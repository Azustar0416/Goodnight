using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Goodnight
{
    // WPF port of NumberFlow's Digit.getDelta, transformTiming and vertical mask.
    // Maxwell Barvian, MIT (NumberFlow-LICENSE.txt), barvian/number-flow c5906cf.
    // Native text stays authoritative for keyboard input, accessibility and the timer.
    internal sealed class NumberFlow : FrameworkElement
    {
        // Samples from packages/number-flow/src/lite.ts. CSS linear() interpolates adjacent stops.
        static readonly double[] curve = {
            0,.005,.019,.039,.066,.096,.129,.165,.202,.24,.278,.316,
            .354,.39,.426,.461,.494,.526,.557,.586,.614,.64,.665,.689,
            .711,.731,.751,.769,.786,.802,.817,.831,.844,.856,.867,.877,
            .887,.896,.904,.912,.919,.925,.931,.937,.942,.947,.951,.955,
            .959,.962,.965,.968,.971,.973,.976,.978,.98,.981,.983,.984,
            .986,.987,.988,.989,.99,.991,.992,.992,.993,.994,.994,.995,
            .995,.996,.996,.9963,.9967,.9969,.9972,.9975,.9977,.9979,.9981,.9982,
            .9984,.9985,.9987,.9988,.9989,1
        };

        static double Ease(double progress)
        {
            if (progress >= 1) return 1;
            double p = Math.Max(0,progress)*(curve.Length-1);
            int i = (int)p;
            return curve[i] + (curve[i+1]-curve[i])*(p-i);
        }

        // A tens column for seconds or clock minutes has six positions, not ten.
        internal static int Delta(int previous, int value, int length, int trend)
        {
            if (trend < 0 && value > previous) return value - length - previous;
            if (trend > 0 && value < previous) return length - previous + value;
            return value - previous;
        }

        sealed class Reel
        {
            internal double Start, End, Position, Alpha, FromAlpha, ToAlpha;
            internal int Length;
        }

        readonly FrameworkElement source;
        readonly TextBox box;
        readonly Reel[] reels = new Reel[8];
        readonly FormattedText[] glyph = new FormattedText[11];
        readonly Stopwatch elapsed = new Stopwatch();
        UIElement original;
        double oldCount, count, dpi;
        int targetCount, duration;
        readonly TextBlock header;
        readonly bool clock;
        internal bool Moving { get { return elapsed.IsRunning; } }

        internal NumberFlow(FrameworkElement source)
        {
            this.source = source;
            box = source as TextBox;
            header = source as TextBlock;
            clock = header != null;
            IsHitTestVisible = false;
            ClipToBounds = true;
            Visibility = Visibility.Collapsed;
            // Bound the fade to the window of the reel, independent of the offscreen glyphs.
            double height = clock ? 88 : 48;
            var mask = new LinearGradientBrush { StartPoint = new Point(0,0), EndPoint = new Point(0,height),
                MappingMode = BrushMappingMode.Absolute };
            mask.GradientStops.Add(new GradientStop(Colors.Transparent,0.02));
            mask.GradientStops.Add(new GradientStop(Colors.Black,clock ? 0.26 : 0.29));
            mask.GradientStops.Add(new GradientStop(Colors.Black,clock ? 0.82 : 0.76));
            mask.GradientStops.Add(new GradientStop(Colors.Transparent,0.98));
            mask.Freeze();
            OpacityMask = mask;
            TextOptions.SetTextHintingMode(this, TextHintingMode.Animated);
            for (int i=0;i<reels.Length;i++) reels[i]=new Reel();
            ((Grid)source.Parent).Children.Add(this);
            source.IsVisibleChanged += delegate { if (!source.IsVisible) Stop(); };
            source.Unloaded += delegate { Stop(); };
            if (box != null)
            {
                box.GotKeyboardFocus += delegate { Stop(); };
                box.PreviewMouseDown += delegate { Stop(); };
            }
        }

        static int Read(string s, int place)
        {
            return place >= s.Length ? 0 : s[s.Length-1-place]-'0';
        }

        int Radix(int place)
        {
            if (clock) return place==1 || place==4 ? 6 : 10; // Extensions can reach 99 h.
            if (box.Name=="Minute" && place==1) return 6;
            if (box.Name=="Hour" && place==1) return 3;
            return 10;
        }

        internal void Stop()
        {
            if (!Moving) return;
            elapsed.Reset();
            CompositionTarget.Rendering -= RenderFrame;
            Visibility = Visibility.Collapsed;
            if (clock) header.ClearValue(TextBlock.TextEffectsProperty);
            else original.Opacity = 1;
        }

        // Snapshot the current visual position on interruption, including partially visible
        // leading digits. Never queue a second roll or change a TextBox's actual value.
        internal void Change(string previous, string next, int trend, bool tick = false)
        {
            if (previous==next) return;
            if (!Motion.Enabled || !source.IsVisible || previous.Length==0 || next.Length==0 ||
                previous.Contains("-") || next.Contains("-") || previous.Length>8 || next.Length>8)
            {
                Stop();
                return;
            }
            bool interrupted = Moving;
            if (!Moving)
            {
                original = clock ? source : box.Template.FindName("PART_ContentHost",box) as UIElement;
                if (original==null) return;
                count = previous.Length;
                for (int i=0;i<reels.Length;i++)
                {
                    reels[i].Position=Read(previous,i);
                    reels[i].Alpha=i<previous.Length ? 1 : 0;
                }
                Visibility = Visibility.Visible;
                if (!clock) original.Opacity = 0;
                CompositionTarget.Rendering += RenderFrame;
            }
            oldCount = count;
            targetCount = next.Length;
            var cutouts = clock ? new TextEffectCollection() : null;
            for (int i=0;i<reels.Length;i++)
            {
                if (clock && (i==2 || i==5)) continue;
                Reel r = reels[i];
                r.Length = Radix(i);
                int from = (int)Math.Round(r.Position);
                int current = ((from%r.Length)+r.Length)%r.Length;
                r.Start = r.Position;
                // A second tick during an hour/minute change must not reverse those reels.
                if (!interrupted || Read(next,i)!=Read(previous,i) || i>=previous.Length)
                    r.End = from + Delta(current, Read(next,i), r.Length, trend);
                r.FromAlpha = r.Alpha;
                r.ToAlpha = i<next.Length ? 1 : 0;
                if (clock && r.Start!=r.End)
                    cutouts.Add(new TextEffect(null,Brushes.Transparent,null,next.Length-i-1,1));
            }
            // Keep the native colons and stationary digits sharp throughout each tick.
            if (clock) header.TextEffects = cutouts;
            duration = tick ? 460 : 740;
            elapsed.Restart();
            InvalidateVisual();
        }

        void RenderFrame(object sender, EventArgs args)
        {
            double t=elapsed.Elapsed.TotalMilliseconds/duration;
            if (t>=1 || !Motion.Enabled) { Stop(); return; }
            double progress=Ease(t);
            count=oldCount+(targetCount-oldCount)*progress;
            foreach (Reel r in reels)
            {
                r.Position = r.Start+(r.End-r.Start)*progress;
                r.Alpha = r.FromAlpha+(r.ToAlpha-r.FromAlpha)*progress;
            }
            InvalidateVisual();
        }

        void PrepareGlyphs()
        {
            double scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (scale == dpi) return;
            dpi = scale;
            var face = new Typeface(TextElement.GetFontFamily(source), TextElement.GetFontStyle(source),
                TextElement.GetFontWeight(source), TextElement.GetFontStretch(source));
            for (int i=0;i<glyph.Length;i++)
                glyph[i]=new FormattedText(i==10 ? ":" : i.ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight,face,
                    TextElement.GetFontSize(source),TextElement.GetForeground(source),scale);
        }

        void DrawDigit(DrawingContext dc, int n, double x, double y, double distance)
        {
            // Segoe UI has proportional alternates (notably 1). Centre each in its tabular cell.
            double left = x+(glyph[0].Width-glyph[n].Width)/2;
            bool fading = distance>0.7;
            if (fading) dc.PushOpacity(Math.Max(0,(1-distance)/0.3));
            dc.DrawText(glyph[n],new Point(left,y));
            if (fading) dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!Moving) return;
            PrepareGlyphs();
            dc.PushClip(new RectangleGeometry(new Rect(RenderSize)));
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
            double width = glyph[0].Width;
            double pitch = glyph[0].Height * (clock ? 0.83 : 0.90);
            double y = clock ? 0 : (ActualHeight-glyph[0].Height)/2;
            double right = clock ? 6*width+2*glyph[10].Width : (ActualWidth+count*width)/2;
            for (int i=0;i<reels.Length;i++)
            {
                if (clock && (i==2 || i==5))
                {
                    right-=glyph[10].Width;
                    continue;
                }
                right-=width;
                Reel r=reels[i];
                if (r.Alpha<=0 || (clock && r.Start==r.End)) continue;
                if (r.Alpha<1) dc.PushOpacity(r.Alpha);
                int low=(int)Math.Floor(r.Position);
                int first=((low%r.Length)+r.Length)%r.Length;
                double top=y-(r.Position-low)*pitch;
                DrawDigit(dc,first,right,top,r.Position-low);
                if (r.Position!=low)
                    DrawDigit(dc,(first+1)%r.Length,right,top+pitch,1-(r.Position-low));
                if (r.Alpha<1) dc.Pop();
            }
            dc.Pop();
        }
    }
}

using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Goodnight
{
    // Only the appearance is persistent. Never restore a timer, target or shutdown option.
    internal sealed class PickerPreference
    {
        readonly string file;
        internal PickerPreference(string path) { file = path; }

        internal static PickerPreference ForUser()
        {
#if TEST || PREVIEW
            return new PickerPreference(null);
#else
            return new PickerPreference(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "Goodnight", "time-input.txt"));
#endif
        }

        internal bool Read()
        {
            if (file == null) return false;
            try { return new FileInfo(file).Length <= 32 && File.ReadAllText(file).Trim()=="ruler"; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal bool Save(bool ruler)
        {
            if (file == null) return true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, ruler ? "ruler" : "wheels");
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }

    // The real TextBox remains the keyboard and automation surface. Pointer changes
    // use the same synchronous SetValue path as presets, never a delayed callback.
    internal sealed class PickerTrack : FrameworkElement
    {
        readonly Grid host;
        readonly TextBox box;   // null for the horizontal ruler
        readonly Action<int> step;
        readonly int cycle;
        const double Pitch = 30;
        int value, wheelDelta, origin;
        bool valid, clock, pressed, dragging;
        double start;
        internal bool Direct { get; private set; }
        internal bool Dragging { get { return dragging; } }
        internal bool IsRuler { get { return box==null; } }
        internal double Position { get { return value + Offset; } }
        double Offset { get { return (double)GetValue(OffsetProperty); } }
        static readonly DependencyProperty OffsetProperty = DependencyProperty.Register(
            "Offset", typeof(double), typeof(PickerTrack),
            new FrameworkPropertyMetadata(0.0,FrameworkPropertyMetadataOptions.AffectsRender, OffsetChanged));

        static void OffsetChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
        {
            var track=(PickerTrack)target;
            // During a physical roll, draw the centre together with the neighbours.
            if (!track.IsRuler) track.box.Opacity = (double)e.NewValue == 0 ? 1 : 0;
        }

        internal PickerTrack(Grid grid, TextBox input, Action<int> change)
        {
            host=grid;
            box=input;
            cycle=IsRuler || box.Name=="Minutes" ? 0 : box.Name=="Hour" ? 24 : 60;
            step=change;
            IsHitTestVisible=false;
            ClipToBounds=true;
            TextOptions.SetTextHintingMode(this,TextHintingMode.Animated);
            host.Children.Add(this);
            host.PreviewMouseWheel += Wheel;
            host.PreviewMouseLeftButtonDown += Down;
            host.PreviewMouseMove += Move;
            host.PreviewMouseLeftButtonUp += Up;
            host.LostMouseCapture += delegate { if (!host.IsMouseCaptured) Cancel(); };
            host.IsVisibleChanged += delegate { if (!host.IsVisible) Reset(); };
            if (IsRuler)
            {
                host.IsKeyboardFocusWithinChanged += delegate { InvalidateVisual(); };
                host.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (!valid) return;
                    if (e.Key==Key.Left || e.Key==Key.Down) Nudge(-1);
                    else if (e.Key==Key.Right || e.Key==Key.Up) Nudge(1);
                    else return;
                    e.Handled=true;
                };
            }
        }

        internal void Enable(bool enabled)
        {
            Reset();
            Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            if (!IsRuler)
            {
                host.Height=enabled ? 88 : 48;
                host.Cursor=enabled ? Cursors.SizeNS : Cursors.IBeam;
                box.Cursor=host.Cursor;
                box.ToolTip = enabled ? "上下拖动或滚动鼠标滚轮，点数字直接输入" : "点数字直接输入，上下键微调";
            }
        }

        internal void Refresh(bool ok, int next, bool byClock, bool animate)
        {
            if (Visibility!=Visibility.Visible) return;
            bool transition=ok && valid && clock==byClock && animate && IsVisible;
            int distance=next-value;
            if (IsRuler && byClock) distance=Wrapped(distance+720,1440)-720;
            if (Direct && !IsRuler && cycle!=0)
                distance=Wrapped(distance+cycle/2,cycle)-cycle/2;
            double previous=Offset;
            value=next;
            valid=ok;
            clock=byClock;
            if (!transition || dragging)
                Slide(0,0);
            else if ((Direct || IsRuler) && distance!=0)
            {
                // Shorten long jumps, retain the live fractional position on reversal.
                double limit=IsRuler ? 30 : 3;
                Slide(Math.Max(-limit,Math.Min(limit,previous-distance)),IsRuler ? 280 : 245);
            }
            else if (!IsRuler && distance!=0)
            {
                Slide(0,0);
                Motion.Enter(this,0,Math.Sign(distance)*5,0.25);
            }
            InvalidateVisual();
        }

        void Slide(double from, int ms)
        {
            Motion.To(this,OffsetProperty,0,ms,from);
        }

        static int Wrapped(int number, int length) { return ((number%length)+length)%length; }
        static int Round(double number) { return (int)Math.Round(number,MidpointRounding.AwayFromZero); }

        void Nudge(int amount)
        {
            if (amount==0 || !valid) return;
            Direct=true;
            try { step(amount); }
            finally { Direct=false; }
            if (!IsRuler && box.IsKeyboardFocused) box.SelectAll();
        }

        void Wheel(object sender, MouseWheelEventArgs e)
        {
            if (Visibility!=Visibility.Visible || !valid || pressed || e.Delta==0 ||
                (Keyboard.Modifiers & ModifierKeys.Control)!=0) return;
            e.Handled=true;
            wheelDelta-=e.Delta;
            int steps=wheelDelta/Mouse.MouseWheelDeltaForOneLine;
            wheelDelta%=Mouse.MouseWheelDeltaForOneLine;
            Nudge(steps);
        }

        double Coordinate(MouseEventArgs e)
        {
            var point=e.GetPosition(host);
            return IsRuler ? point.X : point.Y;
        }

        void Down(object sender, MouseButtonEventArgs e)
        {
            if (Visibility!=Visibility.Visible || !valid) return;
            e.Handled=true;
            if (IsRuler) host.Focus();
            else { box.Focus(); box.SelectAll(); }
            if (host.CaptureMouse()) Begin(Coordinate(e));
        }

        void Move(object sender, MouseEventArgs e)
        {
            if (!pressed || !host.IsMouseCaptured) return;
            if (e.LeftButton!=MouseButtonState.Pressed) { Cancel(); return; }
            Drag(Coordinate(e));
            e.Handled=true;
        }

        void Up(object sender, MouseButtonEventArgs e)
        {
            if (!pressed) return;
            e.Handled=true;
            End(Coordinate(e));
        }

        internal void Begin(double at)
        {
            if (!valid || !IsVisible) return;
            start=at;
            origin=value;
            pressed=true;
            dragging=false;
        }

        internal void Drag(double at)
        {
            if (!pressed || (!dragging && Math.Abs(start-at)<3)) return;
            dragging=true;
            double target=origin + (start-at)/(IsRuler ? ActualWidth/60 : Pitch);
            if (!clock) target=Math.Max(1,Math.Min(1440,target));
            int desired=Round(target);
            int period=IsRuler && clock ? 1440 : cycle;
            int delta=desired-value;
            if (period>0) delta=Wrapped(delta+period/2,period)-period/2;
            Nudge(delta);
            Motion.To(this,OffsetProperty,target-desired,0);
        }

        internal void End(double at)
        {
            if (!pressed) return;
            Drag(at);
            if (!dragging)
            {
                double relative=at-(IsRuler ? ActualWidth : ActualHeight)/2;
                int delta=IsRuler ? Round(relative*60/ActualWidth) :
                    relative < -19 ? -1 : relative > 19 ? 1 : 0;
                Nudge(delta);
            }
            Cancel();
        }

        void Cancel()
        {
            if (!pressed) return;
            bool settle=dragging;
            pressed=dragging=false;
            if (host.IsMouseCaptured) host.ReleaseMouseCapture();
            if (settle) Slide(Offset,155);
        }

        void Reset()
        {
            Cancel();
            Slide(0,0);
            wheelDelta=0;
        }

        static readonly Typeface face=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,
            FontWeights.SemiBold,FontStretches.Normal);
        static readonly Typeface labelFace=new Typeface("Segoe UI");
        static SolidColorBrush Ink(byte r, byte g, byte b)
        {
            var brush=new SolidColorBrush(Color.FromRgb(r,g,b));
            brush.Freeze();
            return brush;
        }
        static readonly Brush text=Ink(243,244,255), violet=Ink(189,181,255),
            minor=Ink(101,122,164), major=Ink(166,185,225);
        readonly System.Collections.Generic.Dictionary<string,FormattedText> cache=
            new System.Collections.Generic.Dictionary<string,FormattedText>();
        double dpi;

        FormattedText Glyph(string label)
        {
            FormattedText glyph;
            if (cache.TryGetValue(label,out glyph)) return glyph;
            if (cache.Count>=96) cache.Clear();
            glyph=new FormattedText(label,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                IsRuler ? labelFace : face,IsRuler ? 11.5 : 28,IsRuler ? major : text,dpi);
            cache[label]=glyph;
            return glyph;
        }

        void DrawColumn(DrawingContext dc)
        {
            double position=Position;
            int first=(int)Math.Floor(position);
            for (int n=first-1;n<=first+2;n++)
            {
                if (cycle==0 && (n<1 || n>1440)) continue;
                double distance=n-position, d=Math.Abs(distance);
                if (d>=1.48 || (Offset==0 && n==value)) continue;
                string label=cycle==0 ? n.ToString(CultureInfo.InvariantCulture)
                    : Wrapped(n,cycle).ToString("00",CultureInfo.InvariantCulture);
                var glyph=Glyph(label);
                double near=1-Math.Min(1,d);
                double scale=(14+14*near)/28;
                double y=ActualHeight/2+distance*Pitch;
                dc.PushTransform(new TranslateTransform(ActualWidth/2,y));
                dc.PushTransform(new ScaleTransform(scale,scale));
                dc.PushOpacity((0.68+near*0.32)*Math.Min(1,(1.48-d)/0.48));
                dc.DrawText(glyph,new Point(-glyph.Width/2,-glyph.Height/2));
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
        }

        void DrawScale(DrawingContext dc)
        {
            double center=ActualWidth/2, spacing=ActualWidth/60, position=Position;
            int first=(int)Math.Floor(position);
            for (int tick=first-33;tick<=first+33;tick++)
            {
                if (!clock && (tick<1 || tick>1440)) continue;
                double x=center+(tick-position)*spacing;
                double edge=Math.Min(x,ActualWidth-x);
                if (edge<=0) continue;
                bool longMark=tick%5==0, quarter=tick%15==0;
                double height=quarter ? 15 : longMark ? 12 : 6;
                dc.PushOpacity(Math.Min(1,edge/28));
                dc.DrawRoundedRectangle(longMark ? major : minor,null,
                    new Rect(x-0.5,10-height/2,1,height),0.5,0.5);
                if (quarter && edge>12)
                {
                    int t=Wrapped(tick,1440);
                    string label=clock ? string.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}",t/60,t%60)
                        : tick.ToString(CultureInfo.InvariantCulture);
                    var glyph=Glyph(label);
                    dc.PushOpacity(Math.Min(1,(edge-12)/13));
                    dc.DrawText(glyph,new Point(x-glyph.Width/2,20));
                    dc.Pop();
                }
                dc.Pop();
            }
            dc.PushOpacity(0.17);
            dc.DrawRoundedRectangle(violet,null,new Rect(center-3.5,0,7,21),3.5,3.5);
            dc.Pop();
            double width=host.IsKeyboardFocusWithin ? 3.5 : 2.5;
            dc.DrawRoundedRectangle(violet,null,new Rect(center-width/2,0,width,21),width/2,width/2);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!valid || ActualWidth<=0 || ActualHeight<=0) return;
            double scale=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (scale!=dpi) { dpi=scale; cache.Clear(); }
            if (IsRuler) DrawScale(dc);
            else DrawColumn(dc);
        }
    }
}

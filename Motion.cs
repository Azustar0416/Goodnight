using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Goodnight
{
    // Visual transitions only. The timer and input values are always committed synchronously.
    internal static class Motion
    {
        // Microsoft Fluent UI motion tokens, mapped to WPF KeySpline. See FluentUI-LICENSE.txt.
        // https://github.com/microsoft/fluentui/tree/master/packages/tokens/src/global
        sealed class Curve : IEasingFunction
        {
            readonly KeySpline spline;
            internal Curve(double x1, double y1, double x2, double y2)
            {
                spline = new KeySpline(x1, y1, x2, y2);
                spline.Freeze();
            }
            public double Ease(double t) { return spline.GetSplineProgress(t); }
        }
        static readonly IEasingFunction ease = new Curve(0.33,0,0.1,1);    // curveDecelerateMin
        static readonly IEasingFunction slide = new Curve(0.33,0,0.67,1);  // curveEasyEase
        static readonly IEasingFunction arrive = new Curve(0.1,0.9,0.2,1); // curveDecelerateMax
        const int Faster = 100, Fast = 150, Normal = 200, Gentle = 250;
        static readonly DependencyPropertyDescriptor pressed =
            DependencyPropertyDescriptor.FromProperty(ButtonBase.IsPressedProperty, typeof(Button));

        internal static bool Enabled
        {
            get { return SystemParameters.ClientAreaAnimation; }
        }

        // Use the interpolated value on interruption, never queue animations behind clicks.
        internal static void To(DependencyObject target, DependencyProperty property, double end, int ms,
                       double? start = null, IEasingFunction curve = null)
        {
            double from = start ?? (double)target.GetValue(property);
            // A local base value must survive FillBehavior.Stop (SetCurrentValue can be discarded).
            target.SetValue(property, end);
            DoubleAnimation animation = null;
            if (ms > 0 && Enabled && Math.Abs(from - end) > 0.001)
            {
                animation = new DoubleAnimation(from, end, TimeSpan.FromMilliseconds(ms)) {
                    EasingFunction = curve ?? ease, FillBehavior = FillBehavior.Stop
                };
            }
            ((IAnimatable)target).BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        static TranslateTransform Offset(UIElement item)
        {
            TranslateTransform t = item.RenderTransform as TranslateTransform;
            if (t == null || t.IsFrozen) item.RenderTransform = t = new TranslateTransform();
            return t;
        }

        static FrameworkElement Part(Control button, string name)
        {
            return (FrameworkElement)button.Template.FindName(name, button);
        }

        static void Fade(UIElement item, double opacity, int ms, double? from = null)
        {
            To(item, UIElement.OpacityProperty, opacity, ms, from);
        }

        static void PaintButton(Button b, bool animate, bool? pointer = null)
        {
            if (!b.IsLoaded || !b.IsVisible) return;
            b.ApplyTemplate();
            bool down = b.IsPressed && b.IsEnabled;
            bool hover = (pointer ?? b.IsMouseOver) && b.IsEnabled;
            bool raised = b.BorderThickness.Top > 0;
            bool selected = (string)b.Tag == "on";
            int ms = !animate ? 0 : down ? Faster : hover ? Fast : Normal;
            // Limit the travel to one DIP, the depth of the slim button base.
            double y = down ? (raised ? 1.0 : 0.8) : hover ? (raised ? -1.0 : -0.9) : 0;
            To(Offset(Part(b,"Face")), TranslateTransform.YProperty, y, ms);
            Fade(Part(b,"Light"), hover && !down ? 1 : 0, ms);
            Fade(Part(b,"Shade"), down ? 1 : 0, down ? ms : Math.Min(ms, Fast));
            Fade(Part(b,"Selected"), selected && raised ? 1 : 0, animate ? Normal : 0);
            if (b.Tag != null)
                Fade(Part(b,"Label"), selected || hover ? 1 : raised ? 0.84 : 0.70, ms);
        }

        internal static void Select(Button b, bool selected)
        {
            string state = selected ? "on" : "";
            if (Equals(b.Tag, state)) return;
            b.Tag = state;
            PaintButton(b, true);
        }

        static void PaintSwitch(CheckBox box, bool animate)
        {
            if (!box.IsLoaded || !box.IsVisible) return;
            box.ApplyTemplate();
            bool on = box.IsChecked == true;
            To(Offset(Part(box,"Handle")), TranslateTransform.XProperty, on ? 19 : 0, animate ? Normal : 0, null, slide);
            Fade(Part(box,"Lit"), on ? 1 : 0, animate ? Normal : 0);
        }

        internal static void Attach(DependencyObject root, Window window)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                var b = child as Button;
                var box = child as CheckBox;
                var field = child as TextBox;
                if (b != null)
                {
                    b.Loaded += delegate { PaintButton(b, false); };
                    b.IsVisibleChanged += delegate { PaintButton(b, false); };
                    b.MouseEnter += delegate { PaintButton(b, true, true); };
                    b.MouseLeave += delegate { PaintButton(b, true, false); };
                    b.IsEnabledChanged += delegate { PaintButton(b, true); };
                    EventHandler change = delegate { PaintButton(b, true); };
                    pressed.AddValueChanged(b, change);
                    window.Closed += delegate { pressed.RemoveValueChanged(b, change); };
                }
                else if (box != null)
                {
                    box.Loaded += delegate { PaintSwitch(box, false); };
                    box.IsVisibleChanged += delegate { PaintSwitch(box, false); };
                    box.Checked += delegate { PaintSwitch(box, true); };
                    box.Unchecked += delegate { PaintSwitch(box, true); };
                    box.MouseEnter += delegate { Fade(Part(box,"Light"), 1, Fast); };
                    box.MouseLeave += delegate { Fade(Part(box,"Light"), 0, Normal); };
                }
                else if (field != null)
                {
                    Action paint = delegate {
                        if (field.IsLoaded)
                            Fade(Part(field,"Input"), field.IsKeyboardFocusWithin ? 1 : field.IsMouseOver ? 0.38 : 0, Fast);
                    };
                    field.MouseEnter += delegate { paint(); };
                    field.MouseLeave += delegate { paint(); };
                    field.IsKeyboardFocusWithinChanged += delegate { paint(); };
                }
                else if (child is DependencyObject) Attach((DependencyObject)child, window);
            }
        }

        internal static void Tab(Grid pill, bool right, bool animate)
        {
            To(Offset(pill), TranslateTransform.XProperty, right ? pill.ActualWidth : 0,
                animate ? Gentle : 0, null, slide);
        }

        internal static void ChangeLabel(Button button)
        {
            if (button.IsLoaded && button.IsVisible)
                Enter(Part(button,"Label"), 0, 5, 0.45);
        }

        internal static void Enter(UIElement content, double dx, double dy, double opacity)
        {
            if (!content.IsVisible || !Enabled) return;
            var t = Offset(content);
            To(t, TranslateTransform.XProperty, 0, Gentle, dx, arrive);
            To(t, TranslateTransform.YProperty, 0, Gentle, dy, arrive);
            Fade(content, (double)content.GetAnimationBaseValue(UIElement.OpacityProperty), Normal, opacity);
        }

        // Snapshot only the small editor. The outgoing boxes leave the keyboard and
        // automation trees immediately. A reversal starts from the current composite.
        internal static void LeaveEditor(Grid editors, Image leaving, int direction)
        {
            if (!editors.IsVisible || !Enabled || editors.ActualWidth<=0 || editors.ActualHeight<=0)
            {
                leaving.Source = null;
                return;
            }
            var dpi = VisualTreeHelper.GetDpi(editors);
            var frame = new RenderTargetBitmap((int)Math.Ceiling(editors.ActualWidth*dpi.DpiScaleX),
                (int)Math.Ceiling(editors.ActualHeight*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,
                PixelFormats.Pbgra32);
            var image = new DrawingVisual();
            // VisualBrush absolute coordinates include the source offset in its parent.
            // Keep the viewport fixed even when a previous slide overflows that rectangle.
            Vector offset=VisualTreeHelper.GetOffset(editors);
            var brush = new VisualBrush(editors) {
                ViewboxUnits=BrushMappingMode.Absolute,
                Viewbox=new Rect(new Point(offset.X,offset.Y),editors.RenderSize)
            };
            using (var dc=image.RenderOpen())
                dc.DrawRectangle(brush,null,new Rect(editors.RenderSize));
            frame.Render(image);
            frame.Freeze();
            leaving.Source=frame;
            To(Offset(leaving),TranslateTransform.YProperty,-direction*26,Gentle,0,slide);
            Fade(leaving,0,Normal,1);
        }

        internal static void EnterEditor(UIElement next, int direction)
        {
            if (!next.IsVisible || !Enabled) return;
            To(Offset(next),TranslateTransform.YProperty,0,340,direction*24,ease);
            To(next,UIElement.OpacityProperty,1,280,0,slide);
        }

        internal static void FieldWidth(TextBox input, int width, bool animate)
        {
            if ((double)input.GetAnimationBaseValue(FrameworkElement.WidthProperty) == width && animate) return;
            To(input,FrameworkElement.WidthProperty,width,animate ? Gentle : 0);
        }
    }
}

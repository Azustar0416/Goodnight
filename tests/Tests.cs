using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Goodnight
{
    internal sealed class FakeMachine : IMachine
    {
        public DateTime Local = new DateTime(2026, 12, 23, 22, 15, 0, DateTimeKind.Local);
        public long Milliseconds;
        public int Calls;
        public bool Awake;
        public string Failure;
        public Moment Now { get { return new Moment(Local.ToUniversalTime(), Milliseconds); } }
        public void Skip(int ms) { Local = Local.AddMilliseconds(ms); Milliseconds += ms; }
        public bool KeepAwake(bool enable) { Awake = enable; return true; }
        public void RequestShutdown(Action<string> done) { Calls++; done(Failure); }
    }

    internal static class Tests
    {
        static int passes;
        static string dest;
        static Window window;
        static View view;
        static FakeMachine pc;
        static T Get<T>(string key) where T:class { return (T)window.FindName(key); }
        static string Label(string name) { return Get<TextBlock>(name).Text; }
        static void Check(bool test, string spec)
        {
            if (!test) throw new ApplicationException("FAIL " + spec);
            Console.WriteLine("PASS " + spec);
            passes++;
        }

        static void Press(string name)
        {
            var button = Get<Button>(name);
            if (!button.IsEnabled || !button.IsVisible) throw new Exception("Not clickable: " + name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
        }

        static void Pump(int ms)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        static void Snapshot(string file, double scale, bool settle = true)
        {
            if (settle) Pump(790);
            window.UpdateLayout();
            var body = Get<Grid>("Surface");
            int w = (int)Math.Round(body.ActualWidth*scale);
            int h = (int)Math.Round(body.ActualHeight*scale);
            var img = new RenderTargetBitmap(w,h,96*scale,96*scale,PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var ctx = visual.RenderOpen())
            {
                ctx.DrawRectangle(new VisualBrush(body), null, new Rect(0,0,body.ActualWidth,body.ActualHeight));
            }
            img.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(img));
            using (Stream s = File.Create(Path.Combine(dest, file+".png"))) png.Save(s);
        }

        static void Unit()
        {
            var zone = TimeZoneInfo.CreateCustomTimeZone("Test",TimeSpan.FromHours(8),"Test","Test");
            var utc = new DateTime(2026,12,31,15,59,59,DateTimeKind.Utc);
            DateTime result;
            Check(Schedule.Next(utc,zone,0,0,out result) && result == utc.AddSeconds(1), "midnight and year boundary");
            Check(Schedule.Next(utc.AddSeconds(1),zone,0,0,out result) && result == utc.AddSeconds(1).AddDays(1), "equal time rolls forward");
            Check(!Schedule.Next(utc,zone,24,0,out result) && !Schedule.Next(utc,zone,23,60,out result), "out of range");
            var eastern = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
            DateTime spring = new DateTime(2026,3,8,6,0,0,DateTimeKind.Utc);
            Check(Schedule.Next(spring,eastern,2,30,out result) && result == spring.AddDays(1).AddMinutes(30),
                  "spring missing hour selects the next valid day");
            Check(Schedule.Next(spring.AddHours(-4),eastern,2,30,out result) && result == spring.AddDays(1).AddMinutes(30),
                  "spring missing hour tomorrow can reach the following day");
            DateTime fall = new DateTime(2026,11,1,5,45,0,DateTimeKind.Utc);
            Check(Schedule.Next(fall,eastern,1,30,out result) && result == fall.AddMinutes(45),
                  "autumn repeated hour picks the earliest future occurrence");
            int n;
            Check(!Schedule.Number(" 1",1,1440,out n) && !Schedule.Number("",1,1440,out n) &&
                !Schedule.Number("-1",1,1440,out n) && !Schedule.Number("1.2",1,1440,out n), "no invalid numeric input");
            Check(Schedule.Clock(3600001) == "01:00:01" && Schedule.Clock(86400000) == "24:00:00" &&
                Schedule.Clock(-1) == "00:00:00", "round up, no wrapping at 24h");
            var plan = new TimerPlan();
            plan.Start(new Moment(utc,0),90000,null,false);
            Check(plan.Left(new Moment(utc.AddHours(4),1000)) == 89000, "countdown independent of clock adjustments");
            Check(plan.Advance(new Moment(utc,30000),true) == Step.Warn && plan.Advance(new Moment(utc,31000),true) == Step.Waiting,
                "warning once at one minute");
            Check(plan.Extend(new Moment(utc,31000),5) && plan.Advance(new Moment(utc,330000),true) == Step.Warn, "extension rearms warning");
            Check(plan.Advance(new Moment(utc,400000),true) == Step.Missed && !plan.Active, "long gap skips overdue action");
            plan.Start(new Moment(utc,0),0,utc.AddHours(2),false);
            Check(plan.Advance(new Moment(utc.AddHours(2),500),false)==Step.Missed,"wall clock jump beyond target is not executed");
            plan.Start(new Moment(utc,0),1200,null,false);
            Check(plan.Advance(new Moment(utc,1199),false)==Step.Waiting && plan.Advance(new Moment(utc,1200),false)==Step.Due
                && plan.Advance(new Moment(utc,1201),false)==Step.Waiting,"due once, never early");
        }

        static FrameworkElement Part(string name, string part)
        {
            var control = Get<Control>(name);
            return (FrameworkElement)control.Template.FindName(part,control);
        }

        static void Pointer(string name, RoutedEvent action)
        {
            var args = new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount);
            args.RoutedEvent = action;
            Get<Button>(name).RaiseEvent(args);
        }

        static void ThinEdges()
        {
            var edge = Get<Border>("WindowEdge");
            Check(edge != null && edge.BorderThickness == new Thickness(2) && !edge.IsHitTestVisible,
                "A1 single 2 DIP outer rim leaves the hit area unchanged");
            foreach (var name in new[] {"Minus", "Plus", "Quick0", "Quick1", "Quick2", "Quick3", "Start"})
            {
                Check(Part(name,"Face").Margin == new Thickness(0,0,0,1) &&
                      ((Border)Part(name,"Shell")).BorderThickness == new Thickness(1) &&
                      ((Border)Part(name,"Light")).BorderThickness == new Thickness(1),
                      "A2 1 DIP edge, highlight and base on " + name);
            }
            Check(((Border)Part("Quick1","Selected")).BorderThickness == new Thickness(1) &&
                  Get<Border>("Field").BorderThickness == new Thickness(1) &&
                  Get<TextBox>("Minutes").Width == 54, "A3 selected preset and time editor match the design");
        }

        static void Transitions()
        {
            bool animate = SystemParameters.ClientAreaAnimation;
            Pump(100);
            var pill = Get<Grid>("ModePill");
            Press("Absolute");
            Pump(110);
            double x = pill == null ? -1 : pill.RenderTransform.Value.OffsetX;
            bool slides = pill != null && (!animate || (x > 0 && x < pill.ActualWidth));
            Console.WriteLine("Tab midpoint X = " + x);
            Snapshot("Slide",1.5,false);
            Pump(340);
            bool lands = pill != null && Math.Abs(pill.RenderTransform.Value.OffsetX - pill.ActualWidth) < 0.5;
            Press("Duration"); Pump(80);
            double before = pill == null ? -1 : pill.RenderTransform.Value.OffsetX;
            Press("Absolute");
            bool continuous = pill != null && (!animate || Math.Abs(before - pill.RenderTransform.Value.OffsetX) < 1);
            Console.WriteLine("probe width={0} lands={1} before={2} after={3}",pill == null ? -1 : pill.ActualWidth, lands,before, pill == null ? -1 : pill.RenderTransform.Value.OffsetX);
            Press("Duration"); Pump(770);
            bool back = pill != null && Math.Abs(pill.RenderTransform.Value.OffsetX) < 0.5;
            Press("Quick2");
            Pump(90);
            var selected = Part("Quick2","Selected");
            var mask = Get<TextBlock>("Digits").TextEffects;
            bool rolling = Flow("Digits").Moving && Flow("Minutes").Moving && mask!=null && mask.Count==2;
            bool fades = selected != null && selected.Opacity > 0 && selected.Opacity < 1;
            Snapshot("Preset",1.5,false);
            Pump(750);
            bool settled = !animate || (rolling && !Flow("Digits").Moving && !Flow("Minutes").Moving &&
                selected.Opacity == 1 && Get<TextBlock>("Digits").Opacity == 1);
            Press("Quick0"); Press("Quick3"); Press("Quick1");
            Pump(340);
            bool final = Label("Digits")=="00:30:00" && Get<TextBox>("Minutes").Text=="30" &&
                !view.Plan.Active && pc.Calls == 0 && Get<StackPanel>("DurationBox").IsVisible;
            Pointer("Quick0", UIElement.MouseEnterEvent);
            Pump(65);
            var face = Part("Quick0","Face");
            var light = Part("Quick0","Light");
            bool hover = face != null && light != null && face.RenderTransform.Value.OffsetY < 0 &&
                light.Opacity > 0 && light.Opacity < 1;
            Snapshot("Hover",1.5);
            bool held = face != null && light != null && face.RenderTransform.Value.OffsetY < 0 &&
                face.RenderTransform.Value.OffsetY >= -1 && light.Opacity == 1;
            Pointer("Quick0", UIElement.MouseLeaveEvent);
            Pump(340);
            bool released = face != null && face.RenderTransform.Value.OffsetY == 0 && light.Opacity == 0;
            Console.WriteLine("Motion probes: U1={0} U2={1} U3={2} G1={3}", slides && lands && continuous && back,
                !animate || (rolling && fades && settled), (!animate || hover) && held && released, final);
            Check(final, "G1 rapid input commits last choice without arming");
            Check(slides && lands && continuous && back, "U1 mode pill travels, reverses continuously and lands");
            Check(!animate || (rolling && fades && settled), "U2 only changed digits roll and selected key fades then settles");
            Check((!animate || hover) && held && released, "U3 pointer enter lifts and lights progressively, leave restores");
            Check(Part("Quick1","Selected").Opacity == 1 && Part("Quick3","Selected").Opacity == 0,
                "only most recent preset remains selected");
            Press("Options");
            var toggle = Get<CheckBox>("Only");
            toggle.IsChecked=true;
            Pump(90);
            var handle = Part("Only","Handle");
            double mid = handle.RenderTransform.Value.OffsetX;
            toggle.IsChecked=false;
            Pump(330);
            Check((!animate || (mid > 0 && mid < 19)) && handle.RenderTransform.Value.OffsetX == 0,
                "switch reverses and returns to its initial position");
            Press("Done");
            Pump(330);
            Press("Quick0");
            Get<TextBox>("Minutes").Text = "0";
            Check(Label("Digits") == "--:--:--" && !Flow("Digits").Moving && !Flow("Minutes").Moving &&
                !Get<Button>("Start").IsEnabled, "invalid direct edit stops an interrupted digit roll");
            Press("Quick1"); Pump(330);

            var rim = Get<Border>("Field").BorderBrush as SolidColorBrush;
            Check(rim != null && rim.Color == Color.FromRgb(0x30,0x3F,0x62),
                "A4 correcting an invalid time restores the thin editor rim");

            // Exercise actual WPF state notifications on this test window without sending system input.
            var key = Get<Button>("Quick0");
            var setPressed = typeof(System.Windows.Controls.Primitives.ButtonBase).GetProperty("IsPressed").GetSetMethod(true);
            setPressed.Invoke(key,new object[]{true}); Pump(165);
            var shade = Part("Quick0","Shade");
            Check(shade.Opacity==1 && face.RenderTransform.Value.OffsetY > 0 &&
                face.RenderTransform.Value.OffsetY <= face.Margin.Bottom, "press stays within the thin base");
            Snapshot("Pressed", 1.5, false);
            setPressed.Invoke(key,new object[]{false}); Pump(320);
            Check(shade.Opacity==0 && face.RenderTransform.Value.OffsetY==0, "release restores face");
            Pointer("Quick0",UIElement.MouseEnterEvent); Pump(90);
            key.IsEnabled=false; Pump(300);
            Check(light.Opacity==0 && face.RenderTransform.Value.OffsetY==0, "disable removes hover");
            key.IsEnabled=true;
            Press("Absolute"); Pump(780);
            Press("Quick2"); Pump(65);
            var saved = pc.Local;
            bool moving = Flow("Digits").Moving;
            pc.Skip(1000); view.Tick();
            Check(Label("Digits")=="01:14:59" && (!animate ||
                (moving && Flow("Digits").Moving && Flow("Minute").Moving)),
                "U4 idle second updates exact wall time without cutting the active roll");
            Pump(780);
            Check(Label("Digits")=="01:14:59" && !Flow("Digits").Moving && !Flow("Minute").Moving &&
                Get<TextBlock>("Digits").Opacity==1, "wall-clock transition settles after tick");
            pc.Local=saved;
            Press("Quick1"); Press("Duration"); Pump(790);
        }

        static NumberFlow Flow(string name)
        {
            return (NumberFlow)((Grid)Get<FrameworkElement>(name).Parent).Children[1];
        }

        // Inspect the pixels above/below the normal glyphs, not the bound values.
        // An entire field fading in or moving up a few pixels cannot pass this check.
        static int MovingInk(string name, bool header = false)
        {
            var label = Get<FrameworkElement>(name);
            var area = Get<Grid>("Surface");
            var offset = label.TranslatePoint(new Point(), area);
            int width = (int)Math.Round(label.ActualWidth * 2);
            int height = (int)Math.Round(label.ActualHeight * 2);
            var viewbox = new Rect(offset.X, offset.Y, width/2.0, height/2.0);
            var image = new RenderTargetBitmap(width, height, 192,192,PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var paint = new VisualBrush(area);
                dc.DrawRectangle(paint,null,new Rect(-viewbox.X,-viewbox.Y,area.ActualWidth,area.ActualHeight));
            }
            image.Render(visual);
            var pixels = new byte[width*height*4];
            image.CopyPixels(pixels,width*4,0);
            int count=0;
            for (int y=0; y<height; y++)
            {
                if (header ? (y>=40 && y<=148) : (y>=25 && y<=77)) continue;
                for (int x=0; x<width; x++)
                {
                    int i = (y*width+x)*4;
                    if (pixels[i+2]>100 && pixels[i+1]>100 && pixels[i+3]>80) count++;
                }
            }
            return count;
        }

        static void InspectDigits()
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            int normal = MovingInk("Minutes");
            Press("Quick2");
            int hits=0, hero=0;
            for(int i=0;i<6;i++)
            {
                Pump(38);
                int center=MovingInk("Minutes");
                int clock=MovingInk("Digits",true);
                Console.WriteLine("M1 sample {0} center {1} clock {2} static {3}", i,center,clock,normal);
                if (center>normal+6) hits++;
                if (clock>15) hero++;
            }
            Pump(750);
            Check(hits>=2 && MovingInk("Minutes")==normal && Get<TextBox>("Minutes").Text=="60",
                "M1 center actually rolls through multiple frames then rests at 60");
            Check(hero>=2 && MovingInk("Digits",true)==0 && Label("Digits")=="01:00:00",
                "M2 hero pixels roll then settle at one hour");
            Press("Quick1"); Pump(750);
        }

        static void CheckRolls()
        {
            bool enabled = SystemParameters.ClientAreaAnimation;
            Check(NumberFlow.Delta(0,5,6,-1)==-1 && NumberFlow.Delta(5,0,6,1)==1 &&
                NumberFlow.Delta(0,9,10,-1)==-1, "M3 59 to 00 is one step in each direction");
            var input = Get<TextBox>("Minutes");
            Press("Plus"); Pump(90);
            Check(input.Text=="35" && (!enabled || (Flow("Minutes").Moving && Flow("Digits").Moving)),
                "M4 plus rolls both values and commits immediately");
            Snapshot("Plus",1.5,false);
            Press("Minus"); Pump(75);
            Check(input.Text=="30" && (!enabled || Flow("Minutes").Moving) && !view.Plan.Active,
                "M5 minus reverses while rolling");
            Press("Quick3"); Pump(130);
            Snapshot("Grow",1.5,false);
            Press("Quick2"); Pump(80); Press("Quick3"); Pump(790);
            Check(input.Text=="120" && input.Width==66 && !Flow("Minutes").Moving &&
                Part("Minutes","PART_ContentHost").Opacity==1 && Label("Digits")=="02:00:00",
                "M6 interrupted two to three digits leaves real text and expected width");
            Press("Absolute"); Pump(760); Press("Quick0");
            int h=0, m=0;
            for(int i=0;i<6;i++)
            {
                Pump(38);
                if (MovingInk("Hour")>6) h++;
                if (MovingInk("Minute")>6) m++;
                if(i==2) Snapshot("TimeChange",1.5,false);
            }
            Check(!enabled || (h>=2 && m>=2), "M7 both hour and minute fields roll on a clock preset");
            Press("Quick3"); Pump(770); Press("Minus"); Pump(90);
            Check(Get<TextBox>("Hour").Text=="23" && Get<TextBox>("Minute").Text=="55" &&
                (!enabled || (Flow("Hour").Moving && Flow("Minute").Moving)), "M8 midnight reverse adjustment");
            Press("Quick1"); Press("Duration");
            Check(!Flow("Hour").Moving && !Flow("Minute").Moving, "M9 hidden fields release animation");
            Press("Quick1"); Pump(770); Press("Start");
            var saved = pc.Local; long savedMs = pc.Milliseconds;
            pc.Skip(1000); view.Tick(); Pump(85);
            Check(Label("Digits")=="00:29:59" && (!enabled || (Flow("Digits").Moving && MovingInk("Digits",true)>15)),
                "M10 running minute boundary visibly rolls to 29:59");
            Snapshot("Rollover",1.5,false); Pump(470);
            pc.Skip(1000); view.Tick(); Pump(90);
            Check(Label("Digits")=="00:29:58" && (!enabled || Flow("Digits").Moving),
                "M11 normal second rolls in a running timer");
            Press("More5"); Pump(70);
            Check(Label("Digits")=="00:34:58" && (!enabled || Flow("Digits").Moving) &&
                view.Plan.Left(pc.Now)==2098000, "M12 mid-roll extension changes true remaining time immediately");
            Press("Cancel"); pc.Local=saved; pc.Milliseconds=savedMs;
            Press("Quick3"); Pump(50); input.Text="25";
            Check(!Flow("Minutes").Moving && Part("Minutes","PART_ContentHost").Opacity==1 &&
                Label("Digits")=="00:25:00" && !view.Plan.Active, "M13 typing restores editable text immediately");
            Press("Quick1"); Pump(770);
        }

        static void Interaction()
        {
            Check(Label("Digits")=="00:30:00" && Label("When").Contains("22:45") && pc.Calls==0 && !pc.Awake, "idle preview and unarmed launch");
            Console.WriteLine("Layout: " + Get<Grid>("Surface").ActualWidth + " x " + Get<Grid>("Surface").ActualHeight +
                " DIP; system scale " + PresentationSource.FromVisual(window).CompositionTarget.TransformToDevice.M11);
            Snapshot("Home",1.5); Snapshot("Small",1);
            ThinEdges();
            Transitions();
            InspectDigits();
            CheckRolls();
            Press("Quick0");
            Check(Label("Digits")=="00:15:00", "15 minute preset");
            Press("Quick2"); Press("Plus");
            Check(Label("Digits")=="01:05:00", "hour preset and increment");
            Press("Minus"); Press("Quick3");
            Check(Label("Digits")=="02:00:00", "decrement and two hour preset");
            var input = Get<TextBox>("Minutes");
            foreach (string invalid in new[] { "0","", "1441", "abc" })
            {
                input.Text = invalid;
                Check(!Get<Button>("Start").IsEnabled && Label("Digits")=="--:--:--", "invalid minutes: '"+invalid+"'");
            }
            input.Text="1440"; Check(Label("Digits")=="24:00:00","max duration");
            Press("Quick1"); Press("Start");
            Check(pc.Awake && view.Plan.Active && pc.Calls==0,"starting holds awake and never schedules system shutdown");
            pc.Skip(15000); view.Tick(); Press("Pause");
            pc.Skip(270000); view.Tick();
            Check(Label("Digits")=="00:29:45" && !pc.Awake && view.Plan.Paused, "pause freezes time and releases awake");
            Press("More10"); Press("Pause");
            Check(Label("Digits")=="00:39:45" && pc.Awake,"extend while paused and resume");
            pc.Skip(740000); view.Tick();
            Snapshot("Running",1.5);
            Press("ToTray");
            Check(!window.IsVisible && view.Plan.Active, "tray hide preserves plan");
            view.Restore();
            Press("Close");
            window.Dispatcher.Invoke(new Action(delegate{}), DispatcherPriority.ApplicationIdle);
            Check(!window.IsVisible && view.Plan.Active, "close hides without losing plan");
            view.Restore(); Press("Cancel");
            pc.Skip(3000000); view.Tick();
            Check(pc.Calls==0 && !pc.Awake && !view.Plan.Active,"cancel leaves no action behind");
            Press("Absolute"); Press("Quick3");
            Check(Label("When").Contains("明天 00:00"),"next day clearly labelled");
            Snapshot("Clock",1.5);
            Get<TextBox>("Hour").Text="25";
            Check(!Get<Button>("Start").IsEnabled,"invalid time disables action");
            Press("Quick3"); Press("Minus");
            Check(Get<TextBox>("Hour").Text=="23" && Get<TextBox>("Minute").Text=="55","midnight wraps both fields");
            Press("Plus"); Press("Start");
            Check(view.Plan.Active && Label("When").Contains("明天 00:00:00"),"scheduled clock target is exact");
            Press("Cancel");
            pc.Local = new DateTime(2026,12,23,23,59,45,DateTimeKind.Local);
            Press("Start");
            Check(!view.Plan.Active && Label("DialogTitle").Contains("不足"), "near deadline requires confirmation");
            pc.Skip(16000); Press("Confirm");
            Check(!view.Plan.Active && pc.Calls==0 && Label("DialogTitle").Contains("太近"), "expired confirmation cannot trigger shutdown");
            Press("Confirm");
            pc.Local = new DateTime(2026,12,24,22,10,0,DateTimeKind.Local);
            Press("Start"); Press("Pause");
            long atPause = view.Plan.Left(pc.Now);
            pc.Skip(125000); Press("Pause");
            Check(view.Plan.Left(pc.Now)==atPause && pc.Awake, "paused wall timer preserves the remaining duration");
            Press("Cancel"); Press("Duration");

            Press("Immediate");
            Check(!view.Plan.Active && pc.Calls==0,"immediate requires confirmation");
            Snapshot("Confirm",1.5);
            Press("Back"); Press("Immediate"); Press("Confirm");
            Check(Label("Digits")=="00:00:10" && pc.Calls==0,"confirmed immediate still has grace period");
            Press("Cancel");
            Press("Reminder");
            Snapshot("Options",1.5);
            Get<CheckBox>("Awake").IsChecked=false;
            Get<CheckBox>("Only").IsChecked=true;
            Press("Done");
            Check(!Get<Button>("Immediate").IsVisible,"remind only hides shutdown action");
            input.Text="1";
            Press("Start");
            Check(!pc.Awake && view.Plan.RemindOnly,"sleep hold optional and remind mode active");
            for(int i=0;i<61;i++) { pc.Skip(1000); view.Tick(); }
            Check(Label("DialogTitle")=="时间到了" && pc.Calls==0,"remind mode never calls shutdown");
            Press("Confirm"); Press("Options");
            Get<CheckBox>("Only").IsChecked=false;
            Get<CheckBox>("Awake").IsChecked=true;
            Press("Done");
            input.Text="2";
            Press("Start"); Press("ToTray"); pc.Skip(60000); view.Tick();
            Check(window.IsVisible && Label("Status")=="即将关机","warning restores hidden window");
            Snapshot("Warning",1.5);
            Press("More5");
            Check(Label("Status")=="正在计时" && Label("Digits")=="00:06:00","extension clears warning");
            pc.Skip(460000); view.Tick();
            Check(Label("DialogTitle").Contains("错过") && !pc.Awake && pc.Calls==0,"missed target returns safely");
            Press("Confirm"); Press("Immediate"); Press("Confirm");
            for(int i=0;i<12;i++) { pc.Skip(1000); view.Tick(); }
            Check(pc.Calls==1 && !pc.Awake && !view.Plan.Active && Label("DialogTitle").Contains("已提交"), "fake request exactly once");
            Press("Confirm");
            input.Text="1"; pc.Failure="fake denial"; Press("Start");
            for(int i=0;i<61;i++) { pc.Skip(1000); view.Tick(); }
            Check(pc.Calls==2 && Label("Message")=="fake denial" && !view.Plan.Active,"failed request surfaced without retries");
            Press("Confirm");
            Check(Get<Button>("Start").IsEnabled && !pc.Awake, "idle restored after failure");
            Press("Start"); Press("Close");
            window.Dispatcher.Invoke(new Action(delegate{}), DispatcherPriority.ApplicationIdle);
            Check(!window.IsVisible && view.Plan.Active, "subsequent close still hides after failed shutdown");
            view.Restore(); Press("Cancel");
        }


        static PickerTrack Track(string key)
        {
            var grid=Get<Grid>(key);
            return (PickerTrack)grid.Children[grid.Children.Count-1];
        }

        static bool Spin(string key, int delta)
        {
            var wheel=new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                Environment.TickCount,delta);
            wheel.RoutedEvent=System.Windows.Input.Mouse.PreviewMouseWheelEvent;
            Get<UIElement>(key).RaiseEvent(wheel);
            window.UpdateLayout();
            return wheel.Handled;
        }

        static bool Hit(string name,double x,double y)
        {
            var item=Get<Grid>(name);
            var point=item.TranslatePoint(new Point(x,y),window);
            var hit=window.InputHitTest(point) as DependencyObject;
            return hit!=null && (hit==item || item.IsAncestorOf(hit));
        }

        static void InputStyles()
        {
            string path=Path.Combine(dest,"input-test-"+Guid.NewGuid().ToString("N")+".txt");
            var saved=new PickerPreference(path);
            Check(!saved.Read(), "P1 default wheels for missing preference");
            File.WriteAllText(path,"something else");
            Check(!saved.Read(), "P2 unrecognised preference uses wheels");
            var blocked=new PickerPreference(Path.Combine(path,"nested"));
            Check(!blocked.Save(true) && !blocked.Read(), "P3 inaccessible storage does not crash");
            File.Delete(path);
            window=Program.Load();
            window.ShowInTaskbar=false;
            window.Opacity=0;
            window.ShowActivated=false;
            pc=new FakeMachine();
            view=new View(window,pc,null,saved);
            window.Show(); window.UpdateLayout(); Pump(350);
            var duration=Get<TextBox>("Minutes");
            var mins=Get<TextBox>("Minute");
            var hours=Get<TextBox>("Hour");
            var wheel=Track("MinutesColumn");
            var scale=Track("Scale");
            Check(wheel.IsVisible && !scale.IsVisible && duration.SelectionOpacity==0 &&
                Part("Minutes","Input").ActualHeight<=2.1, "P4 no rectangular focus or selection");
            Check(Spin("Minutes",-60) && duration.Text=="30" && Spin("Minutes",-60) &&
                duration.Text=="31" && Label("Digits")=="00:31:00", "P5 precise wheel steps accumulate and commit");
            Pump(75);
            Check(!Motion.Enabled || (wheel.Position>30 && wheel.Position<31 && duration.Opacity==0),
                "P6 continuous wheel position during animation");
            Snapshot("Spin",1.5,false);
            Spin("Minutes",120);
            Pump(325);
            Check(wheel.Position==30 && duration.Opacity==1, "P7 reverse ends at the selected minute");
            duration.Text="1"; Spin("Minutes",120);
            Check(duration.Text=="1", "P8 lower end of duration wheel");
            duration.Text="1440"; Spin("Minutes",-120);
            Check(duration.Text=="1440", "P9 upper end of duration wheel");
            duration.Text="30";
            Press("Absolute"); Pump(420);
            var hour=Track("HourColumn");
            var minute=Track("MinuteColumn");
            Check(hour.IsVisible && minute.IsVisible && !wheel.IsVisible && hour.ActualHeight>=86 &&
                !scale.IsVisible && mins.SelectionOpacity==0 && hours.SelectionOpacity==0,
                "P10 two independent wheels replace the outlined boxes");
            Check(Hit("HourColumn",29,14) && Hit("MinuteColumn",29,74) && Hit("MinuteColumn",29,44),
                "P33 clock top, bottom and centre accept pointer hits");
            Spin("Hour",-120); Spin("Minute",120);
            Check(hours.Text=="00" && mins.Text=="59", "P11 separate wrap of hour and minute");
            Spin("Hour",120); Spin("Minute",-120); Pump(340);
            Check(hours.Text=="23" && mins.Text=="00", "P12 independent reverse rolls");
            minute.Begin(44); minute.Drag(44-144);
            Check(mins.Text=="05" && Math.Abs(minute.Position-4.8)<0.01,
                "P13 vertical drag follows the pointer between rows");
            minute.End(44-144); Pump(335);
            Check(minute.Position==5 && mins.Text=="05" && hours.Text=="23" &&
                mins.Opacity==1 && Label("When").Contains("23:05"), "P14 release snaps to five");
            minute.Begin(14); minute.End(14);
            Check(mins.Text=="04", "P15 upper neighbour click");
            minute.Begin(74); minute.End(74);
            Check(mins.Text=="05", "P16 lower neighbour click");
            minute.Begin(44); minute.End(44);
            Check(mins.Text=="05", "P17 centre click does not change time");
            Snapshot("Wheels",1.5);
            Press("Options"); Pump(320); Press("Ruler"); Pump(95);
            var pill=Get<Grid>("PickerPill");
            Check(!Motion.Enabled || (pill.RenderTransform.Value.OffsetX>0 &&
                pill.RenderTransform.Value.OffsetX<pill.ActualWidth), "P18 setting pill animates");
            Snapshot("RulerOptions",1.5);
            Check(saved.Read() && Get<CheckBox>("Notify").IsChecked==true &&
                Get<CheckBox>("Awake").IsChecked==true && Get<CheckBox>("Only").IsChecked==false,
                "P19 setting stored independently of shutdown switches");
            Press("Done");
            Check(scale.IsVisible && !hour.IsVisible && !minute.IsVisible && !wheel.IsVisible &&
                mins.Text=="05" && hours.Text=="23" && scale.Position==1385,
                "P20 style switch preserves selected clock");
            Snapshot("Ruler",1.5);
            Check(Hit("Scale",60,20) && Hit("Scale",225,33) && Hit("MinuteColumn",29,25),
                "P34 ruler ticks, labels and editor are clickable");
            double mid=scale.ActualWidth/2;
            scale.Begin(mid+75); scale.End(mid+75); Pump(90);
            Check(mins.Text=="20" && (!Motion.Enabled || (scale.Position>1385 && scale.Position<1400)),
                "P21 click selects a quarter-hour and ruler slides");
            Snapshot("RulerShift",1.5,false);
            Pump(270);
            scale.Begin(mid); scale.Drag(mid-203);
            Check(hours.Text=="00" && mins.Text=="01" && Math.Abs(scale.Position-0.6)<0.01 &&
                Label("When").Contains("明天 00:01"), "P22 ruler crosses midnight at one minute precision");
            scale.End(mid-203); Pump(240);
            Spin("Scale",240); Pump(110);
            Check(hours.Text=="23" && mins.Text=="59" && (!Motion.Enabled || Math.Abs(scale.Position-1439)<2),
                "P23 wheel scroll across midnight takes the short path");
            var key=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(window),Environment.TickCount,System.Windows.Input.Key.Right);
            key.RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent;
            Get<Grid>("Scale").RaiseEvent(key);
            Check(key.Handled && hours.Text=="00" && mins.Text=="00", "P24 ruler arrow key");
            Press("Duration"); Pump(90);
            var trackGrid=Get<Grid>("Scale");
            Check(!Motion.Enabled || (trackGrid.Opacity>0 && trackGrid.Opacity<1 &&
                trackGrid.RenderTransform.Value.OffsetY<0), "P35 scale and readout transition together");
            Pump(420);
            Check(duration.Text=="30" && scale.Position==30 && scale.IsVisible,
                "P25 ruler shows the original duration");
            Snapshot("RulerMinutes",1.5);
            scale.Begin(mid); scale.Drag(mid+190); scale.End(mid+190);
            Check(duration.Text=="1", "P26 minimum duration on ruler");
            duration.Text="1438"; scale.Begin(mid+80); scale.End(mid+80);
            Check(duration.Text=="1440", "P27 maximum duration on ruler");
            scale.Begin(mid); scale.Drag(mid+200); scale.End(mid+200);
            Check(duration.Text=="1400", "P32 drag right decreases without an extra click on release");
            duration.Text="0";
            Check(!Spin("Scale",-120) && !Get<Button>("Start").IsEnabled, "P28 invalid manual input stays invalid");
            Press("Quick1"); Press("Absolute"); Press("Quick0"); Press("Plus");
            Press("Options"); Press("Wheels"); Press("Ruler"); Press("Done"); Pump(420);
            Check(scale.IsVisible && scale.Position==1355 && Label("When").Contains("22:35") &&
                !view.Plan.Active && !pc.Awake && pc.Calls==0, "P29 rapid changes keep the last time without arming");
            view.Quit();
            window=Program.Load(); window.ShowInTaskbar=false; window.Opacity=0; window.ShowActivated=false;
            view=new View(window,pc,null,new PickerPreference(path));
            window.Show(); window.UpdateLayout(); Pump(320);
            Check(Track("Scale").IsVisible && !Track("MinutesColumn").IsVisible &&
                Get<TextBox>("Minutes").Text=="30" && !view.Plan.Active && pc.Calls==0,
                "P30 a new instance restores the style only");
            Press("Options"); Press("Wheels"); Press("Done"); Pump(365);
            Check(Track("MinutesColumn").IsVisible && !Track("Scale").IsVisible &&
                !new PickerPreference(path).Read(), "P31 switch back to wheels persists");
            view.Quit();
            File.Delete(path);
        }

        static void LiveRefresh()
        {
            // Exercise the real 250 ms DispatcherTimer against a fake machine.
            using (var signal = new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset))
            {
                window=Program.Load();
                window.ShowInTaskbar=false;
                window.Opacity=0;
                window.ShowActivated=false;
                pc=new FakeMachine();
                view=new View(window,pc,signal);
                window.Show();
                window.UpdateLayout();
                Press("Absolute");
                Pump(100);
                var ghost=Get<Image>("LeavingTime");
                var next=Get<StackPanel>("AbsoluteBox");
                Check(!Motion.Enabled || (ghost.Source!=null && ghost.Opacity>0 && ghost.Opacity<1 &&
                    next.Opacity>0 && next.Opacity<1), "M14 time entry crossfades on mode switch");
                if (Motion.Enabled)
                {
                    var bitmap = (BitmapSource)ghost.Source;
                    int w=bitmap.PixelWidth, h=bitmap.PixelHeight;
                    var parts=new byte[w*h*4];
                    bitmap.CopyPixels(parts,w*4,0);
                    int first=w, last=-1;
                    for(int y=0;y<h;y++)
                        for(int x=0;x<w;x++)
                            if(parts[(y*w+x)*4+3]>100) { first=Math.Min(x,first); last=Math.Max(x,last); }
                    Console.WriteLine("M19 outgoing text [{0}, {1}] editor width {2}",first,last,w);
                    Check(first>w*0.20 && first<w*0.45 && last>w*0.55 && last<w*0.80,
                        "M19 outgoing clock stays centered without clipping");
                }
                Snapshot("Mode",1.5,false);
                Pump(690);
                Press("Duration");
                if (Motion.Enabled)
                {
                    var bitmap = (BitmapSource)ghost.Source;
                    int w=bitmap.PixelWidth, h=bitmap.PixelHeight;
                    var parts=new byte[w*h*4];
                    bitmap.CopyPixels(parts,w*4,0);
                    // Only measure the middle line. Wheel neighbours sit 30 DIP away.
                    double pixelScale=bitmap.DpiY/96.0;
                    int top=h, bottom=-1;
                    for(int y=(int)(h/2-18*pixelScale);y<h/2+18*pixelScale;y++)
                        for(int x=0;x<w;x++)
                            if(parts[(y*w+x)*4+3]>100) { top=Math.Min(y,top); bottom=Math.Max(y,bottom); }
                    Console.WriteLine("M20 return text [{0}, {1}] editor height {2}",top,bottom,h);
                    Check(Math.Abs((top+bottom-h)/2.0)<4*pixelScale &&
                        (bottom-top+1)/pixelScale>=18 && (bottom-top+1)/pixelScale<=23,
                        "M20 reverse transition retains glyph height and baseline");
                }
                Pump(420);
                var box=Get<TextBox>("Minutes");
                var key=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(box),Environment.TickCount,System.Windows.Input.Key.Up);
                key.RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent;
                box.RaiseEvent(key); Pump(80);
                Check(key.Handled && box.Text=="31" && Label("Digits")=="00:31:00" &&
                    (!Motion.Enabled || Flow("Minutes").Moving), "M15 keyboard adjustment enters the same roll");
                Press("Quick1"); Pump(780); Press("Start");
                pc.Skip(1000); Pump(330);
                Check(Label("Digits")=="00:29:59" && Flow("Digits").Moving==Motion.Enabled &&
                    !Flow("Minutes").Moving && pc.Calls==0, "M16 real dispatcher pulse starts the rollover");
                Pump(500); pc.Skip(1000); Pump(330);
                var mask=Get<TextBlock>("Digits").TextEffects;
                Check(Label("Digits")=="00:29:58" && (!Motion.Enabled ||
                    (mask!=null && mask.Count==1 && mask[0].PositionStart==7)),
                    "M17 normal tick leaves all stationary digits and colons untouched");
                Press("Cancel"); Pump(790);
                Check(!view.Plan.Active && !Flow("Digits").Moving && Label("Digits")=="00:30:00" &&
                    pc.Calls==0 && !pc.Awake, "M18 cancel during a roll restores idle editor without a request");
                view.Quit();
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                dest = args[0];
                Unit();
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                InputStyles();
                window = Program.Load();
                window.ShowInTaskbar = false;
                window.Opacity = 0;
                window.ShowActivated = false;
                pc = new FakeMachine();
                view = new View(window,pc,null);
                window.Show();
                window.UpdateLayout();
                Interaction();
                view.Quit();
                LiveRefresh();
                app.Shutdown();
                Console.WriteLine("PASS " + passes + " checks. FakeMachine only.");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}

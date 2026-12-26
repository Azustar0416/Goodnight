using System;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Goodnight
{
    internal sealed class View
    {
        readonly Window win;
        readonly IMachine pc;
        readonly EventWaitHandle signal;
        readonly DispatcherTimer pulse;
        readonly Tray tray;
        readonly TimerPlan plan = new TimerPlan();
        readonly Button[] quick = new Button[4];
        readonly TextBox duration, hour, minute;
        readonly TextBlock digits, when;
        readonly NumberFlow clockFlow, minutesFlow, hourFlow, minuteFlow;
        readonly PickerPreference preference;
        readonly PickerTrack durationTrack, hourTrack, minuteTrack, scale;
        bool ruler;
        readonly int[] durations = { 15, 30, 60, 120 };
        readonly int[] times = { 22*60+30, 23*60, 23*60+30, 0 };
        readonly Brush secondary = ColorBrush("#303954"), error = ColorBrush("#FFAAA6"),
                       white = ColorBrush("#ECF0FF"), accent = ColorBrush("#A099FC"),
                       mint = ColorBrush("#79E0B9"), gold = ColorBrush("#FFCD97");
        bool wall, setting, editing, warning, awake, sleepFailed, busy, disposed, hiddenOnce;
        Action confirm;
        readonly int[] extras = { 5, 10, 30 };
        internal TimerPlan Plan { get { return plan; } }
        static Brush ColorBrush(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }
        T Get<T>(string key) where T : class { return (T)win.FindName(key); }
        Button Btn(string name) { return Get<Button>(name); }
        TextBlock Txt(string name) { return Get<TextBlock>(name); }
        bool On(string name) { return Get<CheckBox>(name).IsChecked == true; }
        void Visible(string name, bool yes) { Get<UIElement>(name).Visibility = yes ? Visibility.Visible : Visibility.Collapsed; }
        void Click(string name, Action fn) { Btn(name).Click += delegate { fn(); }; }
        static string Pair(int n) { return n.ToString("00", CultureInfo.InvariantCulture); }

        public View(Window window, IMachine machine, EventWaitHandle activate, PickerPreference inputStyle = null)
        {
            win = window;
            pc = machine;
            signal = activate;
            duration = Get<TextBox>("Minutes"); hour = Get<TextBox>("Hour"); minute = Get<TextBox>("Minute");
            digits = Txt("Digits"); when = Txt("When");
            clockFlow = new NumberFlow(digits);
            minutesFlow = new NumberFlow(duration);
            hourFlow = new NumberFlow(hour);
            minuteFlow = new NumberFlow(minute);
            preference = inputStyle ?? PickerPreference.ForUser();
            durationTrack = new PickerTrack(Get<Grid>("MinutesColumn"),duration,Adjust);
            hourTrack = new PickerTrack(Get<Grid>("HourColumn"),hour,delegate(int step) { AdjustColumn(hour,step); });
            minuteTrack = new PickerTrack(Get<Grid>("MinuteColumn"),minute,delegate(int step) { AdjustColumn(minute,step); });
            scale = new PickerTrack(Get<Grid>("Scale"),null,Adjust);
            Motion.Attach(win, win);
            var pickerPill = Get<Grid>("PickerPill");
            pickerPill.SizeChanged += delegate { Motion.Tab(pickerPill,ruler,false); };
            Click("Wheels",delegate { ChoosePicker(false,true); });
            Click("Ruler",delegate { ChoosePicker(true,true); });
            ChoosePicker(preference.Read(),false);
            var pill = Get<Grid>("ModePill");
            pill.SizeChanged += delegate { Motion.Tab(pill, wall, false); };
#if PREVIEW
            Visible("PreviewMark", true);
            win.Title += "（预览）";
#endif
#if !TEST
            tray = new Tray(Restore, delegate { Add(10); }, Cancel, Quit);
#else
            tray = null;
#endif
            Get<Grid>("Hero").MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed && !InDialog) win.DragMove();
            };
            Click("Minimize", delegate { win.WindowState = WindowState.Minimized; });
            Click("Close", win.Close);
            Click("Options", delegate { Page(!setting); });
            Click("Reminder", delegate { Page(true); });
            Click("Done", delegate { Page(false); });
            Click("Duration", delegate { Mode(false); });
            Click("Absolute", delegate { Mode(true); });
            Click("Minus", delegate { Adjust(-5); });
            Click("Plus", delegate { Adjust(5); });
            Click("Start", Start);
            Click("Immediate", Immediate);
            Click("Back", Dismiss);
            Click("Confirm", delegate
            {
                Action callback = confirm;
                Dismiss();
                if (callback != null) callback();
            });
            Click("Pause", Pause);
            Click("Cancel", Cancel);
            Click("More5", delegate { Add(5); });
            Click("More10", delegate { Add(10); });
            Click("More30", delegate { Add(30); });
            Click("ToTray", Hide);
            for (int i=0; i<quick.Length; i++)
            {
                int slot = i;
                quick[i] = Btn("Quick"+i);
                quick[i].Click += delegate { SetValue(wall ? times[slot] : durations[slot]); };
            }
            foreach (var field in new[] { duration, hour, minute }) WireInput(field);
            foreach (var control in new[] { "Notify", "Awake", "Only" })
                Get<CheckBox>(control).Click += delegate { RefreshIdle(pc.Now); };
            // Cancel and Start share a position on different pages. A second click must never re-arm a cancelled task.
            win.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount > 1 && (Btn("Start").IsMouseOver || Btn("Confirm").IsMouseOver ||
                                        Btn("Immediate").IsMouseOver || Btn("Pause").IsMouseOver))
                    e.Handled = true;
            };
            win.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key != Key.Escape) return;
                if (InDialog) Dismiss();
                else if (setting) Page(false);
                else Keyboard.ClearFocus();
                e.Handled = true;
            };
            win.Closing += Closing;
            win.Closed += delegate
            {
                disposed = true;
                pulse.Stop();
                Hold(false);
                if (tray != null) tray.Dispose();
            };
            pulse = new DispatcherTimer(DispatcherPriority.Normal, win.Dispatcher);
            pulse.Interval = TimeSpan.FromMilliseconds(250);
            pulse.Tick += delegate { Tick(); };
            Mode(false, true);
            Page(false);
            // A visible window is required before enabling the live heartbeat.
            win.Loaded += delegate { if (signal != null) pulse.Start(); };
        }

        void ChoosePicker(bool useRuler, bool save)
        {
            ruler=useRuler;
            foreach (var track in new[] { durationTrack,hourTrack,minuteTrack }) track.Enable(!ruler);
            scale.Enable(ruler);
            Visible("Scale",ruler);
            var align = ruler ? VerticalAlignment.Top : VerticalAlignment.Center;
            Get<StackPanel>("AbsoluteBox").VerticalAlignment=align;
            Get<StackPanel>("DurationBox").VerticalAlignment=align;
            Motion.Select(Btn("Wheels"),!ruler);
            Motion.Select(Btn("Ruler"),ruler);
            Motion.Tab(Get<Grid>("PickerPill"),ruler,save);
            foreach (var name in new[] { "Wheels", "Ruler" })
                System.Windows.Automation.AutomationProperties.SetItemStatus(Btn(name),
                    (name=="Ruler")==ruler ? "已选中" : "");
            bool saved = !save || preference.Save(ruler);
            Txt("PickerHint").Text = !saved ? "未能保存，仅本次生效" :
                ruler ? "左右拖动，或点击刻度" : "上下拖动，或滚动鼠标滚轮";
            if (save) Motion.Enter(Txt("PickerHint"),0,3,0.55);
        }

        void WireInput(TextBox box)
        {
            box.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (!box.IsKeyboardFocusWithin) { e.Handled = true; box.Focus(); box.SelectAll(); }
            };
            box.GotKeyboardFocus += delegate { box.SelectAll(); };
            box.PreviewTextInput += delegate(object s, TextCompositionEventArgs e)
            {
                foreach (char c in e.Text) if (c < '0' || c > '9') e.Handled = true;
            };
            DataObject.AddPastingHandler(box, delegate(object s, DataObjectPastingEventArgs e)
            {
                string raw = e.SourceDataObject.GetData(DataFormats.UnicodeText) as string;
                int parsed;
                if (string.IsNullOrEmpty(raw) || box.Text.Length - box.SelectionLength + raw.Length > box.MaxLength
                    || !Schedule.Number(raw, 0, 9999, out parsed)) e.CancelCommand();
            });
            box.TextChanged += delegate
            {
                if (editing || plan.Active) return;
                // Typing and caret movement always use the native editor.
                (box==duration ? minutesFlow : box==hour ? hourFlow : minuteFlow).Stop();
                RefreshIdle(pc.Now);
            };
            box.LostKeyboardFocus += delegate
            {
                int n;
                if (box != duration && Schedule.Number(box.Text, 0, box == hour ? 23 : 59, out n)) box.Text = Pair(n);
            };
            box.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Up || e.Key == Key.Down)
                {
                    int delta = e.Key == Key.Up ? 1 : -1;
                    Adjust(box == hour ? 60 * delta : delta);
                    box.SelectAll();
                    e.Handled = true;
                }
                else if (e.Key == Key.Enter)
                {
                    Btn("Start").Focus();
                    e.Handled = true;
                }
            };
        }

        void Page(bool options)
        {
            string page = plan.Active ? "Running" : options ? "Settings" : "Editor";
            bool changed = Get<Grid>(page).Visibility != Visibility.Visible;
            setting = options && !plan.Active;
            Visible("Editor", !setting && !plan.Active);
            Visible("Settings", setting);
            Visible("Running", plan.Active);
            Visible("Options", !plan.Active);
            Btn("Close").ToolTip = plan.Active ? "收起到托盘，保留计时" : "退出";
            Btn("Options").ToolTip = setting ? "返回计时" : "计时设置";
            Btn("Options").Background = setting ? secondary : Brushes.Transparent;
            if (!plan.Active) RefreshIdle(pc.Now);
            if (changed) Motion.Enter(Get<Grid>(page), 0, 9, 0.55);
        }

        void Mode(bool byClock, bool initial = false)
        {
            if (wall == byClock && !initial) return;
            bool changed = wall != byClock;
            int direction = byClock ? 1 : -1;
            if (changed) Motion.LeaveEditor(Get<Grid>("TimeEditors"),Get<Image>("LeavingTime"),direction);
            wall = byClock;
            Visible("DurationBox", !wall);
            Visible("AbsoluteBox", wall);
            Motion.Select(Btn("Absolute"), wall);
            Motion.Select(Btn("Duration"), !wall);
            Motion.Tab(Get<Grid>("ModePill"), wall, changed);
            for (int i=0; i<4; i++)
            {
                int m = durations[i];
                quick[i].Content = wall ? Pair(times[i]/60) + ":" + Pair(times[i]%60)
                                        : m < 60 ? m + " 分钟" : (m/60) + " 小时";
            }
            RefreshIdle(pc.Now);
            if (changed)
            {
                Motion.EnterEditor(Get<StackPanel>(wall ? "AbsoluteBox" : "DurationBox"), direction);
                if (ruler) Motion.EnterEditor(Get<Grid>("Scale"),direction);
                Motion.Enter(Txt("StartLabel"), 0, 5, 0.55);
                foreach (var b in quick) Motion.ChangeLabel(b);
            }
        }

        bool Input(out int value)
        {
            if (!wall) return Schedule.Number(duration.Text, 1, 1440, out value);
            int h, m;
            value = 0;
            if (!Schedule.Number(hour.Text, 0, 23, out h) || !Schedule.Number(minute.Text, 0, 59, out m)) return false;
            value = h*60 + m;
            return true;
        }

        void SetValue(int value, int trend = 0)
        {
            int before;
            bool valid = Input(out before);
            string oldMinutes = duration.Text, oldHour = hour.Text, oldMinute = minute.Text;
            editing = true;
            if (wall)
            {
                value = ((value % 1440) + 1440) % 1440;
                hour.Text = Pair(value/60);
                minute.Text = Pair(value%60);
            }
            else
            {
                value = Math.Max(1, Math.Min(1440, value));
                duration.Text = value.ToString(CultureInfo.InvariantCulture);
            }
            editing = false;
            RefreshIdle(pc.Now, false, valid);
            if (!valid || durationTrack.Direct || hourTrack.Direct || minuteTrack.Direct || scale.Dragging)
            {
                minutesFlow.Stop(); hourFlow.Stop(); minuteFlow.Stop();
                return;
            }
            if (trend == 0) trend = Math.Sign(value-before);
            if (wall)
            {
                hourFlow.Change(oldHour, hour.Text, trend);
                minuteFlow.Change(oldMinute, minute.Text, trend);
            }
            else minutesFlow.Change(oldMinutes, duration.Text, trend);
        }

        // The two wheels are independent, including 59 -> 00. The continuous
        // timeline and +/- buttons, by contrast, move the complete time.
        void AdjustColumn(TextBox column, int amount)
        {
            int n;
            if (!Input(out n)) return;
            bool hours = column==hour;
            int modulus = hours ? 24 : 60;
            int old = hours ? n/60 : n%60;
            int next = ((old+amount)%modulus+modulus)%modulus;
            SetValue(n+(next-old)*(hours ? 60 : 1),Math.Sign(amount));
        }

        void Adjust(int amount)
        {
            int n;
            if (!Input(out n)) n = wall ? 23*60 : amount > 0 ? 0 : 5;
            SetValue(n + amount, Math.Sign(amount));
        }

        bool Target(Moment now, out int value, out DateTime target)
        {
            target = now.Utc;
            if (!Input(out value)) return false;
            if (wall) return Schedule.Next(now.Utc, TimeZoneInfo.Local, value/60, value%60, out target);
            target = now.Utc.AddMinutes(value);
            return true;
        }

        void ShowClock(string text, bool tick)
        {
            string old = digits.Text;
            if (old == text) return;
            digits.Text = text;
            clockFlow.Change(old, text, Math.Sign(string.CompareOrdinal(text,old)), tick);
        }

        void RefreshIdle(Moment now, bool periodic = false, bool resize = false)
        {
            int value; DateTime target;
            bool valid = Target(now, out value, out target);
            bool only = On("Only");
            Btn("Start").IsEnabled = valid && !busy;
            Txt("StartLabel").Text = only ? "开始提醒计时" : wall ? "设定关机时间" : "开始计时";
            Txt("ReminderLabel").Text = only ? "仅提醒，不关机" : On("Notify") ? "关机前 1 分钟提醒" : "关机前不提醒";
            Visible("Immediate", !only);
            Visible("WhenIcon", valid);
            string clock = valid ? Schedule.Clock((long)Math.Ceiling((target - now.Utc).TotalMilliseconds)) : "--:--:--";
            ShowClock(clock, periodic);
            string previousWhen = when.Text;
            when.Foreground = valid ? white : error;
            when.Text = valid ? "预计 " + Schedule.At(now.Local, target.ToLocalTime(), false) + (only ? " 提醒" : " 关机")
                              : wall ? "请输入有效时间（00:00 – 23:59）" : "请输入 1 至 1440 分钟";
            Get<Border>("Field").BorderBrush = valid ? (Brush)win.FindResource("FieldEdge") : error;
            if (valid && previousWhen!=when.Text && !periodic) Motion.Enter(when, 0, 4, 0.45);
            if (!periodic)
            {
                Motion.FieldWidth(duration, duration.Text.Length>3 ? 84 : duration.Text.Length==3 ? 66 : 54, resize);
                if (ruler) scale.Refresh(valid,value,wall,resize);
                else if (wall)
                {
                    hourTrack.Refresh(valid,value/60,true,resize);
                    minuteTrack.Refresh(valid,value%60,true,resize);
                }
                else durationTrack.Refresh(valid,value,false,resize);
            }
            for (int i=0; i<4; i++) Motion.Select(quick[i], valid && value == (wall ? times[i] : durations[i]));
        }

        void Start()
        {
            if (InDialog || busy || plan.Active || setting) return;
            Moment now = pc.Now;
            int value; DateTime target;
            if (!Target(now, out value, out target)) return;
            if (wall && (target - now.Utc).TotalSeconds < 30 && !On("Only"))
            {
                Ask("距离关机不足 30 秒", "确定要在 " + target.ToLocalTime().ToString("HH:mm") +
                    " 关机吗？请先保存好文件。", "确认计时", delegate
                    {
                        Moment next = pc.Now;
                        if ((target-next.Utc).TotalSeconds < 3)
                            Info("时间太近了", "没有安排关机，请重新选择时间。");
                        else Begin(next, 0, target, false);
                    });
                return;
            }
            Begin(now, value * 60000L, wall ? target : (DateTime?)null, On("Only"));
        }

        void Immediate()
        {
            if (InDialog || busy || plan.Active || setting || On("Only")) return;
            Ask("现在关机？", "请先保存正在编辑的文件。确认后会倒计时 10 秒，期间仍可取消。", "10 秒后关机",
                delegate { Begin(pc.Now, 10000, null, false); });
        }

        void Begin(Moment now, long ms, DateTime? at, bool only)
        {
            plan.Start(now, ms, at, only);
            warning = false;
            hiddenOnce = false;
            Page(false);
            Hold(On("Awake"));
            Btn("Cancel").Content = only ? "取消提醒" : "取消关机";
            PauseVisual();
            Tick();
        }

        void Hold(bool value)
        {
            if (awake == value) { sleepFailed = false; return; }
            sleepFailed = !pc.KeepAwake(value);
            if (!sleepFailed) awake = value;
        }

        void PauseVisual()
        {
            Txt("PauseLabel").Text = plan.Paused ? "继续" : "暂停";
            Get<System.Windows.Shapes.Path>("PauseIcon").Data = Geometry.Parse(plan.Paused
                ? "M2 2 Q2 0 4 1 L15 7 Q17 8 15 9 L4 15 Q2 16 2 14 Z"
                : "M1 0 H5 V14 H1 Z M10 0 H14 V14 H10 Z");
        }

        void Pause()
        {
            if (!plan.TogglePause(pc.Now)) return;
            Hold(!plan.Paused && On("Awake"));
            PauseVisual();
            RefreshRunning(pc.Now);
        }

        void Cancel()
        {
            if (!plan.Active) return;
            plan.Cancel();
            Finish();
        }

        void Add(int minutes)
        {
            if (!plan.Active) return;
            if (plan.Extend(pc.Now, minutes)) warning = false;
            RefreshRunning(pc.Now);
        }

        void Finish()
        {
            Hold(false);
            if (tray != null) tray.Update(false, Program.Name);
            Page(false);
            win.Topmost = false;
        }

        void RefreshRunning(Moment now)
        {
            long left = plan.Left(now);
            bool urgent = warning && !plan.Paused;
            bool only = plan.RemindOnly;
            string clock = Schedule.Clock(left);
            ShowClock(clock, true);
            var end = now.Utc.AddMilliseconds(left).ToLocalTime();
            when.Text = plan.Paused ? (only ? "提醒已暂停" : "关机已暂停")
                : Schedule.At(now.Local, end, true) + (only ? " 提醒" : " 关机");
            when.Foreground = urgent ? gold : white;
            Txt("Status").Text = plan.Paused ? "已暂停" : urgent ? "即将关机" : only ? "提醒计时中" : "正在计时";
            Get<System.Windows.Shapes.Ellipse>("StatusDot").Fill = plan.Paused ? accent : urgent ? gold : mint;
            double fraction = Math.Max(0, Math.Min(1, 1 - (double)left / plan.TotalMs));
            Txt("Percent").Text = Math.Floor(100*fraction).ToString("0") + "%";
            Get<Border>("Progress").Width = 444*fraction;
            Txt("Hint").Foreground = urgent || sleepFailed ? gold : (Brush)win.FindResource("Dim");
            Txt("Hint").Text = plan.Paused ? "计时已暂停。点击继续后，按剩余时长重新计算时间。"
                : urgent ? "请保存文件。还需要时间的话，可以延时或取消关机。"
                : sleepFailed ? "电脑可能自动休眠。请保持唤醒，以免错过计时。"
                : only ? "时间到了只会显示提醒，不会关机。"
                : "关闭窗口后仍在托盘计时。" + (On("Notify") ? "关机前 1 分钟会弹窗提醒。" : "到点直接请求关机。");
            foreach (int amount in extras)
                Btn("More"+amount).IsEnabled = plan.TotalMs + amount*60000L <= TimerPlan.Max;
            if (tray != null) tray.Update(true, "晚安 · " + (plan.Paused ? "已暂停 " : only ? "提醒 " : "关机 ") + clock);
        }

        long lastIdle = -1;
        internal void Tick()
        {
            if (disposed) return;
            if (signal != null && signal.WaitOne(0)) Restore();
            Moment now = pc.Now;
            if (!plan.Active)
            {
                long second = now.Utc.Ticks / TimeSpan.TicksPerSecond;
                if (second != lastIdle && !InDialog && !busy) { lastIdle = second; RefreshIdle(now, true); }
                return;
            }
            Step step = plan.Advance(now, On("Notify"));
            if (step == Step.Due || step == Step.Missed)
            {
                bool only = plan.RemindOnly;
                Finish();
                if (step == Step.Missed)
                {
                    Info("已错过预定时间", "电脑可能睡眠过或时间发生了变化。本次任务已跳过，没有发出关机请求。");
                }
                else if (only)
                {
                    Info("时间到了", "本次是提醒计时，电脑会继续运行。");
                }
                else
                {
                    busy = true;
                    Get<Grid>("Editor").IsEnabled = false;
                    Btn("Options").IsEnabled = false;
                    when.Text = "正在请求 Windows 关机…";
                    pc.RequestShutdown(delegate(string problem)
                    {
                        if (disposed) return;
                        busy = false;
                        RefreshIdle(pc.Now);
                        if (problem == null)
                            Info("已提交关机请求", "如果有应用阻止关机，请按 Windows 的提示保存文件。");
                        else Info("关机未确认", problem);
                    });
                }
                return;
            }
            if (step == Step.Warn)
            {
                warning = true;
                Restore();
            }
            RefreshRunning(now);
        }

        bool InDialog { get { return Get<Grid>("Dialog").Visibility == Visibility.Visible; } }
        void SetBackgroundControls(bool enabled)
        {
            foreach (string key in new[] { "Editor", "Settings", "Running", "Options", "Minimize", "Close" })
                Get<UIElement>(key).IsEnabled = enabled;
        }

        void Ask(string title, string text, string action, Action callback)
        {
            confirm = callback;
            Txt("DialogTitle").Text = title;
            Txt("Message").Text = text;
            Btn("Confirm").Content = action;
            Visible("Back", callback != null);
            Grid.SetColumn(Btn("Confirm"), callback == null ? 0 : 1);
            Grid.SetColumnSpan(Btn("Confirm"), callback == null ? 2 : 1);
            Btn("Confirm").Margin = new Thickness(callback == null ? 0 : 6,0,0,0);
            SetBackgroundControls(false);
            Visible("Dialog", true);
            Motion.Enter(Get<Border>("DialogCard"), 0, 10, 0.65);
            Btn(callback == null ? "Confirm" : "Back").Focus();
        }

        void Dismiss()
        {
            confirm = null;
            Visible("Dialog", false);
            SetBackgroundControls(true);
            Page(false);
        }

        void Info(string title, string text)
        {
            Restore();
            Ask(title, text, "知道了", null);
        }

        internal void Restore()
        {
            if (disposed) return;
            if (!win.IsVisible) win.Show();
            if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
            win.Topmost = true;
            win.Activate();
            win.Topmost = false;
        }

        void Hide()
        {
            if (!plan.Active || disposed) return;
            win.Hide();
            if (!hiddenOnce && tray != null)
                tray.Tip("计时已收起。点击月亮图标或重新打开程序，即可查看和取消。");
            hiddenOnce = true;
        }

        void Closing(object sender, CancelEventArgs e)
        {
            if (plan.Active && !win.Dispatcher.HasShutdownStarted)
            {
                e.Cancel = true;
                win.Dispatcher.BeginInvoke(new Action(Hide));
            }
        }

        public void Quit()
        {
            plan.Cancel();
            win.Close();
        }
    }
}

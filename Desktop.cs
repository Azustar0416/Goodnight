using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Goodnight
{
    internal interface IMachine
    {
        Moment Now { get; }
        bool KeepAwake(bool enable);
        void RequestShutdown(Action<string> done);
    }

    // Neither the QA build nor the test runner contains a real shutdown implementation.
#if !TEST
    internal sealed class WindowsMachine : IMachine
    {
        [DllImport("kernel32.dll")] static extern long GetTickCount64();
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        public Moment Now { get { return new Moment(DateTime.UtcNow, GetTickCount64()); } }

        public bool KeepAwake(bool enable)
        {
#if PREVIEW
            return true;
#else
            const uint continuous = 0x80000000, systemRequired = 1;
            return SetThreadExecutionState(continuous | (enable ? systemRequired : 0)) != 0;
#endif
        }

        public void RequestShutdown(Action<string> done)
        {
#if PREVIEW
            done("预览模式已拦截关机请求，电脑仍会正常运行。");
#else
            // /t > 0 implies forced closure. Hold the countdown in the app and never use /f or /a.
            var ui = Application.Current.Dispatcher;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string result;
                try
                {
                    var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/s /t 0");
                    info.UseShellExecute = false;
                    info.CreateNoWindow = true;
                    using (Process process = Process.Start(info))
                    {
                        if (process == null) result = "没有启动 Windows 关机程序。";
                        else if (!process.WaitForExit(6000)) result = "Windows 尚未返回结果，请检查系统提示。";
                        else if (process.ExitCode == 0) result = null;
                        else result = "Windows 未接受请求，错误代码 " + process.ExitCode + "。请检查关机权限及现有系统任务。";
                    }
                }
                catch (Exception ex) { result = ex.Message; }
                if (!ui.HasShutdownStarted) ui.BeginInvoke(new Action(delegate { done(result); }));
            });
#endif
        }
    }
#endif

    internal sealed class Tray : IDisposable
    {
        readonly Forms.NotifyIcon icon;
        readonly Icon graphic;
        readonly Forms.ContextMenuStrip menu;
        readonly Forms.ToolStripItem extend, cancel;

        public Tray(Action show, Action add, Action stop, Action quit)
        {
            using (Stream s = Program.Resource("Icon")) graphic = new Icon(s, 32, 32);
            menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开晚安", null, delegate { show(); });
            extend = menu.Items.Add("再加 10 分钟", null, delegate { add(); });
            cancel = menu.Items.Add("取消计时", null, delegate { stop(); show(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("取消计时并退出", null, delegate { quit(); });
            icon = new Forms.NotifyIcon { Icon = graphic, Text = Program.Name, ContextMenuStrip = menu };
            icon.MouseClick += delegate(object sender, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left) show();
            };
        }

        public void Update(bool visible, string hint)
        {
            if (hint != icon.Text) icon.Text = hint;
            extend.Enabled = cancel.Enabled = visible;
            if (icon.Visible != visible) icon.Visible = visible;
        }

        public void Tip(string body)
        {
            if (icon.Visible) icon.ShowBalloonTip(3500, "晚安", body, Forms.ToolTipIcon.Info);
        }

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
            menu.Dispose();
            graphic.Dispose();
        }
    }
}

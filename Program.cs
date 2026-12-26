using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("晚安 · 定时关机")]
[assembly: AssemblyProduct("晚安")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
namespace Goodnight
{
    internal static class Program
    {
        internal const string Name = "晚安 · 定时关机";
        internal static Stream Resource(string name)
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        }

        internal static Window Load()
        {
            Window window;
            using (Stream stream = Resource("Window")) window = (Window)XamlReader.Load(stream);
            var image = new BitmapImage();
            using (Stream stream = Resource("Harbor"))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
            }
            ((System.Windows.Controls.Image)window.FindName("Harbor")).Source = image;
            using (Stream stream = Resource("Icon"))
                window.Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Rect work = SystemParameters.WorkArea;
            double scale = Math.Min(1.0, Math.Min(work.Width / window.Width, work.Height / window.Height));
            window.Width = Math.Round(window.Width * scale);
            window.Height = Math.Round(window.Height * scale);
            return window;
        }

#if !TEST
        [STAThread]
        static void Main()
        {
            try
            {
                bool first;
                const string key = @"Local\Goodnight.Timer.914ba984-3428-424a-9c92-203a8eb1b19a"
#if PREVIEW
                    + ".preview"
#endif
                    ;
                using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, key, out first))
                {
                    if (!first) { signal.Set(); return; }
                    var app = new Application();
                    var window = Load();
                    new View(window, new WindowsMachine(), signal);
                    app.Run(window);
                }
            }
            catch (Exception error)
            {
                MessageBox.Show("程序无法继续运行，未完成的计时已停止。\n" + error.GetBaseException().Message,
                                Name, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
#endif
    }
}

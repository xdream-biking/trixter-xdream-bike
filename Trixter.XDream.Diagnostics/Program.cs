using System;
using System.Threading.Tasks;
using System.Windows;
using Trixter.XDream.Diagnostics.Properties;
using Trixter.XDream.Diagnostics.Update;

namespace Trixter.XDream.Diagnostics
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            var updateManager = new UpdateManager(Settings.Default, Constants.GithubUpdateUrl);
            var application = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
            var window = new MainWindow(new DataAccess(), updateManager);
            window.Loaded += async (sender, args) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(10));
                if (window.IsVisible)
                    await updateManager.CheckForUpdatesIfNeeded(false);
            };
            application.Run(window);
        }
    }
}
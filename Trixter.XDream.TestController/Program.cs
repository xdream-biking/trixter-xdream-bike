using System;
using System.Windows;

namespace Trixter.XDream.TestController
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            var application = new Application
            {
                ShutdownMode = ShutdownMode.OnLastWindowClose
            };
            application.Run(new ControllerWindow());
        }
    }
}

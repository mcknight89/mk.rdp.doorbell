using System.Windows;
using mk.rdp.doorbell.service;
using Velopack;

namespace mk.rdp.doorbell.desktop
{
    public partial class App : Application
    {
        public const string ServiceArgument = "--service";

        public const string UpdateArgument = "--update";

        public const string RefreshArgument = "--refresh-service";

        // the same exe is the window, the service (--service) and the unattended updater (--update)
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Contains(ServiceArgument))
            {
                DoorbellHost.Run();
                return;
            }

            VelopackApp.Build()
                .OnBeforeUninstallFastCallback(_ => LeaveQuietly())
                .OnAfterInstallFastCallback(_ => ComeBack())
                .OnAfterUpdateFastCallback(_ => ComeBack())
                .Run();

            if (args.Contains(UpdateArgument))
            {
                Updater.RunUnattendedAsync().GetAwaiter().GetResult();
                return;
            }

            if (args.Contains(RefreshArgument))
            {
                DoorbellService.EnsureInstalled();
                if (DoorbellService.IsOutOfDate())
                    DoorbellService.Refresh();
                return;
            }

            var app = new App();
            app.InitializeComponent();
            app.Run();
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DarkTitleBar.ForAllWindows();
            DispatcherUnhandledException += (_, x) =>
            {
                MessageBox.Show(x.Exception.Message, "RDP Doorbell hit a problem", MessageBoxButton.OK, MessageBoxImage.Warning);
                x.Handled = true;
            };

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }

        // uninstalling takes the service and the update task with it; a failure here mustn't stop the uninstall
        private static void LeaveQuietly()
        {
            Quietly(DoorbellService.Uninstall);
            Quietly(Updater.RemoveTask);
        }

        // the new version, straight after it's installed: service and update task back if they went with the old one
        private static void ComeBack()
        {
            Quietly(DoorbellService.EnsureInstalled);
            Quietly(Updater.EnsureTask);
        }

        private static void Quietly(Action step)
        {
            try
            {
                step();
            }
            catch (Exception)
            {
            }
        }
    }
}

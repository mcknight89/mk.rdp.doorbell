using System.Windows;
using mk.rdp.doorbell.core;
using mk.rdp.doorbell.service;
using Velopack;

namespace mk.rdp.doorbell.desktop
{
    public partial class App : Application
    {
        public const string ServiceArgument = "--service";

        public const string UpdateArgument = "--update";

        public const string RefreshArgument = "--refresh-service";

        public const string DevArgument = "--dev";

        // the dev port, so a DEV copy can run beside the live doorbell
        public const int DevPort = 3391;

        // the same exe is the window, the service (--service) and the unattended updater (--update)
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Contains(DevArgument))
                AppPaths.UseDev();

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

            // a copy that isn't installed is a test copy
            if (!Updater.IsInstalled)
            {
                StartDev();
                DevCopy.ReplaceOlder();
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
                MessageBox.Show(x.Exception.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                x.Handled = true;
            };

            if (AppPaths.IsDev)
                DevCopy.ListenForNewer(() => Dispatcher.Invoke(Shutdown));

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

        // first run: the live doorbell's people and rules to test with, on its own port and without its service
        private static void StartDev()
        {
            AppPaths.UseDev();
            if (File.Exists(AppPaths.Settings))
                return;

            DoorbellSettings settings;
            try
            {
                settings = DoorbellSettings.Load(Path.Combine(AppPaths.DataFor(AppPaths.LiveName), "settings.json"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                settings = new DoorbellSettings();
            }

            settings.Gateway.ListenPort = DevPort;
            settings.ServiceWanted = false;
            settings.BlockedFirewallRules = [];
            settings.Save(AppPaths.Settings);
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

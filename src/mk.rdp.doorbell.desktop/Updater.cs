using System.Reflection;
using Velopack;
using Velopack.Sources;

namespace mk.rdp.doorbell.desktop
{
    // new versions come from GitHub releases; a scheduled task installs them even when the app isn't open
    public static class Updater
    {
        public const string RepoUrl = "https://github.com/mcknight89/mk.rdp.doorbell";

        private const string TaskName = "RDP Doorbell updates";

        public static string Version { get; } = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "dev";

        public static bool IsInstalled
        {
            get
            {
                try
                {
                    return Manager().IsInstalled;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        // the task runs as SYSTEM, so only a copy in Program Files, which only admins can change, may run it
        public static bool CanUpdateUnattended => IsInstalled &&
            Environment.ProcessPath!.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase);

        public static void EnsureTask()
        {
            if (!CanUpdateUnattended)
                return;

            WindowsCommand.Run("schtasks.exe", $"/Create /F /TN \"{TaskName}\" /TR \"\\\"{Environment.ProcessPath}\\\" {App.UpdateArgument}\" /SC HOURLY /MO 6 /RU SYSTEM /RL HIGHEST");
        }

        public static void RemoveTask()
        {
            WindowsCommand.Run("schtasks.exe", $"/Delete /F /TN \"{TaskName}\"");
        }

        public static async Task<UpdateInfo?> CheckAsync()
        {
            return await Manager().CheckForUpdatesAsync();
        }

        // the app restarts on the new version, which then refreshes the service's copy
        public static async Task InstallAsync(UpdateInfo update, Action<int>? progress)
        {
            var manager = Manager();
            await manager.DownloadUpdatesAsync(update, progress);
            manager.ApplyUpdatesAndRestart(update);
        }

        // what the scheduled task runs: no window, and the new version only refreshes the service
        public static async Task RunUnattendedAsync()
        {
            var update = await CheckAsync();
            if (update == null)
                return;

            var manager = Manager();
            await manager.DownloadUpdatesAsync(update);
            manager.ApplyUpdatesAndRestart(update, [App.RefreshArgument]);
        }

        private static UpdateManager Manager()
        {
            return new UpdateManager(new GithubSource(RepoUrl, null, false));
        }
    }
}

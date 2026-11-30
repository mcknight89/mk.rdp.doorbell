using System.Diagnostics;
using System.ServiceProcess;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop
{
    public static class DoorbellService
    {
        private static string Name => AppPaths.Name;
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

        // the service runs its own copy, so an update can replace the app's files while the doorbell keeps answering
        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name, "Service");

        private static string Exe => Path.Combine(Folder, "RdpDoorbell.exe");

        private static string Arguments => AppPaths.IsDev ? $"{App.ServiceArgument} {App.DevArgument}" : App.ServiceArgument;

        private static string ImagePath => $"\"{Exe}\" {Arguments}";

        // null when the service isn't installed
        public static ServiceControllerStatus? Status()
        {
            try
            {
                using var service = new ServiceController(Name);
                return service.Status;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        public static void Start()
        {
            using var service = new ServiceController(Name);
            if (service.Status == ServiceControllerStatus.Running)
                return;

            service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running, Wait);
        }

        public static void Stop()
        {
            using var service = new ServiceController(Name);
            if (service.Status == ServiceControllerStatus.Stopped)
                return;

            service.Stop();
            service.WaitForStatus(ServiceControllerStatus.Stopped, Wait);
        }

        public static void Restart()
        {
            Stop();
            Start();
        }

        public static bool StartsWithWindows()
        {
            try
            {
                using var service = new ServiceController(Name);
                return service.StartType == ServiceStartMode.Automatic;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        // ServiceController can't change the start type, sc.exe can
        public static void SetStartsWithWindows(bool on)
        {
            WindowsCommand.Run("sc.exe", $"config \"{Name}\" start= {(on ? "auto" : "demand")}");
        }

        public static void Install()
        {
            CopyApp();
            WindowsCommand.Run("sc.exe", $"create \"{Name}\" binPath= \"\\\"{Exe}\\\" {Arguments}\" start= auto DisplayName= \"{Name}\"");
            WindowsCommand.Run("sc.exe", $"description \"{Name}\" \"Asks your phone before letting a Remote Desktop connection in.\"");
            WindowsCommand.Run("sc.exe", $"failure \"{Name}\" reset= 86400 actions= restart/5000/restart/5000/restart/5000");
            Start();
        }

        // after an install or update, and when the app opens: back if it should be there and isn't
        public static void EnsureInstalled()
        {
            if (Status() != null)
                return;

            if (DoorbellSettings.Load(AppPaths.Settings).ServiceWanted)
                Install();
        }

        public static void Uninstall()
        {
            if (Status() == null)
                return;

            Stop();
            WindowsCommand.Run("sc.exe", $"delete \"{Name}\"");
        }

        // after an update, or when an older build left the service pointing somewhere else
        public static bool IsOutOfDate()
        {
            if (Status() == null)
                return false;

            if (!string.Equals(RunsFrom(), ImagePath, StringComparison.OrdinalIgnoreCase) || !File.Exists(Exe))
                return true;

            return FileVersionInfo.GetVersionInfo(Exe).ProductVersion != FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).ProductVersion;
        }

        public static void Refresh()
        {
            if (Status() == null)
                return;

            Stop();
            CopyApp();
            Microsoft.Win32.Registry.SetValue($@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\{Name}", "ImagePath", ImagePath);
            Start();
        }

        public static string? RunsFrom()
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{Name}");
            return key?.GetValue("ImagePath") as string;
        }

        private static void CopyApp()
        {
            var from = AppContext.BaseDirectory;
            if (string.Equals(Path.GetFullPath(from).TrimEnd('\\'), Folder, StringComparison.OrdinalIgnoreCase))
                return;

            foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                var to = Path.Combine(Folder, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to, true);
            }
        }
    }
}

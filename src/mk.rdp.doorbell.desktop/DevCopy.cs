using System.Diagnostics;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop
{
    // a fresh DEV build takes over from the DEV copy already open, so testing never needs a manual close
    public static class DevCopy
    {
        private const string QuitName = @"Local\RdpDoorbellDevQuit";

        // asks the open DEV copy to quit, and ends it if it's an older build that doesn't listen; never the live app
        public static void ReplaceOlder()
        {
            // a copy without admin can't run the doorbell, so it leaves the open one alone
            using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
            {
                if (!new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
                    return;
            }

            if (EventWaitHandle.TryOpenExisting(QuitName, out var quit))
            {
                using (quit)
                    quit.Set();
            }

            foreach (var process in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName))
            {
                using (process)
                {
                    if (process.Id == Environment.ProcessId || process.MainWindowTitle != AppPaths.DevName)
                        continue;

                    try
                    {
                        if (!process.WaitForExit(3000))
                            process.Kill();
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                    }
                }
            }
        }

        public static void ListenForNewer(Action quit)
        {
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName);
            ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => quit(), null, Timeout.Infinite, true);
        }
    }
}

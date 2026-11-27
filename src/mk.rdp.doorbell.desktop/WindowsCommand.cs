using System.Diagnostics;

namespace mk.rdp.doorbell.desktop
{
    // sc.exe and schtasks.exe; arguments go as typed, which keeps nested quotes intact
    public static class WindowsCommand
    {
        public static void Run(string exe, string arguments)
        {
            var info = new ProcessStartInfo(exe, arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Windows said no: {output.Trim()}");
        }
    }
}

namespace mk.rdp.doorbell.core
{
    public static class AppPaths
    {
        public static string Data { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "RDP Doorbell");

        public static string Settings => Path.Combine(Data, "settings.json");

        public static string AccessLog => Path.Combine(Data, "access.log");

        public static string Blocklists => Path.Combine(Data, "blocklists");

        public static string Sessions => Path.Combine(Data, "sessions.json");

        public static string Approvals => Path.Combine(Data, "approvals.json");
    }
}

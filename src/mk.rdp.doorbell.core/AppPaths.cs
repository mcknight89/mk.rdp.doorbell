namespace mk.rdp.doorbell.core
{
    public static class AppPaths
    {
        public const string LiveName = "RDP Doorbell";

        public const string DevName = "RDP Doorbell DEV";

        // the DEV copy keeps its own settings, log and service, so testing never touches the live doorbell
        public static string Name { get; private set; } = LiveName;

        public static bool IsDev => Name == DevName;

        public static string Data => DataFor(Name);

        public static string Settings => Path.Combine(Data, "settings.json");

        public static string AccessLog => Path.Combine(Data, "access.log");

        public static string Blocklists => Path.Combine(Data, "blocklists");

        public static string Sessions => Path.Combine(Data, "sessions.json");

        public static string Approvals => Path.Combine(Data, "approvals.json");

        public static string DataFor(string name)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), name);
        }

        public static void UseDev()
        {
            Name = DevName;
        }
    }
}

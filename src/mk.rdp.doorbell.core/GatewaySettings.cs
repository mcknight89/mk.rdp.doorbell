namespace mk.rdp.doorbell.core
{
    public class GatewaySettings
    {
        public string ListenAddress { get; set; } = "0.0.0.0";

        public int ListenPort { get; set; } = 3390;

        public string RdpHost { get; set; } = "127.0.0.1";

        public int RdpPort { get; set; } = 3389;

        public List<string> Usernames { get; set; } = [];

        public TimeSpan FirstPacketTimeout { get; set; } = TimeSpan.FromSeconds(10);

        public TimeSpan AnswerTimeout { get; set; } = TimeSpan.FromSeconds(20);

        public TimeSpan ReconnectWindow { get; set; } = TimeSpan.FromMinutes(2);

        public string AccessLogPath { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "RDP Doorbell", "access.log");
    }
}

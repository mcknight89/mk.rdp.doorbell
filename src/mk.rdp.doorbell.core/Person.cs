namespace mk.rdp.doorbell.core
{
    // someone who can approve connections, and the ways to reach them
    public class Person
    {
        // mstsc cuts the username in its first packet to 9 characters
        private const int SentLength = 9;

        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        public string Name { get; set; } = "";

        public List<string> Usernames { get; set; } = [];

        // asked about connections that don't match anyone's usernames, or send none
        public bool AsksAboutOthers { get; set; }

        // notify.mobile_app_* in Home Assistant; every phone listed is asked
        public List<string> HomeAssistantPhones { get; set; } = [];

        public long TelegramChatId { get; set; }

        public string NtfyTopic { get; set; } = "";

        public bool HasConnector => HomeAssistantPhones.Count > 0 || TelegramChatId != 0 || NtfyTopic != "";

        // "pixel 10a" for notify.mobile_app_pixel_10a
        public static string PhoneName(string service)
        {
            return service.Replace("mobile_app_", "").Replace('_', ' ');
        }

        public bool Owns(string username)
        {
            return Usernames.Any(x => string.Equals(Shorten(x), Shorten(username), StringComparison.OrdinalIgnoreCase));
        }

        public Person Copy()
        {
            return new Person
            {
                Id = Id,
                Name = Name,
                Usernames = [.. Usernames],
                AsksAboutOthers = AsksAboutOthers,
                HomeAssistantPhones = [.. HomeAssistantPhones],
                TelegramChatId = TelegramChatId,
                NtfyTopic = NtfyTopic
            };
        }

        private static string Shorten(string username)
        {
            return username.Length > SentLength ? username[..SentLength] : username;
        }
    }
}

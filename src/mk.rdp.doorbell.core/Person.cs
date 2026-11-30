using System.Net;

namespace mk.rdp.doorbell.core
{
    // whether a person's trusted addresses skip the doorbell
    public enum BypassMode
    {
        Never,
        Always,
        AtTimes
    }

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

        // allowed to connect when only trusted addresses may; the doorbell still asks unless they bypass it
        public List<string> TrustedAddresses { get; set; } = [];

        public BypassMode Bypass { get; set; }

        // when AtTimes: the times their trusted addresses skip the doorbell
        public List<ScheduleTimes> Times { get; set; } = [];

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

        // half-typed addresses don't count
        public bool HasAddress(IPAddress address)
        {
            foreach (var text in TrustedAddresses)
            {
                if (AddressRange.TryParse(text, out var range) && range.Contains(address))
                    return true;
            }

            return false;
        }

        public bool BypassesFrom(IPAddress address, DateTime now)
        {
            return IsBypassTime(now) && HasAddress(address);
        }

        public bool IsBypassTime(DateTime now)
        {
            return Bypass switch
            {
                BypassMode.Always => true,
                BypassMode.AtTimes => Times.Any(x => x.Allows(now)),
                _ => false
            };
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
                NtfyTopic = NtfyTopic,
                TrustedAddresses = [.. TrustedAddresses],
                Bypass = Bypass,
                Times = Times.Select(x => new ScheduleTimes { Days = [.. x.Days], From = x.From, To = x.To }).ToList()
            };
        }

        private static string Shorten(string username)
        {
            return username.Length > SentLength ? username[..SentLength] : username;
        }
    }
}

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using mk.helpers;

namespace mk.rdp.doorbell.core
{
    // without the doorbell, the gateway is just an address filter
    public enum OthersMode
    {
        Ask,
        LetIn,
        KeepOut
    }

    // saved by the app; the service notices the file change and switches over
    public class DoorbellSettings
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public GatewaySettings Gateway { get; set; } = new();

        public List<Person> People { get; set; } = [];

        // addresses not on anyone's trusted list are kept out before the doorbell
        public bool OnlyTrustedAddresses { get; set; }

        // everyone who isn't trusted or on a blocklist
        public OthersMode Others { get; set; } = OthersMode.Ask;

        // ids of the switched-on attacker lists
        public List<string> Blocklists { get; set; } = [];

        // only usernames on the people list get in or get asked about
        public bool KeepOutUnknownUsernames { get; set; }

        // the names bots try; kept out without asking anyone
        public List<string> BlockedUsernames { get; set; } = ["administrator", "admin", "anonymous", "guest", "user", "test", "root", "nmap"];

        public NtfySettings Ntfy { get; set; } = new();

        public HomeAssistantSettings HomeAssistant { get; set; } = new();

        public TelegramSettings Telegram { get; set; } = new();

        public List<string> BlockedFirewallRules { get; set; } = [];

        // an msi upgrade uninstalls the old version first, which takes the service with it; this puts it back
        public bool ServiceWanted { get; set; }

        // for people who keep Remote Desktop open on purpose, like on a home network only
        public bool IgnoreDirectRdp { get; set; }

        // for people who only ring the doorbell from inside their own network
        public bool IgnoreClosedPort { get; set; }

        // pre-release builds from the win-dev channel instead of the stable ones
        public bool DevUpdates { get; set; }

        public static DoorbellSettings Load(string path)
        {
            if (!File.Exists(path))
                return new DoorbellSettings();

            var json = FileHelper.ReadAllTextWithRetry(path);
            var settings = JsonSerializer.Deserialize<DoorbellSettings>(json, JsonOptions) ?? new DoorbellSettings();
            OldSettings.MoveAcross(json, settings);
            return settings;
        }

        public void Save(string path)
        {
            FileHelper.WriteAllTextAtomic(path, JsonSerializer.Serialize(this, JsonOptions));
        }

        // a running service is a wanted one, so an update that removes it puts it back,
        // even when the window was never opened to record that
        public static void MarkServiceWanted(string path)
        {
            var settings = Load(path);
            if (settings.ServiceWanted)
                return;

            settings.ServiceWanted = true;
            settings.Save(path);
        }

        // the list the gateway checks before asking anyone; empty asks about every username
        public List<string> KnownUsernames()
        {
            return KeepOutUnknownUsernames ? People.SelectMany(x => x.Usernames).Distinct().ToList() : [];
        }

        // mstsc sends at most 9 letters, so "Administr" counts as administrator
        public bool IsBlockedUsername(string? username)
        {
            if (string.IsNullOrEmpty(username))
                return false;

            return BlockedUsernames.Any(x => string.Equals(Person.Shorten(x), Person.Shorten(username), StringComparison.OrdinalIgnoreCase));
        }

        // a test message on every way the person is set up; returns what failed, if anything
        // only picks one way: "HomeAssistant", "Telegram" or "Ntfy"; null tests them all
        public async Task<List<string>> SendTestAsync(Person person, HttpClient http, CancellationToken token, string? only = null)
        {
            var tests = new List<(string Name, IApprover Approver)>();
            if (only is null or "HomeAssistant")
            {
                foreach (var phone in person.HomeAssistantPhones)
                    tests.Add(($"Home Assistant ({Person.PhoneName(phone)})", new HomeAssistantApprover(HomeAssistant, phone, http)));
            }
            if (person.TelegramChatId != 0 && only is null or "Telegram")
                tests.Add(("Telegram", new TelegramApprover(Telegram, person.TelegramChatId, http)));
            if (person.NtfyTopic != "" && only is null or "Ntfy")
                tests.Add(("ntfy", new NtfyApprover(Ntfy, person.NtfyTopic, http)));

            var failed = new List<string>();
            foreach (var (name, approver) in tests)
            {
                try
                {
                    await approver.SendTestAsync(token);
                }
                catch (Exception e)
                {
                    failed.Add($"{name}: {e.Message}");
                }
            }

            return failed;
        }

        // a long random topic keeps strangers from seeing the prompts or answering them
        public static string NewTopic()
        {
            return "doorbell-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        }
    }
}

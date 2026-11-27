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

        // connect without asking
        public List<string> TrustedAddresses { get; set; } = [];

        // everyone who isn't trusted or on a blocklist
        public OthersMode Others { get; set; } = OthersMode.Ask;

        // ids of the switched-on attacker lists
        public List<string> Blocklists { get; set; } = [];

        // no username is still asked about
        public bool KeepOutUnknownUsernames { get; set; }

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

        public List<AddressRange> TrustedRanges()
        {
            var ranges = new List<AddressRange>();
            foreach (var text in TrustedAddresses)
            {
                if (AddressRange.TryParse(text, out var range))
                    ranges.Add(range);
            }

            return ranges;
        }

        // the list the gateway checks before asking anyone; empty asks about every username
        public List<string> KnownUsernames()
        {
            return KeepOutUnknownUsernames ? People.SelectMany(x => x.Usernames).Distinct().ToList() : [];
        }

        // a test message on every way the person is set up; returns what failed, if anything
        public async Task<List<string>> SendTestAsync(Person person, HttpClient http, CancellationToken token)
        {
            var tests = new List<(string Name, IApprover Approver)>();
            foreach (var phone in person.HomeAssistantPhones)
                tests.Add(($"Home Assistant ({Person.PhoneName(phone)})", new HomeAssistantApprover(HomeAssistant, phone, http)));
            if (person.TelegramChatId != 0)
                tests.Add(("Telegram", new TelegramApprover(Telegram, person.TelegramChatId, http)));
            if (person.NtfyTopic != "")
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

using System.Windows;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop
{
    // what every page shares: the settings file, the firewall and the access log
    public class AppState
    {
        // the newest version found, shown in the sidebar and in Settings
        public Velopack.UpdateInfo? Update { get; set; }

        public AppState()
        {
            Settings = DoorbellSettings.Load(AppPaths.Settings);
        }

        public static HttpClient Http { get; } = new() { Timeout = TimeSpan.FromSeconds(30) };

        public DoorbellSettings Settings { get; }

        public Firewall Firewall { get; } = new();

        public AccessLogReader Log { get; } = new(AppPaths.AccessLog);

        private Blocklists Lists { get; } = new(AppPaths.Blocklists, Http);

        public event Action? Changed;

        public void Save()
        {
            Settings.Save(AppPaths.Settings);
        }

        public void NotifyChanged()
        {
            Changed?.Invoke();
        }

        // the service picks up the file; only a new port needs a restart
        public async Task ApplyAsync(bool restart = false)
        {
            Save();
            if (restart && DoorbellService.Status() == System.ServiceProcess.ServiceControllerStatus.Running)
                await Task.Run(DoorbellService.Restart);

            NotifyChanged();
        }

        // the newest entries, reading only what was added since last time
        public IReadOnlyCollection<AccessEntry> Entries()
        {
            Log.Update();
            return Log.Entries;
        }

        // a service change, off the ui thread; what went wrong, or null
        public async Task<string?> RunServiceAsync(Action action)
        {
            string? problem = null;
            try
            {
                await Task.Run(action);
            }
            catch (Exception e)
            {
                problem = e.Message;
            }

            NotifyChanged();
            return problem;
        }

        public static bool ConfirmStop(DependencyObject page)
        {
            var answer = MessageBox.Show(Window.GetWindow(page), "While it's stopped, nobody can connect through the doorbell.",
                "Stop the doorbell?", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            return answer == MessageBoxResult.OK;
        }

        public bool IsFirewallSafe()
        {
            return Firewall.OpenRules(Settings.Gateway.RdpPort).Count == 0;
        }

        public void BlockDirectRdp()
        {
            var port = Settings.Gateway.RdpPort;
            var open = Firewall.OpenRules(port);
            Firewall.SetEnabled(port, open, false);

            Settings.BlockedFirewallRules = Settings.BlockedFirewallRules.Union(open).ToList();
            Save();
            NotifyChanged();
        }

        public void UndoBlock()
        {
            Firewall.SetEnabled(Settings.Gateway.RdpPort, Settings.BlockedFirewallRules, true);
            Settings.BlockedFirewallRules = [];
            Save();
            NotifyChanged();
        }

        public void OpenDoorbellPort()
        {
            Firewall.OpenDoorbellPort(Settings.Gateway.ListenPort);
            NotifyChanged();
        }

        public List<Person> Approvers => Settings.People.Where(x => x.HasConnector).ToList();

        public bool IsAsking => Settings.Others == OthersMode.Ask;

        // someone has to be asked about connections that match nobody
        public bool CanApprove()
        {
            return Settings.People.Any(x => x.HasConnector && x.AsksAboutOthers);
        }

        // switched-on lists with how many addresses each has and when it was fetched
        public List<(BlocklistFeed Feed, int Count, DateTime? Updated)> BlocklistStatus()
        {
            var status = new List<(BlocklistFeed, int, DateTime?)>();
            foreach (var feed in BlocklistFeed.All)
            {
                var path = Lists.PathOf(feed);
                var count = 0;
                try
                {
                    if (File.Exists(path))
                        count = File.ReadLines(path).Count(x => !x.StartsWith('#'));
                }
                catch (IOException)
                {
                }

                status.Add((feed, count, Lists.UpdatedAt(feed)?.ToLocalTime()));
            }

            return status;
        }

        // "Home Assistant, Telegram"
        public static string WaysOf(Person person)
        {
            var ways = new List<string>();
            if (person.HomeAssistantPhones.Count > 0)
                ways.Add($"Home Assistant ({string.Join(", ", person.HomeAssistantPhones.Select(Person.PhoneName))})");
            if (person.TelegramChatId != 0)
                ways.Add("Telegram");
            if (person.NtfyTopic != "")
                ways.Add("ntfy");

            return string.Join(", ", ways);
        }
    }
}

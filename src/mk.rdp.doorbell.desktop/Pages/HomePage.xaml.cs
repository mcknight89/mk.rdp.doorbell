using System.ServiceProcess;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using mk.helpers;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop.Pages
{
    public partial class HomePage : UserControl, IPage
    {
        private const string Check = "";
        private const string Warning = "";
        private const string Cross = "";
        private const string Ignored = "";
        private const int ShownVisitors = 6;
        private static readonly TimeSpan FirewallEvery = TimeSpan.FromSeconds(30);

        private readonly AppState _state;
        private readonly Action<string> _go;
        private DateTime _firewallCheckedAt = DateTime.MinValue;
        private Dictionary<string, (long Bytes, DateTime At)> _lastSeen = [];
        private bool _rdpBlocked;
        private bool _portOpen;
        private ServiceControllerStatus? _status;

        public HomePage(AppState state, Action<string> go)
        {
            InitializeComponent();
            _state = state;
            _go = go;
            _state.Changed += () =>
            {
                _firewallCheckedAt = DateTime.MinValue;
                _listsText = null;
            };
        }

        public void Refresh()
        {
            // the firewall is slow to read, so it's checked less often than the rest
            if (DateTime.UtcNow - _firewallCheckedAt > FirewallEvery)
            {
                _rdpBlocked = _state.IsFirewallSafe();
                _portOpen = _state.Firewall.IsOpen(_state.Settings.Gateway.ListenPort);
                _firewallCheckedAt = DateTime.UtcNow;
            }

            _status = DoorbellService.Status();
            ShowHero();
            ShowService();
            ShowPhone();
            ShowFirewall();
            ShowPort();
            ShowLists();
            ShowLive();
            ShowVisitors();
        }

        private void ShowHero()
        {
            var settings = _state.Settings;
            var problems = (_rdpBlocked || settings.IgnoreDirectRdp ? 0 : 1) + (_portOpen || settings.IgnoreClosedPort ? 0 : 1);

            if (_status == null)
                SetHero(Cross, "Bad", "Not installed", "Nothing is answering connections", "Install the doorbell");
            else if (_status != ServiceControllerStatus.Running)
                SetHero(Cross, "Bad", "The doorbell is off", "Nothing is answering connections", "Start the doorbell");
            else if (_state.IsAsking && !_state.CanApprove())
                SetHero(Warning, "Warn", "Nobody to ask", "Add someone who can approve connections", "Add a person");
            else if (problems > 0)
                SetHero(Warning, "Warn", "Almost protected", problems == 1 ? "1 issue below" : "2 issues below", null);
            else
                SetHero(Check, "Good", "You're protected", settings.Others switch
                {
                    OthersMode.LetIn => "Everyone else is let in",
                    OthersMode.KeepOut => "Everyone else is blocked",
                    _ => "Connections wait for approval"
                }, null);
        }

        private void SetHero(string icon, string colour, string title, string text, string? button)
        {
            HeroIcon.Text = icon;
            HeroIcon.Foreground = Brush(colour);
            HeroCircle.Background = Brush(colour + "Dim");
            HeroTitle.Text = title;
            HeroText.Text = text;
            HeroButton.Content = button;
            HeroButton.Visibility = button == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ShowService()
        {
            var running = _status == ServiceControllerStatus.Running;
            var port = _state.Settings.Gateway.ListenPort;

            if (running)
                SetRow(ServiceIcon, Check, "Good", ServiceTitle, "Running", ServiceText, $"On port {port}");
            else if (_status == null)
                SetRow(ServiceIcon, Cross, "Bad", ServiceTitle, "Not installed", ServiceText, "Nothing is answering connections");
            else
                SetRow(ServiceIcon, Cross, "Bad", ServiceTitle, "Stopped", ServiceText, "Nothing is answering connections");

            ServiceRow.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            StartButton.Visibility = _status != null && !running ? Visibility.Visible : Visibility.Collapsed;
            RestartButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            StopButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowPhone()
        {
            var approvers = _state.Approvers;
            if (!_state.IsAsking)
            {
                SetRow(PhoneIcon, Check, "Good", PhoneTitle, "Not asking anyone", PhoneText,
                    _state.Settings.Others == OthersMode.LetIn ? "Everyone else is let in" : "Everyone else is kept out");
                PhoneButton.Content = "Change";
            }
            else if (_state.CanApprove())
            {
                var names = string.Join(", ", approvers.Select(x => x.Name));
                SetRow(PhoneIcon, Check, "Good", PhoneTitle, approvers.Count == 1 ? $"{names} approves" : $"{approvers.Count} people approve", PhoneText, approvers.Count == 1 ? AppState.WaysOf(approvers[0]) : names);
                PhoneButton.Content = null;
            }
            else
            {
                SetRow(PhoneIcon, Warning, "Warn", PhoneTitle, "Nobody to ask", PhoneText, "Everyone who connects is kept out");
                PhoneButton.Content = "Set up";
            }

            PhoneButton.Visibility = PhoneButton.Content == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ShowFirewall()
        {
            var rdpPort = _state.Settings.Gateway.RdpPort;

            if (_rdpBlocked)
                SetRow(FirewallIcon, Check, "Good", FirewallTitle, "Remote Desktop is behind the doorbell", FirewallText, $"Port {rdpPort} is closed");
            else if (_state.Settings.IgnoreDirectRdp)
                SetRow(FirewallIcon, Ignored, "Faint", FirewallTitle, "Remote Desktop is open directly", FirewallText, "Ignored");
            else
                SetRow(FirewallIcon, Warning, "Warn", FirewallTitle, "Remote Desktop is open directly", FirewallText, $"Port {rdpPort} skips the doorbell");

            FirewallFix.Visibility = !_rdpBlocked && !_state.Settings.IgnoreDirectRdp ? Visibility.Visible : Visibility.Collapsed;
            FirewallIgnore.Visibility = _rdpBlocked ? Visibility.Collapsed : Visibility.Visible;
            FirewallIgnore.Content = _state.Settings.IgnoreDirectRdp ? "Stop ignoring" : "Ignore";
            FirewallRow.Visibility = !_rdpBlocked && _state.Settings.IgnoreDirectRdp ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ShowPort()
        {
            var port = _state.Settings.Gateway.ListenPort;

            if (_portOpen)
                SetRow(PortIcon, Check, "Good", PortTitle, $"Doorbell port {port} is open", PortText, "Reachable from outside");
            else if (_state.Settings.IgnoreClosedPort)
                SetRow(PortIcon, Ignored, "Faint", PortTitle, $"Doorbell port {port} is closed", PortText, "Ignored");
            else
                SetRow(PortIcon, Warning, "Warn", PortTitle, $"Doorbell port {port} is closed", PortText, "Only this network can connect");

            PortFix.Visibility = !_portOpen && !_state.Settings.IgnoreClosedPort ? Visibility.Visible : Visibility.Collapsed;
            PortIgnore.Visibility = _portOpen ? Visibility.Collapsed : Visibility.Visible;
            PortIgnore.Content = _state.Settings.IgnoreClosedPort ? "Stop ignoring" : "Ignore";
            PortRow.Visibility = !_portOpen && _state.Settings.IgnoreClosedPort ? Visibility.Collapsed : Visibility.Visible;
        }

        // counted once, the files only change daily; only the service downloads them
        private string? _listsText;
        private bool _listsRunning;

        private void ShowLists()
        {
            var on = _state.Settings.Blocklists;
            if (on.Count == 0)
            {
                SetRow(ListsIcon, Ignored, "Faint", ListsTitle, "No blocklists", ListsText, "Known attackers can still ask to come in");
                ListsButton.Visibility = Visibility.Visible;
                return;
            }

            var running = _status == ServiceControllerStatus.Running;
            if (running != _listsRunning)
                _listsText = null;
            _listsRunning = running;
            _listsText ??= string.Join(", ", _state.BlocklistStatus().Where(x => on.Contains(x.Feed.Id))
                .Select(x => x.Updated != null ? $"{x.Feed.Name} {x.Count:N0}" : running ? $"{x.Feed.Name} downloading" : $"{x.Feed.Name} not downloaded"));
            SetRow(ListsIcon, Check, "Good", ListsTitle, on.Count == 1 ? "1 blocklist on" : $"{on.Count} blocklists on", ListsText, _listsText);
            ListsButton.Visibility = Visibility.Collapsed;
        }

        private void Lists_Click(object sender, RoutedEventArgs e)
        {
            _go("Access:Rules");
        }

        private void SetRow(TextBlock icon, string glyph, string colour, TextBlock title, string titleText, TextBlock text, string detail)
        {
            icon.Text = glyph;
            icon.Foreground = Brush(colour);
            title.Text = titleText;
            title.Foreground = Brush(colour == "Faint" ? "Muted" : "Text");
            text.Text = detail;
        }

        // the service rewrites the file every 3 seconds; much older means it isn't running
        private void ShowLive()
        {
            var now = ActiveSessions.Read(AppPaths.Sessions, TimeSpan.FromSeconds(15));
            var rows = now.Select(x => new LiveRow(x, _lastSeen.GetValueOrDefault(Key(x)))).ToList();

            _lastSeen = now.ToDictionary(Key, x => (x.BytesIn + x.BytesOut, DateTime.UtcNow));
            Live.ItemsSource = rows;
            LivePanel.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string Key(ActiveSession session)
        {
            return $"{session.Address} {session.Started:o}";
        }

        private void ShowVisitors()
        {
            var visits = _state.Entries().Select(x => new Visit(x, this)).ToList();
            var today = visits.Where(x => x.Time.Date == DateTime.Today && x.IsNewTry).ToList();

            TriesText.Text = today.Count.ToString();
            LetInText.Text = today.Count(x => x.Kind == VisitKind.LetIn).ToString();
            KeptOutText.Text = today.Count(x => x.Kind == VisitKind.KeptOut).ToString();

            var recent = visits.Where(x => x.Kind != VisitKind.Left).TakeLast(ShownVisitors).Reverse().ToList();
            Visitors.ItemsSource = recent;
            NoVisitors.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private Brush Brush(string key)
        {
            return (Brush)FindResource(key);
        }

        private async Task ServiceAsync(Action action, string doing)
        {
            ActionNote.Text = doing;
            ActionNote.Text = await _state.RunServiceAsync(action) ?? "";
        }

        private async void HeroButton_Click(object sender, RoutedEventArgs e)
        {
            if (_status == null)
                {
                _state.Settings.ServiceWanted = true;
                _state.Save();
                await ServiceAsync(DoorbellService.Install, "Installing the doorbell...");
            }
            else if (_status != ServiceControllerStatus.Running)
                await ServiceAsync(DoorbellService.Start, "Starting...");
            else
                _go("Access:People");
        }

        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            await ServiceAsync(DoorbellService.Start, "Starting...");
        }

        private async void Stop_Click(object sender, RoutedEventArgs e)
        {
            if (AppState.ConfirmStop(this))
                await ServiceAsync(DoorbellService.Stop, "Stopping...");
        }

        private async void Restart_Click(object sender, RoutedEventArgs e)
        {
            await ServiceAsync(DoorbellService.Restart, "Restarting...");
        }

        private async void Phone_Click(object sender, RoutedEventArgs e)
        {
            if (!_state.IsAsking)
            {
                _go("Access:Rules");
                return;
            }

            if (!_state.CanApprove())
            {
                _go("Access:People");
                return;
            }

            ActionNote.Text = "Sending tests...";
            var failed = new List<string>();
            foreach (var person in _state.Approvers)
                failed.AddRange((await _state.Settings.SendTestAsync(person, AppState.Http, CancellationToken.None)).Select(x => $"{person.Name}, {x}"));

            ActionNote.Text = failed.Count == 0 ? "Sent." : $"Failed: {string.Join("; ", failed)}";
        }

        private void FirewallFix_Click(object sender, RoutedEventArgs e)
        {
            _state.BlockDirectRdp();
            ActionNote.Text = "Blocked, undo in Settings";
        }

        private void FirewallIgnore_Click(object sender, RoutedEventArgs e)
        {
            _state.Settings.IgnoreDirectRdp = !_state.Settings.IgnoreDirectRdp;
            _state.Save();
            _state.NotifyChanged();
        }

        private void PortFix_Click(object sender, RoutedEventArgs e)
        {
            _state.OpenDoorbellPort();
        }

        private void PortIgnore_Click(object sender, RoutedEventArgs e)
        {
            _state.Settings.IgnoreClosedPort = !_state.Settings.IgnoreClosedPort;
            _state.Save();
            _state.NotifyChanged();
        }

        private void Activity_Click(object sender, RoutedEventArgs e)
        {
            _go("Activity");
        }

        private class LiveRow
        {
            public LiveRow(ActiveSession session, (long Bytes, DateTime At) before)
            {
                Who = session.Username is { Length: > 0 } user ? $"{user} from {session.Address}" : session.Address;
                var connected = (DateTime.UtcNow - session.Started).ToClock();
                var transport = session.UdpIn > 0 && session.UdpOut > 0 ? "TCP + UDP" : "TCP only";
                var udp = session.UdpIn + session.UdpOut > 0 ? $" (UDP {session.UdpIn} in, {session.UdpOut} back)" : "";
                Detail = $"connected {connected} · {transport}{udp} · {session.BytesOut.BytesToString()} down · {session.BytesIn.BytesToString()} up";

                var seconds = (DateTime.UtcNow - before.At).TotalSeconds;
                var moved = session.BytesIn + session.BytesOut - before.Bytes;
                Speed = before.At != default && seconds > 0 && moved > 0 ? $"{((long)(moved / seconds)).BytesToString()}/s" : "";
            }

            public string Who { get; }

            public string Detail { get; }

            public string Speed { get; }
        }
    }
}

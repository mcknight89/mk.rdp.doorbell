using System.ServiceProcess;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace mk.rdp.doorbell.desktop.Pages
{
    // the machine side: the service, its port and the firewall; everything saves as it changes
    public partial class SettingsPage : UserControl, IPage
    {
        private readonly AppState _state;
        private readonly Debounce _savePort;
        private bool _loaded;
        private bool _checked;
        private Velopack.UpdateInfo? _update;

        public SettingsPage(AppState state)
        {
            InitializeComponent();
            _state = state;
            _savePort = new Debounce(SavePortAsync, TimeSpan.FromSeconds(1.5));
            _state.Changed += () => _loaded = false;
        }

        public void Refresh()
        {
            ShowService();

            // the firewall is slow to read, so only on first show and after a change
            if (_loaded)
                return;

            _loaded = true;
            ShowUpdates();
            if (!_checked)
                _ = CheckAsync();

            if (!PortBox.IsKeyboardFocused)
                PortBox.Text = _state.Settings.Gateway.ListenPort.ToString();
            ShowFirewall();
        }

        private void ShowUpdates()
        {
            VersionText.Text = $"Version {Updater.Shown}";
            DevUpdatesBox.IsChecked = _state.Settings.DevUpdates;
            UpdateButton.Visibility = _update != null ? Visibility.Visible : Visibility.Collapsed;
            CheckButton.Visibility = Updater.IsInstalled ? Visibility.Visible : Visibility.Collapsed;
            if (!Updater.IsInstalled)
                UpdateNote.Text = "Installed version only";
        }

        private async Task CheckAsync()
        {
            _checked = true;
            if (!Updater.IsInstalled)
                return;

            UpdateNote.Text = "Checking...";
            try
            {
                _update = await Updater.CheckAsync(_state.Settings.DevUpdates);
                _state.Update = _update;
                UpdateNote.Text = _update != null
                    ? $"Version {_update.TargetFullRelease.Version} is ready."
                    : Updater.CanUpdateUnattended ? "Up to date. New versions install themselves." : "Up to date.";
            }
            catch (Exception e)
            {
                UpdateNote.Text = $"Update check failed: {e.Message}";
            }

            ShowUpdates();
        }

        private async void DevUpdates_Click(object sender, RoutedEventArgs e)
        {
            _state.Settings.DevUpdates = DevUpdatesBox.IsChecked == true;
            _state.Save();
            _update = _state.Update = null;
            await CheckAsync();
        }

        // Tag is the path on the repo's GitHub page
        private void Web_Click(object sender, RoutedEventArgs e)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Updater.RepoUrl + (string)((Button)sender).Tag) { UseShellExecute = true });
        }

        private async void Check_Click(object sender, RoutedEventArgs e)
        {
            await CheckAsync();
        }

        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            if (_update == null)
                return;

            UpdateButton.IsEnabled = false;
            try
            {
                await Updater.InstallAsync(_update, _state.Settings.DevUpdates, x => Dispatcher.Invoke(() => UpdateNote.Text = $"Downloading... {x}%"));
            }
            catch (Exception ex)
            {
                UpdateNote.Text = $"The update didn't install. {ex.Message}";
                UpdateButton.IsEnabled = true;
            }
        }

        private void ShowService()
        {
            var status = DoorbellService.Status();
            var running = status == ServiceControllerStatus.Running;

            StatusText.Text = status switch
            {
                null => "Not installed",
                ServiceControllerStatus.Running => "Running",
                ServiceControllerStatus.Stopped => "Stopped",
                _ => status.ToString()
            };
            StatusDot.Fill = (Brush)FindResource(running ? "Good" : "Bad");

            InstallButton.Visibility = status == null ? Visibility.Visible : Visibility.Collapsed;
            StartButton.Visibility = status != null && !running ? Visibility.Visible : Visibility.Collapsed;
            StopButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            RestartButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            StartWithWindows.IsEnabled = status != null;
            StartHint.Visibility = status == null ? Visibility.Visible : Visibility.Collapsed;
            StartWithWindows.IsChecked = DoorbellService.StartsWithWindows();
            UninstallButton.Visibility = status != null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowFirewall()
        {
            var rdpPort = _state.Settings.Gateway.RdpPort;
            var open = _state.Firewall.OpenRules(rdpPort).Count > 0;
            var ignoreRdp = _state.Settings.IgnoreDirectRdp;
            RdpText.Text = open ? $"RDP port {rdpPort} is open" : $"RDP port {rdpPort} is closed";
            RdpHint.Text = !open ? "Remote Desktop is only reachable through the doorbell" : ignoreRdp ? "Ignored" : "Connections can skip the doorbell";
            RdpText.Foreground = (Brush)FindResource(!open ? "Text" : ignoreRdp ? "Muted" : "Warn");
            BlockButton.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            UndoButton.Visibility = !open && _state.Settings.BlockedFirewallRules.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            IgnoreRdp.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            IgnoreRdp.Content = ignoreRdp ? "Stop ignoring" : "Ignore";

            var port = _state.Settings.Gateway.ListenPort;
            var portOpen = _state.Firewall.IsOpen(port);
            var ignorePort = _state.Settings.IgnoreClosedPort;
            PortText.Text = portOpen ? $"Doorbell port {port} is open" : $"Doorbell port {port} is closed";
            PortHint.Text = portOpen ? "Reachable from outside" : ignorePort ? "Ignored" : "Only this network can connect";
            PortText.Foreground = (Brush)FindResource(portOpen ? "Text" : ignorePort ? "Muted" : "Warn");
            OpenPortButton.Visibility = portOpen ? Visibility.Collapsed : Visibility.Visible;
            IgnorePort.Visibility = portOpen ? Visibility.Collapsed : Visibility.Visible;
            IgnorePort.Content = ignorePort ? "Stop ignoring" : "Ignore";
        }

        private void Port_Changed(object sender, TextChangedEventArgs e)
        {
            if (PortBox.IsKeyboardFocused)
                _savePort.Poke();
        }

        private async void Port_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            await _savePort.FlushAsync();
        }

        private const string PortHintText = "Remote Desktop clients connect to this port";

        // the port's hint doubles as its error line
        private void ShowPortNote(string text, bool problem)
        {
            PortNote.Text = text;
            PortNote.Foreground = (Brush)FindResource(problem ? "Warn" : "Faint");
        }

        private async Task SavePortAsync()
        {
            if (!int.TryParse(PortBox.Text.Trim(), out var port) || port is < 1 or > 65535)
            {
                ShowPortNote("Port must be between 1 and 65535", true);
                return;
            }

            if (port == _state.Settings.Gateway.RdpPort)
            {
                ShowPortNote($"Port {port} is used by Remote Desktop", true);
                return;
            }

            if (port == _state.Settings.Gateway.ListenPort)
            {
                ShowPortNote(PortHintText, false);
                return;
            }

            _state.Settings.Gateway.ListenPort = port;
            try
            {
                await _state.ApplyAsync(restart: true);
                ShowPortNote(PortHintText, false);
            }
            catch (Exception ex)
            {
                ShowPortNote($"The service failed to restart: {ex.Message}", true);
            }
        }

        private void IgnoreRdp_Click(object sender, RoutedEventArgs e)
        {
            _state.Settings.IgnoreDirectRdp = !_state.Settings.IgnoreDirectRdp;
            _state.Save();
            _state.NotifyChanged();
        }

        private void IgnorePort_Click(object sender, RoutedEventArgs e)
        {
            _state.Settings.IgnoreClosedPort = !_state.Settings.IgnoreClosedPort;
            _state.Save();
            _state.NotifyChanged();
        }

        private async Task ServiceAsync(Action action, string doing)
        {
            ServiceNote.Text = doing;
            ServiceNote.Text = await _state.RunServiceAsync(action) ?? "";
            ShowService();
        }

        private async void Install_Click(object sender, RoutedEventArgs e)
        {
            _state.Settings.ServiceWanted = true;
            _state.Save();
            await ServiceAsync(DoorbellService.Install, "Installing...");
        }

        private async void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            var answer = MessageBox.Show(Window.GetWindow(this), "The doorbell stops and is removed from Windows. Your settings and the activity log are kept.",
                "Remove the doorbell service?", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (answer == MessageBoxResult.OK)
            {
                _state.Settings.ServiceWanted = false;
                _state.Save();
                await ServiceAsync(DoorbellService.Uninstall, "Removing...");
            }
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

        private async void StartWithWindows_Click(object sender, RoutedEventArgs e)
        {
            var on = StartWithWindows.IsChecked == true;
            await ServiceAsync(() => DoorbellService.SetStartsWithWindows(on), "Saving...");
        }

        private void Block_Click(object sender, RoutedEventArgs e)
        {
            _state.BlockDirectRdp();
        }

        private void Undo_Click(object sender, RoutedEventArgs e)
        {
            _state.UndoBlock();
        }

        private void OpenPort_Click(object sender, RoutedEventArgs e)
        {
            _state.OpenDoorbellPort();
        }
    }
}

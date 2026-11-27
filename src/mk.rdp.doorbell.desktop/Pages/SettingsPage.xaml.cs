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
            VersionText.Text = $"Version {Updater.Version}";
            UpdateButton.Visibility = _update != null ? Visibility.Visible : Visibility.Collapsed;
            CheckButton.Visibility = Updater.IsInstalled ? Visibility.Visible : Visibility.Collapsed;
            if (!Updater.IsInstalled)
                UpdateNote.Text = "Updates work once it's installed with the installer.";
        }

        private async Task CheckAsync()
        {
            _checked = true;
            if (!Updater.IsInstalled)
                return;

            UpdateNote.Text = "Checking...";
            try
            {
                _update = await Updater.CheckAsync();
                UpdateNote.Text = _update != null
                    ? $"Version {_update.TargetFullRelease.Version} is ready."
                    : Updater.CanUpdateUnattended ? "Up to date. New versions install themselves." : "Up to date.";
            }
            catch (Exception e)
            {
                UpdateNote.Text = $"Couldn't check for updates. {e.Message}";
            }

            ShowUpdates();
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
                await Updater.InstallAsync(_update, x => Dispatcher.Invoke(() => UpdateNote.Text = $"Downloading... {x}%"));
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
            StartWithWindows.IsChecked = DoorbellService.StartsWithWindows();
            UninstallButton.Visibility = status != null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowFirewall()
        {
            var rdpPort = _state.Settings.Gateway.RdpPort;
            var open = _state.Firewall.OpenRules(rdpPort).Count > 0;
            RdpText.Text = open ? $"Remote Desktop's port {rdpPort} is open, so people can skip the doorbell." : $"Remote Desktop's port {rdpPort} is closed.";
            RdpText.Foreground = (Brush)FindResource(open ? "Warn" : "Text");
            BlockButton.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            UndoButton.Visibility = !open && _state.Settings.BlockedFirewallRules.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            IgnoreRdp.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            IgnoreRdp.IsChecked = _state.Settings.IgnoreDirectRdp;

            var port = _state.Settings.Gateway.ListenPort;
            var portOpen = _state.Firewall.IsOpen(port);
            PortText.Text = portOpen ? $"The doorbell's port {port} is open." : $"The doorbell's port {port} is closed, so only this network can connect.";
            PortText.Foreground = (Brush)FindResource(portOpen ? "Text" : "Warn");
            OpenPortButton.Visibility = portOpen ? Visibility.Collapsed : Visibility.Visible;
            IgnorePort.Visibility = portOpen ? Visibility.Collapsed : Visibility.Visible;
            IgnorePort.IsChecked = _state.Settings.IgnoreClosedPort;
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

        private async Task SavePortAsync()
        {
            if (!int.TryParse(PortBox.Text.Trim(), out var port) || port is < 1 or > 65535)
            {
                PortNote.Text = "A number from 1 to 65535.";
                return;
            }

            if (port == _state.Settings.Gateway.RdpPort)
            {
                PortNote.Text = $"{port} is Remote Desktop's own port.";
                return;
            }

            if (port == _state.Settings.Gateway.ListenPort)
            {
                PortNote.Text = "";
                return;
            }

            _state.Settings.Gateway.ListenPort = port;
            try
            {
                await _state.ApplyAsync(restart: true);
                PortNote.Text = "Saved.";
            }
            catch (Exception ex)
            {
                PortNote.Text = $"Saved, but the doorbell couldn't restart. {ex.Message}";
            }
        }

        private void Ignore_Click(object sender, RoutedEventArgs e)
        {
            _state.Settings.IgnoreDirectRdp = IgnoreRdp.IsChecked == true;
            _state.Settings.IgnoreClosedPort = IgnorePort.IsChecked == true;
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

using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using mk.rdp.doorbell.core;
using mk.rdp.doorbell.desktop.Pages;

namespace mk.rdp.doorbell.desktop
{
    public partial class MainWindow : Window
    {
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
        private readonly DispatcherTimer _updates = new() { Interval = TimeSpan.FromHours(1) };
        private readonly Dictionary<string, FrameworkElement> _pages = [];
        private readonly AppState _state = new();

        public MainWindow()
        {
            InitializeComponent();
            FitToScreen();

            _pages["Home"] = new HomePage(_state, Go);
            _pages["Activity"] = new ActivityPage(_state);
            _pages["Access"] = new AccessPage(_state);
            _pages["Settings"] = new SettingsPage(_state);

            Title = AppPaths.Name;
            AppName.Text = AppPaths.Name;
            Icon = Logo.Source = AppIcon.Create();
            VersionText.Text = $"Version {Updater.Shown}";

            _state.Changed += RefreshPage;
            _timer.Tick += (_, _) => RefreshPage();
            Loaded += async (_, _) =>
            {
                Go(_state.CanApprove() || !_state.IsAsking ? "Home" : "Access");
                _timer.Start();
                _updates.Tick += async (_, _) => await CheckUpdatesAsync();
                _updates.Start();
                await CheckUpdatesAsync();
                await KeepCurrentAsync();
            };
        }

        // after an update the service still runs the old copy until it's refreshed
        private async Task KeepCurrentAsync()
        {
            await Task.Run(() =>
            {
                try
                {
                    Updater.EnsureTask();
                }
                catch (InvalidOperationException)
                {
                }
            });

            // a service that's there is wanted; one that should be there and isn't comes back
            if (DoorbellService.Status() != null && !_state.Settings.ServiceWanted)
            {
                _state.Settings.ServiceWanted = true;
                _state.Save();
            }

            if (DoorbellService.Status() == null && _state.Settings.ServiceWanted)
                await _state.RunServiceAsync(DoorbellService.Install);

            if (DoorbellService.IsOutOfDate())
                await _state.RunServiceAsync(DoorbellService.Refresh);
        }

        // quietly; Settings says why when a check fails
        private async Task CheckUpdatesAsync()
        {
            if (!Updater.IsInstalled)
                return;

            try
            {
                _state.Update = await Updater.CheckAsync(_state.Settings.DevUpdates);
            }
            catch (Exception)
            {
            }

            ShowUpdate();
        }

        private void ShowUpdate()
        {
            UpdateLink.Content = $"Update available: {_state.Update?.TargetFullRelease.Version}";
            UpdateLink.Visibility = _state.Update != null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateLink_Click(object sender, RoutedEventArgs e)
        {
            Go("Settings");
        }

        // remote sessions and small consoles are often shorter than the window wants to be
        private void FitToScreen()
        {
            var area = SystemParameters.WorkArea;
            Width = Math.Min(Width, area.Width - 40);
            Height = Math.Min(Height, area.Height - 40);
        }

        // "Access:Rules" opens a page at one of its tabs
        public void Go(string page)
        {
            var parts = page.Split(':');
            foreach (ListBoxItem item in Nav.Items)
            {
                if ((string)item.Tag == parts[0])
                    Nav.SelectedItem = item;
            }

            if (parts.Length > 1 && _pages[parts[0]] is AccessPage access)
                access.Show(parts[1]);
        }

        private void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Nav.SelectedItem is not ListBoxItem item)
                return;

            PageHost.Content = _pages[(string)item.Tag];
            Scroller.ScrollToTop();
            RefreshPage();
        }

        // the scrollbar takes its width out of the right margin, so pages don't change width as they grow
        private void Scroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            var right = Scroller.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 18 : 28;
            if (PageHost.Margin.Right != right)
                PageHost.Margin = new Thickness(28, 22, right, 28);
        }

        private void RefreshPage()
        {
            ShowUpdate();
            (PageHost.Content as IPage)?.Refresh();
        }
    }
}

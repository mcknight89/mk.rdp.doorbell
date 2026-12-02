using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop.Pages
{
    // who gets in, and the blocklists; each choice saves as soon as it's picked
    public partial class RulesPanel : UserControl, IPage
    {
        private readonly AppState _state;
        private bool _showing;

        // asks the Access page to switch tabs
        public event Action<string>? Go;

        public RulesPanel(AppState state)
        {
            InitializeComponent();
            _state = state;
        }

        public void Refresh()
        {
            if (IsKeyboardFocusWithin)
                return;

            var settings = _state.Settings;
            _showing = true;
            OthersList.SelectedIndex = (int)settings.Others;
            Pick(RingList, settings.Gateway.AnswerTimeout.TotalSeconds);
            Pick(RememberList, settings.Gateway.ReconnectWindow.TotalMinutes);
            OnlyTrustedBox.IsChecked = settings.OnlyTrustedAddresses;
            KeepOutBox.IsChecked = settings.KeepOutUnknownUsernames;
            BlockedBox.Text = string.Join(", ", settings.BlockedUsernames);
            ShowWhich(settings);
            ShowLists();
            _showing = false;
        }

        // asking needs the timings; usernames count whenever anyone can get in
        private void ShowWhich(DoorbellSettings settings)
        {
            AskingRules.Visibility = settings.Others == OthersMode.Ask ? Visibility.Visible : Visibility.Collapsed;
            UsernameRules.Visibility = settings.Others == OthersMode.KeepOut ? Visibility.Collapsed : Visibility.Visible;

            var trusted = settings.People.Sum(x => x.TrustedAddresses.Count(y => AddressRange.TryParse(y, out _)));
            TrustedText.Text = trusted == 0
                ? settings.OnlyTrustedAddresses ? "No trusted IPs set, all connections are blocked" : "Trusted IPs are set per person"
                : $"{trusted} trusted IPs, set per person";

            var known = settings.People.SelectMany(x => x.Usernames).Distinct().ToList();
            KnownText.Text = known.Count == 0 ? "No usernames set ·" : string.Join(", ", known);
            KnownLink.Visibility = known.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // the nearest choice, in case the file has a time that isn't on the list
        private static void Pick(Selector list, double value)
        {
            var items = list.Items.Cast<FrameworkElement>().ToList();
            list.SelectedItem = items.OrderBy(x => Math.Abs(int.Parse((string)x.Tag) - value)).First();
        }

        private static int Chosen(Selector list)
        {
            return int.Parse((string)((FrameworkElement)list.SelectedItem).Tag);
        }

        private async void Changed(object sender, RoutedEventArgs e)
        {
            if (_showing || OthersList.SelectedItem == null || RingList.SelectedItem == null || RememberList.SelectedItem == null)
                return;

            var settings = _state.Settings;
            settings.Others = Enum.Parse<OthersMode>((string)((FrameworkElement)OthersList.SelectedItem).Tag);
            settings.Gateway.AnswerTimeout = TimeSpan.FromSeconds(Chosen(RingList));
            settings.Gateway.ReconnectWindow = TimeSpan.FromMinutes(Chosen(RememberList));
            settings.OnlyTrustedAddresses = OnlyTrustedBox.IsChecked == true;
            settings.KeepOutUnknownUsernames = KeepOutBox.IsChecked == true;
            ShowWhich(settings);

            await _state.ApplyAsync();
        }

        private void Blocked_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                Keyboard.ClearFocus();
        }

        private async void Blocked_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            var blocked = BlockedBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            BlockedBox.Text = string.Join(", ", blocked);
            if (blocked.SequenceEqual(_state.Settings.BlockedUsernames))
                return;

            _state.Settings.BlockedUsernames = blocked;
            await _state.ApplyAsync();
        }

        private void People_Click(object sender, RoutedEventArgs e)
        {
            Go?.Invoke("People");
        }

        private async void List_Click(object sender, RoutedEventArgs e)
        {
            var box = (CheckBox)sender;
            var id = (string)box.Tag;
            var on = _state.Settings.Blocklists;
            if (box.IsChecked == true && !on.Contains(id))
                on.Add(id);
            if (box.IsChecked != true)
                on.Remove(id);

            await _state.ApplyAsync();
            ShowLists();
        }

        private void ShowLists()
        {
            var on = _state.Settings.Blocklists;
            var status = _state.BlocklistStatus();
            var running = DoorbellService.Status() == System.ServiceProcess.ServiceControllerStatus.Running;
            BlocklistItems.ItemsSource = status.Select(x => new ListRow
            {
                Id = x.Feed.Id,
                Name = x.Feed.Name,
                On = on.Contains(x.Feed.Id),
                Detail = x.Updated is DateTime updated
                    ? $"{x.Feed.Description} {x.Count:N0} IPs, updated {updated:d MMM HH:mm}"
                    : on.Contains(x.Feed.Id) ? $"{x.Feed.Description} {(running ? "Downloading" : "Not downloaded")}" : x.Feed.Description
            }).ToList();
            Credits.Text = string.Join(" ", status.Select(x => x.Feed.Credit).OfType<string>());
        }

        private class ListRow
        {
            public string Id { get; init; } = "";

            public string Name { get; init; } = "";

            public string Detail { get; init; } = "";

            public bool On { get; set; }
        }
    }
}

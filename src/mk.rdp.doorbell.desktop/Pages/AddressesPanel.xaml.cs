using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop.Pages
{
    // decided by address, before anyone is asked
    public partial class AddressesPanel : UserControl, IPage
    {
        private readonly AppState _state;
        private readonly Debounce _saveTrusted;
        private bool _loaded;

        public AddressesPanel(AppState state)
        {
            InitializeComponent();
            _state = state;
            _saveTrusted = new Debounce(SaveTrustedAsync, TimeSpan.FromSeconds(1.5));
        }

        public void Refresh()
        {
            if (_loaded)
                return;

            _loaded = true;
            TrustedBox.Text = string.Join(Environment.NewLine, _state.Settings.TrustedAddresses);
            TrustedNote.Text = "";
            ShowLists();
        }

        private void Trusted_Changed(object sender, TextChangedEventArgs e)
        {
            if (_loaded)
                _saveTrusted.Poke();
        }

        private async void Trusted_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            await _saveTrusted.FlushAsync();
        }

        // half-typed lines aren't saved; the rest are
        private async Task SaveTrustedAsync()
        {
            var lines = TrustedBox.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var bad = lines.Where(x => !AddressRange.TryParse(x, out _)).ToList();
            var good = lines.Except(bad).ToList();

            if (good.SequenceEqual(_state.Settings.TrustedAddresses))
            {
                TrustedNote.Text = bad.Count > 0 ? $"Not an address: {string.Join(", ", bad)}" : "";
                return;
            }

            _state.Settings.TrustedAddresses = good;
            await _state.ApplyAsync();
            TrustedNote.Text = bad.Count > 0 ? $"Saved, except {string.Join(", ", bad)}, which isn't an address." : "Saved.";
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
            ListNote.Text = box.IsChecked == true ? "On. It downloads in a moment." : "Off.";
            ShowLists();
        }

        private void ShowLists()
        {
            var on = _state.Settings.Blocklists;
            BlocklistItems.ItemsSource = _state.BlocklistStatus().Select(x => new ListRow
            {
                Id = x.Feed.Id,
                Name = x.Feed.Name,
                Description = x.Feed.Description,
                Credit = x.Feed.Credit ?? "",
                On = on.Contains(x.Feed.Id),
                Status = x.Updated is DateTime updated
                    ? $"{x.Count:N0} addresses, updated {updated:d MMM HH:mm}"
                    : on.Contains(x.Feed.Id) ? "Downloading" : "Off"
            }).ToList();
        }

        private class ListRow
        {
            public string Id { get; init; } = "";

            public string Name { get; init; } = "";

            public string Description { get; init; } = "";

            public string Credit { get; init; } = "";

            public string Status { get; init; } = "";

            public bool On { get; set; }
        }
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace mk.rdp.doorbell.desktop.Pages
{
    public partial class ActivityPage : UserControl, IPage
    {
        private const int Shown = 300;

        private readonly AppState _state;
        private int _shownLines = -1;

        public ActivityPage(AppState state)
        {
            InitializeComponent();
            _state = state;
            Visits.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(Block_Click));
        }

        public void Refresh()
        {
            var entries = _state.Entries();
            if (entries.Count == _shownLines)
                return;

            _shownLines = entries.Count;
            var filter = (Filter.SelectedItem as ListBoxItem)?.Tag as string ?? "All";
            var days = int.Parse((WhenList.SelectedItem as ComboBoxItem)?.Tag as string ?? "0");
            var since = days == 0 ? DateTime.MinValue : DateTime.Today.AddDays(1 - days);
            var search = SearchBox.Text.Trim();
            var settings = _state.Settings;
            var known = settings.People.SelectMany(x => x.Usernames).ToList();

            var visits = entries
                .Where(x => search == "" || x.Address.Contains(search, StringComparison.OrdinalIgnoreCase) || (x.Username ?? "").Contains(search, StringComparison.OrdinalIgnoreCase))
                .Select(x => new Visit(x, this, CanBlock(x, settings, known)))
                .Where(x => x.Time >= since)
                .Where(x => filter switch
                {
                    "LetIn" => x.Kind == VisitKind.LetIn,
                    "KeptOut" => x.Kind == VisitKind.KeptOut,
                    _ => true
                })
                .Reverse()
                .ToList();

            Visits.ItemsSource = visits.Take(Shown).ToList();
            Empty.Text = "No connections";
            Empty.Visibility = visits.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            MoreText.Text = visits.Count > Shown ? $"Showing {Shown} of {visits.Count}" : "";
        }

        // a username that was kept out, isn't blocked yet and isn't one of the people's own
        private static bool CanBlock(core.AccessEntry entry, core.DoorbellSettings settings, List<string> known)
        {
            if (string.IsNullOrEmpty(entry.Username) || settings.IsBlockedUsername(entry.Username))
                return false;

            if (entry.Outcome is core.AccessOutcome.Approved or core.AccessOutcome.Reconnected or core.AccessOutcome.Trusted
                or core.AccessOutcome.Allowed or core.AccessOutcome.Closed)
                return false;

            return !known.Any(x => string.Equals(core.Person.Shorten(x), core.Person.Shorten(entry.Username), StringComparison.OrdinalIgnoreCase));
        }

        private async void Block_Click(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is not Button { Tag: "BlockUsername", DataContext: Visit visit })
                return;

            _state.Settings.BlockedUsernames.Add(visit.Username);
            await _state.ApplyAsync();
            _shownLines = -1;
            Refresh();
        }

        private void Search_Changed(object sender, TextChangedEventArgs e)
        {
            SearchHint.Visibility = SearchBox.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            _shownLines = -1;
            Refresh();
        }

        private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded)
                return;

            _shownLines = -1;
            Refresh();
        }
    }
}

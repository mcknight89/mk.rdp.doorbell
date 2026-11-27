using System.Windows;
using System.Windows.Controls;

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
        }

        public void Refresh()
        {
            var entries = _state.Entries();
            if (entries.Count == _shownLines)
                return;

            _shownLines = entries.Count;
            var filter = (Filter.SelectedItem as ListBoxItem)?.Tag as string ?? "All";

            var visits = entries.Select(x => new Visit(x, this))
                .Where(x => filter switch
                {
                    "LetIn" => x.Kind == VisitKind.LetIn,
                    "KeptOut" => x.Kind == VisitKind.KeptOut,
                    _ => true
                })
                .Reverse()
                .ToList();

            Visits.ItemsSource = visits.Take(Shown).ToList();
            Empty.Text = filter switch
            {
                "LetIn" => "Nobody has been let in yet.",
                "KeptOut" => "Nobody has been kept out yet.",
                _ => "Nobody yet."
            };
            Empty.Visibility = visits.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            MoreText.Text = visits.Count > Shown ? $"Showing the newest {Shown} of {visits.Count}." : "";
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

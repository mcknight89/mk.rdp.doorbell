using System.Windows;
using System.Windows.Controls;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop.Pages
{
    // each choice saves as soon as it's picked
    public partial class RulesPanel : UserControl, IPage
    {
        private readonly AppState _state;
        private bool _showing;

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
            KeepOutBox.IsChecked = settings.KeepOutUnknownUsernames;
            AskingRules.Visibility = settings.Others == OthersMode.Ask ? Visibility.Visible : Visibility.Collapsed;
            _showing = false;
        }

        // the nearest choice, in case the file has a time that isn't on the list
        private static void Pick(ListBox list, double value)
        {
            var items = list.Items.Cast<ListBoxItem>().ToList();
            list.SelectedItem = items.OrderBy(x => Math.Abs(int.Parse((string)x.Tag) - value)).First();
        }

        private static int Chosen(ListBox list)
        {
            return int.Parse((string)((ListBoxItem)list.SelectedItem).Tag);
        }

        private async void Changed(object sender, RoutedEventArgs e)
        {
            if (_showing || OthersList.SelectedItem == null || RingList.SelectedItem == null || RememberList.SelectedItem == null)
                return;

            var settings = _state.Settings;
            settings.Others = Enum.Parse<OthersMode>((string)((ListBoxItem)OthersList.SelectedItem).Tag);
            settings.Gateway.AnswerTimeout = TimeSpan.FromSeconds(Chosen(RingList));
            settings.Gateway.ReconnectWindow = TimeSpan.FromMinutes(Chosen(RememberList));
            settings.KeepOutUnknownUsernames = KeepOutBox.IsChecked == true;
            AskingRules.Visibility = settings.Others == OthersMode.Ask ? Visibility.Visible : Visibility.Collapsed;

            await _state.ApplyAsync();
            SavedNote.Text = "Saved.";
        }
    }
}

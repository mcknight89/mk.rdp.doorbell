using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop.Pages
{
    // the people who can approve, and for each one the ways they're asked; changes save as they're made
    public partial class PeoplePanel : UserControl, IPage
    {
        private readonly AppState _state;
        private Person _draft = new();
        private bool _isNew;
        private HomeAssistantSettings _ha = new();
        private TelegramSettings _bot = new();
        private readonly Debounce _save;
        private bool _filling;

        public PeoplePanel(AppState state)
        {
            InitializeComponent();
            _state = state;
            _save = new Debounce(SaveDraftAsync, TimeSpan.FromSeconds(1.2));
            Guide.Finished += async () =>
            {
                ShowDetails();
                await SaveDraftAsync();
            };
            Guide.Left += ShowDetails;
            Times.Changed += ShowBypass;
            Times.Changed += _save.Poke;
            Addresses.Changed += ShowBypass;
            Addresses.Changed += _save.Poke;
        }

        public void Refresh()
        {
            if (Editor.Visibility == Visibility.Visible)
                return;

            ModeNote.Text = _state.Settings.Others switch
            {
                OthersMode.LetIn => "Doorbell is off, all other connections are allowed (see Rules)",
                OthersMode.KeepOut => "Doorbell is off, all other connections are blocked (see Rules)",
                _ => ""
            };

            var people = _state.Settings.People;
            People.ItemsSource = people.Select(x => new PersonRow(x, this)).ToList();
            Empty.Visibility = people.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (people.Count > 0 && !_state.CanApprove() && ListNote.Text == "")
                ListNote.Text = "No one is set to answer for everyone else, connections without a username are blocked";
        }

        private async void TestDraft_Click(object sender, RoutedEventArgs e)
        {
            await _save.FlushAsync();
            SavedNote.Text = "Sending test...";
            var failed = await _state.Settings.SendTestAsync(_draft, AppState.Http, CancellationToken.None);
            SavedNote.Text = failed.Count == 0 ? "Test sent" : $"Failed: {string.Join("; ", failed)}";
        }

        // a test through one way, with the result on that way's row
        private async void TestWay_Click(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            var way = (string)button.Tag;
            var status = way switch { "HomeAssistant" => HaStatus, "Telegram" => TgStatus, _ => NtfyStatus };

            await _save.FlushAsync();
            button.IsEnabled = false;
            status.Text = "Sending...";
            status.Foreground = (Brush)FindResource("Muted");
            var failed = await _state.Settings.SendTestAsync(_draft, AppState.Http, CancellationToken.None, way);
            status.Text = failed.Count == 0 ? "Test sent" : string.Join("; ", failed);
            status.Foreground = (Brush)FindResource(failed.Count == 0 ? "Good" : "Bad");
            button.IsEnabled = true;
        }

        private void AddPerson_Click(object sender, RoutedEventArgs e)
        {
            Edit(new Person { AsksAboutOthers = _state.Settings.People.Count == 0 }, true);
        }

        private void EditPerson_Click(object sender, RoutedEventArgs e)
        {
            Edit((Person)((Button)sender).Tag, false);
        }

        private void Edit(Person person, bool isNew)
        {
            _isNew = isNew;
            _draft = person.Copy();
            _ha = new HomeAssistantSettings { Url = _state.Settings.HomeAssistant.Url, Token = _state.Settings.HomeAssistant.Token };
            _bot = new TelegramSettings { BotToken = _state.Settings.Telegram.BotToken, ApiBase = _state.Settings.Telegram.ApiBase };

            _filling = true;
            EditorTitle.Text = isNew ? "Add a person" : person.Name;
            NameBox.Text = person.Name;
            UsernamesBox.Text = string.Join(", ", person.Usernames);
            OthersBox.IsChecked = person.AsksAboutOthers;
            BypassList.SelectedIndex = (int)person.Bypass;
            _filling = false;
            Times.Show(_draft.Times);
            Addresses.Show(_draft.TrustedAddresses);
            ShowBypass();
            DeleteButton.Visibility = isNew ? Visibility.Collapsed : Visibility.Visible;
            EditorError.Text = "";
            SavedNote.Text = "";
            ListNote.Text = "";

            List.Visibility = Visibility.Collapsed;
            Editor.Visibility = Visibility.Visible;
            ShowDetails();
        }

        private void ShowDetails()
        {
            Guide.Stop();
            Guide.Visibility = Visibility.Collapsed;
            Details.Visibility = Visibility.Visible;

            ShowWay(HaStatus, HaSetUp, HaRemove, HaTest, _draft.HomeAssistantPhones.Count > 0, $"Asks {string.Join(", ", _draft.HomeAssistantPhones.Select(Person.PhoneName))}");
            ShowWay(TgStatus, TgSetUp, TgRemove, TgTest, _draft.TelegramChatId != 0, "Paired");
            ShowWay(NtfyStatus, NtfySetUp, NtfyRemove, NtfyTest, _draft.NtfyTopic != "", "Set up");
            TestButton.IsEnabled = _draft.HasConnector;
        }

        private void ShowWay(TextBlock status, Button setUp, Button remove, Button test, bool on, string onText)
        {
            test.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            status.Text = on ? onText : "Not set up";
            status.Foreground = (Brush)FindResource(on ? "Good" : "Faint");
            setUp.Content = on ? "Change" : "Set up";
            remove.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void DoneEdit_Click(object sender, RoutedEventArgs e)
        {
            await _save.FlushAsync();
            CloseEditor();
        }

        private void CloseEditor()
        {
            Guide.Stop();
            Editor.Visibility = Visibility.Collapsed;
            List.Visibility = Visibility.Visible;
            Refresh();
        }

        private void Field_Changed(object sender, TextChangedEventArgs e)
        {
            if (!_filling)
                _save.Poke();
        }

        private void Bypass_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_filling || BypassList.SelectedItem is not FrameworkElement item)
                return;

            _draft.Bypass = Enum.Parse<BypassMode>((string)item.Tag);
            if (_draft.Bypass == BypassMode.AtTimes && _draft.Times.Count == 0)
            {
                _draft.Times.Add(ScheduleTimes.WorkingHours());
                Times.Show(_draft.Times);
            }

            ShowBypass();
            _save.Poke();
        }

        // bypass only means something once there's an IP to bypass from
        private void ShowBypass()
        {
            var hasIp = _draft.TrustedAddresses.Any(x => AddressRange.TryParse(x, out _));
            BypassRow.IsEnabled = hasIp;
            BypassRow.Opacity = hasIp ? 1 : 0.5;
            Times.Visibility = hasIp && _draft.Bypass == BypassMode.AtTimes ? Visibility.Visible : Visibility.Collapsed;
            BypassNote.Text = !hasIp ? "No valid IPs" : _draft.Bypass switch
            {
                BypassMode.Always => "From these IPs they come straight in at any time.",
                BypassMode.AtTimes when _draft.Times.Any(x => x.Problem() == "") => "From these IPs they come straight in at these times. Other times, the doorbell asks.",
                BypassMode.AtTimes => "No valid times set, the doorbell will always ask",
                _ => "The doorbell asks every time, even from these IPs."
            };
        }

        private async void Others_Click(object sender, RoutedEventArgs e)
        {
            await SaveDraftAsync();
        }

        // a person needs a name before they're saved; until then, changes just wait
        private async Task SaveDraftAsync()
        {
            var name = NameBox.Text.Trim();
            if (name == "")
            {
                EditorError.Text = "Name is required";
                return;
            }

            EditorError.Text = "";
            _draft.Name = name;
            _draft.Usernames = UsernamesBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            _draft.AsksAboutOthers = OthersBox.IsChecked == true;

            var settings = _state.Settings;
            if (_draft.HomeAssistantPhones.Count > 0)
                settings.HomeAssistant = new HomeAssistantSettings { Url = _ha.Url, Token = _ha.Token };

            // a different bot can't reach chats paired with the old one
            if (_draft.TelegramChatId != 0 && _bot.BotToken != settings.Telegram.BotToken)
            {
                foreach (var other in settings.People)
                    other.TelegramChatId = 0;

                settings.Telegram = new TelegramSettings { BotToken = _bot.BotToken, ApiBase = _bot.ApiBase };
            }

            var saved = _draft.Copy();
            var index = settings.People.FindIndex(x => x.Id == saved.Id);
            if (index >= 0)
                settings.People[index] = saved;
            else
                settings.People.Add(saved);

            _isNew = false;
            EditorTitle.Text = name;
            DeleteButton.Visibility = Visibility.Visible;

            await _state.ApplyAsync();
            SavedNote.Text = "Saved";
        }

        private async void DeletePerson_Click(object sender, RoutedEventArgs e)
        {
            var answer = MessageBox.Show(Window.GetWindow(this), $"{_draft.Name} won't be asked about connections any more.",
                $"Remove {_draft.Name}?", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (answer != MessageBoxResult.OK)
                return;

            _state.Settings.People.RemoveAll(x => x.Id == _draft.Id);
            await _state.ApplyAsync();
            CloseEditor();
        }

        private async void HaRemove_Click(object sender, RoutedEventArgs e)
        {
            _draft.HomeAssistantPhones = [];
            ShowDetails();
            await SaveDraftAsync();
        }

        private async void TgRemove_Click(object sender, RoutedEventArgs e)
        {
            _draft.TelegramChatId = 0;
            ShowDetails();
            await SaveDraftAsync();
        }

        private async void NtfyRemove_Click(object sender, RoutedEventArgs e)
        {
            _draft.NtfyTopic = "";
            ShowDetails();
            await SaveDraftAsync();
        }

        private void HaSetUp_Click(object sender, RoutedEventArgs e)
        {
            StartGuide(Way.HomeAssistant);
        }

        private void TgSetUp_Click(object sender, RoutedEventArgs e)
        {
            StartGuide(Way.Telegram);
        }

        private void NtfySetUp_Click(object sender, RoutedEventArgs e)
        {
            StartGuide(Way.Ntfy);
        }

        private void StartGuide(Way way)
        {
            Details.Visibility = Visibility.Collapsed;
            Guide.Visibility = Visibility.Visible;
            Guide.Start(way, _draft, _ha, _bot, _state.Settings.Ntfy);
        }

        private class PersonRow
        {
            public PersonRow(Person person, FrameworkElement owner)
            {
                Person = person;
                Name = person.Name;
                Initial = person.Name.Length > 0 ? person.Name[..1].ToUpperInvariant() : "?";

                var ways = AppState.WaysOf(person);
                var covers = new List<string>();
                if (person.Usernames.Count > 0)
                    covers.Add(string.Join(", ", person.Usernames));
                if (person.AsksAboutOthers)
                    covers.Add(person.Usernames.Count > 0 ? "everyone else" : "everyone");
                var asks = covers.Count == 0 ? "" : $"  ·  asked about {string.Join(" and ", covers)}";
                Summary = ways == "" ? "No way to ask set up" : ways + asks;
                SummaryBrush = (Brush)owner.FindResource(ways == "" ? "Warn" : "Muted");

                var count = person.TrustedAddresses.Count(x => AddressRange.TryParse(x, out _));
                var ips = count == 1 ? "1 trusted IP" : $"{count} trusted IPs";
                Access = count == 0 ? "" : person.Bypass switch
                {
                    BypassMode.Always => $"{ips}  ·  Bypass: any time",
                    BypassMode.AtTimes => $"{ips}  ·  Bypass: {string.Join("; ", person.Times.Select(x => x.Describe()))}",
                    _ => ips
                };
            }

            public Person Person { get; }

            public string Name { get; }

            public string Initial { get; }

            public string Summary { get; }

            public Brush SummaryBrush { get; }

            public string Access { get; }
        }
    }
}

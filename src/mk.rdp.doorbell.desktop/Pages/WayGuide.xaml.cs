using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop.Pages
{
    public enum Way
    {
        HomeAssistant,
        Telegram,
        Ntfy
    }

    public enum GuideStep
    {
        HaConnect,
        HaPick,
        TgBot,
        TgPair,
        NtfyScan,
        Buzz
    }

    // sets up one way to ask, a step at a time, ending with a check that it arrived
    public partial class WayGuide : UserControl
    {
        private static readonly TimeSpan PairingTime = TimeSpan.FromMinutes(5);

        private Person _person = new();
        private HomeAssistantSettings _ha = new();
        private TelegramSettings _bot = new();
        private NtfySettings _ntfy = new();
        private Way _way;
        private List<GuideStep> _steps = [];
        private int _step;
        private CancellationTokenSource? _pairing;
        private long _pairedChat;
        private List<string> _pickedPhones = [];

        public WayGuide()
        {
            InitializeComponent();
        }

        // the person, Home Assistant and bot passed to Start have been filled in
        public event Action? Finished;

        // backed out before the end
        public event Action? Left;

        private GuideStep Current => _steps[_step];

        public void Start(Way way, Person person, HomeAssistantSettings ha, TelegramSettings bot, NtfySettings ntfy)
        {
            _way = way;
            _person = person;
            _ha = ha;
            _bot = bot;
            _ntfy = ntfy;

            switch (way)
            {
                case Way.HomeAssistant:
                    HaUrlBox.Text = ha.Url;
                    HaTokenBox.Password = ha.Token;
                    Begin("Home Assistant", [GuideStep.HaConnect, GuideStep.HaPick, GuideStep.Buzz]);
                    break;
                case Way.Telegram:
                    TgTokenBox.Password = bot.BotToken;
                    Begin("Telegram", [GuideStep.TgBot, GuideStep.TgPair, GuideStep.Buzz]);
                    break;
                case Way.Ntfy:
                    var topic = person.NtfyTopic != "" ? person.NtfyTopic : DoorbellSettings.NewTopic();
                    TopicBox.Text = topic;
                    NtfyQr.Source = QrImage.Create(ntfy.SubscribeLink(topic));
                    Begin("ntfy app", [GuideStep.NtfyScan, GuideStep.Buzz]);
                    break;
            }
        }

        public void Stop()
        {
            _pairing?.Cancel();
            _pairing = null;
        }

        private void Begin(string title, List<GuideStep> steps)
        {
            _steps = steps;
            GuideTitle.Text = $"Set up {title}";
            Show(0);
        }

        private void Show(int step)
        {
            Stop();
            _step = step;
            GuideError.Text = "";

            foreach (var panel in new FrameworkElement[] { HaConnect, HaPick, TgBot, TgPair, NtfyScan, Buzz })
                panel.Visibility = Visibility.Collapsed;

            Panel(Current).Visibility = Visibility.Visible;
            StepText.Text = $"Step {_step + 1} of {_steps.Count}";
            GuideFooter.Visibility = Current == GuideStep.Buzz ? Visibility.Collapsed : Visibility.Visible;
            NextButton.Visibility = Current == GuideStep.TgPair ? Visibility.Collapsed : Visibility.Visible;
            NextButton.IsEnabled = true;
        }

        private FrameworkElement Panel(GuideStep step)
        {
            return step switch
            {
                GuideStep.HaConnect => HaConnect,
                GuideStep.HaPick => HaPick,
                GuideStep.TgBot => TgBot,
                GuideStep.TgPair => TgPair,
                GuideStep.NtfyScan => NtfyScan,
                _ => Buzz
            };
        }

        private async void Next_Click(object sender, RoutedEventArgs e)
        {
            NextButton.IsEnabled = false;
            GuideError.Text = "";

            try
            {
                await NextAsync();
            }
            catch (Exception ex)
            {
                GuideError.Text = ex.Message;
            }

            NextButton.IsEnabled = true;
        }

        private async Task NextAsync()
        {
            switch (Current)
            {
                case GuideStep.HaConnect:
                    _ha.Url = HaUrlBox.Text.Trim();
                    _ha.Token = HaTokenBox.Password.Trim();
                    if (_ha.Url == "" || _ha.Token == "")
                        throw new InvalidOperationException("URL and token are required");

                    var phones = await new HomeAssistantApprover(_ha, "", AppState.Http).FindPhonesAsync(CancellationToken.None);
                    if (phones.Count == 0)
                        throw new InvalidOperationException("No phones found, sign in to the Home Assistant app on the phone and try again");

                    var items = phones.Select(x => new Phone(x)).ToList();
                    HaPhones.ItemsSource = items;
                    HaPhones.SelectedItems.Clear();
                    foreach (var item in items.Where(x => _person.HomeAssistantPhones.Contains(x.Service)))
                        HaPhones.SelectedItems.Add(item);
                    Show(_step + 1);
                    break;

                case GuideStep.HaPick:
                    var picked = HaPhones.SelectedItems.Cast<Phone>().ToList();
                    if (picked.Count == 0)
                        throw new InvalidOperationException("Select at least one phone");

                    foreach (var phone in picked)
                        await new HomeAssistantApprover(_ha, phone.Service, AppState.Http).SendTestAsync(CancellationToken.None);

                    _pickedPhones = picked.Select(x => x.Service).ToList();
                    BuzzTitle.Text = picked.Count == 1
                        ? $"We sent a test to {picked[0]}. Did it arrive?"
                        : $"We sent a test to {string.Join(" and ", picked)}. Did they all get it?";
                    Show(_step + 1);
                    break;

                case GuideStep.TgBot:
                    var token = TgTokenBox.Password.Trim();
                    if (token == "")
                        throw new InvalidOperationException("Bot token is required");

                    _bot.BotToken = token;
                    var username = await new TelegramBot(_bot, AppState.Http).GetUsernameAsync(CancellationToken.None);
                    Show(_step + 1);
                    _ = PairAsync(username);
                    break;

                case GuideStep.NtfyScan:
                    await new NtfyApprover(_ntfy, TopicBox.Text, AppState.Http).SendTestAsync(CancellationToken.None);
                    BuzzTitle.Text = "We sent a test to ntfy. Did it arrive?";
                    Show(_step + 1);
                    break;
            }
        }

        // whoever opens t.me/<bot>?start=<code> and taps Start becomes this person's chat
        private async Task PairAsync(string username)
        {
            _pairing = new CancellationTokenSource(PairingTime);
            var token = _pairing.Token;
            var code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
            var link = $"https://t.me/{username}?start={code}";

            TgQr.Source = QrImage.Create(link);
            TgLinkBox.Text = link;

            try
            {
                var bot = new TelegramBot(_bot, AppState.Http);
                var chat = await bot.WaitForStartAsync(code, token);
                await bot.SendAsync(chat, "Paired with RDP Doorbell. Connections will ask here.", null, token);

                _pairedChat = chat;
                BuzzTitle.Text = "We sent a message in Telegram. Did it arrive?";
                Show(_step + 1);
            }
            catch (OperationCanceledException)
            {
                if (Current == GuideStep.TgPair)
                    GuideError.Text = "Timed out waiting for Start, go back and try again";
            }
            catch (Exception ex)
            {
                GuideError.Text = $"Pairing failed: {ex.Message}";
            }
        }

        private void Yes_Click(object sender, RoutedEventArgs e)
        {
            switch (_way)
            {
                case Way.HomeAssistant:
                    _person.HomeAssistantPhones = _pickedPhones;
                    break;
                case Way.Telegram:
                    _person.TelegramChatId = _pairedChat;
                    break;
                case Way.Ntfy:
                    _person.NtfyTopic = TopicBox.Text;
                    break;
            }

            Finished?.Invoke();
        }

        private void No_Click(object sender, RoutedEventArgs e)
        {
            Back();
            GuideError.Text = _way switch
            {
                Way.HomeAssistant => "Check notifications are enabled in the Home Assistant app and the correct phone is selected",
                Way.Telegram => "Check Start was tapped in the chat with the bot",
                _ => "Check ntfy is subscribed to the code and notifications are enabled"
            };
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            Back();
        }

        // pairing can't pick up where it left off, so going back skips over it
        private void Back()
        {
            var back = _step - 1;
            if (back >= 0 && _steps[back] == GuideStep.TgPair)
                back--;

            if (back < 0)
            {
                Stop();
                Left?.Invoke();
                return;
            }

            Show(back);
        }

        private void CopyTopic_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(TopicBox.Text);
        }
    }
}

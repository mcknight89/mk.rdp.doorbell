using System.Net;

namespace mk.rdp.doorbell.core
{
    // asks everyone who should know, on every way they've set up, all at once; the first answer counts
    public class PeopleAsker : IAsker
    {
        private readonly LiveSettings _live;
        private readonly HttpClient _http;
        private readonly Dictionary<string, TelegramAnswers> _telegramAnswers = [];

        public PeopleAsker(LiveSettings live, HttpClient http)
        {
            _live = live;
            _http = http;
        }

        private DoorbellSettings Settings => _live.Current;

        // a matching username asks its owners; anything else asks the people who look after the rest
        public List<Person> Pick(string? username)
        {
            if (!string.IsNullOrEmpty(username))
            {
                var owners = Settings.People.Where(x => x.Owns(username) && x.HasConnector).ToList();
                if (owners.Count > 0)
                    return owners;
            }

            return Settings.People.Where(x => x.AsksAboutOthers && x.HasConnector).ToList();
        }

        public async Task<Answer> AskAsync(IPAddress address, string? username, List<string> problems, CancellationToken token, List<string>? sent = null)
        {
            var people = Pick(username);
            if (people.Count == 0)
                throw new InvalidOperationException("Nobody is set up to approve this connection");

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            string? settled = null;
            sent ??= [];
            var asks = Start(Settings, people, address, username, () => settled, x => { lock (sent) sent.Add(x); }, cts.Token);

            Exception? failure = null;
            while (asks.Count > 0)
            {
                var done = await Task.WhenAny(asks.Keys);
                var who = asks[done];
                asks.Remove(done);

                try
                {
                    var answer = await done;
                    settled = $"{(answer.Approved ? "Approved" : "Denied")} by {answer.By}";
                    cts.Cancel();
                    return answer;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception e)
                {
                    failure = e;
                    lock (problems)
                        problems.Add($"{who}: {e.GetBaseException().Message}");
                }
            }

            throw new IOException("Failed to reach anyone", failure);
        }

        // each ask with who it's for, so a failure can say which one broke
        private Dictionary<Task<Answer>, string> Start(DoorbellSettings settings, List<Person> people, IPAddress address, string? username, Func<string?> settled, Action<string> reached, CancellationToken token)
        {
            var asks = new Dictionary<Task<Answer>, string>();

            foreach (var person in people)
            {
                foreach (var phone in person.HomeAssistantPhones)
                {
                    var by = $"{person.Name} (Home Assistant, {Person.PhoneName(phone)})";
                    asks[AskOneAsync(new HomeAssistantApprover(settings.HomeAssistant, phone, _http, settled, () => reached(by)), by, address, username, token)] = by;
                }

                if (person.NtfyTopic != "")
                {
                    var by = $"{person.Name} (ntfy)";
                    asks[AskOneAsync(new NtfyApprover(settings.Ntfy, person.NtfyTopic, _http, () => reached(by)), by, address, username, token)] = by;
                }
            }

            // one Telegram prompt per chat, but one shared wait, since a bot has only one reader
            var telegram = people.Where(x => x.TelegramChatId != 0).ToList();
            if (telegram.Count > 0)
                asks[AskTelegramAsync(settings.Telegram, telegram, address, username, settled, reached, token)] = "Telegram";

            return asks;
        }

        private static async Task<Answer> AskOneAsync(IApprover approver, string by, IPAddress address, string? username, CancellationToken token)
        {
            return new Answer(await approver.ApproveAsync(address, username, token), by);
        }

        private async Task<Answer> AskTelegramAsync(TelegramSettings bot, List<Person> people, IPAddress address, string? username, Func<string?> settled, Action<string> reached, CancellationToken token)
        {
            var approver = new TelegramApprover(bot, 0, _http, AnswersFor(bot));
            var chats = people.Select(x => x.TelegramChatId).ToList();
            var (approved, chat) = await approver.AskAsync(address, username, chats, token, settled, x => reached($"{people.First(p => p.TelegramChatId == x).Name} (Telegram)"));
            var who = people.First(x => x.TelegramChatId == chat);
            return new Answer(approved, $"{who.Name} (Telegram)");
        }

        // one shared reader per bot, kept across asks; a new token gets its own
        private TelegramAnswers AnswersFor(TelegramSettings bot)
        {
            lock (_telegramAnswers)
            {
                if (!_telegramAnswers.TryGetValue(bot.BotToken, out var answers))
                {
                    answers = new TelegramAnswers(new TelegramBot(bot, _http));
                    _telegramAnswers[bot.BotToken] = answers;
                }

                return answers;
            }
        }
    }
}

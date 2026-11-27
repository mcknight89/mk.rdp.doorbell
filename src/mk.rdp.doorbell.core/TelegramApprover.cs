using System.Net;

namespace mk.rdp.doorbell.core
{
    // asks in one or more paired chats with Approve / Deny buttons; taps from anyone else are ignored
    public class TelegramApprover : IApprover
    {
        private readonly long _chat;
        private readonly TelegramBot _bot;
        private readonly TelegramAnswers _answers;

        // chat is the one paired person this approver asks; AskAsync can ask several
        public TelegramApprover(TelegramSettings settings, long chat, HttpClient http, TelegramAnswers? answers = null)
        {
            _chat = chat;
            _bot = new TelegramBot(settings, http);
            _answers = answers ?? new TelegramAnswers(_bot);
        }

        public async Task<bool> ApproveAsync(IPAddress address, string? username, CancellationToken token)
        {
            if (_chat == 0)
                throw new InvalidOperationException("No phone is paired with the Telegram bot");

            var (approved, _) = await AskAsync(address, username, [_chat], token);
            return approved;
        }

        // returns the answer and the chat that gave it
        public async Task<(bool Approved, long Chat)> AskAsync(IPAddress address, string? username, IReadOnlyList<long> chats, CancellationToken token)
        {
            if (chats.Count == 0)
                throw new InvalidOperationException("No phone is paired with the Telegram bot");

            var id = ApprovalMessage.NewId();
            var text = ApprovalMessage.For(address, username);
            var buttons = new
            {
                inline_keyboard = new[]
                {
                    new[]
                    {
                        new { text = "Approve", callback_data = $"approve:{id}" },
                        new { text = "Deny", callback_data = $"deny:{id}" }
                    }
                }
            };

            var sent = new Dictionary<long, long>();
            foreach (var chat in chats)
                sent[chat] = await _bot.SendAsync(chat, text, buttons, token);

            TelegramTap tap;
            try
            {
                tap = await _answers.WaitAsync(x => sent.ContainsKey(x.From) && (x.Data == $"approve:{id}" || x.Data == $"deny:{id}"), token);
            }
            catch (OperationCanceledException)
            {
                await EditAllAsync(sent, $"{text}\n\nNo answer in time, dropped");
                throw;
            }

            var approved = tap.Data == $"approve:{id}";
            var answer = approved ? "Approved" : "Denied";
            await _bot.AnswerButtonAsync(tap.CallbackId, answer, token);
            await EditAllAsync(sent, $"{text}\n\n{answer}");
            return (approved, tap.From);
        }

        public async Task SendTestAsync(CancellationToken token)
        {
            if (_chat == 0)
                throw new InvalidOperationException("No phone is paired with the Telegram bot");

            await _bot.SendAsync(_chat, ApprovalMessage.Test, null, token);
        }

        // so nobody taps a prompt that's already been answered, or has run out
        private async Task EditAllAsync(Dictionary<long, long> sent, string text)
        {
            foreach (var (chat, message) in sent)
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await _bot.EditAsync(chat, message, text, cts.Token);
                }
                catch (Exception)
                {
                }
            }
        }
    }
}

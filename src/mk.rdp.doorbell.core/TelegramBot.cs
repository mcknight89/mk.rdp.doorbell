using System.Net.Http.Json;
using System.Text.Json;

namespace mk.rdp.doorbell.core
{
    // the few Bot API calls the doorbell needs; only outgoing calls, so no port or web address is needed
    public class TelegramBot
    {
        private readonly TelegramSettings _settings;
        private readonly HttpClient _http;

        public TelegramBot(TelegramSettings settings, HttpClient http)
        {
            _settings = settings;
            _http = http;
        }

        public async Task<string> GetUsernameAsync(CancellationToken token)
        {
            var me = await CallAsync("getMe", new { }, token);
            return me.GetProperty("username").GetString()!;
        }

        public async Task<long> SendAsync(long chatId, string text, object? buttons, CancellationToken token)
        {
            var body = new Dictionary<string, object> { ["chat_id"] = chatId, ["text"] = text };
            if (buttons != null)
                body["reply_markup"] = buttons;

            var sent = await CallAsync("sendMessage", body, token);
            return sent.GetProperty("message_id").GetInt64();
        }

        public async Task EditAsync(long chatId, long messageId, string text, CancellationToken token)
        {
            await CallAsync("editMessageText", new { chat_id = chatId, message_id = messageId, text }, token);
        }

        public async Task AnswerButtonAsync(string callbackId, string text, CancellationToken token)
        {
            await CallAsync("answerCallbackQuery", new { callback_query_id = callbackId, text }, token);
        }

        // long poll; reading past an update tells Telegram it's been handled
        public async Task<List<JsonElement>> GetUpdatesAsync(long offset, int waitSeconds, string kind, CancellationToken token)
        {
            var updates = await CallAsync("getUpdates", new { offset, timeout = waitSeconds, allowed_updates = new[] { kind } }, token);
            return updates.EnumerateArray().ToList();
        }

        // t.me/<bot>?start=<code> sends "/start <code>" from their chat
        public async Task<long> WaitForStartAsync(string code, CancellationToken token)
        {
            long offset = 0;
            while (true)
            {
                foreach (var update in await GetUpdatesAsync(offset, 10, "message", token))
                {
                    offset = update.GetProperty("update_id").GetInt64() + 1;
                    if (!update.TryGetProperty("message", out var message) || !message.TryGetProperty("text", out var text))
                        continue;

                    if (text.GetString() == $"/start {code}")
                        return message.GetProperty("chat").GetProperty("id").GetInt64();
                }
            }
        }

        private async Task<JsonElement> CallAsync(string method, object body, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(_settings.BotToken))
                throw new InvalidOperationException("No Telegram bot token is set");

            using var response = await _http.PostAsJsonAsync($"{_settings.ApiBase.TrimEnd('/')}/bot{_settings.BotToken}/{method}", body, token);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>(token);

            if (!json.TryGetProperty("ok", out var ok) || !ok.GetBoolean())
            {
                var reason = json.TryGetProperty("description", out var d) ? d.GetString() : $"status {(int)response.StatusCode}";
                throw new InvalidOperationException($"Telegram said: {reason}");
            }

            return json.GetProperty("result").Clone();
        }
    }
}

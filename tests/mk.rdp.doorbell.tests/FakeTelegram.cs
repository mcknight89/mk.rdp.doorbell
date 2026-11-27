using System.Net;
using System.Text.Json;
using mk.helpers;

namespace mk.rdp.doorbell.tests
{
    // just enough of the Telegram Bot API: messages, button taps and long-polled updates
    public sealed class FakeTelegram : IDisposable
    {
        public const string Token = "123:abc";

        private readonly HttpListener _listener;
        private readonly List<object> _updates = [];
        private readonly TaskCompletionSource<JsonElement> _sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _nextUpdate = 1;

        public FakeTelegram()
        {
            var port = TestPorts.Free();
            Url = $"http://localhost:{port}";
            _listener = LocalHttp.Listen(port, HandleAsync);
        }

        public string Url { get; }

        public Task<JsonElement> Sent => _sent.Task;

        public List<string> Edits { get; } = [];

        public void Tap(long fromId, string data)
        {
            lock (_updates)
                _updates.Add(new { update_id = _nextUpdate++, callback_query = new { id = "tap" + _nextUpdate, from = new { id = fromId }, data } });
        }

        public void Message(long chatId, string text)
        {
            lock (_updates)
                _updates.Add(new { update_id = _nextUpdate++, message = new { chat = new { id = chatId }, text } });
        }


        private async Task HandleAsync(HttpListenerContext context)
        {
            var parts = context.Request.Url!.AbsolutePath.Trim('/').Split('/');
            if (parts[0] != $"bot{Token}")
            {
                context.Response.StatusCode = 401;
                await context.Response.WriteJsonAsync(new { ok = false, description = "Unauthorized" });
                return;
            }

            using var reader = new StreamReader(context.Request.InputStream);
            var body = JsonDocument.Parse(await reader.ReadToEndAsync()).RootElement.Clone();

            switch (parts[1])
            {
                case "getMe":
                    await context.Response.WriteJsonAsync(new { ok = true, result = new { username = "doorbell_test_bot" } });
                    break;

                case "sendMessage":
                    _sent.TrySetResult(body);
                    await context.Response.WriteJsonAsync(new { ok = true, result = new { message_id = 42 } });
                    break;

                case "editMessageText":
                    lock (Edits)
                        Edits.Add(body.GetProperty("text").GetString()!);
                    await context.Response.WriteJsonAsync(new { ok = true, result = new { } });
                    break;

                case "getUpdates":
                    await context.Response.WriteJsonAsync(new { ok = true, result = await WaitForUpdatesAsync(body.GetProperty("offset").GetInt64()) });
                    break;

                default:
                    await context.Response.WriteJsonAsync(new { ok = true, result = true });
                    break;
            }
        }

        private async Task<List<JsonElement>> WaitForUpdatesAsync(long offset)
        {
            for (var i = 0; i < 20; i++)
            {
                List<JsonElement> waiting;
                lock (_updates)
                {
                    waiting = _updates.Select(x => JsonSerializer.SerializeToElement(x))
                        .Where(x => x.GetProperty("update_id").GetInt64() >= offset)
                        .ToList();
                }

                if (waiting.Count > 0)
                    return waiting;

                await Task.Delay(50);
            }

            return [];
        }


        public void Dispose()
        {
            _listener.Close();
        }
    }
}

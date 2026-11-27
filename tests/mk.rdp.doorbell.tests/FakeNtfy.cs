using System.Net;
using System.Text;
using System.Text.Json;
using mk.helpers;

namespace mk.rdp.doorbell.tests
{
    // just enough of an ntfy server: publish JSON, post to a topic, and stream a topic as JSON lines
    public sealed class FakeNtfy : IDisposable
    {
        private readonly HttpListener _listener;
        private readonly List<(string Topic, HttpListenerResponse Response)> _subscribers = [];
        private readonly TaskCompletionSource<JsonElement> _published = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public FakeNtfy()
        {
            var port = TestPorts.Free();
            Url = $"http://localhost:{port}";
            _listener = LocalHttp.Listen(port, HandleAsync);
        }

        public string Url { get; }

        public Task<JsonElement> Published => _published.Task;

        private async Task HandleAsync(HttpListenerContext context)
        {
            var path = context.Request.Url!.AbsolutePath.Trim('/');

            // a subscriber's stream stays open until the fake is stopped
            if (context.Request.HttpMethod == "GET" && path.EndsWith("/json"))
            {
                context.Response.SendChunked = true;
                await WriteLineAsync(context.Response, new { @event = "open" });

                lock (_subscribers)
                    _subscribers.Add((path[..^"/json".Length], context.Response));

                await _stopped.Task;
                return;
            }

            using var reader = new StreamReader(context.Request.InputStream);
            var body = await reader.ReadToEndAsync();

            if (path == "")
            {
                _published.TrySetResult(JsonDocument.Parse(body).RootElement.Clone());
                return;
            }

            List<HttpListenerResponse> listening;
            lock (_subscribers)
                listening = _subscribers.Where(x => x.Topic == path).Select(x => x.Response).ToList();

            foreach (var response in listening)
                await WriteLineAsync(response, new { @event = "message", message = body });
        }

        private static async Task WriteLineAsync(HttpListenerResponse response, object message)
        {
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message) + "\n");
            await response.OutputStream.WriteAsync(bytes);
            await response.OutputStream.FlushAsync();
        }

        public void Dispose()
        {
            _stopped.TrySetResult();
            _listener.Close();
        }
    }
}

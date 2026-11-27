using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using mk.helpers;

namespace mk.rdp.doorbell.tests
{
    // just enough of Home Assistant: the services list, notify calls and the event websocket
    public sealed class FakeHomeAssistant : IDisposable
    {
        public const string Token = "good-token";

        private readonly HttpListener _listener;
        private readonly List<WebSocket> _subscribers = [];
        private readonly TaskCompletionSource<(string Service, JsonElement Body)> _notified = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _subscribed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public FakeHomeAssistant()
        {
            var port = TestPorts.Free();
            Url = $"http://localhost:{port}";
            _listener = LocalHttp.Listen(port, HandleAsync);
        }

        public string Url { get; }

        public Task<(string Service, JsonElement Body)> Notified => _notified.Task;

        public Task Subscribed => _subscribed.Task;

        public int SubscriberCount
        {
            get
            {
                lock (_subscribers)
                    return _subscribers.Count;
            }
        }

        // every notify call, in order
        public List<string> NotifiedServices { get; } = [];

        public List<JsonElement> Bodies { get; } = [];

        public async Task TapAsync(string action)
        {
            var message = new { id = 1, type = "event", @event = new { event_type = "mobile_app_notification_action", data = new { action } } };

            List<WebSocket> listening;
            lock (_subscribers)
                listening = _subscribers.ToList();

            foreach (var socket in listening)
                await SendAsync(socket, message);
        }

        private async Task HandleAsync(HttpListenerContext context)
        {
            var path = context.Request.Url!.AbsolutePath;

            if (context.Request.IsWebSocketRequest)
            {
                await HandleSocketAsync(context);
                return;
            }

            if (context.Request.Headers["Authorization"] != $"Bearer {Token}")
            {
                context.Response.StatusCode = 401;
                return;
            }

            if (path == "/api/services")
            {
                await context.Response.WriteJsonAsync(new object[]
                {
                    new { domain = "light", services = new { turn_on = new { } } },
                    new { domain = "notify", services = new { mobile_app_pixel = new { }, persistent_notification = new { } } }
                });
                return;
            }

            if (path.StartsWith("/api/services/notify/"))
            {
                using var reader = new StreamReader(context.Request.InputStream);
                var body = JsonDocument.Parse(await reader.ReadToEndAsync()).RootElement.Clone();
                var service = path["/api/services/notify/".Length..];

                lock (NotifiedServices)
                {
                    NotifiedServices.Add(service);
                    Bodies.Add(body);
                }

                _notified.TrySetResult((service, body));
                await context.Response.WriteJsonAsync(Array.Empty<object>());
                return;
            }

            context.Response.StatusCode = 404;
        }

        // the socket stays open until the fake is stopped
        private async Task HandleSocketAsync(HttpListenerContext context)
        {
            var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
            await SendAsync(socket, new { type = "auth_required" });

            var auth = await ReceiveAsync(socket);
            if (auth.GetProperty("access_token").GetString() != Token)
            {
                await SendAsync(socket, new { type = "auth_invalid" });
                await _stopped.Task;
                return;
            }

            await SendAsync(socket, new { type = "auth_ok" });
            var subscribe = await ReceiveAsync(socket);
            await SendAsync(socket, new { id = subscribe.GetProperty("id").GetInt32(), type = "result", success = true });

            lock (_subscribers)
                _subscribers.Add(socket);

            _subscribed.TrySetResult();
            await _stopped.Task;
        }

        private static async Task SendAsync(WebSocket socket, object message)
        {
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, true, CancellationToken.None);
        }

        private static async Task<JsonElement> ReceiveAsync(WebSocket socket)
        {
            var buffer = new byte[8192];
            var result = await socket.ReceiveAsync(buffer, CancellationToken.None);
            return JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, result.Count)).RootElement.Clone();
        }

        public void Dispose()
        {
            _stopped.TrySetResult();
            _listener.Close();
        }
    }
}

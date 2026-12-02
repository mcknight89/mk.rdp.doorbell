using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace mk.rdp.doorbell.core
{
    // the tap comes back as an event on HA's websocket
    public class HomeAssistantApprover : IApprover
    {
        private const string ApprovePrefix = "DOORBELL_APPROVE_";
        private const string DenyPrefix = "DOORBELL_DENY_";
        private const string ActionEvent = "mobile_app_notification_action";

        private readonly HomeAssistantSettings _settings;
        private readonly string _phone;
        private readonly HttpClient _http;
        private readonly Func<string?>? _settled;
        private readonly Action? _sent;

        // phone is the notify service, like mobile_app_pixel_10a; empty when only looking phones up
        // settled says how it ended when it's cancelled because someone answered elsewhere
        public HomeAssistantApprover(HomeAssistantSettings settings, string phone, HttpClient http, Func<string?>? settled = null, Action? sent = null)
        {
            _settings = settings;
            _phone = phone;
            _http = http;
            _settled = settled;
            _sent = sent;
        }

        public async Task<bool> ApproveAsync(IPAddress address, string? username, CancellationToken token)
        {
            CheckSettings();
            if (string.IsNullOrWhiteSpace(_phone))
                throw new InvalidOperationException("No phone selected");

            var id = ApprovalMessage.NewId();

            using var socket = new ClientWebSocket();
            await ListenAsync(socket, token);

            var data = new Dictionary<string, object>
            {
                ["tag"] = id,
                ["priority"] = "high",
                ["ttl"] = 0,
                ["channel"] = "RDP Doorbell",
                ["push"] = new Dictionary<string, object> { ["interruption-level"] = "time-sensitive" },
                ["actions"] = new[]
                {
                    new { action = ApprovePrefix + id, title = "Approve" },
                    new { action = DenyPrefix + id, title = "Deny" }
                }
            };
            var text = ApprovalMessage.For(address, username);
            await NotifyAsync(text, data, token);
            _sent?.Invoke();

            try
            {
                while (await ReceiveAsync(socket, token) is JsonElement message)
                {
                    if (!message.TryGetProperty("event", out var e) || !e.TryGetProperty("data", out var eventData))
                        continue;

                    var action = eventData.TryGetProperty("action", out var a) ? a.GetString() : null;
                    if (action == ApprovePrefix + id)
                        return true;

                    if (action == DenyPrefix + id)
                        return false;
                }
            }
            catch (OperationCanceledException)
            {
                await ReplaceAsync(id, $"{text}\n\n{_settled?.Invoke() ?? "Timed out, blocked"}");
                throw;
            }

            throw new IOException("Connection to Home Assistant closed");
        }

        // answered elsewhere or timed out: the same tag swaps the prompt for how it ended, without the buttons
        private async Task ReplaceAsync(string id, string text)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var data = new Dictionary<string, object> { ["tag"] = id, ["channel"] = "RDP Doorbell", ["alert_once"] = true };
                await NotifyAsync(text, data, cts.Token);
            }
            catch (Exception)
            {
            }
        }

        public async Task SendTestAsync(CancellationToken token)
        {
            CheckSettings();
            if (string.IsNullOrWhiteSpace(_phone))
                throw new InvalidOperationException("No phone selected");

            await NotifyAsync(ApprovalMessage.Test, new Dictionary<string, object>(), token, ApprovalMessage.TestTitle);
        }

        // phones show up in Home Assistant as notify.mobile_app_<name>
        public async Task<List<string>> FindPhonesAsync(CancellationToken token)
        {
            CheckSettings();

            using var request = Request(HttpMethod.Get, "api/services");
            using var response = await _http.SendAsync(request, token);
            await ThrowIfFailedAsync(response);

            var domains = await response.Content.ReadFromJsonAsync<JsonElement>(token);
            var phones = new List<string>();
            foreach (var domain in domains.EnumerateArray())
            {
                if (domain.GetProperty("domain").GetString() != "notify")
                    continue;

                foreach (var service in domain.GetProperty("services").EnumerateObject())
                {
                    if (service.Name.StartsWith("mobile_app_"))
                        phones.Add(service.Name);
                }
            }

            return phones;
        }

        private void CheckSettings()
        {
            if (string.IsNullOrWhiteSpace(_settings.Url) || string.IsNullOrWhiteSpace(_settings.Token))
                throw new InvalidOperationException("Home Assistant URL and token not set");
        }

        private async Task NotifyAsync(string text, Dictionary<string, object> data, CancellationToken token, string title = ApprovalMessage.Title)
        {
            using var request = Request(HttpMethod.Post, $"api/services/notify/{_phone}");
            request.Content = JsonContent.Create(new { title, message = text, data });

            using var response = await _http.SendAsync(request, token);
            await ThrowIfFailedAsync(response);
        }

        private HttpRequestMessage Request(HttpMethod method, string path)
        {
            var request = new HttpRequestMessage(method, $"{_settings.Url.TrimEnd('/')}/{path}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.Token);
            return request;
        }

        private static async Task ThrowIfFailedAsync(HttpResponseMessage response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new InvalidOperationException("Invalid Home Assistant token");

            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Home Assistant returned {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        private async Task ListenAsync(ClientWebSocket socket, CancellationToken token)
        {
            var url = new UriBuilder(_settings.Url.TrimEnd('/') + "/api/websocket");
            url.Scheme = url.Scheme == "https" ? "wss" : "ws";
            await socket.ConnectAsync(url.Uri, token);

            await ReceiveAsync(socket, token);
            await SendAsync(socket, new { type = "auth", access_token = _settings.Token }, token);

            var auth = await ReceiveAsync(socket, token);
            if (auth?.GetProperty("type").GetString() != "auth_ok")
                throw new InvalidOperationException("Invalid Home Assistant token");

            await SendAsync(socket, new { id = 1, type = "subscribe_events", event_type = ActionEvent }, token);
        }

        private static async Task SendAsync(ClientWebSocket socket, object message, CancellationToken token)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(message);
            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, token);
        }

        // null once the socket closes
        private static async Task<JsonElement?> ReceiveAsync(ClientWebSocket socket, CancellationToken token)
        {
            using var message = new MemoryStream();
            var buffer = new byte[8192];

            while (true)
            {
                var result = await socket.ReceiveAsync(buffer, token);
                if (result.MessageType == WebSocketMessageType.Close)
                    return null;

                message.Write(buffer, 0, result.Count);
                if (result.EndOfMessage)
                    break;
            }

            return JsonDocument.Parse(Encoding.UTF8.GetString(message.ToArray())).RootElement.Clone();
        }
    }
}

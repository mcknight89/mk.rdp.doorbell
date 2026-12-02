using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace mk.rdp.doorbell.core
{
    // the phone's Approve / Deny buttons post back to a second topic, so the phone never connects to this PC
    public class NtfyApprover : IApprover
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly NtfySettings _settings;
        private readonly string _topic;
        private readonly HttpClient _http;
        private readonly Action? _sent;

        public NtfyApprover(NtfySettings settings, string topic, HttpClient http, Action? sent = null)
        {
            _settings = settings;
            _topic = topic;
            _http = http;
            _sent = sent;
        }

        public async Task<bool> ApproveAsync(IPAddress address, string? username, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(_topic))
                throw new InvalidOperationException("No ntfy topic set");

            var server = _settings.Server.TrimEnd('/');
            var answers = $"{server}/{_topic}-answers";
            var id = ApprovalMessage.NewId();

            using var response = await _http.GetAsync($"{answers}/json", HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(token);
            using var reader = new StreamReader(stream);

            var message = new
            {
                topic = _topic,
                title = ApprovalMessage.Title,
                message = ApprovalMessage.For(address, username),
                priority = 5,
                tags = new[] { "bell" },
                actions = new[]
                {
                    new { action = "http", label = "Approve", url = answers, method = "POST", body = $"approve {id}", clear = true },
                    new { action = "http", label = "Deny", url = answers, method = "POST", body = $"deny {id}", clear = true }
                }
            };

            using var published = await _http.PostAsJsonAsync(server, message, token);
            published.EnsureSuccessStatusCode();
            _sent?.Invoke();

            while (await reader.ReadLineAsync(token) is string line)
            {
                var answer = JsonSerializer.Deserialize<NtfyMessage>(line, JsonOptions);
                if (answer?.Event != "message")
                    continue;

                if (answer.Message == $"approve {id}")
                    return true;

                if (answer.Message == $"deny {id}")
                    return false;
            }

            throw new IOException("Connection to ntfy closed");
        }

        public async Task SendTestAsync(CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(_topic))
                throw new InvalidOperationException("No ntfy topic set");

            var message = new
            {
                topic = _topic,
                title = ApprovalMessage.TestTitle,
                message = ApprovalMessage.Test,
                tags = new[] { "bell" }
            };

            using var response = await _http.PostAsJsonAsync(_settings.Server.TrimEnd('/'), message, token);
            response.EnsureSuccessStatusCode();
        }

        private class NtfyMessage
        {
            public string? Event { get; set; }

            public string? Message { get; set; }
        }
    }
}

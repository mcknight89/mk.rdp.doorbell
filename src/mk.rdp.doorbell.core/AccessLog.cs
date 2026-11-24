using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace mk.rdp.doorbell.core
{
    public enum AccessOutcome
    {
        NotRdp,
        UnknownUsername,
        AlreadyAsking,
        Approved,
        Reconnected,
        Denied,
        NoAnswer,
        RdpUnreachable,
        Closed
    }

    public class AccessEntry
    {
        public DateTime Time { get; set; }

        public string Address { get; set; } = "";

        public string? Username { get; set; }

        public AccessOutcome Outcome { get; set; }

        public long? BytesIn { get; set; }

        public long? BytesOut { get; set; }
    }

    public class AccessLog
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly string _path;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public AccessLog(string path)
        {
            _path = path;
        }

        public async Task WriteAsync(IPAddress address, string? username, AccessOutcome outcome, TrafficPipe? pipe = null)
        {
            var entry = new AccessEntry
            {
                Time = DateTime.UtcNow,
                Address = address.ToString(),
                Username = username,
                Outcome = outcome,
                BytesIn = pipe?.BytesFromClient,
                BytesOut = pipe?.BytesFromServer
            };

            var line = JsonSerializer.Serialize(entry, JsonOptions) + Environment.NewLine;

            await _lock.WaitAsync();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);

                await using var file = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                await using var writer = new StreamWriter(file);
                await writer.WriteAsync(line);
            }
            finally
            {
                _lock.Release();
            }
        }

        public List<AccessEntry> Read()
        {
            if (!File.Exists(_path))
                return [];

            using var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file);

            var entries = new List<AccessEntry>();
            while (reader.ReadLine() is string line)
            {
                var entry = ParseLine(line);
                if (entry != null)
                    entries.Add(entry);
            }

            return entries;
        }

        // the last line can be half written while the gateway is still writing it
        private static AccessEntry? ParseLine(string line)
        {
            try
            {
                return JsonSerializer.Deserialize<AccessEntry>(line, JsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}

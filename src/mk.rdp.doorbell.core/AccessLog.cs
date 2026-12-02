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
        Blocked,
        TooManyAsks,
        Approved,
        Reconnected,
        Denied,
        NoAnswer,
        ApproverFailed,
        RdpUnreachable,
        Closed,
        Trusted,
        OnBlocklist,
        NotTrusted,
        Allowed,
        // only in old logs, from the removed no-username rule
        NoUsername,
        BlockedUsername
    }

    public class AccessEntry
    {
        public DateTime Time { get; set; }

        public string Address { get; set; } = "";

        public string? Username { get; set; }

        public AccessOutcome Outcome { get; set; }

        public long? BytesIn { get; set; }

        public long? BytesOut { get; set; }

        // who answered, like "Mike (Telegram)"
        public string? By { get; set; }

        // ways to ask that failed, like "Mike (Home Assistant, pixel 10a): 401"
        public string? Problems { get; set; }

        // ways that got the prompt, like "Mike (Home Assistant, pixel 10a); Mike (Telegram)"
        public string? Sent { get; set; }
    }

    public class AccessLog
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() }
        };

        // past this the log moves to access.old.log and a new one starts, so it never grows without end
        public const long MaxBytes = 5 * 1024 * 1024;

        private readonly string _path;
        private readonly long _maxBytes;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public AccessLog(string path, long maxBytes = MaxBytes)
        {
            _path = path;
            _maxBytes = maxBytes;
        }

        public string Path => _path;

        public string OldPath => System.IO.Path.ChangeExtension(_path, ".old.log");

        public async Task WriteAsync(IPAddress address, string? username, AccessOutcome outcome, TrafficPipe? pipe = null, string? by = null, string? problems = null, string? sent = null)
        {
            var entry = new AccessEntry
            {
                Time = DateTime.UtcNow,
                Address = address.ToString(),
                Username = username,
                Outcome = outcome,
                BytesIn = pipe?.BytesFromClient,
                BytesOut = pipe?.BytesFromServer,
                By = by,
                Problems = problems,
                Sent = sent
            };

            var line = JsonSerializer.Serialize(entry, JsonOptions) + Environment.NewLine;

            await _lock.WaitAsync();
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
                if (File.Exists(_path) && new FileInfo(_path).Length > _maxBytes)
                    File.Move(_path, OldPath, true);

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
        public static AccessEntry? ParseLine(string line)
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

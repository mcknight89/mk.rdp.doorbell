using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using mk.helpers;

namespace mk.rdp.doorbell.core
{
    public class ActiveSession
    {
        public string Address { get; set; } = "";

        public string? Username { get; set; }

        public DateTime Started { get; set; }

        public long BytesIn { get; set; }

        public long BytesOut { get; set; }

        public long UdpIn { get; set; }

        public long UdpOut { get; set; }
    }

    // who's connected right now; the service writes it to a file every few seconds and the app shows it
    public class ActiveSessions
    {
        private readonly ConcurrentDictionary<Guid, (IPAddress Address, string? Username, DateTime Started, TrafficPipe Pipe)> _open = new();

        public Guid Add(IPAddress address, string? username, TrafficPipe pipe)
        {
            var id = Guid.NewGuid();
            _open[id] = (address, username, DateTime.UtcNow, pipe);
            return id;
        }

        public void Remove(Guid id)
        {
            _open.TryRemove(id, out _);
        }

        public List<ActiveSession> Now(Func<IPAddress, (long In, long Out)>? udp = null)
        {
            return _open.Values.Select(x =>
            {
                var counts = udp?.Invoke(x.Address) ?? (0, 0);
                return new ActiveSession
                {
                    Address = x.Address.ToString(),
                    Username = x.Username,
                    Started = x.Started,
                    BytesIn = x.Pipe.BytesFromClient,
                    BytesOut = x.Pipe.BytesFromServer,
                    UdpIn = counts.In,
                    UdpOut = counts.Out
                };
            }).OrderBy(x => x.Started).ToList();
        }

        public void Write(string path, Func<IPAddress, (long In, long Out)>? udp = null)
        {
            FileHelper.WriteAllTextAtomic(path, JsonSerializer.Serialize(Now(udp)));
        }

        // an old file means the service isn't running, so nobody is connected through it
        public static List<ActiveSession> Read(string path, TimeSpan freshFor)
        {
            try
            {
                if (!File.Exists(path) || DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > freshFor)
                    return [];

                return JsonSerializer.Deserialize<List<ActiveSession>>(FileHelper.ReadAllTextWithRetry(path)) ?? [];
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                return [];
            }
        }
    }
}

using System.Net;
using System.Text.Json;
using mk.helpers;

namespace mk.rdp.doorbell.core
{
    // approvals outlive a service restart, so an update doesn't make everyone ask again when mstsc reconnects
    public class RememberedApprovals
    {
        private readonly string? _path;

        public RememberedApprovals(string? path)
        {
            _path = path;
        }

        public Dictionary<IPAddress, DateTime> Load()
        {
            var approved = new Dictionary<IPAddress, DateTime>();
            if (_path == null || !File.Exists(_path))
                return approved;

            try
            {
                var saved = JsonSerializer.Deserialize<Dictionary<string, DateTime>>(FileHelper.ReadAllTextWithRetry(_path)) ?? [];
                foreach (var (text, until) in saved)
                {
                    if (until > DateTime.UtcNow && IPAddress.TryParse(text, out var address))
                        approved[address] = until;
                }
            }
            catch (Exception e) when (e is IOException or JsonException)
            {
            }

            return approved;
        }

        public void Save(IEnumerable<KeyValuePair<IPAddress, DateTime>> approved)
        {
            if (_path == null)
                return;

            var live = approved.Where(x => x.Value > DateTime.UtcNow).ToDictionary(x => x.Key.ToString(), x => x.Value);
            try
            {
                FileHelper.WriteAllTextAtomic(_path, JsonSerializer.Serialize(live));
            }
            catch (IOException)
            {
            }
        }
    }
}

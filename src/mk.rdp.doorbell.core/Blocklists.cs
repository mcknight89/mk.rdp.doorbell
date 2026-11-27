using System.Net;
using mk.helpers;

namespace mk.rdp.doorbell.core
{
    public interface IBlocklist
    {
        // the name of the list the address is on, or null
        string? Find(IPAddress address);
    }

    // the downloaded lists, kept as one file each in the data folder so they survive restarts
    public class Blocklists : IBlocklist
    {
        private readonly string _folder;
        private readonly HttpClient _http;
        private readonly IReadOnlyList<BlocklistFeed> _feeds;
        private readonly Dictionary<string, AddressSet> _loaded = [];

        public Blocklists(string folder, HttpClient http, IReadOnlyList<BlocklistFeed>? feeds = null)
        {
            _folder = folder;
            _http = http;
            _feeds = feeds ?? BlocklistFeed.All;
        }

        public IReadOnlyList<BlocklistFeed> Feeds => _feeds;

        public string? Find(IPAddress address)
        {
            lock (_loaded)
            {
                foreach (var (id, set) in _loaded)
                {
                    if (set.Contains(address))
                        return _feeds.FirstOrDefault(x => x.Id == id)?.Name ?? id;
                }
            }

            return null;
        }

        public string PathOf(BlocklistFeed feed)
        {
            return Path.Combine(_folder, feed.Id + ".txt");
        }

        public DateTime? UpdatedAt(BlocklistFeed feed)
        {
            var path = PathOf(feed);
            return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : null;
        }

        public bool IsDue(BlocklistFeed feed)
        {
            var updated = UpdatedAt(feed);
            return updated == null || DateTime.UtcNow - updated > BlocklistFeed.RefreshEvery;
        }

        // only the lists that are switched on are kept in memory
        public void Use(IEnumerable<string> ids)
        {
            var wanted = ids.ToHashSet();
            lock (_loaded)
            {
                foreach (var id in _loaded.Keys.Where(x => !wanted.Contains(x)).ToList())
                    _loaded.Remove(id);
            }

            foreach (var id in wanted)
            {
                var feed = _feeds.FirstOrDefault(x => x.Id == id);
                if (feed != null)
                    Load(feed);
            }
        }

        public int Load(BlocklistFeed feed)
        {
            var set = new AddressSet();
            var path = PathOf(feed);
            if (File.Exists(path))
            {
                foreach (var line in File.ReadLines(path))
                {
                    if (!line.StartsWith('#'))
                        set.Add(line);
                }
            }

            lock (_loaded)
                _loaded[feed.Id] = set;

            return set.Count;
        }

        public async Task<int> DownloadAsync(BlocklistFeed feed, CancellationToken token)
        {
            var entries = new List<string>();
            foreach (var url in feed.Urls)
            {
                var text = await _http.GetStringAsync(url, token);
                entries.AddRange(feed.Parse(text).Where(x => AddressRange.TryParse(x, out _)));
            }

            if (entries.Count == 0)
                throw new InvalidDataException($"{feed.Name} came back empty");

            // the list's own terms and credit stay with the copy
            var header = new List<string> { $"# {feed.Name}, downloaded {DateTime.UtcNow:u}", $"# from {string.Join(", ", feed.Urls)}" };
            if (feed.Credit != null)
                header.Add($"# {feed.Credit}");

            FileHelper.WriteAllTextAtomic(PathOf(feed), string.Join(Environment.NewLine, header.Concat(entries)) + Environment.NewLine);
            return Load(feed);
        }
    }
}

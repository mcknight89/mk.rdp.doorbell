using System.Text.Json;

namespace mk.rdp.doorbell.core
{
    // a public list of known attackers; only lists whose terms allow this use are offered
    public class BlocklistFeed
    {
        public required string Id { get; init; }

        public required string Name { get; init; }

        public required string Description { get; init; }

        // shown wherever the list is used, when its terms ask for it
        public string? Credit { get; init; }

        public required string[] Urls { get; init; }

        public required Func<string, IEnumerable<string>> Parse { get; init; }

        // Spamhaus asks for no more than one download a day
        public static TimeSpan RefreshEvery { get; } = TimeSpan.FromHours(24);

        public static IReadOnlyList<BlocklistFeed> All { get; } =
        [
            new BlocklistFeed
            {
                Id = "spamhaus-drop",
                Name = "Spamhaus DROP",
                Description = "Networks run by criminals and spammers.",
                Credit = "DROP list by The Spamhaus Project, spamhaus.org",
                Urls = ["https://www.spamhaus.org/drop/drop_v4.json", "https://www.spamhaus.org/drop/drop_v6.json"],
                Parse = ParseDrop
            },
            new BlocklistFeed
            {
                Id = "ipsum",
                Name = "IPsum",
                Description = "Addresses reported for attacks by at least three public lists.",
                Urls = ["https://raw.githubusercontent.com/stamparm/ipsum/master/levels/3.txt"],
                Parse = ParseLines
            }
        ];

        public static BlocklistFeed? Find(string id)
        {
            return All.FirstOrDefault(x => x.Id == id);
        }

        // one JSON object per line; the last line is metadata with no cidr
        private static IEnumerable<string> ParseDrop(string text)
        {
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string? cidr = null;
                try
                {
                    using var json = JsonDocument.Parse(line);
                    if (json.RootElement.TryGetProperty("cidr", out var value))
                        cidr = value.GetString();
                }
                catch (JsonException)
                {
                }

                if (cidr != null)
                    yield return cidr;
            }
        }

        private static IEnumerable<string> ParseLines(string text)
        {
            return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(x => !x.StartsWith('#'))
                .Select(x => x.Split('\t', ' ')[0]);
        }
    }
}

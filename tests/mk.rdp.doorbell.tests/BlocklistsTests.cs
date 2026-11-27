using System.Net;
using mk.helpers;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public sealed class BlocklistsTests : IDisposable
    {
        private const string Drop = """
            {"cidr":"1.10.16.0/20","sblid":"SBL256894","rir":"apnic"}
            {"cidr":"2001:678:254::/48","sblid":"SBL697648","rir":"ripencc"}
            {"type":"metadata","timestamp":1795683404,"records":2,"copyright":"(c) 2026 The Spamhaus Project SLU"}
            """;

        private const string Ipsum = """
            # IPsum
            3.129.187.38
            27.102.116.43
            """;

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "rdp-doorbell-lists", Guid.NewGuid().ToString("N"));
        private readonly HttpListener _server;
        private readonly Dictionary<string, string> _files = [];
        private readonly string _url;

        public BlocklistsTests()
        {
            var port = TestPorts.Free();
            _url = $"http://localhost:{port}";
            _server = LocalHttp.Listen(port, x => x.Response.WriteTextAsync(_files.GetValueOrDefault(x.Request.Url!.AbsolutePath, "")));

            _files["/drop.json"] = Drop;
            _files["/ipsum.txt"] = Ipsum;
        }

        [Fact]
        public async Task DownloadsAndFindsAddressesOnAList()
        {
            var lists = Lists();

            Assert.Equal(2, await lists.DownloadAsync(lists.Feeds[0], CancellationToken.None));
            lists.Use(["drop"]);

            Assert.Equal("Drop", lists.Find(IPAddress.Parse("1.10.20.5")));
            Assert.Equal("Drop", lists.Find(IPAddress.Parse("2001:678:254::1")));
            Assert.Null(lists.Find(IPAddress.Parse("8.8.8.8")));
        }

        [Fact]
        public async Task KeepsTheCreditWithTheCopy()
        {
            var lists = Lists();
            await lists.DownloadAsync(lists.Feeds[0], CancellationToken.None);

            Assert.Contains("# Credit to Spamhaus", File.ReadAllLines(lists.PathOf(lists.Feeds[0])));
        }

        [Fact]
        public async Task LoadsTheSavedCopyAfterARestart()
        {
            var first = Lists();
            await first.DownloadAsync(first.Feeds[1], CancellationToken.None);

            var second = Lists();
            second.Use(["ipsum"]);

            Assert.Equal("Ipsum", second.Find(IPAddress.Parse("27.102.116.43")));
            Assert.False(second.IsDue(second.Feeds[1]));
            Assert.True(second.IsDue(second.Feeds[0]));
        }

        [Fact]
        public async Task OnlyChecksTheListsThatAreSwitchedOn()
        {
            var lists = Lists();
            await lists.DownloadAsync(lists.Feeds[0], CancellationToken.None);
            await lists.DownloadAsync(lists.Feeds[1], CancellationToken.None);

            lists.Use(["ipsum"]);

            Assert.Null(lists.Find(IPAddress.Parse("1.10.20.5")));
            Assert.Equal("Ipsum", lists.Find(IPAddress.Parse("3.129.187.38")));
        }

        [Fact]
        public async Task KeepsTheOldCopyWhenADownloadComesBackEmpty()
        {
            var lists = Lists();
            await lists.DownloadAsync(lists.Feeds[1], CancellationToken.None);
            _files["/ipsum.txt"] = "# nothing today\n";

            await Assert.ThrowsAsync<InvalidDataException>(() => lists.DownloadAsync(lists.Feeds[1], CancellationToken.None));
            lists.Use(["ipsum"]);

            Assert.Equal("Ipsum", lists.Find(IPAddress.Parse("3.129.187.38")));
        }

        [Fact]
        public void OffersOnlyListsWeMayUse()
        {
            Assert.Equal(["spamhaus-drop", "ipsum"], BlocklistFeed.All.Select(x => x.Id));
            Assert.NotNull(BlocklistFeed.Find("spamhaus-drop")!.Credit);
        }

        private Blocklists Lists()
        {
            var drop = BlocklistFeed.Find("spamhaus-drop")!;
            var ipsum = BlocklistFeed.Find("ipsum")!;
            return new Blocklists(_folder, new HttpClient(),
            [
                new BlocklistFeed { Id = "drop", Name = "Drop", Description = "", Credit = "Credit to Spamhaus", Urls = [_url + "/drop.json"], Parse = drop.Parse },
                new BlocklistFeed { Id = "ipsum", Name = "Ipsum", Description = "", Urls = [_url + "/ipsum.txt"], Parse = ipsum.Parse }
            ]);
        }


        public void Dispose()
        {
            _server.Close();
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
            }
        }
    }
}

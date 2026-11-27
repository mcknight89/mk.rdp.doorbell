using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.service
{
    // fetches each switched-on list again once it's a day old
    public class BlocklistService : BackgroundService
    {
        private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);
        private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(15);

        private readonly Blocklists _blocklists;
        private readonly LiveSettings _live;
        private readonly ILogger<BlocklistService> _logger;
        private readonly SemaphoreSlim _wake = new(0);

        public BlocklistService(Blocklists blocklists, LiveSettings live, ILogger<BlocklistService> logger)
        {
            _blocklists = blocklists;
            _live = live;
            _logger = logger;

            // a list switched on in the app is loaded and fetched straight away
            _live.Changed += () => _wake.Release();
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var ids = _live.Current.Blocklists;
                _blocklists.Use(ids);

                var failed = false;
                foreach (var feed in _blocklists.Feeds.Where(x => ids.Contains(x.Id) && _blocklists.IsDue(x)))
                {
                    try
                    {
                        var count = await _blocklists.DownloadAsync(feed, stoppingToken);
                        _logger.LogInformation("{List} updated: {Count} entries", feed.Name, count);
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        // the old copy stays in use until a download works
                        failed = true;
                        _logger.LogWarning(e, "Couldn't update {List}", feed.Name);
                    }
                }

                try
                {
                    await _wake.WaitAsync(failed ? RetryAfterFailure : CheckEvery, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}

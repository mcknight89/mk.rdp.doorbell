using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.service
{
    // picks up the app's saves without a restart, so people already connected stay connected
    public class SettingsWatcher : BackgroundService
    {
        private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(400);
        private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(30);

        private readonly LiveSettings _live;
        private readonly ILogger<SettingsWatcher> _logger;
        private readonly SemaphoreSlim _changed = new(0);
        private DateTime _loadedAt;

        public SettingsWatcher(LiveSettings live, ILogger<SettingsWatcher> logger)
        {
            _live = live;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _loadedAt = WrittenAt();

            Directory.CreateDirectory(AppPaths.Data);
            using var watcher = new FileSystemWatcher(AppPaths.Data, Path.GetFileName(AppPaths.Settings));
            watcher.Changed += (_, _) => _changed.Release();
            watcher.Created += (_, _) => _changed.Release();
            watcher.Renamed += (_, _) => _changed.Release();
            watcher.EnableRaisingEvents = true;

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // a missed event is caught by the regular check
                    await _changed.WaitAsync(CheckEvery, stoppingToken);
                    await Task.Delay(Settle, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                while (_changed.CurrentCount > 0)
                    _changed.Wait(0);

                var writtenAt = WrittenAt();
                if (writtenAt == _loadedAt)
                    continue;

                try
                {
                    _live.Apply(DoorbellSettings.Load(AppPaths.Settings));
                    _loadedAt = writtenAt;
                    _logger.LogInformation("Settings changed, now using them");
                }
                catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
                {
                    // half saved; the next change or check tries again
                    _logger.LogWarning(e, "Couldn't read the changed settings yet");
                }
            }
        }

        private static DateTime WrittenAt()
        {
            return File.Exists(AppPaths.Settings) ? File.GetLastWriteTimeUtc(AppPaths.Settings) : DateTime.MinValue;
        }
    }
}

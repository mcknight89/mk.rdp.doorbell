using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.service
{
    // keeps sessions.json current for the app's "connected now"
    public class SessionsWriter : BackgroundService
    {
        private static readonly TimeSpan Every = TimeSpan.FromSeconds(3);

        private readonly ActiveSessions _sessions;
        private readonly UdpRelay _relay;
        private readonly ILogger<SessionsWriter> _logger;

        public SessionsWriter(ActiveSessions sessions, UdpRelay relay, ILogger<SessionsWriter> logger)
        {
            _sessions = sessions;
            _relay = relay;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    _sessions.Write(AppPaths.Sessions, _relay.Counts);
                }
                catch (IOException e)
                {
                    _logger.LogWarning(e, "Couldn't write the sessions file");
                }

                try
                {
                    await Task.Delay(Every, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}

using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.service
{
    public class GatewayService : BackgroundService
    {
        private readonly Gateway _gateway;

        public GatewayService(Gateway gateway)
        {
            _gateway = gateway;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _gateway.Start();
            await _gateway.RunAsync(stoppingToken);
        }
    }
}

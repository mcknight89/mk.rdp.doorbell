using System.Net.Sockets;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.service
{
    public class GatewayService : BackgroundService
    {
        private readonly Gateway _gateway;
        private readonly UdpRelay _relay;
        private readonly ILogger<GatewayService> _logger;

        public GatewayService(Gateway gateway, UdpRelay relay, ILogger<GatewayService> logger)
        {
            _gateway = gateway;
            _relay = relay;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _gateway.Start();

            // without udp remote desktop still works, just less smoothly
            var udp = Task.CompletedTask;
            try
            {
                _relay.Start(_gateway.Port);
                udp = _relay.RunAsync(stoppingToken);
            }
            catch (SocketException e)
            {
                _logger.LogWarning(e, "Couldn't listen for UDP on port {Port}", _gateway.Port);
            }

            await Task.WhenAll(_gateway.RunAsync(stoppingToken), udp);
        }
    }
}

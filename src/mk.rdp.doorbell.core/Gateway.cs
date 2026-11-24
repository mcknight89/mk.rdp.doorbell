using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;

namespace mk.rdp.doorbell.core
{
    public class Gateway
    {
        // mstsc cuts the username in its first packet to 9 characters
        private const int UsernameLength = 9;

        private readonly GatewaySettings _settings;
        private readonly IApprover _approver;
        private readonly AccessLog _accessLog;
        private readonly ILogger<Gateway> _logger;
        private readonly ConcurrentDictionary<IPAddress, bool> _asking = new();
        private readonly ConcurrentDictionary<IPAddress, DateTime> _approved = new();
        private TcpListener? _listener;

        public Gateway(GatewaySettings settings, IApprover approver, AccessLog accessLog, ILogger<Gateway> logger)
        {
            _settings = settings;
            _approver = approver;
            _accessLog = accessLog;
            _logger = logger;
        }

        public int Port { get; private set; }

        public void Start()
        {
            _listener = new TcpListener(IPAddress.Parse(_settings.ListenAddress), _settings.ListenPort);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;

            _logger.LogInformation("Listening on {Address}:{Port}, passing approved connections to {RdpHost}:{RdpPort}",
                _settings.ListenAddress, Port, _settings.RdpHost, _settings.RdpPort);
        }

        public async Task RunAsync(CancellationToken token)
        {
            if (_listener == null)
                throw new InvalidOperationException("Start the gateway before running it");

            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync(token);
                    _ = HandleAsync(client, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            finally
            {
                _listener.Stop();
            }
        }

        private async Task HandleAsync(TcpClient client, CancellationToken token)
        {
            using (client)
            {
                var address = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
                string? username = null;

                try
                {
                    var stream = client.GetStream();

                    var request = await ConnectionRequest.ReadAsync(stream, _settings.FirstPacketTimeout, token);
                    if (request == null)
                    {
                        await LogAsync(address, null, AccessOutcome.NotRdp);
                        return;
                    }

                    username = request.Username;
                    if (IsReconnect(address))
                    {
                        await LogAsync(address, username, AccessOutcome.Reconnected);
                    }
                    else
                    {
                        if (!IsAllowed(username))
                        {
                            await LogAsync(address, username, AccessOutcome.UnknownUsername);
                            return;
                        }

                        if (!await IsApprovedAsync(address, username, token))
                            return;
                    }

                    using var server = new TcpClient();
                    try
                    {
                        await server.ConnectAsync(_settings.RdpHost, _settings.RdpPort, token);
                    }
                    catch (SocketException)
                    {
                        await LogAsync(address, username, AccessOutcome.RdpUnreachable);
                        return;
                    }

                    var serverStream = server.GetStream();
                    await serverStream.WriteAsync(request.Bytes, token);

                    var pipe = new TrafficPipe();
                    await pipe.RunAsync(stream, serverStream, token);

                    await LogAsync(address, username, AccessOutcome.Closed, pipe);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Connection from {Address} ({Username}) failed", address, username);
                }
            }
        }

        // mstsc only sends a username when it remembers one, so no username still gets asked about; no list asks about everyone
        private bool IsAllowed(string? username)
        {
            if (string.IsNullOrEmpty(username) || _settings.Usernames.Count == 0)
                return true;

            return _settings.Usernames.Any(x => string.Equals(Shorten(x), username, StringComparison.OrdinalIgnoreCase));
        }

        private static string Shorten(string username)
        {
            return username.Length > UsernameLength ? username[..UsernameLength] : username;
        }

        // after an approval mstsc reconnects, often with the username typed at the login prompt
        private bool IsReconnect(IPAddress address)
        {
            if (!_approved.TryGetValue(address, out var until))
                return false;

            if (until > DateTime.UtcNow)
                return true;

            _approved.TryRemove(address, out _);
            return false;
        }

        private async Task<bool> IsApprovedAsync(IPAddress address, string? username, CancellationToken token)
        {
            if (!_asking.TryAdd(address, true))
            {
                await LogAsync(address, username, AccessOutcome.AlreadyAsking);
                return false;
            }

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                cts.CancelAfter(_settings.AnswerTimeout);

                bool approved;
                try
                {
                    approved = await _approver.ApproveAsync(address, username, cts.Token);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    await LogAsync(address, username, AccessOutcome.NoAnswer);
                    return false;
                }

                if (!approved)
                {
                    await LogAsync(address, username, AccessOutcome.Denied);
                    return false;
                }

                _approved[address] = DateTime.UtcNow + _settings.ReconnectWindow;
                await LogAsync(address, username, AccessOutcome.Approved);
                return true;
            }
            finally
            {
                _asking.TryRemove(address, out _);
            }
        }

        private async Task LogAsync(IPAddress address, string? username, AccessOutcome outcome, TrafficPipe? pipe = null)
        {
            _logger.LogInformation("{Address} {Username}: {Outcome}", address, username ?? "-", outcome);

            try
            {
                await _accessLog.WriteAsync(address, username, outcome, pipe);
            }
            catch (IOException e)
            {
                _logger.LogError(e, "Couldn't write the access log");
            }
        }
    }
}

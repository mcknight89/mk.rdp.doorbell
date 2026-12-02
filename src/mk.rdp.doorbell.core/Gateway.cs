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

        private readonly LiveSettings _live;
        private readonly IAsker _asker;
        private readonly IBlocklist _blocklist;
        private readonly ActiveSessions _sessions;
        private readonly RememberedApprovals _remembered;
        private readonly AccessLog _accessLog;
        private readonly ILogger<Gateway> _logger;
        private readonly ConcurrentDictionary<IPAddress, Task<bool>> _asking = new();
        private readonly ConcurrentDictionary<IPAddress, int> _connected = new();
        private readonly ConcurrentDictionary<IPAddress, DateTime> _approved;
        private readonly ConcurrentDictionary<IPAddress, DateTime> _blocked = new();
        private readonly Queue<DateTime> _recentAsks = new();
        private TcpListener? _listener;

        public Gateway(LiveSettings live, IAsker asker, IBlocklist blocklist, ActiveSessions sessions, RememberedApprovals remembered, AccessLog accessLog, ILogger<Gateway> logger)
        {
            _live = live;
            _asker = asker;
            _blocklist = blocklist;
            _sessions = sessions;
            _remembered = remembered;
            _approved = new ConcurrentDictionary<IPAddress, DateTime>(remembered.Load());
            _accessLog = accessLog;
            _logger = logger;
        }

        public int Port { get; private set; }

        // an address with a connection let in right now; only these may use the udp relay
        public bool IsConnected(IPAddress address)
        {
            return _connected.TryGetValue(AddressRange.Normal(address), out var count) && count > 0;
        }

        // read on every use, so a saved change applies to the next connection
        private GatewaySettings Settings => _live.Current.Gateway;

        public void Start()
        {
            _listener = new TcpListener(IPAddress.Parse(Settings.ListenAddress), Settings.ListenPort);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;

            _logger.LogInformation("Listening on {Address}:{Port}, passing approved connections to {RdpHost}:{RdpPort}",
                Settings.ListenAddress, Port, Settings.RdpHost, Settings.RdpPort);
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

                    // remote desktop sends lots of small packets; holding them back to batch them makes it laggy
                    client.NoDelay = true;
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

                    var request = await ConnectionRequest.ReadAsync(stream, Settings.FirstPacketTimeout, token);
                    if (request == null)
                    {
                        await LogAsync(address, null, AccessOutcome.NotRdp);
                        return;
                    }

                    username = request.Username;
                    var people = _live.Current.People;
                    if (people.FirstOrDefault(x => x.BypassesFrom(address, DateTime.Now)) is Person bypass)
                    {
                        await LogAsync(address, username, AccessOutcome.Trusted, by: bypass.Name);
                    }
                    else if (_blocklist.Find(address) is string list)
                    {
                        await LogAsync(address, username, AccessOutcome.OnBlocklist, by: list);
                        return;
                    }
                    else if (_live.Current.IsBlockedUsername(username))
                    {
                        await LogAsync(address, username, AccessOutcome.BlockedUsername);
                        return;
                    }
                    else if (_live.Current.OnlyTrustedAddresses && !people.Any(x => x.HasAddress(address)))
                    {
                        await LogAsync(address, username, AccessOutcome.NotTrusted);
                        return;
                    }

                    else if (_live.Current.Others == OthersMode.KeepOut)
                    {
                        await LogAsync(address, username, AccessOutcome.NotTrusted);
                        return;
                    }
                    else if (IsReconnect(address))
                    {
                        await LogAsync(address, username, AccessOutcome.Reconnected);
                    }
                    else if (!IsAllowed(username))
                    {
                        await LogAsync(address, username, AccessOutcome.UnknownUsername);
                        return;
                    }
                    else if (_live.Current.Others == OthersMode.LetIn)
                    {
                        await LogAsync(address, username, AccessOutcome.Allowed);
                    }
                    else
                    {
                        if (IsBlocked(address))
                        {
                            await LogAsync(address, username, AccessOutcome.Blocked);
                            return;
                        }

                        if (!await IsApprovedAsync(address, username, token))
                            return;
                    }

                    using var server = new TcpClient { NoDelay = true };
                    try
                    {
                        await server.ConnectAsync(Settings.RdpHost, Settings.RdpPort, token);
                    }
                    catch (SocketException)
                    {
                        await LogAsync(address, username, AccessOutcome.RdpUnreachable);
                        return;
                    }

                    var serverStream = server.GetStream();
                    await serverStream.WriteAsync(request.Bytes, token);

                    var pipe = new TrafficPipe();
                    var key = AddressRange.Normal(address);
                    var session = _sessions.Add(key, username, pipe);
                    _connected.AddOrUpdate(key, 1, (_, x) => x + 1);
                    try
                    {
                        await pipe.RunAsync(stream, serverStream, token);
                    }
                    finally
                    {
                        _connected.AddOrUpdate(key, 0, (_, x) => x - 1);
                        _sessions.Remove(session);
                    }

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

        // mstsc only sends a username it remembers, so none still gets asked about
        private bool IsAllowed(string? username)
        {
            var known = _live.KnownUsernames;
            if (string.IsNullOrEmpty(username) || known.Count == 0)
                return true;

            return known.Any(x => string.Equals(Shorten(x), Shorten(username), StringComparison.OrdinalIgnoreCase));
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

        private bool IsBlocked(IPAddress address)
        {
            if (!_blocked.TryGetValue(address, out var until))
                return false;

            if (until > DateTime.UtcNow)
                return true;

            _blocked.TryRemove(address, out _);
            return false;
        }

        private bool IsUnderHourlyCap()
        {
            lock (_recentAsks)
            {
                var hourAgo = DateTime.UtcNow.AddHours(-1);
                while (_recentAsks.Count > 0 && _recentAsks.Peek() < hourAgo)
                    _recentAsks.Dequeue();

                if (_recentAsks.Count >= Settings.MaxAsksPerHour)
                    return false;

                _recentAsks.Enqueue(DateTime.UtcNow);
                return true;
            }
        }

        // mstsc retries while it waits; the retry shares the same prompt
        private async Task<bool> IsApprovedAsync(IPAddress address, string? username, CancellationToken token)
        {
            var mine = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var current = _asking.GetOrAdd(address, mine.Task);
            if (current != mine.Task)
            {
                await LogAsync(address, username, AccessOutcome.AlreadyAsking);
                return await current;
            }

            try
            {
                var approved = await AskAsync(address, username, token);
                mine.TrySetResult(approved);
                return approved;
            }
            finally
            {
                mine.TrySetResult(false);
                _asking.TryRemove(address, out _);
            }
        }

        private async Task<bool> AskAsync(IPAddress address, string? username, CancellationToken token)
        {
            if (!IsUnderHourlyCap())
            {
                await LogAsync(address, username, AccessOutcome.TooManyAsks);
                return false;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            cts.CancelAfter(Settings.AnswerTimeout);

            var problems = new List<string>();
            var sent = new List<string>();
            Answer answer;
            try
            {
                answer = await _asker.AskAsync(address, username, problems, cts.Token, sent);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                await LogAsync(address, username, AccessOutcome.NoAnswer, problems: Join(problems), sent: Join(sent));
                return false;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                _logger.LogError(e, "Couldn't ask about {Address}", address);
                await LogAsync(address, username, AccessOutcome.ApproverFailed, problems: Join(problems) ?? e.Message, sent: Join(sent));
                return false;
            }

            if (!answer.Approved)
            {
                _blocked[address] = DateTime.UtcNow + Settings.BlockAfterDeny;
                await LogAsync(address, username, AccessOutcome.Denied, by: answer.By, problems: Join(problems), sent: Join(sent));
                return false;
            }

            _approved[address] = DateTime.UtcNow + Settings.ReconnectWindow;
            _remembered.Save(_approved);
            await LogAsync(address, username, AccessOutcome.Approved, by: answer.By, problems: Join(problems), sent: Join(sent));
            return true;
        }

        private static string? Join(List<string> problems)
        {
            lock (problems)
                return problems.Count == 0 ? null : string.Join("; ", problems);
        }

        private async Task LogAsync(IPAddress address, string? username, AccessOutcome outcome, TrafficPipe? pipe = null, string? by = null, string? problems = null, string? sent = null)
        {
            _logger.LogInformation("{Address} {Username}: {Outcome} {Problems}", address, username ?? "-", outcome, problems ?? "");

            try
            {
                await _accessLog.WriteAsync(address, username, outcome, pipe, by, problems, sent);
            }
            catch (IOException e)
            {
                _logger.LogError(e, "Couldn't write the access log");
            }
        }
    }
}

using System.Net;
using System.Net.Sockets;

namespace mk.rdp.doorbell.tests
{
    public sealed class SocketPair : IDisposable
    {
        private readonly TcpClient _client;
        private readonly TcpClient _server;

        private SocketPair(TcpClient client, TcpClient server)
        {
            _client = client;
            _server = server;
        }

        public NetworkStream Client => _client.GetStream();

        public NetworkStream Server => _server.GetStream();

        public static async Task<SocketPair> OpenAsync()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();

            try
            {
                var client = new TcpClient();
                var accepting = listener.AcceptTcpClientAsync();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);

                return new SocketPair(client, await accepting);
            }
            finally
            {
                listener.Stop();
            }
        }

        public void CloseClient()
        {
            _client.Close();
        }

        public void Dispose()
        {
            _client.Dispose();
            _server.Dispose();
        }
    }
}

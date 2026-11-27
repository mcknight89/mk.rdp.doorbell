using System.Net;
using System.Net.Sockets;

namespace mk.rdp.doorbell.tests
{
    public static class TestPorts
    {
        // a port nothing is listening on right now, for a fake server
        public static int Free()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}

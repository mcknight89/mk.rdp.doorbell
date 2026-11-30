using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace mk.rdp.doorbell.core
{
    // one address like 86.12.4.9, or a range like 192.168.1.0/24
    public class AddressRange
    {
        private readonly byte[] _network;
        private readonly int _bits;

        private AddressRange(IPAddress network, int bits)
        {
            _network = network.GetAddressBytes();
            _bits = bits;
            Text = bits == _network.Length * 8 ? network.ToString() : $"{network}/{bits}";
        }

        public string Text { get; }

        public static bool TryParse(string text, [NotNullWhen(true)] out AddressRange? range)
        {
            range = null;
            var parts = text.Trim().Split('/');
            if (parts.Length > 2 || !IPAddress.TryParse(parts[0], out var address))
                return false;

            // IPAddress reads "86.1" as 86.0.0.1, which is never what was meant
            if (address.AddressFamily == AddressFamily.InterNetwork && parts[0].Split('.').Length != 4)
                return false;

            address = Normal(address);
            var max = address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
            var bits = max;
            if (parts.Length == 2 && (!int.TryParse(parts[1], out bits) || bits < 0 || bits > max))
                return false;

            range = new AddressRange(address, bits);
            return true;
        }

        public bool Contains(IPAddress address)
        {
            var bytes = Normal(address).GetAddressBytes();
            if (bytes.Length != _network.Length)
                return false;

            var whole = _bits / 8;
            for (var i = 0; i < whole; i++)
            {
                if (bytes[i] != _network[i])
                    return false;
            }

            var rest = _bits % 8;
            if (rest == 0)
                return true;

            var mask = (byte)(0xFF << (8 - rest));
            return (bytes[whole] & mask) == (_network[whole] & mask);
        }

        public override string ToString()
        {
            return Text;
        }

        public static IPAddress Normal(IPAddress address)
        {
            return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        }
    }
}

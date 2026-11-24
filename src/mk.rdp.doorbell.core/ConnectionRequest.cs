using System.Buffers.Binary;
using System.Text;

namespace mk.rdp.doorbell.core
{
    public class ConnectionRequest
    {
        public const int MaxLength = 512;

        private const byte TpktVersion = 0x03;
        private const int TpktHeaderLength = 4;
        private const int X224HeaderLength = 7;
        private const byte X224ConnectionRequest = 0xE0;
        private const byte NegotiationRequest = 0x01;
        private const string CookiePrefix = "Cookie: mstshash=";

        public byte[] Bytes { get; set; } = [];

        public string? Username { get; set; }

        public uint RequestedProtocols { get; set; }

        public static async Task<ConnectionRequest?> ReadAsync(Stream stream, TimeSpan timeout, CancellationToken token)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            cts.CancelAfter(timeout);

            try
            {
                var header = new byte[TpktHeaderLength];
                await stream.ReadExactlyAsync(header, cts.Token);

                if (header[0] != TpktVersion)
                    return null;

                var length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2));
                if (length < TpktHeaderLength + X224HeaderLength || length > MaxLength)
                    return null;

                var bytes = new byte[length];
                header.CopyTo(bytes, 0);
                await stream.ReadExactlyAsync(bytes.AsMemory(TpktHeaderLength), cts.Token);

                return Parse(bytes);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                return null;
            }
            catch (EndOfStreamException)
            {
                return null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        public static ConnectionRequest? Parse(byte[] bytes)
        {
            if (bytes.Length < TpktHeaderLength + X224HeaderLength || bytes[0] != TpktVersion)
                return null;

            if (BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(2)) != bytes.Length)
                return null;

            if ((bytes[TpktHeaderLength + 1] & 0xF0) != X224ConnectionRequest)
                return null;

            var request = new ConnectionRequest { Bytes = bytes };
            var at = TpktHeaderLength + X224HeaderLength;

            if (StartsWith(bytes, at, CookiePrefix))
            {
                var start = at + CookiePrefix.Length;
                var end = IndexOfLineEnd(bytes, start);
                if (end < 0)
                    return null;

                request.Username = Encoding.ASCII.GetString(bytes, start, end - start);
                at = end + 2;
            }

            if (bytes.Length - at >= 8 && bytes[at] == NegotiationRequest)
                request.RequestedProtocols = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 4));

            return request;
        }

        private static bool StartsWith(byte[] bytes, int at, string text)
        {
            if (bytes.Length - at < text.Length)
                return false;

            return Encoding.ASCII.GetString(bytes, at, text.Length) == text;
        }

        private static int IndexOfLineEnd(byte[] bytes, int start)
        {
            for (var i = start; i < bytes.Length - 1; i++)
            {
                if (bytes[i] == '\r' && bytes[i + 1] == '\n')
                    return i;
            }

            return -1;
        }
    }
}

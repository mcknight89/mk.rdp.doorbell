using System.Text;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public class ConnectionRequestTests
    {
        // first packet mstsc sent on 2026-11-24 with the username "doorbelltestuser" (it cuts it to 9 characters)
        public static byte[] FromMstsc()
        {
            return Packet("Cookie: mstshash=doorbellt\r\n", [0x01, 0x00, 0x08, 0x00, 0x0B, 0x00, 0x00, 0x00]);
        }

        public static byte[] Packet(string cookie, byte[] negotiation)
        {
            var body = new List<byte> { 0x00, 0xE0, 0x00, 0x00, 0x00, 0x00, 0x00 };
            body.AddRange(Encoding.ASCII.GetBytes(cookie));
            body.AddRange(negotiation);
            body[0] = (byte)(body.Count - 1);

            var length = body.Count + 4;
            return [0x03, 0x00, (byte)(length >> 8), (byte)length, .. body];
        }

        [Fact]
        public void ReadsTheUsernameMstscSends()
        {
            var bytes = FromMstsc();

            var request = ConnectionRequest.Parse(bytes);

            Assert.Equal(47, bytes.Length);
            Assert.NotNull(request);
            Assert.Equal("doorbellt", request.Username);
            Assert.Equal(0x0Bu, request.RequestedProtocols);
            Assert.Equal(bytes, request.Bytes);
        }

        [Fact]
        public void NoCookieMeansNoUsername()
        {
            var request = ConnectionRequest.Parse(Packet("", [0x01, 0x00, 0x08, 0x00, 0x03, 0x00, 0x00, 0x00]));

            Assert.NotNull(request);
            Assert.Null(request.Username);
            Assert.Equal(0x03u, request.RequestedProtocols);
        }

        [Fact]
        public void RejectsSomethingThatIsNotRdp()
        {
            Assert.Null(ConnectionRequest.Parse(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: x\r\n\r\n")));
        }

        [Fact]
        public void RejectsACookieWithNoLineEnd()
        {
            Assert.Null(ConnectionRequest.Parse(Packet("Cookie: mstshash=doorbellt", [])));
        }

        [Fact]
        public async Task ReadsThePacketFromAStream()
        {
            using var stream = new MemoryStream(FromMstsc());

            var request = await ConnectionRequest.ReadAsync(stream, TimeSpan.FromSeconds(1), CancellationToken.None);

            Assert.Equal("doorbellt", request?.Username);
        }

        [Fact]
        public async Task GivesUpOnAHugeLength()
        {
            using var stream = new MemoryStream([0x03, 0x00, 0xFF, 0xFF, 0x00, 0xE0]);

            Assert.Null(await ConnectionRequest.ReadAsync(stream, TimeSpan.FromSeconds(1), CancellationToken.None));
        }

        [Fact]
        public async Task GivesUpWhenTheClientSendsNothing()
        {
            using var pair = await SocketPair.OpenAsync();

            var started = DateTime.UtcNow;
            var request = await ConnectionRequest.ReadAsync(pair.Server, TimeSpan.FromMilliseconds(300), CancellationToken.None);

            Assert.Null(request);
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        }

        [Fact]
        public async Task ReadsAPacketThatArrivesInPieces()
        {
            using var pair = await SocketPair.OpenAsync();
            var bytes = FromMstsc();

            var reading = ConnectionRequest.ReadAsync(pair.Server, TimeSpan.FromSeconds(5), CancellationToken.None);
            await pair.Client.WriteAsync(bytes.AsMemory(0, 10));
            await Task.Delay(100);
            await pair.Client.WriteAsync(bytes.AsMemory(10));

            Assert.Equal("doorbellt", (await reading)?.Username);
        }
    }
}

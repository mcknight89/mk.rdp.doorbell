using System.Text;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public class TrafficPipeTests
    {
        [Fact]
        public async Task PassesBytesBothWaysAndStopsWhenOneSideCloses()
        {
            using var user = await SocketPair.OpenAsync();
            using var pc = await SocketPair.OpenAsync();
            var pipe = new TrafficPipe();

            var running = pipe.RunAsync(user.Server, pc.Client, CancellationToken.None);

            await user.Client.WriteAsync(Encoding.ASCII.GetBytes("hello"));
            Assert.Equal("hello", await ReadAsync(pc.Server, 5));

            await pc.Server.WriteAsync(Encoding.ASCII.GetBytes("hi back"));
            Assert.Equal("hi back", await ReadAsync(user.Client, 7));

            user.CloseClient();
            await running.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(5, pipe.BytesFromClient);
            Assert.Equal(7, pipe.BytesFromServer);
        }

        private static async Task<string> ReadAsync(Stream stream, int count)
        {
            var buffer = new byte[count];
            await stream.ReadExactlyAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(5));

            return Encoding.ASCII.GetString(buffer);
        }
    }
}

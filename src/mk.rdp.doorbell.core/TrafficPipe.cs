namespace mk.rdp.doorbell.core
{
    public class TrafficPipe
    {
        private const int BufferSize = 16384;

        public long BytesFromClient { get; private set; }

        public long BytesFromServer { get; private set; }

        public async Task RunAsync(Stream client, Stream server, CancellationToken token)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);

            var up = CopyAsync(client, server, x => BytesFromClient += x, cts.Token);
            var down = CopyAsync(server, client, x => BytesFromServer += x, cts.Token);

            await Task.WhenAny(up, down);
            cts.Cancel();

            await Task.WhenAll(up, down);
        }

        private static async Task CopyAsync(Stream from, Stream to, Action<int> counted, CancellationToken token)
        {
            var buffer = new byte[BufferSize];

            try
            {
                while (true)
                {
                    var read = await from.ReadAsync(buffer, token);
                    if (read == 0)
                        return;

                    await to.WriteAsync(buffer.AsMemory(0, read), token);
                    counted(read);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }
}

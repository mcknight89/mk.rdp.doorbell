namespace mk.rdp.doorbell.core
{
    public class TrafficPipe
    {
        private const int BufferSize = 65536;

        private long _fromClient;
        private long _fromServer;

        public long BytesFromClient => Interlocked.Read(ref _fromClient);

        public long BytesFromServer => Interlocked.Read(ref _fromServer);

        public async Task RunAsync(Stream client, Stream server, CancellationToken token)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);

            var up = CopyAsync(client, server, x => Interlocked.Add(ref _fromClient, x), cts.Token);
            var down = CopyAsync(server, client, x => Interlocked.Add(ref _fromServer, x), cts.Token);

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

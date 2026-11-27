using System.Net;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public sealed class AccessLogTests : IDisposable
    {
        private static readonly IPAddress Address = IPAddress.Parse("203.0.113.5");

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "rdp-doorbell-log", Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task StartsANewFileOnceItGetsBig()
        {
            var log = new AccessLog(Path.Combine(_folder, "access.log"), maxBytes: 300);

            for (var i = 0; i < 10; i++)
                await log.WriteAsync(Address, "mike", AccessOutcome.Approved);

            Assert.True(File.Exists(log.OldPath));
            Assert.True(new FileInfo(log.Path).Length <= 400);
        }

        [Fact]
        public async Task ReadsOnlyWhatsNew()
        {
            var log = new AccessLog(Path.Combine(_folder, "access.log"));
            var reader = new AccessLogReader(log.Path);

            await log.WriteAsync(Address, "mike", AccessOutcome.Approved);
            Assert.True(reader.Update());
            Assert.False(reader.Update());

            await log.WriteAsync(Address, "mike", AccessOutcome.Closed);
            Assert.True(reader.Update());

            Assert.Equal([AccessOutcome.Approved, AccessOutcome.Closed], reader.Entries.Select(x => x.Outcome));
        }

        [Fact]
        public async Task WaitsForAHalfWrittenLine()
        {
            var log = new AccessLog(Path.Combine(_folder, "access.log"));
            var reader = new AccessLogReader(log.Path);
            await log.WriteAsync(Address, "mike", AccessOutcome.Approved);
            File.AppendAllText(log.Path, "{\"Time\":\"2026-");

            reader.Update();

            Assert.Single(reader.Entries);
        }

        [Fact]
        public async Task StartsOverAfterTheLogIsRotated()
        {
            var log = new AccessLog(Path.Combine(_folder, "access.log"), maxBytes: 150);
            var reader = new AccessLogReader(log.Path);

            await log.WriteAsync(Address, "mike", AccessOutcome.Approved);
            await log.WriteAsync(Address, "mike", AccessOutcome.Approved);
            reader.Update();
            await log.WriteAsync(Address, "mike", AccessOutcome.Denied);
            reader.Update();

            Assert.Equal(AccessOutcome.Denied, reader.Entries.Last().Outcome);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
            }
        }
    }
}

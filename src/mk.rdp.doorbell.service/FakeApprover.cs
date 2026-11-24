using System.Net;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.service
{
    // stands in for the phone until ntfy is added
    public class FakeApprover : IApprover
    {
        private readonly FakeApproverSettings _settings;

        public FakeApprover(FakeApproverSettings settings)
        {
            _settings = settings;
        }

        public async Task<bool> ApproveAsync(IPAddress address, string? username, CancellationToken token)
        {
            await Task.Delay(_settings.Delay, token);
            return _settings.Approve;
        }
    }

    public class FakeApproverSettings
    {
        public bool Approve { get; set; } = true;

        public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(5);
    }
}

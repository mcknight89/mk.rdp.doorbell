using System.Net;

namespace mk.rdp.doorbell.core
{
    public interface IApprover
    {
        Task<bool> ApproveAsync(IPAddress address, string? username, CancellationToken token);

        Task SendTestAsync(CancellationToken token);
    }
}

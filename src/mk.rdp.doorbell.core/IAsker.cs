using System.Net;

namespace mk.rdp.doorbell.core
{
    public record Answer(bool Approved, string By);

    // the first answer wins; ways that failed go in problems
    public interface IAsker
    {
        Task<Answer> AskAsync(IPAddress address, string? username, List<string> problems, CancellationToken token);
    }
}

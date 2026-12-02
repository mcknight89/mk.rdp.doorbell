using System.Net;

namespace mk.rdp.doorbell.core
{
    public record Answer(bool Approved, string By);

    // the first answer wins; ways that failed go in problems, ways that got the prompt go in sent
    public interface IAsker
    {
        Task<Answer> AskAsync(IPAddress address, string? username, List<string> problems, CancellationToken token, List<string>? sent = null);
    }
}

using System.Net;
using System.Security.Cryptography;

namespace mk.rdp.doorbell.core
{
    // the same words on every kind of phone prompt
    public static class ApprovalMessage
    {
        public const string Title = "Remote Desktop";

        public const string TestTitle = "RDP Doorbell";

        public const string Test = "Your phone is set up. Connections will ask here.";

        public static string For(IPAddress address, string? username)
        {
            return $"{username ?? "Someone"} from {address} wants to connect";
        }

        // ties an answer to one prompt, so an old or guessed answer can't let anyone in
        public static string NewId()
        {
            return Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        }
    }
}

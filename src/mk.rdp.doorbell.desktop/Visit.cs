using System.Windows;
using System.Windows.Media;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop
{
    public enum VisitKind
    {
        LetIn,
        KeptOut,
        Left
    }

    // one access log line in plain words: "You let in 86.12.4.9", "mike · 12:31", Approved
    public class Visit
    {
        public Visit(AccessEntry entry, FrameworkElement owner, bool offerBlock = false)
        {
            Username = entry.Username ?? "";
            BlockVisibility = offerBlock ? Visibility.Visible : Visibility.Collapsed;
            Kind = entry.Outcome switch
            {
                AccessOutcome.Approved or AccessOutcome.Reconnected or AccessOutcome.Trusted or AccessOutcome.Allowed => VisitKind.LetIn,
                AccessOutcome.Closed => VisitKind.Left,
                _ => VisitKind.KeptOut
            };

            IsNewTry = entry.Outcome is not (AccessOutcome.Closed or AccessOutcome.Reconnected);

            var address = entry.Address;
            Sentence = entry.Outcome switch
            {
                AccessOutcome.Approved => $"You let in {address}",
                AccessOutcome.Reconnected => $"{address} reconnected",
                AccessOutcome.Trusted => $"{address} came straight in",
                AccessOutcome.Allowed => $"{address} came in",
                AccessOutcome.Closed => $"{address} disconnected",
                AccessOutcome.Denied => $"You kept out {address}",
                _ => $"Kept out {address}"
            };

            var parts = new List<string>();
            if (!string.IsNullOrEmpty(entry.Username))
                parts.Add(entry.Username);

            if (!string.IsNullOrEmpty(entry.By) && entry.Outcome is AccessOutcome.Approved or AccessOutcome.Denied)
                parts.Add($"{(entry.Outcome == AccessOutcome.Denied ? "denied" : "approved")} by {entry.By}");
            if (!string.IsNullOrEmpty(entry.By) && entry.Outcome == AccessOutcome.Trusted)
                parts.Add($"trusted for {entry.By}");
            if (!string.IsNullOrEmpty(entry.By) && entry.Outcome == AccessOutcome.OnBlocklist)
                parts.Add($"on {entry.By}");

            var reason = Reason(entry.Outcome);
            if (reason != null)
                parts.Add(reason);

            var time = entry.Time.ToLocalTime();
            parts.Add(time.Date == DateTime.Today ? time.ToString("HH:mm") : time.ToString("d MMM HH:mm"));
            Detail = string.Join(" · ", parts);

            Chip = Label(entry.Outcome);
            var colour = entry.Outcome switch
            {
                AccessOutcome.Approved or AccessOutcome.Reconnected or AccessOutcome.Trusted or AccessOutcome.Allowed => "Good",
                AccessOutcome.Closed or AccessOutcome.NoAnswer or AccessOutcome.AlreadyAsking => "Muted",
                AccessOutcome.ApproverFailed or AccessOutcome.RdpUnreachable => "Warn",
                _ => "Bad"
            };

            Brush = (Brush)owner.FindResource(colour);
            ChipBackground = (Brush)owner.FindResource(colour switch
            {
                "Good" => "GoodDim",
                "Bad" => "BadDim",
                "Warn" => "WarnDim",
                _ => "Card"
            });
            Time = time;
            if (!string.IsNullOrEmpty(entry.Problems))
                Problems = $"Failed: {entry.Problems}";
        }

        public VisitKind Kind { get; }

        public string Username { get; }

        // the Activity page offers to block a username it kept out
        public Visibility BlockVisibility { get; }

        // reconnects and disconnects follow a try, they aren't new ones
        public bool IsNewTry { get; }

        public DateTime Time { get; }

        public string Sentence { get; }

        public string Detail { get; }

        public string Problems { get; } = "";

        public string Chip { get; }

        public Brush Brush { get; }

        public Brush ChipBackground { get; }

        private static string? Reason(AccessOutcome outcome)
        {
            return outcome switch
            {
                AccessOutcome.NotRdp => "not Remote Desktop traffic",
                AccessOutcome.UnknownUsername => "nobody has this username",
                AccessOutcome.Trusted => "trusted address",
                AccessOutcome.NotTrusted => "not a trusted address",
                AccessOutcome.NoUsername => "no username sent",
                AccessOutcome.BlockedUsername => "blocked username",
                AccessOutcome.AlreadyAsking => "already waiting on your answer",
                AccessOutcome.Blocked => "you denied them earlier",
                AccessOutcome.TooManyAsks => "too many tries this hour",
                AccessOutcome.NoAnswer => "you didn't answer in time",
                AccessOutcome.ApproverFailed => "couldn't reach anyone to ask",
                AccessOutcome.RdpUnreachable => "Remote Desktop isn't running",
                _ => null
            };
        }

        private static string Label(AccessOutcome outcome)
        {
            return outcome switch
            {
                AccessOutcome.Approved => "Approved",
                AccessOutcome.Reconnected => "Reconnected",
                AccessOutcome.Trusted => "Trusted",
                AccessOutcome.Allowed => "Let in",
                AccessOutcome.OnBlocklist => "Blocklist",
                AccessOutcome.NotTrusted => "Not trusted",
                AccessOutcome.NoUsername => "No username",
                AccessOutcome.BlockedUsername => "Blocked user",
                AccessOutcome.Closed => "Left",
                AccessOutcome.Denied => "Denied",
                AccessOutcome.NoAnswer => "No answer",
                AccessOutcome.Blocked => "Blocked",
                AccessOutcome.UnknownUsername => "Unknown user",
                AccessOutcome.NotRdp => "Not RDP",
                AccessOutcome.TooManyAsks => "Too many",
                AccessOutcome.AlreadyAsking => "Waiting",
                AccessOutcome.ApproverFailed => "Nobody reached",
                AccessOutcome.RdpUnreachable => "RDP off",
                _ => outcome.ToString()
            };
        }
    }
}

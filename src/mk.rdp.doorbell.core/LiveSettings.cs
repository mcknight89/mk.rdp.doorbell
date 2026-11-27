namespace mk.rdp.doorbell.core
{
    // swapped whole when the file changes, so no restart is needed
    public class LiveSettings
    {
        public LiveSettings(DoorbellSettings settings)
        {
            Current = settings;
            Trusted = settings.TrustedRanges();
            KnownUsernames = settings.KnownUsernames();
        }

        public DoorbellSettings Current { get; private set; }

        // worked out once per change, not on every connection
        public IReadOnlyList<AddressRange> Trusted { get; private set; }

        public IReadOnlyList<string> KnownUsernames { get; private set; }

        public event Action? Changed;

        public void Apply(DoorbellSettings settings)
        {
            Trusted = settings.TrustedRanges();
            KnownUsernames = settings.KnownUsernames();
            Current = settings;
            Changed?.Invoke();
        }
    }
}

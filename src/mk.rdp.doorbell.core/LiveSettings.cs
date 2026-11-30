namespace mk.rdp.doorbell.core
{
    // swapped whole when the file changes, so no restart is needed
    public class LiveSettings
    {
        public LiveSettings(DoorbellSettings settings)
        {
            Current = settings;
            KnownUsernames = settings.KnownUsernames();
        }

        public DoorbellSettings Current { get; private set; }

        // worked out once per change, not on every connection
        public IReadOnlyList<string> KnownUsernames { get; private set; }

        public event Action? Changed;

        public void Apply(DoorbellSettings settings)
        {
            KnownUsernames = settings.KnownUsernames();
            Current = settings;
            Changed?.Invoke();
        }
    }
}

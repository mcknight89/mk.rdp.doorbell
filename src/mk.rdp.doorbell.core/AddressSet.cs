using System.Net;

namespace mk.rdp.doorbell.core
{
    // many addresses and ranges; single addresses go in a hash set so big lists stay quick to check
    public class AddressSet
    {
        private readonly HashSet<IPAddress> _single = [];
        private readonly List<AddressRange> _ranges = [];

        public int Count => _single.Count + _ranges.Count;

        public bool Add(string text)
        {
            text = text.Trim();
            if (!text.Contains('/') && IPAddress.TryParse(text, out var address))
            {
                _single.Add(AddressRange.Normal(address));
                return true;
            }

            if (!AddressRange.TryParse(text, out var range))
                return false;

            _ranges.Add(range);
            return true;
        }

        public bool Contains(IPAddress address)
        {
            return _single.Contains(AddressRange.Normal(address)) || _ranges.Any(x => x.Contains(address));
        }
    }
}

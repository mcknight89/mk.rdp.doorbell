using System.Net;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public class AddressRangeTests
    {
        [Theory]
        [InlineData("86.12.4.9", "86.12.4.9", true)]
        [InlineData("86.12.4.9", "86.12.4.10", false)]
        [InlineData("192.168.1.0/24", "192.168.1.200", true)]
        [InlineData("192.168.1.0/24", "192.168.2.1", false)]
        [InlineData("10.0.0.0/8", "10.250.3.4", true)]
        [InlineData("172.16.0.0/12", "172.31.255.255", true)]
        [InlineData("172.16.0.0/12", "172.32.0.1", false)]
        [InlineData("0.0.0.0/0", "8.8.8.8", true)]
        [InlineData("2001:db8::/32", "2001:db8:1::5", true)]
        [InlineData("2001:db8::/32", "2001:db9::5", false)]
        [InlineData("192.168.1.0/24", "::ffff:192.168.1.7", true)]
        public void ContainsWhatItShould(string range, string address, bool expected)
        {
            Assert.True(AddressRange.TryParse(range, out var parsed));
            Assert.Equal(expected, parsed.Contains(IPAddress.Parse(address)));
        }

        [Theory]
        [InlineData("")]
        [InlineData("not an address")]
        [InlineData("1.2.3.4/33")]
        [InlineData("1.2.3.4/x")]
        [InlineData("1.2.3.4/8/8")]
        public void TurnsDownNonsense(string text)
        {
            Assert.False(AddressRange.TryParse(text, out _));
        }
    }
}

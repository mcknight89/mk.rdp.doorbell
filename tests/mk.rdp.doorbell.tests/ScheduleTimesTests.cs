using System.Net;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public class ScheduleTimesTests
    {
        private static readonly DayOfWeek[] Weekdays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

        // 30 Nov 2026 is a Monday
        private static DateTime Monday(int hour, int minute = 0) => new(2026, 11, 30, hour, minute, 0);

        [Theory]
        [InlineData(0, 8, 0, true)]
        [InlineData(0, 17, 49, true)]
        [InlineData(0, 17, 50, false)]
        [InlineData(0, 7, 59, false)]
        [InlineData(4, 12, 0, true)]
        [InlineData(5, 12, 0, false)]
        public void WorkingHoursOnWeekdays(int daysAfterMonday, int hour, int minute, bool allowed)
        {
            var times = new ScheduleTimes { Days = [.. Weekdays], From = "08:00", To = "17:50" };

            Assert.Equal(allowed, times.Allows(Monday(hour, minute).AddDays(daysAfterMonday)));
        }

        [Fact]
        public void OvernightCountsFromTheDayItStarts()
        {
            var times = new ScheduleTimes { Days = [DayOfWeek.Friday], From = "22:00", To = "06:00" };
            var friday = Monday(0).AddDays(4);

            Assert.True(times.Allows(friday.AddHours(23)));
            Assert.True(times.Allows(friday.AddDays(1).AddHours(5)));
            Assert.False(times.Allows(friday.AddHours(5)));
            Assert.False(times.Allows(friday.AddDays(1).AddHours(23)));
        }

        [Fact]
        public void APersonCanBypassAtAnyMixOfTimes()
        {
            var person = new Person
            {
                Bypass = BypassMode.AtTimes,
                Times =
                [
                    new ScheduleTimes { Days = [DayOfWeek.Monday], From = "08:00", To = "12:00" },
                    new ScheduleTimes { Days = [DayOfWeek.Monday], From = "18:00", To = "20:00" },
                    new ScheduleTimes { Days = [DayOfWeek.Saturday, DayOfWeek.Sunday] }
                ]
            };

            Assert.True(person.IsBypassTime(Monday(9)));
            Assert.False(person.IsBypassTime(Monday(15)));
            Assert.True(person.IsBypassTime(Monday(19)));
            Assert.True(person.IsBypassTime(Monday(15).AddDays(6)));
            Assert.False(person.IsBypassTime(Monday(15).AddDays(1)));
        }

        [Theory]
        [InlineData(BypassMode.Never, false)]
        [InlineData(BypassMode.Always, true)]
        [InlineData(BypassMode.AtTimes, false)]
        public void BypassWithoutTimes(BypassMode bypass, bool bypasses)
        {
            var person = new Person { Bypass = bypass, TrustedAddresses = ["86.12.4.9"] };

            Assert.Equal(bypasses, person.BypassesFrom(IPAddress.Parse("86.12.4.9"), Monday(9)));
        }

        [Fact]
        public void OnlyFullAddressesAreTrusted()
        {
            var person = new Person { TrustedAddresses = ["86.12.4.9", "192.168.1.0/24", "86.1"] };

            Assert.True(person.HasAddress(IPAddress.Parse("86.12.4.9")));
            Assert.True(person.HasAddress(IPAddress.Parse("192.168.1.40")));
            Assert.False(person.HasAddress(IPAddress.Parse("86.0.0.1")));
        }

        [Fact]
        public void BypassesOnlyFromTheirIpsInsideTheirTimes()
        {
            var person = new Person { TrustedAddresses = ["86.12.4.9"], Bypass = BypassMode.AtTimes, Times = [new ScheduleTimes { Days = [.. Weekdays], From = "08:00", To = "17:30" }] };

            Assert.True(person.BypassesFrom(IPAddress.Parse("86.12.4.9"), Monday(9)));
            Assert.False(person.BypassesFrom(IPAddress.Parse("86.12.4.9"), Monday(18)));
            Assert.False(person.BypassesFrom(IPAddress.Parse("86.12.4.10"), Monday(9)));
        }

        [Fact]
        public void CopyingAPersonCopiesTheirTimes()
        {
            var person = new Person { Bypass = BypassMode.AtTimes, Times = [ScheduleTimes.WorkingHours()], TrustedAddresses = ["86.12.4.9"] };
            var copy = person.Copy();
            copy.Times[0].Days.Clear();
            copy.TrustedAddresses.Clear();

            Assert.Equal(5, person.Times[0].Days.Count);
            Assert.Single(person.TrustedAddresses);
            Assert.Equal(BypassMode.AtTimes, copy.Bypass);
        }

        [Theory]
        [InlineData("", "08:00", "17:00", "Select at least one day")]
        [InlineData("Mon", "8am", "17:00", "Invalid time")]
        [InlineData("Mon", "08:00", "", "Invalid time")]
        [InlineData("Mon", "25:00", "26:00", "Invalid time")]
        [InlineData("Mon", "09:00", "09:00", "must be different")]
        public void SaysWhatsWrongAndAllowsNothingUntilFixed(string day, string from, string to, string problem)
        {
            var times = new ScheduleTimes { Days = day == "" ? [] : [DayOfWeek.Monday], From = from, To = to };

            Assert.Contains(problem, times.Problem());
            Assert.False(times.Allows(Monday(9)));
        }

        [Theory]
        [InlineData(new[] { 1, 2, 3, 4, 5 }, "08:00", "17:50", "Mon–Fri, 08:00–17:50")]
        [InlineData(new[] { 6, 0 }, "", "", "Sat, Sun, all day")]
        [InlineData(new[] { 0, 1, 2, 3, 4, 5, 6 }, "22:00", "06:00", "Every day, 22:00–06:00")]
        [InlineData(new[] { 1, 3, 4, 5 }, "", "", "Mon, Wed–Fri, all day")]
        public void DescribesItsTimes(int[] days, string from, string to, string said)
        {
            var times = new ScheduleTimes { Days = days.Select(x => (DayOfWeek)x).ToList(), From = from, To = to };

            Assert.Equal(said, times.Describe());
        }
    }
}

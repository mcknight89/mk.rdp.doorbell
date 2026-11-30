using System.Globalization;

namespace mk.rdp.doorbell.core
{
    // some days, all day or between two times in the pc's own time; overnight counts from the day it starts
    public class ScheduleTimes
    {
        private static readonly DayOfWeek[] Week =
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

        public List<DayOfWeek> Days { get; set; } = [];

        // "08:00"; both empty means all day
        public string From { get; set; } = "";

        public string To { get; set; } = "";

        public static ScheduleTimes WorkingHours()
        {
            return new ScheduleTimes { Days = Week[..5].ToList(), From = "08:00", To = "17:30" };
        }

        // what's stopping these times counting, or empty; times with a problem never trust anyone
        public string Problem()
        {
            if (Days.Count == 0)
                return "Select at least one day";
            if (IsAllDay)
                return "";
            if (!TryClock(From, out var from) || !TryClock(To, out var to))
                return "Invalid time, use HH:mm";
            if (from == to)
                return "Start and end time must be different";

            return "";
        }

        public bool Allows(DateTime now)
        {
            if (Problem() != "")
                return false;
            if (IsAllDay)
                return Days.Contains(now.DayOfWeek);

            TryClock(From, out var from);
            TryClock(To, out var to);
            var time = now.TimeOfDay;
            if (from < to)
                return time >= from && time < to && Days.Contains(now.DayOfWeek);
            if (time >= from)
                return Days.Contains(now.DayOfWeek);

            return time < to && Days.Contains(now.AddDays(-1).DayOfWeek);
        }

        // "Mon–Fri, 08:00–17:50", "Sat, Sun, all day"
        public string Describe()
        {
            var days = Days.Count == 7 ? "Every day" : DaysText();
            if (Days.Count == 0)
                return "No days picked";

            return IsAllDay ? $"{days}, all day" : $"{days}, {From.Trim()}–{To.Trim()}";
        }

        public static bool TryClock(string text, out TimeSpan time)
        {
            return TimeSpan.TryParseExact(text.Trim(), [@"h\:mm", @"hh\:mm"], CultureInfo.InvariantCulture, out time) && time < TimeSpan.FromDays(1);
        }

        private bool IsAllDay => From.Trim() == "" && To.Trim() == "";

        // runs of days in week order, Monday first: Mon–Fri, Mon, Wed, Sat, Sun
        private string DaysText()
        {
            var runs = new List<string>();
            for (var i = 0; i < Week.Length; i++)
            {
                if (!Days.Contains(Week[i]))
                    continue;

                var start = i;
                while (i + 1 < Week.Length && Days.Contains(Week[i + 1]))
                    i++;

                if (i - start >= 2)
                    runs.Add($"{Short(Week[start])}–{Short(Week[i])}");
                else
                    runs.AddRange(Week[start..(i + 1)].Select(Short));
            }

            return string.Join(", ", runs);
        }

        private static string Short(DayOfWeek day)
        {
            return CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedDayName(day);
        }
    }
}

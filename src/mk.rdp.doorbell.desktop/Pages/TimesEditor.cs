using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop.Pages
{
    // any number of times cards, each some days and an optional from-to; edits the list it's given
    public class TimesEditor : StackPanel
    {
        private static readonly DayOfWeek[] Week =
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

        private readonly StackPanel _cards = new();
        private List<ScheduleTimes> _times = [];

        public TimesEditor()
        {
            Children.Add(new TextBlock
            {
                Style = Find<Style>("Small"),
                Margin = new Thickness(0, 6, 0, 0),
                Text = "24-hour, in this PC's time. Leave the hours empty for all day. 22:00 to 06:00 runs overnight."
            });
            Children.Add(_cards);

            var add = new Button { Content = "Add more times", Style = Find<Style>("Link"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
            add.Click += (_, _) =>
            {
                _times.Add(new ScheduleTimes { Days = [DayOfWeek.Saturday, DayOfWeek.Sunday] });
                ShowCards();
                Changed?.Invoke();
            };
            Children.Add(add);
        }

        public event Action? Changed;

        public void Show(List<ScheduleTimes> times)
        {
            _times = times;
            ShowCards();
        }

        private void ShowCards()
        {
            _cards.Children.Clear();
            foreach (var times in _times)
                _cards.Children.Add(Card(times));
        }

        private Border Card(ScheduleTimes times)
        {
            var problem = new TextBlock { Style = Find<Style>("Note"), Foreground = Find<Brush>("Warn"), Text = Problem(times) };
            void Edited()
            {
                problem.Text = Problem(times);
                Changed?.Invoke();
            }

            var days = new WrapPanel();
            foreach (var day in Week)
            {
                var button = new ToggleButton { Content = day.ToString()[..3], IsChecked = times.Days.Contains(day), Style = Find<Style>("DayToggle") };
                button.Click += (_, _) =>
                {
                    times.Days.Remove(day);
                    if (button.IsChecked == true)
                        times.Days.Add(day);
                    Edited();
                };
                days.Children.Add(button);
            }

            var from = new TextBox { Text = times.From, Width = 70, FontFamily = Find<FontFamily>("Mono") };
            var to = new TextBox { Text = times.To, Width = 70, FontFamily = Find<FontFamily>("Mono") };
            from.TextChanged += (_, _) =>
            {
                times.From = from.Text.Trim();
                Edited();
            };
            to.TextChanged += (_, _) =>
            {
                times.To = to.Text.Trim();
                Edited();
            };

            var hours = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            hours.Children.Add(from);
            hours.Children.Add(new TextBlock { Text = "to", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) });
            hours.Children.Add(to);

            if (_times.Count > 1)
            {
                var remove = new Button { Content = "Remove these times", Style = Find<Style>("Link"), Foreground = Find<Brush>("Bad"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) };
                remove.Click += (_, _) =>
                {
                    _times.Remove(times);
                    ShowCards();
                    Changed?.Invoke();
                };
                hours.Children.Add(remove);
            }

            return new Border
            {
                Background = Find<Brush>("Card"),
                BorderBrush = Find<Brush>("Border"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 10, 0, 0),
                Child = new StackPanel { Children = { days, hours, problem } }
            };
        }

        private static string Problem(ScheduleTimes times)
        {
            return times.Problem();
        }

        private static T Find<T>(string key)
        {
            return (T)Application.Current.FindResource(key);
        }
    }
}

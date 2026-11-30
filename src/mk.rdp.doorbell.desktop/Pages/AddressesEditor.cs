using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop.Pages
{
    // one editable row per address, each with Remove, and a link to add another; edits the list it's given
    public class AddressesEditor : StackPanel
    {
        private readonly StackPanel _rows = new();
        private readonly TextBlock _hint;
        private List<string> _addresses = [];

        public AddressesEditor()
        {
            var add = new Button { Content = "Add another address", Style = Find<Style>("Link"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            add.Click += (_, _) =>
            {
                _addresses.Add("");
                ShowRows();
                ((_rows.Children[^1] as StackPanel)?.Children[0] as DockPanel)?.Children.OfType<TextBox>().First().Focus();
            };

            Children.Add(_rows);
            _hint = new TextBlock { Style = Find<Style>("Small"), Margin = new Thickness(0, 4, 0, 0), Text = "e.g. 86.12.4.9 or 192.168.1.0/24" };
            Children.Add(_hint);
            Children.Add(add);
        }

        public event Action? Changed;

        // empty rows left from last time are dropped
        public void Show(List<string> addresses)
        {
            _addresses = addresses;
            _addresses.RemoveAll(string.IsNullOrWhiteSpace);
            if (_addresses.Count == 0)
                _addresses.Add("");
            ShowRows();
        }

        private void ShowRows()
        {
            _rows.Children.Clear();
            for (var i = 0; i < _addresses.Count; i++)
                _rows.Children.Add(Row(i));
            ShowHint();
        }

        // the example only shows while nothing is wrong
        private void ShowHint()
        {
            _hint.Visibility = _addresses.Any(x => Problem(x) != "") ? Visibility.Collapsed : Visibility.Visible;
        }

        private StackPanel Row(int index)
        {
            var box = new TextBox { Text = _addresses[index], Width = 240, FontFamily = Find<FontFamily>("Mono") };
            var problem = new TextBlock { Style = Find<Style>("Note"), FontSize = 12, Foreground = Find<Brush>("Bad"), Text = Problem(_addresses[index]) };
            box.TextChanged += (_, _) =>
            {
                _addresses[index] = box.Text.Trim();
                problem.Text = Problem(_addresses[index]);
                problem.Visibility = problem.Text == "" ? Visibility.Collapsed : Visibility.Visible;
                ShowHint();
                Changed?.Invoke();
            };

            problem.Visibility = problem.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            var remove = new Button { Content = "\uE711", Style = Find<Style>("IconLink"), ToolTip = "Remove", Margin = new Thickness(10, 0, 0, 0) };
            remove.Click += (_, _) =>
            {
                _addresses.RemoveAt(index);
                if (_addresses.Count == 0)
                    _addresses.Add("");
                ShowRows();
                Changed?.Invoke();
            };

            var line = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left };
            line.Children.Add(box);
            line.Children.Add(remove);
            return new StackPanel { Margin = new Thickness(0, 8, 0, 0), Children = { line, problem } };
        }

        private static string Problem(string text)
        {
            return text == "" || AddressRange.TryParse(text, out _) ? "" : "Invalid IP address";
        }

        private static T Find<T>(string key)
        {
            return (T)Application.Current.FindResource(key);
        }
    }
}

using System.Windows;
using System.Windows.Controls;

namespace mk.rdp.doorbell.desktop.Pages
{
    public partial class AccessPage : UserControl, IPage
    {
        private readonly Dictionary<string, FrameworkElement> _tabs;

        public AccessPage(AppState state)
        {
            InitializeComponent();
            var rules = new RulesPanel(state);
            rules.Go += Show;
            _tabs = new Dictionary<string, FrameworkElement>
            {
                ["People"] = new PeoplePanel(state),
                ["Rules"] = rules
            };
            Tabs.SelectedIndex = 0;
        }

        public void Show(string tab)
        {
            foreach (ListBoxItem item in Tabs.Items)
            {
                if ((string)item.Tag == tab)
                    Tabs.SelectedItem = item;
            }
        }

        public void Refresh()
        {
            (TabHost.Content as IPage)?.Refresh();
        }

        private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Tabs.SelectedItem is not ListBoxItem item)
                return;

            TabHost.Content = _tabs[(string)item.Tag];
            Refresh();
        }
    }
}

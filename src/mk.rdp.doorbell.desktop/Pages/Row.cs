using System.Windows;
using System.Windows.Controls;

namespace mk.rdp.doorbell.desktop.Pages
{
    // one setting: its name and hint on the left, its control in column 1 on the right
    public class Row : Grid
    {
        public Row()
        {
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Margin = new Thickness(0, 11, 0, 11);
        }
    }
}

using System.Windows.Controls;
using ODEliteTracker.Models.CommanderLogs;
using System.Windows;
using System.Windows.Input;

namespace ODEliteTracker.Controls.CommanderLogs
{
    /// <summary>
    /// Interaction logic for MissionLogControl.xaml
    /// </summary>
    public partial class MissionLogControl : UserControl
    {
        public MissionLogControl()
        {
            InitializeComponent();
        }

        private void Row_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: MissionLogRow mission })
                mission.IsExpanded = !mission.IsExpanded;
        }
    }
}

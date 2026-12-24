using System.Windows.Controls;

namespace ODEliteTracker.Controls.CommanderLogs
{
    /// <summary>
    /// Interaction logic for SessionLogControl.xaml
    /// </summary>
    public partial class SessionLogControl : UserControl
    {
        public SessionLogControl()
        {
            InitializeComponent();
            // Long lists scroll rather than push the rest off the screen
            SizeChanged += (_, e) => Lists.MaxHeight = e.NewSize.Height * 0.45;
        }
    }
}

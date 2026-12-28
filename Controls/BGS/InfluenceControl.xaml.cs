using ODEliteTracker.ViewModels.ModelViews.BGS;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Controls.BGS
{
    public partial class InfluenceControl : UserControl
    {
        public InfluenceControl()
        {
            InitializeComponent();
        }

        private void Row_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: InfluenceFactionVM faction } && DataContext is InfluenceVM influence)
                influence.ToggleCommand.Execute(faction);
        }
    }
}

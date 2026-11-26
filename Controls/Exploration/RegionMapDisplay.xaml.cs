using EliteJournalReader;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for RegionMapDisplay.xaml
    /// </summary>
    public partial class RegionMapDisplay : UserControl
    {
        public List<GalacticRegions> Regions
        {
            get { return (List<GalacticRegions>)GetValue(RegionsProperty); }
            set { SetValue(RegionsProperty, value); }
        }

        // Using a DependencyProperty as the backing store for MyProperty.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty RegionsProperty =
            DependencyProperty.Register("Regions", typeof(List<GalacticRegions>), typeof(RegionMapDisplay), new PropertyMetadata());

        public RegionMapDisplay()
        {
            InitializeComponent();
        }
    }
}

using EliteJournalReader;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Exploration
{
    public sealed class ExoScanStageControl : ItemsControl
    {
        public double BorderSize
        {
            get { return (double)GetValue(BorderSizeProperty); }
            set { SetValue(BorderSizeProperty, value); }
        }
        // Using a DependencyProperty as the backing store for BorderSize.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty BorderSizeProperty =
            DependencyProperty.Register(nameof(BorderSize), typeof(double), typeof(ExoScanStageControl), new PropertyMetadata(20d));

        public double DotSize
        {
            get { return (double)GetValue(DotSizeProperty); }
            set { SetValue(DotSizeProperty, value); }
        }
        // Using a DependencyProperty as the backing store for DotSize.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty DotSizeProperty =
            DependencyProperty.Register(nameof(DotSize), typeof(double), typeof(ExoScanStageControl), new PropertyMetadata(10d));

        public OrganicScanStage ScanStage
        {
            get { return (OrganicScanStage)GetValue(ScanStageProperty); }
            set { SetValue(ScanStageProperty, value); }
        }
        // Using a DependencyProperty as the backing store for ScanStage.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ScanStageProperty =
            DependencyProperty.Register(nameof(ScanStage), typeof(OrganicScanStage), typeof(ExoScanStageControl), new PropertyMetadata(OrganicScanStage.None));
    }
}

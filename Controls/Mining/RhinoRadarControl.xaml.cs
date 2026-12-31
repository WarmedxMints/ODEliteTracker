using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Mining
{
    /// <summary>The Rhino radar as a tab, with how to use it and its keys.</summary>
    public partial class RhinoRadarControl : UserControl
    {
        public RhinoRadarControl()
        {
            InitializeComponent();
        }

        /// <summary>The right side fits in the height there is, or that of the left, so opening the help can't bring up the scroll bar and move everything.</summary>
        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            // In a tall window it is under the radar, and only as high as what is in it
            var isStacked = Grid.GetColumn(Viewer) == 0;
            Right.MaxHeight = isStacked ? Left.ActualHeight : Math.Max(Left.ActualHeight, Math.Floor(Viewer.ActualHeight));
        }
    }
}

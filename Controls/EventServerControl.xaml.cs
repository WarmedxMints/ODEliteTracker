using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls
{
    /// <summary>
    /// Interaction logic for EventServerControl.xaml
    /// </summary>
    public partial class EventServerControl : UserControl
    {
        public EventServerControl()
        {
            InitializeComponent();
        }

        private const double SmallestWidth = 300;

        // Always asks for the smallest, so that a long address can't make it wider than the space there is.
        // What is in it is measured for the width it was last given, or the text would be cut off at the smallest
        protected override Size MeasureOverride(Size constraint)
        {
            if (!double.IsInfinity(constraint.Width))
                return base.MeasureOverride(constraint);

            var size = base.MeasureOverride(new Size(Math.Max(SmallestWidth, ActualWidth), constraint.Height));
            return new Size(SmallestWidth, size.Height);
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            if (sizeInfo.WidthChanged)
                InvalidateMeasure();
        }
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ODEliteTracker.Controls
{
    /// <summary>
    /// Keeps the tabs on one row by making them a little smaller when they don't fit, such as in a language with longer words.
    /// If that isn't enough they stay full size and go on to another row, so none are ever hidden.
    /// </summary>
    public sealed class FittingTabPanel : TabPanel
    {
        // Any smaller is hard to read
        private const double SmallestScale = 0.75;

        private double scale = 1;

        protected override Size MeasureOverride(Size constraint)
        {
            var width = 0d;
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                width += child.DesiredSize.Width;
            }

            // What it would be at full size
            width /= scale;
            var wanted = double.IsInfinity(constraint.Width) || width <= constraint.Width ? 1 : constraint.Width / width;
            // Down to the nearest step, so rounding can't push the last tab off and resizing doesn't redraw for every pixel
            wanted = Math.Floor(wanted * 50) / 50;
            // They need another row whatever their size, so they may as well be easy to read
            if (wanted < SmallestScale)
                wanted = 1;

            scale = wanted;

            foreach (UIElement child in InternalChildren)
            {
                if (child is FrameworkElement element && GetScale(element) != scale)
                    element.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
            }
            return base.MeasureOverride(constraint);
        }

        private static double GetScale(FrameworkElement element) => element.LayoutTransform is ScaleTransform transform ? transform.ScaleX : 1;
    }
}

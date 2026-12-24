using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ODEliteTracker.Controls
{
    /// <summary>
    /// Makes text a little smaller when there isn't room for it, such as in a language with longer words.
    /// If that isn't enough it ends in dots, and its tooltip has all of it. Anything that fits is left as it is.
    /// </summary>
    public sealed class FittingContent : ContentPresenter
    {
        // Any smaller is hard to read
        private const double SmallestScale = 0.8;

        private bool isShortened;

        protected override Size MeasureOverride(Size constraint)
        {
            var wanted = base.MeasureOverride(new Size(double.PositiveInfinity, constraint.Height));

            if (VisualChildrenCount == 0 || VisualTreeHelper.GetChild(this, 0) is not TextBlock { TextWrapping: TextWrapping.NoWrap } text)
                return base.MeasureOverride(constraint);

            var current = text.LayoutTransform is ScaleTransform transform ? transform.ScaleX : 1;
            var width = wanted.Width / current;
            // Some room for rounding, or text that only just fits would change
            var scale = double.IsInfinity(constraint.Width) || width <= constraint.Width + 0.5 ? 1 : Math.Max(SmallestScale, constraint.Width / width);

            if (Math.Abs(scale - current) > 0.001)
                text.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);

            var shorten = width * scale > constraint.Width + 0.5;
            if (shorten != isShortened)
            {
                isShortened = shorten;
                text.TextTrimming = shorten ? TextTrimming.CharacterEllipsis : TextTrimming.None;
            }

            if (shorten)
                text.ToolTip = text.Text;
            else
                text.ClearValue(ToolTipProperty);

            return base.MeasureOverride(constraint);
        }
    }

    /// <summary>For grid headers, as they are made by Windows. Those that aren't text, such as icons, are left as they are.</summary>
    public sealed class FittingHeaderSelector : DataTemplateSelector
    {
        public DataTemplate? Text { get; set; }

        public override DataTemplate? SelectTemplate(object item, DependencyObject container) => item is string ? Text : null;
    }
}

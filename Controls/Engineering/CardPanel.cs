using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Engineering
{
    /// <summary>
    /// Stacks cards in as many columns as fit. Each card has a fixed column for each number of them,
    /// so that they don't swap places when one gets taller. A card can also go across all of them, at the bottom.
    /// </summary>
    public sealed class CardPanel : Panel
    {
        /// <summary>A place under the other cards, as wide as all the columns.</summary>
        public const int Bottom = -1;

        /// <summary>The columns of a card, counted from 0: with two columns, with three, and so on. It is in the first one if there are none.</summary>
        public static readonly DependencyProperty PlacesProperty = DependencyProperty.RegisterAttached("Places", typeof(IReadOnlyList<int>), typeof(CardPanel),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

        public static IReadOnlyList<int>? GetPlaces(DependencyObject element) => (IReadOnlyList<int>?)element.GetValue(PlacesProperty);
        public static void SetPlaces(DependencyObject element, IReadOnlyList<int>? value) => element.SetValue(PlacesProperty, value);

        public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(nameof(MinColumnWidth), typeof(double), typeof(CardPanel),
            new FrameworkPropertyMetadata(560d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double MinColumnWidth
        {
            get => (double)GetValue(MinColumnWidthProperty);
            set => SetValue(MinColumnWidthProperty, value);
        }

        public static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.Register(nameof(MaxColumns), typeof(int), typeof(CardPanel),
            new FrameworkPropertyMetadata(3, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public int MaxColumns
        {
            get => (int)GetValue(MaxColumnsProperty);
            set => SetValue(MaxColumnsProperty, value);
        }

        public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double), typeof(CardPanel),
            new FrameworkPropertyMetadata(8d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double Gap
        {
            get => (double)GetValue(GapProperty);
            set => SetValue(GapProperty, value);
        }

        private int GetColumns(double width) => double.IsInfinity(width) ? 1 : Math.Clamp((int)((width + Gap) / (MinColumnWidth + Gap)), 1, MaxColumns);

        private double GetColumnWidth(double width, int columns) => Math.Max(0, (width - Gap * (columns - 1)) / columns);

        private static int GetColumn(UIElement child, int columns)
            => columns > 1 && GetPlaces(child) is { } places && columns - 2 < places.Count ? Math.Clamp(places[columns - 2], Bottom, columns - 1) : 0;

        protected override Size MeasureOverride(Size availableSize)
        {
            var columns = GetColumns(availableSize.Width);
            var isEndless = double.IsInfinity(availableSize.Width);
            var columnWidth = isEndless ? availableSize.Width : GetColumnWidth(availableSize.Width, columns);
            var heights = new double[columns];
            var widest = 0d;

            foreach (UIElement child in InternalChildren)
            {
                var column = GetColumn(child, columns);
                child.Measure(new(column == Bottom ? availableSize.Width : columnWidth, double.PositiveInfinity));
                Place(heights, column, child);
                widest = Math.Max(widest, child.DesiredSize.Width);
            }

            return new(isEndless ? widest : availableSize.Width, heights.Max());
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var columns = GetColumns(finalSize.Width);
            var columnWidth = GetColumnWidth(finalSize.Width, columns);
            var heights = new double[columns];

            foreach (UIElement child in InternalChildren)
            {
                var column = GetColumn(child, columns);
                var top = Place(heights, column, child);
                
                if (column == Bottom)
                    child.Arrange(new(0, top, finalSize.Width, child.DesiredSize.Height));
                else
                    child.Arrange(new(column * (columnWidth + Gap), top, columnWidth, child.DesiredSize.Height));
            }

            return finalSize;
        }

        /// <summary>Adds the child to the bottom of its column, and returns where it starts.</summary>
        private double Place(double[] heights, int column, UIElement child)
        {
            var height = column == Bottom ? heights.Max() : heights[column];
            var top = height > 0 ? height + Gap : 0;

            if (column == Bottom)
                Array.Fill(heights, top + child.DesiredSize.Height);
            else
                heights[column] = top + child.DesiredSize.Height;

            return top;
        }
    }
}

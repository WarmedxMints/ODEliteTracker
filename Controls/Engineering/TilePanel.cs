using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Engineering
{
    /// <summary>Tiles in as many columns as fit, all of the same width. Those in a row are as tall as the tallest of them.</summary>
    public sealed class TilePanel : Panel
    {
        public static readonly DependencyProperty MinTileWidthProperty = DependencyProperty.Register(nameof(MinTileWidth), typeof(double), typeof(TilePanel),
            new FrameworkPropertyMetadata(320d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double MinTileWidth
        {
            get => (double)GetValue(MinTileWidthProperty);
            set => SetValue(MinTileWidthProperty, value);
        }

        private int GetColumns(double width) => double.IsInfinity(width) ? Math.Max(1, InternalChildren.Count) : Math.Max(1, (int)(width / MinTileWidth));

        protected override Size MeasureOverride(Size availableSize)
        {
            var columns = GetColumns(availableSize.Width);
            var tileWidth = double.IsInfinity(availableSize.Width) ? MinTileWidth : availableSize.Width / columns;

            foreach (UIElement child in InternalChildren)
                child.Measure(new(tileWidth, double.PositiveInfinity));

            return new(tileWidth * columns, GetRows(columns).Sum(GetHeight));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var columns = GetColumns(finalSize.Width);
            var tileWidth = finalSize.Width / columns;
            var top = 0d;

            foreach (var row in GetRows(columns))
            {
                var height = GetHeight(row);

                for (var i = 0; i < row.Length; i++)
                    row[i].Arrange(new(i * tileWidth, top, tileWidth, height));

                top += height;
            }

            return finalSize;
        }

        private IEnumerable<UIElement[]> GetRows(int columns) => InternalChildren.Cast<UIElement>().Chunk(columns);

        private static double GetHeight(UIElement[] row) => row.Max(x => x.DesiredSize.Height);
    }
}

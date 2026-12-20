using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Engineering
{
    /// <summary>A list of rows of the same height, which goes down each column in turn. Each column that is used gets one of its headers.</summary>
    public sealed class ListColumnsPanel : Panel
    {
        public static readonly DependencyProperty IsHeaderProperty = DependencyProperty.RegisterAttached("IsHeader", typeof(bool), typeof(ListColumnsPanel),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

        public static bool GetIsHeader(DependencyObject element) => (bool)element.GetValue(IsHeaderProperty);
        public static void SetIsHeader(DependencyObject element, bool value) => element.SetValue(IsHeaderProperty, value);

        public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(nameof(MinColumnWidth), typeof(double), typeof(ListColumnsPanel),
            new FrameworkPropertyMetadata(540d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double MinColumnWidth
        {
            get => (double)GetValue(MinColumnWidthProperty);
            set => SetValue(MinColumnWidthProperty, value);
        }

        public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double), typeof(ListColumnsPanel),
            new FrameworkPropertyMetadata(8d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double Gap
        {
            get => (double)GetValue(GapProperty);
            set => SetValue(GapProperty, value);
        }

        private (List<UIElement> Headers, List<UIElement> Rows) GetChildren()
        {
            var children = InternalChildren.Cast<UIElement>().ToLookup(GetIsHeader);
            return ([.. children[true]], [.. children[false]]);
        }

        //No more than there are headers for
        private int GetColumns(double width, int headers) => double.IsInfinity(width) ? 1 : Math.Clamp((int)((width + Gap) / (MinColumnWidth + Gap)), 1, Math.Max(1, headers));

        private static double GetHeight(List<UIElement> children) => children.Count == 0 ? 0 : children.Max(x => x.DesiredSize.Height);

        protected override Size MeasureOverride(Size availableSize)
        {
            var (headers, rows) = GetChildren();
            var columns = GetColumns(availableSize.Width, headers.Count);
            var isEndless = double.IsInfinity(availableSize.Width);
            var columnWidth = isEndless ? availableSize.Width : Math.Max(0, (availableSize.Width - Gap * (columns - 1)) / columns);

            foreach (UIElement child in InternalChildren)
                child.Measure(new(columnWidth, double.PositiveInfinity));

            var width = isEndless ? InternalChildren.Cast<UIElement>().Select(x => x.DesiredSize.Width).DefaultIfEmpty().Max() : availableSize.Width;
            return new(width, GetHeight(headers) + GetHeight(rows) * Math.Ceiling(rows.Count / (double)columns));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var (headers, rows) = GetChildren();
            var columns = GetColumns(finalSize.Width, headers.Count);
            var columnWidth = Math.Max(0, (finalSize.Width - Gap * (columns - 1)) / columns);
            var perColumn = Math.Max(1, (int)Math.Ceiling(rows.Count / (double)columns));
            var headerHeight = GetHeight(headers);
            var rowHeight = GetHeight(rows);

            for (var i = 0; i < headers.Count; i++)
                headers[i].Arrange(i * perColumn < rows.Count && i < columns ? new(i * (columnWidth + Gap), 0, columnWidth, headerHeight) : new(0, 0, 0, 0));

            for (var i = 0; i < rows.Count; i++)
                rows[i].Arrange(new(i / perColumn * (columnWidth + Gap), headerHeight + i % perColumn * rowHeight, columnWidth, rowHeight));

            return finalSize;
        }
    }
}

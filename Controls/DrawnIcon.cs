using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ODEliteTracker.Controls
{
    /// <summary>
    /// Draws an icon from a 24 x 24 grid in the Fill colour, as large as its space allows.
    /// Like a Rectangle it asks for no space of its own, so give it a size or stretch it.
    /// </summary>
    public sealed class DrawnIcon : Shape
    {
        private const double GridSize = 24;

        public static readonly DependencyProperty IconProperty =
            DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(DrawnIcon),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public Geometry? Icon
        {
            get => (Geometry?)GetValue(IconProperty);
            set => SetValue(IconProperty, value);
        }

        protected override Geometry DefiningGeometry => Icon ?? Geometry.Empty;

        protected override Size MeasureOverride(Size constraint) => new();

        protected override Size ArrangeOverride(Size finalSize) => finalSize;

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (Icon is null)
                return;

            //Lets tooltips and clicks work in the gaps
            drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

            var size = Math.Min(RenderSize.Width, RenderSize.Height);
            var scale = size / GridSize;

            drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale, (RenderSize.Width - size) / 2, (RenderSize.Height - size) / 2));
            drawingContext.DrawGeometry(Fill, null, Icon);
            drawingContext.Pop();
        }
    }
}

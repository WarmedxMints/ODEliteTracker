using ODMVVM.Helpers.Engineering;
using System.Windows;
using System.Windows.Media;

namespace ODEliteTracker.Controls.Engineering
{
    /// <summary>
    /// A rank with an engineer as a row of icons, like the game shows it. Those still to get are faded.
    /// Set a height, and it takes the width it needs.
    /// </summary>
    public sealed class EngineerRankIcons : FrameworkElement
    {
        private const double GridSize = 24, Spacing = 23, FadedOpacity = 0.25;

        public static readonly DependencyProperty RankProperty =
            DependencyProperty.Register(nameof(Rank), typeof(int), typeof(EngineerRankIcons),
                new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty FillProperty =
            DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(EngineerRankIcons),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public int Rank
        {
            get => (int)GetValue(RankProperty);
            set => SetValue(RankProperty, value);
        }

        public Brush? Fill
        {
            get => (Brush?)GetValue(FillProperty);
            set => SetValue(FillProperty, value);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var height = double.IsInfinity(availableSize.Height) ? GridSize : availableSize.Height;
            return new(EngineeringRecipes.MaxEngineerRank * Spacing * height / GridSize, height);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            //Lets the tooltip work in the gaps
            drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

            var scale = RenderSize.Height / GridSize;

            for (var i = 0; i < EngineeringRecipes.MaxEngineerRank; i++)
            {
                drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale, (i * Spacing - (GridSize - Spacing) / 2) * scale, 0));
                drawingContext.PushOpacity(i < Rank ? 1 : FadedOpacity);
                drawingContext.DrawGeometry(Fill, null, AppIcons.EngineerRank);
                drawingContext.Pop();
                drawingContext.Pop();
            }
        }
    }
}

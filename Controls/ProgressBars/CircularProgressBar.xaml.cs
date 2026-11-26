using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ODEliteTracker.Controls.ProgressBars
{
    /// <summary>
    /// Interaction logic for CircularProgressBar.xaml
    /// </summary>
    public partial class CircularProgressBar : UserControl
    {
        public CircularProgressBar()
        {
            InitializeComponent();
            SizeChanged += (s, e) => UpdateArc();
        }

        public static readonly DependencyProperty ValueProperty =
            DependencyProperty.Register(nameof(Value), typeof(double), typeof(CircularProgressBar),
                new PropertyMetadata(0.0, OnPropertyChanged));

        public static readonly DependencyProperty MaximumProperty =
            DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(CircularProgressBar),
                new PropertyMetadata(100.0, OnPropertyChanged));

        public static readonly DependencyProperty StrokeThicknessProperty =
            DependencyProperty.Register(nameof(StrokeThickness), typeof(double), typeof(CircularProgressBar),
                new PropertyMetadata(10.0, OnPropertyChanged));

        public static readonly DependencyProperty IndicatorBrushProperty =
            DependencyProperty.Register(nameof(IndicatorBrush), typeof(Brush), typeof(CircularProgressBar),
                new PropertyMetadata(Brushes.DodgerBlue));

        public static readonly DependencyProperty PercentageTextProperty =
            DependencyProperty.Register(nameof(PercentageText), typeof(string), typeof(CircularProgressBar),
                new PropertyMetadata("0%"));

        public double Value
        {
            get => (double)GetValue(ValueProperty);
            set => SetValue(ValueProperty, value);
        }

        public double Maximum
        {
            get => (double)GetValue(MaximumProperty);
            set => SetValue(MaximumProperty, value);
        }

        public double StrokeThickness
        {
            get => (double)GetValue(StrokeThicknessProperty);
            set => SetValue(StrokeThicknessProperty, value);
        }

        public Brush IndicatorBrush
        {
            get => (Brush)GetValue(IndicatorBrushProperty);
            set => SetValue(IndicatorBrushProperty, value);
        }

        public string PercentageText
        {
            get => (string)GetValue(PercentageTextProperty);
            private set => SetValue(PercentageTextProperty, value);
        }

        private static void OnPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is CircularProgressBar bar) bar.UpdateArc();
        }

        private void UpdateArc()
        {
            double width = ActualWidth > 0 ? ActualWidth : Width;
            double height = ActualHeight > 0 ? ActualHeight : Height;
            double radius = (Math.Min(width, height) - StrokeThickness) / 2.0;

            if (radius <= 0)
                return;

            double centerX = width / 2.0;
            double centerY = height / 2.0;
            double percentage = Maximum > 0 ? Math.Clamp(Value / Maximum, 0, 1) : 0;

            PercentageText = $"{Math.Round(percentage * 100)}%";

            // Prevent 360-degree rendering collapse in WPF ArcSegment
            double angle = percentage * 360.0;
            if (angle >= 360.0) angle = 359.999;

            double angleRad = (angle - 90.0) * Math.PI / 180.0;
            double endX = centerX + radius * Math.Cos(angleRad);
            double endY = centerY + radius * Math.Sin(angleRad);

            ProgressFigure.StartPoint = new Point(centerX, centerY - radius);
            ProgressArc.Size = new Size(radius, radius);
            ProgressArc.Point = new Point(endX, endY);
            ProgressArc.IsLargeArc = angle > 180.0;
        }
    }
}

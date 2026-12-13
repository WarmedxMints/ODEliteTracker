using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace ODEliteTracker.Controls.Spinners
{
    public class EDLoaderControl : ContentControl
    {
        private readonly List<(Polygon Shape, double Angle)> _facets = [];
        private Storyboard? _storyboard;
        private DoubleAnimation? _sweepAnim;
        private Canvas? _hexCanvas;
        private FrameworkElement? _mainContentPresenter;
        private FrameworkElement? _busyOverlay;

        static EDLoaderControl()
        {
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(EDLoaderControl),
                new FrameworkPropertyMetadata(typeof(EDLoaderControl)));
        }

        public EDLoaderControl()
        {
            Template = BuildDefaultTemplate();
            Loaded += OnLoaded;
        }

        public static readonly DependencyProperty IsBusyProperty =
            DependencyProperty.Register(nameof(IsBusy), typeof(bool), typeof(EDLoaderControl),
                new PropertyMetadata(false, OnIsBusyChanged));

        public bool IsBusy
        {
            get => (bool)GetValue(IsBusyProperty);
            set => SetValue(IsBusyProperty, value);
        }

        public static readonly DependencyProperty SpinnerSizeProperty =
            DependencyProperty.Register(nameof(SpinnerSize), typeof(double), typeof(EDLoaderControl),
                new PropertyMetadata(80d));

        public double SpinnerSize
        {
            get => (double)GetValue(SpinnerSizeProperty);
            set => SetValue(SpinnerSizeProperty, value);
        }

        public static readonly DependencyProperty SpinDurationProperty =
            DependencyProperty.Register(nameof(SpinDuration), typeof(Duration), typeof(EDLoaderControl),
                new PropertyMetadata(new Duration(TimeSpan.FromSeconds(1.2)), OnSpinDurationChanged));

        public Duration SpinDuration
        {
            get => (Duration)GetValue(SpinDurationProperty);
            set => SetValue(SpinDurationProperty, value);
        }

        public static readonly DependencyProperty StatusTextProperty =
            DependencyProperty.Register(nameof(StatusText), typeof(string), typeof(EDLoaderControl),
                new PropertyMetadata(string.Empty));

        public string StatusText
        {
            get => (string)GetValue(StatusTextProperty);
            set => SetValue(StatusTextProperty, value);
        }

        public static readonly DependencyProperty StatusFontSizeProperty =
            DependencyProperty.Register(nameof(StatusFontSize), typeof(double), typeof(EDLoaderControl),
                new PropertyMetadata(14.0));

        public double StatusFontSize
        {
            get => (double)GetValue(StatusFontSizeProperty);
            set => SetValue(StatusFontSizeProperty, value);
        }

        public static readonly DependencyProperty AccentBrushProperty =
            DependencyProperty.Register(nameof(AccentBrush), typeof(Brush), typeof(EDLoaderControl),
                new PropertyMetadata(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF7100"))));

        public Brush AccentBrush
        {
            get => (Brush)GetValue(AccentBrushProperty);
            set => SetValue(AccentBrushProperty, value);
        }

        private static readonly DependencyProperty SweepProgressProperty =
            DependencyProperty.Register(nameof(SweepProgress), typeof(double), typeof(EDLoaderControl),
                new PropertyMetadata(0.0, OnSweepProgressChanged));

        private double SweepProgress
        {
            get => (double)GetValue(SweepProgressProperty);
            set => SetValue(SweepProgressProperty, value);
        }
        public static readonly DependencyProperty OverlayBackgroundProperty =
            DependencyProperty.Register(nameof(OverlayBackground), typeof(Brush), typeof(EDLoaderControl),
                new PropertyMetadata(Brushes.Transparent));

        public Brush OverlayBackground
        {
            get => (Brush)GetValue(OverlayBackgroundProperty);
            set => SetValue(OverlayBackgroundProperty, value);
        }

        private static readonly string[] AllTriangles =
        [
            "50,0 75,43.3 25,43.3", "50,0 100,0 75,43.3", "100,0 125,43.3 75,43.3",
            "100,0 150,0 125,43.3", "150,0 175,43.3 125,43.3", "25,43.3 50,86.6 0,86.6",
            "25,43.3 75,43.3 50,86.6", "75,43.3 100,86.6 50,86.6", "75,43.3 125,43.3 100,86.6",
            "125,43.3 150,86.6 100,86.6", "125,43.3 175,43.3 150,86.6", "175,43.3 200,86.6 150,86.6",
            "0,86.6 50,86.6 25,129.9", "50,86.6 75,129.9 25,129.9", "50,86.6 100,86.6 75,129.9",
            "100,86.6 125,129.9 75,129.9", "100,86.6 150,86.6 125,129.9", "150,86.6 175,129.9 125,129.9",
            "150,86.6 200,86.6 175,129.9", "25,129.9 75,129.9 50,173.2", "75,129.9 100,173.2 50,173.2",
            "75,129.9 125,129.9 100,173.2", "125,129.9 150,173.2 100,173.2", "125,129.9 175,129.9 150,173.2"
        ];

        private static ControlTemplate BuildDefaultTemplate()
        {
            var template = new ControlTemplate(typeof(EDLoaderControl));
            var rootGrid = new FrameworkElementFactory(typeof(Grid));

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter), "PART_Content");
            rootGrid.AppendChild(presenter);

            //var overlayGrid = new FrameworkElementFactory(typeof(Grid), "PART_BusyOverlay");
            //overlayGrid.SetValue(VisibilityProperty, Visibility.Collapsed);
            //overlayGrid.SetBinding(Panel.BackgroundProperty, new Binding(nameof(OverlayBackground)) { RelativeSource = RelativeSource.TemplatedParent });
            var overlayGrid = new FrameworkElementFactory(typeof(Grid))
            {
                Name = "PART_BusyOverlay"
            };
            overlayGrid.SetValue(VisibilityProperty, Visibility.Collapsed);
            overlayGrid.SetValue(IsHitTestVisibleProperty, false);
            overlayGrid.SetBinding(Panel.BackgroundProperty, new Binding(nameof(OverlayBackground))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });

            var row0 = new FrameworkElementFactory(typeof(RowDefinition));
            row0.SetValue(RowDefinition.HeightProperty, new GridLength(1, GridUnitType.Star));
            var row1 = new FrameworkElementFactory(typeof(RowDefinition));
            row1.SetValue(RowDefinition.HeightProperty, GridLength.Auto);
            var row2 = new FrameworkElementFactory(typeof(RowDefinition));
            row2.SetValue(RowDefinition.HeightProperty, new GridLength(1, GridUnitType.Star));

            overlayGrid.AppendChild(row0);
            overlayGrid.AppendChild(row1);
            overlayGrid.AppendChild(row2);

            var viewbox = new FrameworkElementFactory(typeof(Viewbox));
            viewbox.SetValue(Grid.RowProperty, 1);
            viewbox.SetValue(Viewbox.StretchProperty, Stretch.Uniform);
            viewbox.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            viewbox.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            viewbox.SetBinding(WidthProperty, new Binding(nameof(SpinnerSize)) { RelativeSource = RelativeSource.TemplatedParent });
            viewbox.SetBinding(HeightProperty, new Binding(nameof(SpinnerSize)) { RelativeSource = RelativeSource.TemplatedParent });

            var canvas = new FrameworkElementFactory(typeof(Canvas), "PART_HexCanvas");
            canvas.SetValue(WidthProperty, 200.0);
            canvas.SetValue(HeightProperty, 173.2);
            viewbox.AppendChild(canvas);
            overlayGrid.AppendChild(viewbox);

            var statusText = new FrameworkElementFactory(typeof(TextBlock));
            statusText.SetValue(Grid.RowProperty, 2);
            statusText.SetBinding(TextBlock.TextProperty, new Binding(nameof(StatusText)) { RelativeSource = RelativeSource.TemplatedParent });
            statusText.SetBinding(TextBlock.FontSizeProperty, new Binding(nameof(StatusFontSize)) { RelativeSource = RelativeSource.TemplatedParent });
            statusText.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(AccentBrush)) { RelativeSource = RelativeSource.TemplatedParent });
            statusText.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
            statusText.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            statusText.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            statusText.SetValue(VerticalAlignmentProperty, VerticalAlignment.Top);
            statusText.SetValue(MarginProperty, new Thickness(16, 12, 16, 0));
            statusText.SetValue(MaxWidthProperty, 360.0);
            overlayGrid.AppendChild(statusText);

            var hexHalo = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 10,
                ShadowDepth = 0,
                Opacity = 0.9
            };
            hexHalo.Freeze();

            canvas.SetValue(EffectProperty, hexHalo);

            var textShadow = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 6,
                ShadowDepth = 0,
                Opacity = 0.95
            };
            textShadow.Freeze();
            statusText.SetValue(EffectProperty, textShadow);
            rootGrid.AppendChild(overlayGrid);
            template.VisualTree = rootGrid;
            return template;
        }
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            _mainContentPresenter = GetTemplateChild("PART_Content") as FrameworkElement;
            _busyOverlay = GetTemplateChild("PART_BusyOverlay") as FrameworkElement;
            _hexCanvas = GetTemplateChild("PART_HexCanvas") as Canvas;

            BuildHexagonIfNeeded();
            UpdateBusyState(IsBusy);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            BuildHexagonIfNeeded();
            UpdateBusyState(IsBusy);
        }

        private void BuildHexagonIfNeeded()
        {
            if (_storyboard != null || _hexCanvas == null) return;

            _hexCanvas.Children.Clear();
            _facets.Clear();

            const double centerX = 100.0;
            const double centerY = 86.6;

            foreach (string pts in AllTriangles)
            {
                PointCollection points = PointCollection.Parse(pts);
                double cx = (points[0].X + points[1].X + points[2].X) / 3.0;
                double cy = (points[0].Y + points[1].Y + points[2].Y) / 3.0;

                double angle = Math.Atan2(cy - centerY, cx - centerX);
                if (angle < 0) angle += 2.0 * Math.PI;
                double normalizedAngle = angle / (2.0 * Math.PI);

                var polygon = new Polygon { Points = points, StrokeThickness = 0.5 };
                polygon.SetBinding(Shape.FillProperty, new Binding(nameof(AccentBrush)) { Source = this });
                polygon.SetBinding(Shape.StrokeProperty, new Binding(nameof(AccentBrush)) { Source = this });

                _hexCanvas.Children.Add(polygon);
                _facets.Add((polygon, normalizedAngle));
            }

            _sweepAnim = new DoubleAnimation(0.0, 1.0, SpinDuration) { RepeatBehavior = RepeatBehavior.Forever };
            Storyboard.SetTarget(_sweepAnim, this);
            Storyboard.SetTargetProperty(_sweepAnim, new PropertyPath(SweepProgressProperty));

            _storyboard = new Storyboard();
            _storyboard.Children.Add(_sweepAnim);
            UpdateFacetOpacities(0.0);
        }

        private static void OnSpinDurationChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is EDLoaderControl control && control._sweepAnim != null)
            {
                control._sweepAnim.Duration = (Duration)e.NewValue;
                if (control.IsBusy && control.IsLoaded)
                    control._storyboard?.Begin(control, true);
            }
        }

        private static void OnSweepProgressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is EDLoaderControl control)
                control.UpdateFacetOpacities((double)e.NewValue);
        }

        private void UpdateFacetOpacities(double sweepProgress)
        {
            const double minOpacity = 0.06;
            const double leadRamp = 0.04;
            const double solidWidth = 0.16;

            foreach (var (shape, facetAngle) in _facets)
            {
                double lag = (sweepProgress - facetAngle + 1.0) % 1.0;

                if (lag < leadRamp)
                    shape.Opacity = minOpacity + (lag / leadRamp) * (1.0 - minOpacity);
                else if (lag < solidWidth)
                    shape.Opacity = 1.0;
                else
                {
                    double tailT = (lag - solidWidth) / (1.0 - solidWidth);
                    shape.Opacity = minOpacity + Math.Pow(1.0 - tailT, 2.2) * (1.0 - minOpacity);
                }
            }
        }

        private static void OnIsBusyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is EDLoaderControl control)
                control.UpdateBusyState((bool)e.NewValue);
        }

        private void UpdateBusyState(bool isBusy)
        {
            if (_mainContentPresenter == null || _busyOverlay == null)
                return;

            BuildHexagonIfNeeded();

            if (isBusy)
            {
                UpdateFacetOpacities(0.0);
                _busyOverlay.Visibility = Visibility.Visible;
                _storyboard?.Begin(this, true);
            }
            else
            {
                _storyboard?.Stop(this);
                _busyOverlay.Visibility = Visibility.Collapsed;
            }
        }
    }
}
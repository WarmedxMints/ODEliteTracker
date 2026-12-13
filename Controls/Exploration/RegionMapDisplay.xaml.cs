using EliteJournalReader;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Services;
using ODEliteTracker.WPFConverters;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace ODEliteTracker.Controls.Exploration
{
    public enum RegionMapZoomMode
    {
        Galaxy,
        Region,
        Sector
    }

    public partial class RegionMapDisplay : UserControl
    {
        private const double SolPixelX = 1012.879638671875;
        private const double SolPixelY = 1559.544189453125;
        private const double PixelsPerLy = 202.63671875 / 10000.0;
        private Dictionary<GalacticRegions, Rect>? _regionBoundsCache;
        private readonly List<Path> _regionPaths = [];
        private Point _dragStartPoint;
        private Point _dragStartPan;
        private bool _isDragging;
        private bool _hasDragged;

        public List<GalacticRegions>? Regions
        {
            get => (List<GalacticRegions>?)GetValue(RegionsProperty);
            set => SetValue(RegionsProperty, value);
        }

        public static readonly DependencyProperty BoxelProperty =
            DependencyProperty.Register(
                nameof(Boxel),
                typeof(BoxelProgress),
                typeof(RegionMapDisplay),
                new PropertyMetadata(null, OnBoxelChanged));

        public BoxelProgress? Boxel
        {
            get => (BoxelProgress?)GetValue(BoxelProperty);
            set => SetValue(BoxelProperty, value);
        }

        public static readonly DependencyProperty MarkerXProperty =
            DependencyProperty.Register(nameof(MarkerX), typeof(double), typeof(RegionMapDisplay), new PropertyMetadata(0.0));
        public double MarkerX { get => (double)GetValue(MarkerXProperty); private set => SetValue(MarkerXProperty, value); }

        public static readonly DependencyProperty MarkerYProperty =
            DependencyProperty.Register(nameof(MarkerY), typeof(double), typeof(RegionMapDisplay), new PropertyMetadata(0.0));
        public double MarkerY { get => (double)GetValue(MarkerYProperty); private set => SetValue(MarkerYProperty, value); }

        public static readonly DependencyProperty BoxelRectLeftProperty =
            DependencyProperty.Register(nameof(BoxelRectLeft), typeof(double), typeof(RegionMapDisplay), new PropertyMetadata(0.0));
        public double BoxelRectLeft { get => (double)GetValue(BoxelRectLeftProperty); private set => SetValue(BoxelRectLeftProperty, value); }

        public static readonly DependencyProperty BoxelRectTopProperty =
            DependencyProperty.Register(nameof(BoxelRectTop), typeof(double), typeof(RegionMapDisplay), new PropertyMetadata(0.0));
        public double BoxelRectTop { get => (double)GetValue(BoxelRectTopProperty); private set => SetValue(BoxelRectTopProperty, value); }

        public static readonly DependencyProperty BoxelRectSizeProperty =
            DependencyProperty.Register(nameof(BoxelRectSize), typeof(double), typeof(RegionMapDisplay), new PropertyMetadata(0.0));
        public double BoxelRectSize { get => (double)GetValue(BoxelRectSizeProperty); private set => SetValue(BoxelRectSizeProperty, value); }

        public static readonly DependencyProperty HasBoxelMarkerProperty =
            DependencyProperty.Register(nameof(HasBoxelMarker), typeof(bool), typeof(RegionMapDisplay), new PropertyMetadata(false));
        public bool HasBoxelMarker { get => (bool)GetValue(HasBoxelMarkerProperty); private set => SetValue(HasBoxelMarkerProperty, value); }

        public static readonly DependencyProperty ReticleScaleProperty =
            DependencyProperty.Register(nameof(ReticleScale), typeof(double), typeof(RegionMapDisplay), new PropertyMetadata(1.0));
        public double ReticleScale { get => (double)GetValue(ReticleScaleProperty); private set => SetValue(ReticleScaleProperty, value); }

        public static readonly DependencyProperty ReticleStrokeThicknessProperty =
            DependencyProperty.Register(nameof(ReticleStrokeThickness), typeof(double), typeof(RegionMapDisplay), new PropertyMetadata(2.0));
        public double ReticleStrokeThickness { get => (double)GetValue(ReticleStrokeThicknessProperty); private set => SetValue(ReticleStrokeThicknessProperty, value); }

        private static void OnBoxelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not RegionMapDisplay ctrl)
                return;

            if (e.NewValue is BoxelProgress boxel)
            {
                double centerX = SolPixelX + (boxel.Center.X * PixelsPerLy);
                double centerY = SolPixelY - (boxel.Center.Z * PixelsPerLy);
                double sizePx = boxel.SideLengthLy * PixelsPerLy;

                ctrl.MarkerX = centerX;
                ctrl.MarkerY = centerY;
                ctrl.BoxelRectSize = sizePx;
                ctrl.BoxelRectLeft = centerX - (sizePx * 0.5);
                ctrl.BoxelRectTop = centerY - (sizePx * 0.5);
                ctrl.HasBoxelMarker = true;
                ctrl.BoxelMarkerCanvas.Visibility = Visibility.Visible;
            }
            else
            {
                ctrl.HasBoxelMarker = false;
                ctrl.BoxelMarkerCanvas.Visibility = Visibility.Collapsed;
            }

            ctrl.UpdateCameraZoom();
        }

        public static readonly DependencyProperty RegionsProperty =
            DependencyProperty.Register(
                nameof(Regions),
                typeof(List<GalacticRegions>),
                typeof(RegionMapDisplay),
                new PropertyMetadata(null, (d, _) => ((RegionMapDisplay)d).UpdateCameraZoom()));

        public static readonly DependencyProperty ZoomModeProperty =
            DependencyProperty.Register(
                nameof(ZoomMode),
                typeof(RegionMapZoomMode),
                typeof(RegionMapDisplay),
                new PropertyMetadata(RegionMapZoomMode.Galaxy, (d, _) => ((RegionMapDisplay)d).UpdateCameraZoom()));

        public RegionMapZoomMode ZoomMode
        {
            get => (RegionMapZoomMode)GetValue(ZoomModeProperty);
            set => SetValue(ZoomModeProperty, value);
        }

        public static readonly DependencyProperty IsInteractiveProperty =
            DependencyProperty.Register(
                nameof(IsInteractive),
                typeof(bool),
                typeof(RegionMapDisplay),
                new PropertyMetadata(false, (d, e) => ((RegionMapDisplay)d).UpdateInteractivity((bool)e.NewValue)));

        public bool IsInteractive
        {
            get => (bool)GetValue(IsInteractiveProperty);
            set => SetValue(IsInteractiveProperty, value);
        }

        public static readonly DependencyProperty RegionClickedCommandProperty =
            DependencyProperty.Register(
                nameof(RegionClickedCommand),
                typeof(ICommand),
                typeof(RegionMapDisplay),
                new PropertyMetadata(null));

        public ICommand? RegionClickedCommand
        {
            get => (ICommand?)GetValue(RegionClickedCommandProperty);
            set => SetValue(RegionClickedCommandProperty, value);
        }

        public RegionMapDisplay()
        {
            InitializeComponent();
            InitialiseMouseNavigation();

            Loaded += (_, _) =>
            {
                GetRegionBoundsCache();
                UpdateCameraZoom(animate: false);
                UpdateReticleScale();
            };
        }

        private void UpdateCameraZoom(bool animate = true)
        {
            switch (ZoomMode)
            {
                case RegionMapZoomMode.Sector when Boxel is { } center:
                    ZoomToBoxelSector(center.Center, viewWidthLy: 5120.0, animate: animate);
                    break;

                case RegionMapZoomMode.Region when Regions is { Count: > 0 } activeRegions:
                    ZoomToRegions(activeRegions, paddingFactor: 1.25, animate: animate);
                    break;

                default:
                    ZoomToBounds(new Rect(0, 0, 2048, 2048), paddingFactor: 1.0, animate: animate);
                    break;
            }
        }

        private void ZoomToRegions(IEnumerable<GalacticRegions> regions, double paddingFactor, bool animate)
        {
            var cache = GetRegionBoundsCache();
            Rect combinedBounds = Rect.Empty;

            foreach (var region in regions)
            {
                if (region == GalacticRegions.Unknown)
                    continue;

                if (cache.TryGetValue(region, out Rect b))
                {
                    combinedBounds = combinedBounds.IsEmpty ? b : Rect.Union(combinedBounds, b);
                }
            }

            if (combinedBounds.IsEmpty)
            {
                ZoomToBounds(new Rect(0, 0, 2048, 2048), paddingFactor: 1.0, animate: animate);
                return;
            }

            ZoomToBounds(combinedBounds, paddingFactor, animate);
        }


        private void ZoomToBoxelSector(Position center, double viewWidthLy, bool animate)
        {
            double pxX = SolPixelX + (center.X * PixelsPerLy);
            double pxY = SolPixelY - (center.Z * PixelsPerLy);
            double sizePx = viewWidthLy * PixelsPerLy;

            var sectorRect = new Rect(pxX - sizePx * 0.5, pxY - sizePx * 0.5, sizePx, sizePx);
            ZoomToBounds(sectorRect, paddingFactor: 1.0, animate: animate);
        }

        private void ZoomToBounds(Rect bounds, double paddingFactor, bool animate)
        {
            if (ZoomTransform is null || PanTransform is null)
                return;

            const double canvasSize = 2048.0;

            double targetScale = Math.Min(
                canvasSize / (bounds.Width * paddingFactor),
                canvasSize / (bounds.Height * paddingFactor));

            targetScale = Math.Clamp(targetScale, 1.0, 12.0);

            double centerX = bounds.X + bounds.Width * 0.5;
            double centerY = bounds.Y + bounds.Height * 0.5;

            double targetPanX = (canvasSize * 0.5) - (centerX * targetScale);
            double targetPanY = (canvasSize * 0.5) - (centerY * targetScale);

            double minPan = canvasSize * (1.0 - targetScale);
            targetPanX = Math.Clamp(targetPanX, minPan, 0.0);
            targetPanY = Math.Clamp(targetPanY, minPan, 0.0);

            if (!animate)
            {
                ZoomTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                ZoomTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                PanTransform.BeginAnimation(TranslateTransform.XProperty, null);
                PanTransform.BeginAnimation(TranslateTransform.YProperty, null);

                ZoomTransform.ScaleX = targetScale;
                ZoomTransform.ScaleY = targetScale;
                PanTransform.X = targetPanX;
                PanTransform.Y = targetPanY;
                return;
            }

            var duration = TimeSpan.FromMilliseconds(350);
            var easing = new CubicEase { EasingMode = EasingMode.EaseOut };

            ZoomTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(targetScale, duration) { EasingFunction = easing });
            ZoomTransform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(targetScale, duration) { EasingFunction = easing });
            PanTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(targetPanX, duration) { EasingFunction = easing });
            PanTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(targetPanY, duration) { EasingFunction = easing });
        }

        private Dictionary<GalacticRegions, Rect> GetRegionBoundsCache()
        {
            if (_regionBoundsCache is not null)
                return _regionBoundsCache;

            _regionBoundsCache = new Dictionary<GalacticRegions, Rect>();
            _regionPaths.Clear();

            foreach (var path in FindVisualChildren<Path>(MapCanvas))
            {
                if (path.Data is null)
                    continue;

                var binding = BindingOperations.GetBinding(path, Shape.FillProperty);
                if (binding?.Converter is RegionMapConverter &&
                    binding.ConverterParameter is string paramStr &&
                    int.TryParse(paramStr, out int regionIndex))
                {
                    var region = (GalacticRegions)regionIndex;
                    path.Tag = region;

                    // Use a real ToolTip object (XAML gives a plain string) so it can be closed on MouseLeave
                    if (path.ToolTip is string tipText)
                        path.ToolTip = new ToolTip { Content = tipText };
                    path.MouseLeftButtonUp += OnRegionPathClicked;
                    _regionPaths.Add(path);

                    Rect b = path.Data.Bounds;
                    if (!b.IsEmpty && b.Width > 0 && b.Height > 0)
                    {
                        _regionBoundsCache[region] = _regionBoundsCache.TryGetValue(region, out var existing)
                            ? Rect.Union(existing, b)
                            : b;
                    }
                }
            }
            UpdateInteractivity(IsInteractive);
            return _regionBoundsCache;
        }

        private void UpdateInteractivity(bool isInteractive)
        {
            // Leave IsHitTestVisible = true on the control and Paths so hover tooltips work everywhere
            foreach (var path in _regionPaths)
            {
                path.Cursor = isInteractive ? Cursors.Hand : Cursors.Arrow;
            }
        }

        private void OnRegionPathClicked(object sender, MouseButtonEventArgs e)
        {
            if (!IsInteractive || sender is not Path { Tag: GalacticRegions clickedRegion })
                return;

            e.Handled = true;

            if (RegionClickedCommand?.CanExecute(clickedRegion) == true)
            {
                RegionClickedCommand.Execute(clickedRegion);
            }
            else
            {
                Regions = [clickedRegion];
            }
        }



        private void InitialiseMouseNavigation()
        {
            MapContainer.MouseWheel += OnMapMouseWheel;
            MapContainer.MouseLeftButtonDown += OnMapMouseLeftButtonDown;
            MapContainer.MouseMove += OnMapMouseMove;
            MapContainer.MouseLeftButtonUp += OnMapMouseLeftButtonUp;

            // Keep ReticleScale in sync even during animated zoom transitions
            ZoomTransform.Changed += (_, _) =>
            {
                double scale = ZoomTransform.ScaleX;
                ReticleScale = scale > 0.001 ? 1.0 / scale : 1.0;
                ReticleStrokeThickness = 2.0 / Math.Max(scale, 0.1);
            };

            // A tooltip can stay open if the pointer leaves the control while zoomed in; close them explicitly
            MapContainer.MouseLeave += (_, _) =>
            {
                foreach (var path in _regionPaths)
                {
                    if (path.ToolTip is ToolTip { IsOpen: true } tip)
                        tip.IsOpen = false;
                }
            };
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typedChild)
                    yield return typedChild;

                foreach (var descendant in FindVisualChildren<T>(child))
                    yield return descendant;
            }
        }

        private void ClearTransformAnimations()
        {
            double currentScale = ZoomTransform.ScaleX;
            double currentPanX = PanTransform.X;
            double currentPanY = PanTransform.Y;

            ZoomTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ZoomTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            PanTransform.BeginAnimation(TranslateTransform.XProperty, null);
            PanTransform.BeginAnimation(TranslateTransform.YProperty, null);

            ZoomTransform.ScaleX = currentScale;
            ZoomTransform.ScaleY = currentScale;
            PanTransform.X = currentPanX;
            PanTransform.Y = currentPanY;
        }

        private void OnMapMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!IsInteractive)
                return;

            e.Handled = true;
            ClearTransformAnimations();

            const double canvasSize = 2048.0;
            double oldScale = ZoomTransform.ScaleX;
            double zoomFactor = e.Delta > 0 ? 1.2 : (1.0 / 1.2);
            double newScale = Math.Clamp(oldScale * zoomFactor, 1.0, 12.0);

            if (Math.Abs(newScale - oldScale) < 0.0001)
                return;

            // Cursor position in 2048x2048 canvas space (before current transform)
            Point cursorInContainer = e.GetPosition(MapContainer);
            double viewScale = MapContainer.ActualWidth / canvasSize;
            if (viewScale <= 0)
                return;

            double mouseCanvasX = cursorInContainer.X / viewScale;
            double mouseCanvasY = cursorInContainer.Y / viewScale;

            // Keep the point under the cursor stationary while zooming
            double worldX = (mouseCanvasX - PanTransform.X) / oldScale;
            double worldY = (mouseCanvasY - PanTransform.Y) / oldScale;

            double newPanX = mouseCanvasX - (worldX * newScale);
            double newPanY = mouseCanvasY - (worldY * newScale);

            double minPan = canvasSize * (1.0 - newScale);
            ZoomTransform.ScaleX = newScale;
            ZoomTransform.ScaleY = newScale;
            PanTransform.X = Math.Clamp(newPanX, minPan, 0.0);
            PanTransform.Y = Math.Clamp(newPanY, minPan, 0.0);
        }

        private void OnMapMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!IsInteractive)
                return;

            // Double-click anywhere on the map resets smoothly to full Galaxy view
            if (e.ClickCount == 2)
            {
                e.Handled = true;
                _isDragging = false;
                _hasDragged = false;

                if (ZoomMode != RegionMapZoomMode.Galaxy)
                {
                    ZoomMode = RegionMapZoomMode.Galaxy;
                }
                else
                {
                    ZoomToBounds(new Rect(0, 0, 2048, 2048), paddingFactor: 1.0, animate: true);
                }
                return;
            }

            ClearTransformAnimations();
            _isDragging = true;
            _hasDragged = false;
            _dragStartPoint = e.GetPosition(MapContainer);
            _dragStartPan = new Point(PanTransform.X, PanTransform.Y);
            MapContainer.CaptureMouse();
        }

        private void OnMapMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging || !IsInteractive)
                return;

            const double canvasSize = 2048.0;
            Point current = e.GetPosition(MapContainer);
            double dx = current.X - _dragStartPoint.X;
            double dy = current.Y - _dragStartPoint.Y;

            if (!_hasDragged && (Math.Abs(dx) > 4.0 || Math.Abs(dy) > 4.0))
            {
                _hasDragged = true;
                MapContainer.Cursor = Cursors.SizeAll;
            }

            if (!_hasDragged)
                return;

            double viewScale = MapContainer.ActualWidth / canvasSize;
            if (viewScale <= 0)
                return;

            double minPan = canvasSize * (1.0 - ZoomTransform.ScaleX);
            PanTransform.X = Math.Clamp(_dragStartPan.X + (dx / viewScale), minPan, 0.0);
            PanTransform.Y = Math.Clamp(_dragStartPan.Y + (dy / viewScale), minPan, 0.0);
        }

        private void OnMapMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging)
                return;

            _isDragging = false;
            MapContainer.ReleaseMouseCapture();
            MapContainer.Cursor = Cursors.Arrow;

            if (_hasDragged)
            {
                // Suppress region click when finishing a pan drag
                e.Handled = true;
                _hasDragged = false;
            }
        }

        private void UpdateReticleScale()
        {
            double zoomScale = ZoomTransform?.ScaleX ?? 1.0;
            double viewScale = MapContainer.ActualHeight > 0 ? MapContainer.ActualHeight / 2048.0 : 0.25;

            // Total effective scale from 2048x2048 canvas space to actual screen pixels
            double totalScale = zoomScale * viewScale;

            // Keep the 52-unit reticle at ~22 physical pixels on screen (clamp so it never gets huge or sub-pixel)
            double desiredScreenPx = 22.0;
            double desiredCanvasUnits = desiredScreenPx / Math.Max(totalScale, 0.05);

            ReticleScale = desiredCanvasUnits / 52.0;
            ReticleStrokeThickness = 1.5 / Math.Max(totalScale, 0.05);
        }
    }
}
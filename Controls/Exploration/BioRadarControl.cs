using ODCompass;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Stores;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ODEliteTracker.Controls.Exploration
{
    public sealed record BioRadarBlip(
        double Latitude,
        double Longitude,
        string SpeciesName,
        string Genus,
        bool IsCodexScan,
        bool IsActiveSpecies,
        bool IsCompleted);

    public class ODBioRadar : Control
    {
        private double _currentHeading;
        private double _currentRangeMeters = 300.0;
        private DateTime _lastFrameTime = DateTime.UtcNow;
        private Pen? _cachedRingPen;
        private readonly record struct RenderedMarker(Point ScreenPos, string Label, double DistanceMeters);
        private readonly List<RenderedMarker> _renderedMarkers = [];
        private RenderedMarker? _hoveredMarker;

        private static readonly Brush TooltipBgBrush = new SolidColorBrush(Color.FromArgb(220, 14, 18, 26));
        static ODBioRadar()
        {
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(ODBioRadar),
                new FrameworkPropertyMetadata(typeof(ODBioRadar)));

            RadarBgBrush.Freeze();
            TooCloseBrush.Freeze();
            ReadyBrush.Freeze();
            OtherBioBrush.Freeze();
            ClonalRingPen.Freeze();
            TooltipBgBrush.Freeze();
        }

        public ODBioRadar()
        {
            Loaded += (_, _) =>
            {
                _currentHeading = Heading;
                _currentRangeMeters = RadarRangeMeters;
                _lastFrameTime = DateTime.UtcNow;
                CompositionTarget.Rendering += OnRendering;
            };
            Unloaded += (_, _) => CompositionTarget.Rendering -= OnRendering;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var pos = e.GetPosition(this);

            RenderedMarker? closest = null;
            double bestDistSq = 12.0 * 12.0;

            foreach (var marker in _renderedMarkers)
            {
                double dx = marker.ScreenPos.X - pos.X;
                double dy = marker.ScreenPos.Y - pos.Y;
                double dSq = dx * dx + dy * dy;
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    closest = marker;
                }
            }

            if (_hoveredMarker != closest)
            {
                _hoveredMarker = closest;
                InvalidateVisual();
            }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoveredMarker != null)
            {
                _hoveredMarker = null;
                InvalidateVisual();
            }
        }

        #region Dependency Properties
        public Brush ForegroundBrush
        {
            get => (Brush)GetValue(ForegroundBrushProperty);
            set => SetValue(ForegroundBrushProperty, value);
        }
        public static readonly DependencyProperty ForegroundBrushProperty =
            DependencyProperty.Register(nameof(ForegroundBrush), typeof(Brush), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(Brushes.DarkOrange, FrameworkPropertyMetadataOptions.AffectsRender, OnForegroundBrushChanged));

        private static void OnForegroundBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ODBioRadar radar)
                radar._cachedRingPen = null;
        }

        public double Heading
        {
            get => (double)GetValue(HeadingProperty);
            set => SetValue(HeadingProperty, value);
        }
        public static readonly DependencyProperty HeadingProperty =
            DependencyProperty.Register(nameof(Heading), typeof(double), typeof(ODBioRadar),
                new PropertyMetadata(0.0));

        public double PlayerLatitude
        {
            get => (double)GetValue(PlayerLatitudeProperty);
            set => SetValue(PlayerLatitudeProperty, value);
        }
        public static readonly DependencyProperty PlayerLatitudeProperty =
            DependencyProperty.Register(nameof(PlayerLatitude), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double PlayerLongitude
        {
            get => (double)GetValue(PlayerLongitudeProperty);
            set => SetValue(PlayerLongitudeProperty, value);
        }
        public static readonly DependencyProperty PlayerLongitudeProperty =
            DependencyProperty.Register(nameof(PlayerLongitude), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double PlanetRadius
        {
            get => (double)GetValue(PlanetRadiusProperty);
            set => SetValue(PlanetRadiusProperty, value);
        }
        public static readonly DependencyProperty PlanetRadiusProperty =
            DependencyProperty.Register(nameof(PlanetRadius), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double ClonalRangeMeters
        {
            get => (double)GetValue(ClonalRangeMetersProperty);
            set => SetValue(ClonalRangeMetersProperty, value);
        }
        public static readonly DependencyProperty ClonalRangeMetersProperty =
            DependencyProperty.Register(nameof(ClonalRangeMeters), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool AutoZoom
        {
            get => (bool)GetValue(AutoZoomProperty);
            set => SetValue(AutoZoomProperty, value);
        }
        public static readonly DependencyProperty AutoZoomProperty =
            DependencyProperty.Register(nameof(AutoZoom), typeof(bool), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public double RadarRangeMeters
        {
            get => (double)GetValue(RadarRangeMetersProperty);
            set => SetValue(RadarRangeMetersProperty, value);
        }
        public static readonly DependencyProperty RadarRangeMetersProperty =
            DependencyProperty.Register(nameof(RadarRangeMeters), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(300.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double CompassMovementSpeed
        {
            get => (double)GetValue(CompassMovementSpeedProperty);
            set => SetValue(CompassMovementSpeedProperty, value);
        }
        public static readonly DependencyProperty CompassMovementSpeedProperty =
            DependencyProperty.Register(nameof(CompassMovementSpeed), typeof(double), typeof(ODBioRadar),
                new PropertyMetadata(0.25d));

        public IReadOnlyList<BioRadarBlip> Blips
        {
            get => (IReadOnlyList<BioRadarBlip>)GetValue(BlipsProperty);
            set => SetValue(BlipsProperty, value);
        }
        public static readonly DependencyProperty BlipsProperty =
            DependencyProperty.Register(nameof(Blips), typeof(IReadOnlyList<BioRadarBlip>), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(Array.Empty<BioRadarBlip>(), FrameworkPropertyMetadataOptions.AffectsRender));

        public double RadarBackgroundOpacity
        {
            get => (double)GetValue(RadarBackgroundOpacityProperty);
            set => SetValue(RadarBackgroundOpacityProperty, value);
        }
        public static readonly DependencyProperty RadarBackgroundOpacityProperty =
            DependencyProperty.Register(nameof(RadarBackgroundOpacity), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(0.6, FrameworkPropertyMetadataOptions.AffectsRender, OnRadarBackgroundOpacityChanged));
        public IReadOnlyList<RadarVehiclePin> VehiclePins
        {
            get => (IReadOnlyList<RadarVehiclePin>)GetValue(VehiclePinsProperty);
            set => SetValue(VehiclePinsProperty, value);
        }
        public static readonly DependencyProperty VehiclePinsProperty =
            DependencyProperty.Register(nameof(VehiclePins), typeof(IReadOnlyList<RadarVehiclePin>), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(Array.Empty<RadarVehiclePin>(), FrameworkPropertyMetadataOptions.AffectsRender));

        public bool UseImperialUnits
        {
            get => (bool)GetValue(UseImperialUnitsProperty);
            set => SetValue(UseImperialUnitsProperty, value);
        }
        public static readonly DependencyProperty UseImperialUnitsProperty =
            DependencyProperty.Register(nameof(UseImperialUnits), typeof(bool), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        #endregion
        private Brush? _cachedRadarBgBrush;
        private static readonly Brush RadarBgBrush = new SolidColorBrush(Color.FromArgb(150, 10, 14, 20));
        private static readonly Brush TooCloseBrush = new SolidColorBrush(Color.FromRgb(255, 0, 50));    // Red (too close)
        private static readonly Brush CompletedBrush = new SolidColorBrush(Color.FromRgb(0, 191, 255));    // Blue (completed)
        private static readonly Brush ReadyBrush = new SolidColorBrush(Color.FromRgb(50, 205, 50));       // Green (far enough)
        private static readonly Brush OtherBioBrush = new SolidColorBrush(Color.FromRgb(186, 85, 211));   // Purple (different bio)
        private static readonly Brush ActiveBioCodexScanBrush = new SolidColorBrush(Color.FromRgb(255, 255, 255));   // White (codex scan for active bio)
        private static readonly Pen ClonalRingPen = new(new SolidColorBrush(Color.FromArgb(130, 0, 191, 255)), 1.2)
        {
            DashStyle = DashStyles.Dash
        };

        private static void OnRadarBackgroundOpacityChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ODBioRadar radar)
                radar._cachedRadarBgBrush = null;
        }

        private static string FormatDistance(double meters, bool useImperial)
        {
            if (!useImperial)
                return meters >= 1000.0 ? $"{meters / 1000.0:F2}km" : $"{meters:F0}m";

            double feet = meters * 3.28084;
            return feet >= 5280.0 ? $"{meters / 1609.344:F2}mi" : $"{feet:F0}ft";
        }

        private Brush GetRadarBgBrush()
        {
            if (_cachedRadarBgBrush != null) return _cachedRadarBgBrush;

            byte alpha = (byte)(Math.Clamp(RadarBackgroundOpacity, 0.0, 1.0) * 255);
            var brush = new SolidColorBrush(Color.FromArgb(alpha, 10, 14, 20));
            brush.Freeze();
            _cachedRadarBgBrush = brush;
            return _cachedRadarBgBrush;
        }

        private Pen GetRingPen()
        {
            if (_cachedRingPen != null) return _cachedRingPen;

            var brush = ForegroundBrush.Clone();
            brush.Opacity = 0.45;
            if (brush.CanFreeze) brush.Freeze();

            _cachedRingPen = new Pen(brush, 1.0);
            if (_cachedRingPen.CanFreeze) _cachedRingPen.Freeze();
            return _cachedRingPen;
        }

        private double ComputeTargetRangeMeters()
        {
            if (!AutoZoom)
                return RadarRangeMeters;

            double target = ClonalRangeMeters > 0 ? ClonalRangeMeters * 1.6 : 300.0;

            if (Blips != null && PlanetRadius > 0)
            {
                double maxActiveDist = 0;
                double maxAnyDist = 0;
                bool hasActive = false;

                foreach (var blip in Blips)
                {
                    double dist = CompassMath.CalculateDistance(
                        PlayerLatitude, PlayerLongitude, blip.Latitude, blip.Longitude, PlanetRadius);

                    if (dist > maxAnyDist && dist <= 5000.0)
                        maxAnyDist = dist;

                    if (blip.IsActiveSpecies && !blip.IsCompleted)
                    {
                        hasActive = true;
                        if (dist > maxActiveDist && dist <= 5000.0)
                            maxActiveDist = dist;
                    }
                }

                if (hasActive)
                    target = Math.Max(target, maxActiveDist * 1.15);
                else if (maxAnyDist > 0)
                    target = Math.Max(150.0, maxAnyDist * 1.2);
            }

            return Math.Clamp(target, 75.0, 5000.0);
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            if (!IsVisible) return;

            var now = DateTime.UtcNow;
            double elapsedMs = Math.Min((now - _lastFrameTime).TotalMilliseconds, 100.0);
            _lastFrameTime = now;

            bool needsRender = false;

            double targetHeading = CompassMath.NormaliseDegrees(Heading);
            double diff = CompassMath.CalculateDifferenceBetweenAngles(_currentHeading, targetHeading);
            if (Math.Abs(diff) > 0.1)
            {
                double step = CompassMovementSpeed * elapsedMs;
                _currentHeading = Math.Abs(diff) <= step
                    ? targetHeading
                    : CompassMath.NormaliseDegrees(_currentHeading + Math.Sign(diff) * step);
                needsRender = true;
            }

            double targetRange = ComputeTargetRangeMeters();
            if (Math.Abs(_currentRangeMeters - targetRange) > 0.5)
            {
                double alpha = Math.Clamp(elapsedMs / 150.0, 0.05, 1.0);
                _currentRangeMeters += (targetRange - _currentRangeMeters) * alpha;
                if (AutoZoom)
                    SetCurrentValue(RadarRangeMetersProperty, Math.Round(_currentRangeMeters));
                needsRender = true;
            }

            if (needsRender)
                InvalidateVisual();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if (AutoZoom)
                SetCurrentValue(AutoZoomProperty, false);

            double factor = e.Delta > 0 ? 0.8 : 1.25;
            double next = Math.Clamp(RadarRangeMeters * factor, 50.0, 5000.0);
            SetCurrentValue(RadarRangeMetersProperty, next);
            _currentRangeMeters = next;
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            _renderedMarkers.Clear();
            double size = Math.Min(ActualWidth, ActualHeight);
            if (size <= 16 || PlanetRadius <= 0 || _currentRangeMeters <= 0)
                return;

            double cx = ActualWidth / 2.0;
            double cy = ActualHeight / 2.0;
            double maxR = (size / 2.0) - 14.0;
            var center = new Point(cx, cy);
            var ringPen = GetRingPen();

            // Background & range rings
            dc.DrawEllipse(GetRadarBgBrush(), ringPen, center, maxR, maxR);
            dc.DrawEllipse(null, ringPen, center, maxR * 0.66, maxR * 0.66);
            dc.DrawEllipse(null, ringPen, center, maxR * 0.33, maxR * 0.33);
            dc.DrawLine(ringPen, center, new Point(cx, cy - maxR));

            // Rotating N / E / S / W cardinal markers around outer rim
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var typeface = new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            (string Label, double Deg)[] cardinals = [("N", 0), ("E", 90), ("S", 180), ("W", 270)];

            foreach (var (label, deg) in cardinals)
            {
                double rad = (deg - _currentHeading) * (Math.PI / 180.0);
                double tx = cx + (maxR + 8) * Math.Sin(rad);
                double ty = cy - (maxR + 8) * Math.Cos(rad);
                var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 15, ForegroundBrush, dpi);
                dc.DrawText(ft, new Point(tx - ft.Width / 2.0, ty - ft.Height / 2.0));
            }

            double clonalPx = (ClonalRangeMeters / _currentRangeMeters) * maxR;

            // Do not draw blips or vehicle pins until Status.json has provided real player coordinates
            if (Math.Abs(PlayerLatitude) <= 0.001 && Math.Abs(PlayerLongitude) <= 0.001)
                return;

            if (Blips != null)
            {
                foreach (var blip in Blips)
                {
                    double dist = CompassMath.CalculateDistance(PlayerLatitude, PlayerLongitude, blip.Latitude, blip.Longitude, PlanetRadius);
                    double bearing = CompassMath.CalculateHeading(PlayerLatitude, PlayerLongitude, blip.Latitude, blip.Longitude);
                    double relRad = (bearing - _currentHeading) * (Math.PI / 180.0);

                    bool clamped = dist > _currentRangeMeters;
                    double rPx = Math.Min(dist / _currentRangeMeters, 1.0) * maxR;
                    var pt = new Point(cx + rPx * Math.Sin(relRad), cy - rPx * Math.Cos(relRad));

                    string tooltipLabel = blip.IsCodexScan
                        ? Loc.Format($"{blip.Genus} {blip.SpeciesName} (Codex sighting)")
                        : $"{blip.Genus} {blip.SpeciesName}";
                    _renderedMarkers.Add(new RenderedMarker(pt, tooltipLabel, dist));

                    Brush fill = GetBlipBrush(blip, dist);

                    if (!blip.IsCodexScan && blip.IsActiveSpecies && !blip.IsCompleted && clonalPx > 4 && clonalPx < maxR * 2)
                    {
                        dc.DrawEllipse(null, ClonalRingPen, pt, clonalPx, clonalPx);
                    }

                    if (blip.IsCodexScan)
                    {
                        // Render Codex sightings as a hollow/soft-ring marker to indicate approximate scan area
                        double codexR = clamped ? 4.0 : Math.Clamp((50.0 / _currentRangeMeters) * maxR, 5.5, 14.0);
                        dc.DrawEllipse(null, ringPen, pt, codexR, codexR);
                        dc.DrawEllipse(fill, null, pt, 2.0, 2.0);
                    }
                    else
                    {
                        double dotR = clamped ? 3.5 : 5.0;
                        dc.DrawEllipse(fill, null, pt, dotR, dotR);
                    }
                }
            }

            if (VehiclePins != null && PlanetRadius > 0)
            {
                var vehiclePen = new Pen(ForegroundBrush, 1.5);
                if (vehiclePen.CanFreeze) vehiclePen.Freeze();

                Point? prevPinPos = null;

                foreach (var pin in VehiclePins)
                {
                    double dist = MathsHelpers.DistanceBetweenLongLats(
                        pin.Latitude, pin.Longitude, PlayerLatitude, PlayerLongitude, PlanetRadius);
                    double bearing = MathsHelpers.CalculateHeading(PlayerLatitude, PlayerLongitude, pin.Latitude, pin.Longitude);
                    double relRad = (bearing - _currentHeading) * (Math.PI / 180.0);

                    double rPx = Math.Min(dist / _currentRangeMeters, 1.0) * maxR;
                    double vx = cx + rPx * Math.Sin(relRad);
                    double vy = cy - rPx * Math.Cos(relRad);

                    _renderedMarkers.Add(new RenderedMarker(new Point(vx, vy), pin.Label, dist));

                    var diamond = new StreamGeometry();
                    using (var dCtx = diamond.Open())
                    {
                        dCtx.BeginFigure(new Point(vx, vy - 5.5), true, true);
                        dCtx.LineTo(new Point(vx + 5.5, vy), true, false);
                        dCtx.LineTo(new Point(vx, vy + 5.5), true, false);
                        dCtx.LineTo(new Point(vx - 5.5, vy), true, false);
                    }
                    diamond.Freeze();
                    dc.DrawGeometry(GetRadarBgBrush(), vehiclePen, diamond);

                    var tag = new FormattedText(
                        pin.Label,
                        CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        9.5,
                        ForegroundBrush,
                        dpi);

                    // If this pin is within 25px of the previous pin, place its label above the diamond
                    bool placeAbove = prevPinPos is { } prev && (new Point(vx, vy) - prev).Length < 25.0;
                    double labelY = placeAbove ? vy - 6.5 - tag.Height : vy + 6.5;

                    dc.DrawText(tag, new Point(vx - tag.Width / 2.0, labelY));
                    prevPinPos = new Point(vx, vy);
                }
            }
            // Center player chevron
            var chevron = new StreamGeometry();
            using (var ctx = chevron.Open())
            {
                ctx.BeginFigure(new Point(cx, cy - 7), true, true);
                ctx.LineTo(new Point(cx + 5, cy + 5), true, false);
                ctx.LineTo(new Point(cx, cy + 2), true, false);
                ctx.LineTo(new Point(cx - 5, cy + 5), true, false);
            }
            chevron.Freeze();
            dc.DrawGeometry(ForegroundBrush, null, chevron);

            // Zoom scale label
            var zoomText = new FormattedText(FormatDistance(
                _currentRangeMeters,
                UseImperialUnits), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 15, ForegroundBrush, dpi);
            dc.DrawText(zoomText, new Point(cx - zoomText.Width / 2.0, cy + maxR - zoomText.Height - 4));

            if (_hoveredMarker is { } hovered)
            {
                string text = $"{hovered.Label} ({FormatDistance(hovered.DistanceMeters, UseImperialUnits)})";

                var tipText = new FormattedText(
                    text,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    14,
                    Brushes.White,
                    dpi);

                double pad = 5.0;
                double boxW = tipText.Width + pad * 2;
                double boxH = tipText.Height + pad * 2;
                double boxX = Math.Clamp(hovered.ScreenPos.X - boxW / 2.0, 4, ActualWidth - boxW - 4);
                double boxY = Math.Max(4, hovered.ScreenPos.Y - boxH - 10);

                dc.DrawRoundedRectangle(TooltipBgBrush, ringPen, new Rect(boxX, boxY, boxW, boxH), 4, 4);
                dc.DrawText(tipText, new Point(boxX + pad, boxY + pad));
            }
        }

        private Brush GetBlipBrush(BioRadarBlip blip, double dist)
        {
            if (!blip.IsActiveSpecies && !blip.IsCompleted)
                return OtherBioBrush;

            if (blip.IsActiveSpecies && blip.IsCodexScan)
                return ActiveBioCodexScanBrush;

            if (blip.IsCompleted)
                return CompletedBrush;

            return dist < ClonalRangeMeters ? TooCloseBrush : ReadyBrush;
        }
    }
}
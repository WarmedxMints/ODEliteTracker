using ODCompass;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Stores;
using ODMVVM.Helpers.Mining;
using System.Diagnostics;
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
        // Degrees, about 20 km on a small planet. Further than this between updates and it isn't travel worth showing
        private const double LongestMove = 1;

        private readonly HeadingSmoother _heading = new();
        private readonly PositionSmoother _position = new();
        private bool _positionChanged;
        private double _currentRangeMeters = 300.0;
        private double _shownAt;
        private double _lastFrame;
        private TimeSpan _lastRenderingTime;
        private bool _rendering;
        private Point? _mousePosition;
        private Pen? _cachedRingPen;
        private readonly Dictionary<(string Text, double Size), FormattedText> _texts = [];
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
            AtLimitBrush.Freeze();
            OtherBioBrush.Freeze();
            ClonalRingPen.Freeze();
            TooltipBgBrush.Freeze();
        }

        public ODBioRadar()
        {
            IsVisibleChanged += OnIsVisibleChanged;
            Unloaded += (_, _) => StopRendering();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mousePosition = e.GetPosition(this);

            if (_hoveredMarker != GetClosestMarker())
                InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _mousePosition = null;

            if (_hoveredMarker != null)
                InvalidateVisual();
        }

        private RenderedMarker? GetClosestMarker()
        {
            if (_mousePosition is not { } pos)
                return null;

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

            return closest;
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
                new PropertyMetadata(0.0, OnHeadingChanged));

        private static void OnHeadingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((ODBioRadar)d).TurnTo((double)e.NewValue);

        // Latitude and longitude arrive one after the other, so they are used together on the next frame
        private static void OnPositionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var radar = (ODBioRadar)d;
            radar._positionChanged = true;
            radar.StartRendering();
        }

        private static void OnRangeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((ODBioRadar)d).StartRendering();

        public double PlayerLatitude
        {
            get => (double)GetValue(PlayerLatitudeProperty);
            set => SetValue(PlayerLatitudeProperty, value);
        }
        public static readonly DependencyProperty PlayerLatitudeProperty =
            DependencyProperty.Register(nameof(PlayerLatitude), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnPositionChanged));

        public double PlayerLongitude
        {
            get => (double)GetValue(PlayerLongitudeProperty);
            set => SetValue(PlayerLongitudeProperty, value);
        }
        public static readonly DependencyProperty PlayerLongitudeProperty =
            DependencyProperty.Register(nameof(PlayerLongitude), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnPositionChanged));

        public double PlanetRadius
        {
            get => (double)GetValue(PlanetRadiusProperty);
            set => SetValue(PlanetRadiusProperty, value);
        }
        public static readonly DependencyProperty PlanetRadiusProperty =
            DependencyProperty.Register(nameof(PlanetRadius), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnRangeChanged));

        public double ClonalRangeMeters
        {
            get => (double)GetValue(ClonalRangeMetersProperty);
            set => SetValue(ClonalRangeMetersProperty, value);
        }
        public static readonly DependencyProperty ClonalRangeMetersProperty =
            DependencyProperty.Register(nameof(ClonalRangeMeters), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnRangeChanged));

        public bool AutoZoom
        {
            get => (bool)GetValue(AutoZoomProperty);
            set => SetValue(AutoZoomProperty, value);
        }
        public static readonly DependencyProperty AutoZoomProperty =
            DependencyProperty.Register(nameof(AutoZoom), typeof(bool), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender, OnRangeChanged));

        public double RadarRangeMeters
        {
            get => (double)GetValue(RadarRangeMetersProperty);
            set => SetValue(RadarRangeMetersProperty, value);
        }
        public static readonly DependencyProperty RadarRangeMetersProperty =
            DependencyProperty.Register(nameof(RadarRangeMeters), typeof(double), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(300.0, FrameworkPropertyMetadataOptions.AffectsRender, OnRangeChanged));

        public IReadOnlyList<BioRadarBlip> Blips
        {
            get => (IReadOnlyList<BioRadarBlip>)GetValue(BlipsProperty);
            set => SetValue(BlipsProperty, value);
        }
        public static readonly DependencyProperty BlipsProperty =
            DependencyProperty.Register(nameof(Blips), typeof(IReadOnlyList<BioRadarBlip>), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(Array.Empty<BioRadarBlip>(), FrameworkPropertyMetadataOptions.AffectsRender, OnRangeChanged));

        /// <summary>The number of the first rig of the Rhino being driven. Those of others are only shown to keep away from.</summary>
        public int FirstRig
        {
            get => (int)GetValue(FirstRigProperty);
            set => SetValue(FirstRigProperty, value);
        }
        public static readonly DependencyProperty FirstRigProperty =
            DependencyProperty.Register(nameof(FirstRig), typeof(int), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsRender, OnRangeChanged));

        private bool IsOwn(Rig rig) => rig.Number >= FirstRig && rig.Number < FirstRig + RigField.MostRigs;

        /// <summary>Shown over the top of the radar, or empty for none.</summary>
        public string Warning
        {
            get => (string)GetValue(WarningProperty);
            set => SetValue(WarningProperty, value);
        }
        public static readonly DependencyProperty WarningProperty =
            DependencyProperty.Register(nameof(Warning), typeof(string), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>How high the ship is and what to do about it, for the Rhino radar. Empty for nothing.</summary>
        public string DropHeight
        {
            get => (string)GetValue(DropHeightProperty);
            set => SetValue(DropHeightProperty, value);
        }
        public static readonly DependencyProperty DropHeightProperty =
            DependencyProperty.Register(nameof(DropHeight), typeof(string), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool CanDrop
        {
            get => (bool)GetValue(CanDropProperty);
            set => SetValue(CanDropProperty, value);
        }
        public static readonly DependencyProperty CanDropProperty =
            DependencyProperty.Register(nameof(CanDrop), typeof(bool), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>The rigs of every Rhino, for the Rhino radar. Null for the bio radar.</summary>
        public IReadOnlyList<Rig>? Rigs
        {
            get => (IReadOnlyList<Rig>?)GetValue(RigsProperty);
            set => SetValue(RigsProperty, value);
        }
        public static readonly DependencyProperty RigsProperty =
            DependencyProperty.Register(nameof(Rigs), typeof(IReadOnlyList<Rig>), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnRangeChanged));

        /// <summary>From a saved map, where rigs should go.</summary>
        public IReadOnlyList<Rig>? Spots
        {
            get => (IReadOnlyList<Rig>?)GetValue(SpotsProperty);
            set => SetValue(SpotsProperty, value);
        }
        public static readonly DependencyProperty SpotsProperty =
            DependencyProperty.Register(nameof(Spots), typeof(IReadOnlyList<Rig>), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnRangeChanged));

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

        /// <summary>To have degrees around it, and not N, E, S and W.</summary>
        public bool ShowDegrees
        {
            get => (bool)GetValue(ShowDegreesProperty);
            set => SetValue(ShowDegreesProperty, value);
        }
        public static readonly DependencyProperty ShowDegreesProperty =
            DependencyProperty.Register(nameof(ShowDegrees), typeof(bool), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>Off when not in the Rhino, as then there is no next rig to show, or to be too close.</summary>
        public bool CanDeployRig
        {
            get => (bool)GetValue(CanDeployRigProperty);
            set => SetValue(CanDeployRigProperty, value);
        }
        public static readonly DependencyProperty CanDeployRigProperty =
            DependencyProperty.Register(nameof(CanDeployRig), typeof(bool), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool UseImperialUnits
        {
            get => (bool)GetValue(UseImperialUnitsProperty);
            set => SetValue(UseImperialUnitsProperty, value);
        }
        public static readonly DependencyProperty UseImperialUnitsProperty =
            DependencyProperty.Register(nameof(UseImperialUnits), typeof(bool), typeof(ODBioRadar),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        #endregion
        private static readonly string[] Degrees = ["0", "90", "180", "270"];
        private Brush? _cachedRadarBgBrush;
        private static readonly Brush RadarBgBrush = new SolidColorBrush(Color.FromArgb(150, 10, 14, 20));
        private static readonly Brush TooCloseBrush = new SolidColorBrush(Color.FromRgb(255, 0, 50));    // Red (too close)
        private static readonly Brush CompletedBrush = new SolidColorBrush(Color.FromRgb(0, 191, 255));    // Blue (completed)
        private static readonly Brush ReadyBrush = new SolidColorBrush(Color.FromRgb(50, 205, 50));       // Green (far enough)
        private static readonly Brush AtLimitBrush = new SolidColorBrush(Color.FromRgb(255, 215, 0));      // Amber (may be far enough). Yellower than the orange of the OD theme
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

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);

            if (e.Property == ForegroundBrushProperty || e.Property == FontFamilyProperty)
            {
                _texts.Clear();
                InvalidateVisual();
            }
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            _texts.Clear();
            InvalidateVisual();
        }

        // Making these is slow, and most are the same every frame
        private FormattedText GetText(string text, double size)
        {
            if (_texts.TryGetValue((text, size), out var made))
                return made;

            // The range and distances keep changing
            if (_texts.Count > 100)
                _texts.Clear();

            var typeface = new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            made = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, ForegroundBrush,
                                     VisualTreeHelper.GetDpi(this).PixelsPerDip);
            _texts[(text, size)] = made;
            return made;
        }

        public static string FormatDistance(double meters, bool useImperial)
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

            if (Rigs != null)
            {
                var furthest = Rigs.Where(IsOwn).Concat(Spots ?? []).Select(DistanceShown).Where(x => x <= 5000).DefaultIfEmpty().Max();
                return Math.Clamp(furthest * 1.2, RigField.Range * 1.5, 5000);
            }

            double target = ClonalRangeMeters > 0 ? ClonalRangeMeters * 1.6 : 300.0;

            if (Blips != null && PlanetRadius > 0)
            {
                double maxActiveDist = 0;
                double maxAnyDist = 0;
                bool hasActive = false;

                foreach (var blip in Blips)
                {
                    double dist = CompassMath.CalculateDistance(
                        _position.Latitude, _position.Longitude, blip.Latitude, blip.Longitude, PlanetRadius);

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

        #region Movement
        private static double Now => Stopwatch.GetTimestamp() * 1000d / Stopwatch.Frequency;

        // The first readings often arrive just after being shown, and shouldn't be moved to from the old ones
        private bool GoStraightThere(double now) => !IsVisible || now - _shownAt < 250;

        private void TurnTo(double heading)
        {
            if (GoStraightThere(Now))
            {
                _heading.Jump(heading);
                InvalidateVisual();
                return;
            }

            _heading.TurnTo(heading, Now);
            StartRendering();
        }

        private void MoveToPlayer(double now)
        {
            _positionChanged = false;

            var isTravel = HasPosition(_position.Latitude, _position.Longitude)
                           && HasPosition(PlayerLatitude, PlayerLongitude)
                           && Math.Abs(PlayerLatitude - _position.Latitude) < LongestMove
                           && Math.Abs(CompassMath.CalculateDifferenceBetweenAngles(_position.Longitude, PlayerLongitude)) < LongestMove;

            if (GoStraightThere(now) || !isTravel)
                _position.Jump(PlayerLatitude, PlayerLongitude);
            else
                _position.MoveTo(PlayerLatitude, PlayerLongitude, now);
        }

        private static bool HasPosition(double latitude, double longitude) => Math.Abs(latitude) > 0.001 || Math.Abs(longitude) > 0.001;

        private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            StopRendering();

            if (!IsVisible)
                return;

            _shownAt = Now;
            _heading.Jump(Heading);
            _position.Jump(PlayerLatitude, PlayerLongitude);
            _currentRangeMeters = ComputeTargetRangeMeters();
            StartRendering();
            InvalidateVisual();
        }

        // The event is static and would keep the control in memory, so it is only used while something is moving
        private void StartRendering()
        {
            if (_rendering || !IsVisible)
                return;

            _rendering = true;
            _lastFrame = Now;
            CompositionTarget.Rendering += OnRendering;
        }

        private void StopRendering()
        {
            if (!_rendering)
                return;

            _rendering = false;
            CompositionTarget.Rendering -= OnRendering;
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            // It can be raised more than once for a frame
            if (e is RenderingEventArgs args)
            {
                if (args.RenderingTime == _lastRenderingTime)
                    return;

                _lastRenderingTime = args.RenderingTime;
            }

            var now = Now;
            var elapsed = now - _lastFrame;
            _lastFrame = now;

            if (_positionChanged)
                MoveToPlayer(now);

            // All three have to run
            var changed = _heading.Update(now) | _position.Update(now) | UpdateRange(elapsed);

            if (changed)
                InvalidateVisual();

            if (!changed && !_heading.IsMoving && !_position.IsMoving)
                StopRendering();
        }

        private bool UpdateRange(double elapsed)
        {
            var target = ComputeTargetRangeMeters();

            if (_currentRangeMeters == target)
                return false;

            _currentRangeMeters += (target - _currentRangeMeters) * (1 - Math.Exp(-elapsed / 150));

            if (Math.Abs(_currentRangeMeters - target) > 0.5)
                return true;

            _currentRangeMeters = target;

            // Only when it gets there, as this is also the saved setting
            if (AutoZoom)
                SetCurrentValue(RadarRangeMetersProperty, Math.Round(target));

            return true;
        }
        #endregion

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if (AutoZoom)
                SetCurrentValue(AutoZoomProperty, false);

            double factor = e.Delta > 0 ? 0.8 : 1.25;
            double next = Math.Clamp(_currentRangeMeters * factor, 50.0, 5000.0);
            SetCurrentValue(RadarRangeMetersProperty, next);
            _currentRangeMeters = next;
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            _renderedMarkers.Clear();
            _hoveredMarker = null;

            // Can be drawn before the next frame gets to it
            if (_positionChanged)
                MoveToPlayer(Now);

            double size = Math.Min(ActualWidth, ActualHeight);
            if (size <= 16 || PlanetRadius <= 0 || _currentRangeMeters <= 0)
                return;

            double cx = ActualWidth / 2.0;
            double cy = ActualHeight / 2.0;
            // Room for what is around it, and the numbers are wider
            double edge = ShowDegrees ? 22 : 14;
            double maxR = (size / 2.0) - edge;
            var center = new Point(cx, cy);
            var ringPen = GetRingPen();

            // Background & range rings
            dc.DrawEllipse(GetRadarBgBrush(), ringPen, center, maxR, maxR);
            dc.DrawEllipse(null, ringPen, center, maxR * 0.66, maxR * 0.66);
            dc.DrawEllipse(null, ringPen, center, maxR * 0.33, maxR * 0.33);
            dc.DrawLine(ringPen, center, new Point(cx, cy - maxR));

            // Rotating N / E / S / W cardinal markers around outer rim, or the degrees as the game has them
            var cardinals = ShowDegrees ? Degrees : Loc.Get("N|E|S|W").Split('|');
            double rim = maxR + (ShowDegrees ? 11 : 8);

            for (var i = 0; i < cardinals.Length; i++)
            {
                double rad = (i * 90 - _heading.Current) * (Math.PI / 180.0);
                double tx = cx + rim * Math.Sin(rad);
                double ty = cy - rim * Math.Cos(rad);
                var ft = GetText(cardinals[i], ShowDegrees ? 13 : 15);
                dc.DrawText(ft, new Point(tx - ft.Width / 2.0, ty - ft.Height / 2.0));
            }

            double clonalPx = (ClonalRangeMeters / _currentRangeMeters) * maxR;

            // Do not draw blips or vehicle pins until Status.json has provided real player coordinates
            if (!HasPosition(PlayerLatitude, PlayerLongitude))
                return;

            if (Spots is { Count: > 0 } spots)
                DrawSpots(dc, spots, center, maxR);

            if (Rigs is { } rigs)
                DrawRigs(dc, rigs, center, maxR);

            if (Blips != null)
            {
                foreach (var blip in Blips)
                {
                    // The colour and distance use where we really are, which is slightly ahead of what is drawn
                    double dist = CompassMath.CalculateDistance(PlayerLatitude, PlayerLongitude, blip.Latitude, blip.Longitude, PlanetRadius);
                    double shownDist = CompassMath.CalculateDistance(_position.Latitude, _position.Longitude, blip.Latitude, blip.Longitude, PlanetRadius);
                    double bearing = CompassMath.CalculateHeading(_position.Latitude, _position.Longitude, blip.Latitude, blip.Longitude);
                    double relRad = (bearing - _heading.Current) * (Math.PI / 180.0);

                    bool clamped = shownDist > _currentRangeMeters;
                    double rPx = Math.Min(shownDist / _currentRangeMeters, 1.0) * maxR;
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
                    double shownDist = MathsHelpers.DistanceBetweenLongLats(
                        pin.Latitude, pin.Longitude, _position.Latitude, _position.Longitude, PlanetRadius);
                    double bearing = MathsHelpers.CalculateHeading(_position.Latitude, _position.Longitude, pin.Latitude, pin.Longitude);
                    double relRad = (bearing - _heading.Current) * (Math.PI / 180.0);

                    double rPx = Math.Min(shownDist / _currentRangeMeters, 1.0) * maxR;
                    double vx = cx + rPx * Math.Sin(relRad);
                    double vy = cy - rPx * Math.Cos(relRad);

                    _renderedMarkers.Add(new RenderedMarker(new Point(vx, vy), pin.Label, dist));

                    if (pin.IsLandingSite)
                    {
                        // A ring with a cross in it
                        dc.DrawEllipse(GetRadarBgBrush(), vehiclePen, new Point(vx, vy), 7, 7);
                        dc.DrawLine(vehiclePen, new Point(vx - 3.5, vy), new Point(vx + 3.5, vy));
                        dc.DrawLine(vehiclePen, new Point(vx, vy - 3.5), new Point(vx, vy + 3.5));
                    }

                    var diamond = new StreamGeometry();
                    using (var dCtx = diamond.Open())
                    {
                        dCtx.BeginFigure(new Point(vx, vy - 5.5), true, true);
                        dCtx.LineTo(new Point(vx + 5.5, vy), true, false);
                        dCtx.LineTo(new Point(vx, vy + 5.5), true, false);
                        dCtx.LineTo(new Point(vx - 5.5, vy), true, false);
                    }
                    diamond.Freeze();
                    if (!pin.IsLandingSite)
                        dc.DrawGeometry(GetRadarBgBrush(), vehiclePen, diamond);

                    var tag = GetText(pin.Label, 9.5);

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
            var zoomText = GetText(FormatDistance(_currentRangeMeters, UseImperialUnits), 15);
            dc.DrawText(zoomText, Rigs != null ? GetCorner(zoomText, center, maxR, 1, 1) : new Point(cx - zoomText.Width / 2.0, cy + maxR - zoomText.Height - 4));

            if (!string.IsNullOrEmpty(Warning))
                DrawBox(dc, center, maxR, Warning, TooCloseBrush, TooCloseRigPen, -0.55);
            if (!string.IsNullOrEmpty(DropHeight))
                DrawBox(dc, center, maxR, DropHeight, CanDrop ? ReadyBrush : ForegroundBrush, CanDrop ? ReadyRigPen : GetRingPen(), 0.55);

            // Looked for again each time, as it moves under the mouse
            _hoveredMarker = GetClosestMarker();

            if (_hoveredMarker is { } hovered)
            {
                string text = $"{hovered.Label} ({FormatDistance(hovered.DistanceMeters, UseImperialUnits)})";

                var tipText = new FormattedText(
                    text,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                    14,
                    Brushes.White,
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);

                double pad = 5.0;
                double boxW = tipText.Width + pad * 2;
                double boxH = tipText.Height + pad * 2;
                double boxX = Math.Clamp(hovered.ScreenPos.X - boxW / 2.0, 4, Math.Max(4, ActualWidth - boxW - 4));
                double boxY = Math.Max(4, hovered.ScreenPos.Y - boxH - 10);

                dc.DrawRoundedRectangle(TooltipBgBrush, ringPen, new Rect(boxX, boxY, boxW, boxH), 4, 4);
                dc.DrawText(tipText, new Point(boxX + pad, boxY + pad));
            }
        }

        /// <param name="down">How far from the middle to the edge. Less than 0 for up.</param>
        private void DrawBox(DrawingContext dc, Point center, double maxR, string words, Brush brush, Pen pen, double down)
        {
            var text = new FormattedText(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                         new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Math.Clamp(maxR * 0.14, 12, 16),
                                         brush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
            {
                // As wide as the ring is there. Warnings go at the top, as the rigs are behind when driving away
                MaxTextWidth = maxR * 1.3,
                TextAlignment = TextAlignment.Center
            };
            const double pad = 6;
            var top = center.Y + maxR * down - text.Height / 2;
            dc.DrawRoundedRectangle(TooltipBgBrush, pen, new Rect(center.X - text.Width / 2 - pad, top - pad, text.Width + pad * 2, text.Height + pad * 2), 4, 4);
            dc.DrawText(text, new Point(center.X - text.MaxTextWidth / 2, top));
        }

        private double DistanceShown(Rig rig)
            => CompassMath.CalculateDistance(_position.Latitude, _position.Longitude, rig.Latitude, rig.Longitude, PlanetRadius);

        /// <summary>Those that don't have a rig yet, and how far the next would land from the nearest.</summary>
        private void DrawSpots(DrawingContext dc, IReadOnlyList<Rig> spots, Point center, double maxR)
        {
            var scale = maxR / _currentRangeMeters;
            var (landingLatitude, landingLongitude) = RigField.GetLanding(PlayerLatitude, PlayerLongitude, Heading, PlanetRadius);
            var landing = new Rig(0, landingLatitude, landingLongitude);
            Rig? nearest = null;
            var distance = double.MaxValue;

            foreach (var spot in spots)
            {
                if (Rigs?.Any(x => RigField.Distance(x, spot, PlanetRadius) < TakenSpot) == true)
                    continue;

                var from = RigField.Distance(landing, spot, PlanetRadius);
                if (from < distance)
                    (nearest, distance) = (spot, from);

                var angle = (CompassMath.CalculateHeading(_position.Latitude, _position.Longitude, spot.Latitude, spot.Longitude) - _heading.Current) * (Math.PI / 180.0);
                var r = Math.Min(DistanceShown(spot) * scale, maxR);
                var at = new Point(center.X + r * Math.Sin(angle), center.Y - r * Math.Cos(angle));
                var pen = new Pen(from <= OnSpot ? ReadyBrush : ForegroundBrush, 1.5) { DashStyle = SpotDashes };
                dc.DrawEllipse(GetRadarBgBrush(), pen, at, 10, 10);
                var number = GetText(spot.Number.ToString(), 13);
                dc.DrawText(number, new Point(at.X - number.Width / 2, at.Y - number.Height / 2));
            }

            if (nearest == null)
                return;

            var text = new FormattedText($"{nearest.Number}: {FormatDistance(distance, UseImperialUnits)}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                         new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 18,
                                         distance <= OnSpot ? ReadyBrush : ForegroundBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, GetCorner(text, center, maxR, 1, -1));
        }

        /// <summary>In metres. A rig this close to a spot is taken to be the one for it.</summary>
        private const double TakenSpot = 20;
        /// <summary>In metres. About as well as the game's positions allow.</summary>
        private const double OnSpot = 2;
        private static readonly DashStyle SpotDashes = new([2, 2], 0);

        /// <summary>A circle around each rig, and where the next would land, which has to be outside of them all.</summary>
        private void DrawRigs(DrawingContext dc, IReadOnlyList<Rig> rigs, Point center, double maxR)
        {
            var scale = maxR / _currentRangeMeters;
            var nearest = double.MaxValue;
            var (landingLatitude, landingLongitude) = CanDeployRig ? RigField.GetLanding(PlayerLatitude, PlayerLongitude, Heading, PlanetRadius) : (PlayerLatitude, PlayerLongitude);
            T Pick<T>(double distance, T tooClose, T atLimit, T ready)
                => !CanDeployRig || distance >= RigField.Range ? ready : distance >= RigField.Limit ? atLimit : tooClose;

            dc.PushClip(new EllipseGeometry(center, maxR, maxR));
            var points = new List<(Rig Rig, Point At, bool IsClamped, double Distance)>();
            foreach (var rig in rigs)
            {
                var distance = CompassMath.CalculateDistance(landingLatitude, landingLongitude, rig.Latitude, rig.Longitude, PlanetRadius);
                nearest = Math.Min(nearest, distance);

                var shown = DistanceShown(rig);
                var angle = (CompassMath.CalculateHeading(_position.Latitude, _position.Longitude, rig.Latitude, rig.Longitude) - _heading.Current) * (Math.PI / 180.0);
                var r = Math.Min(shown * scale, maxR);
                var at = new Point(center.X + r * Math.Sin(angle), center.Y - r * Math.Cos(angle));
                points.Add((rig, at, shown > _currentRangeMeters, distance));

                if (shown <= _currentRangeMeters)
                    dc.DrawEllipse(null, Pick(distance, TooClosePen, AtLimitPen, IsOwn(rig) ? ReadyPen : OthersPen), at, RigField.Range * scale, RigField.Range * scale);
            }
            dc.Pop();

            foreach (var (rig, at, isClamped, distance) in points)
            {
                // Another Rhino can be at the next mining location, so it is enough to show which way
                if (isClamped && !IsOwn(rig))
                {
                    dc.DrawEllipse(CompletedBrush, null, at, 4, 4);
                    continue;
                }

                var size = isClamped ? 8 : 10;
                dc.DrawEllipse(GetRadarBgBrush(), !IsOwn(rig) ? OthersRigPen : Pick(distance, TooCloseRigPen, AtLimitRigPen, ReadyRigPen), at, size, size);
                var number = GetText(rig.Number.ToString(), isClamped ? 10 : 13);
                dc.DrawText(number, new Point(at.X - number.Width / 2, at.Y - number.Height / 2));
            }

            if (CanDeployRig)
                dc.DrawEllipse(null, rigs.Count == 0 ? GetRingPen() : Pick(nearest, TooCloseRigPen, AtLimitRigPen, ReadyRigPen),
                               new Point(center.X, center.Y + Math.Max(RigField.Behind * scale, 12)), 4, 4);

            if (rigs.Count == 0)
                return;

            var text = new FormattedText(FormatDistance(nearest, UseImperialUnits), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                         new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 20,
                                         Pick(nearest, TooCloseBrush, AtLimitBrush, ReadyBrush), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, GetCorner(text, center, maxR, -1, -1));
        }

        /// <summary>Just off the ring, where nothing can be under it. Left and top for -1, and right and bottom for 1.</summary>
        private static Point GetCorner(FormattedText text, Point center, double maxR, int sideX, int sideY)
        {
            // Past the N, E, S and W, but not outside of the square the radar is in
            var edge = maxR + 14;
            var off = (maxR + 20) * Math.Sqrt(0.5);
            var x = Math.Min(off, edge - text.Width);
            var y = Math.Min(off, edge - text.Height);
            return new(sideX < 0 ? center.X - x - text.Width : center.X + x, sideY < 0 ? center.Y - y - text.Height : center.Y + y);
        }

        private static readonly Pen TooClosePen = MakePen(TooCloseBrush, 1.5, DashStyles.Dash);
        private static readonly Pen AtLimitPen = MakePen(AtLimitBrush, 1.5, DashStyles.Dash);
        private static readonly Pen ReadyPen = MakePen(ReadyBrush, 1.5, DashStyles.Dash);
        private static readonly Pen OthersPen = MakePen(CompletedBrush, 1.5, DashStyles.Dash);
        private static readonly Pen OthersRigPen = MakePen(CompletedBrush, 2, DashStyles.Solid);
        private static readonly Pen TooCloseRigPen = MakePen(TooCloseBrush, 2, DashStyles.Solid);
        private static readonly Pen AtLimitRigPen = MakePen(AtLimitBrush, 2, DashStyles.Solid);
        private static readonly Pen ReadyRigPen = MakePen(ReadyBrush, 2, DashStyles.Solid);

        private static Pen MakePen(Brush brush, double width, DashStyle dashes)
        {
            var pen = new Pen(brush, width) { DashStyle = dashes };
            pen.Freeze();
            return pen;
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
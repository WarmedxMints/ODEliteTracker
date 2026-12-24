using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Services;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace ODEliteTracker.Controls.Exploration.Boxel
{


    public sealed partial class Boxel2DMapControl : FrameworkElement
    {
        #region Fields and Drawing Resources
        private static readonly (Pen Dashed, Pen Solid)[] RoutePenBuckets = CreateRoutePenBuckets();
        private static readonly Brush CurrentStarBrush = CreateFrozenBrush(Color.FromRgb(0, 255, 136));
        private static readonly Pen CurrentStarRingPen = CreateFrozenPen(Color.FromRgb(0, 255, 136), 1.5);
        private readonly HashSet<char> _enabledMassCodes = ['A', 'B', 'C', 'D', 'E', 'F', 'G', 'H'];
        private IReadOnlyList<BoxelProgress> _neighbourBoxels = [];
        private Dictionary<(int Ix, int Iz), SubOctantHoverInfo> _heatmapColumns = [];
        private SubOctantHoverInfo? _hoveredSubOctant;
        private readonly Dictionary<(string Text, Brush Brush, int Size), FormattedText> _textCache = [];
        private readonly HashSet<Key> _pressedKeys = [];
        private DateTime _lastRenderTime = DateTime.UtcNow;
        private bool _isMovementLoopHooked;
        private BoxelProgress? _currentBoxel;
        private bool _needsInitialFit;
        private double dpiScale;
        private double _pixelsPerLy = 1.5;
        private Point _panOffset = new(400, 300);
        private Point? _lastDragPoint;
        private Point? _mouseDownPos;
        private Point? _rightDownPos;
        private Point _lastMousePos;
        private Point? _pendingCenterWorld;
        private BoxelStar? _hoveredStar;

        // ---- Performance state --------------------------------------------------------------------
        // Hover ring, hovered heatmap cell and tooltips live on their own child visual so a mouse move only
        // re-renders that small layer instead of the whole scene.
        private readonly DrawingVisual _overlayVisual = new();

        // Stars that were on screen in the last render, with their screen positions. Used for hover hit-testing
        // (instead of re-projecting every star on every mouse move) and for label placement.
        private readonly List<(BoxelStar Star, bool IsVisited, Point Screen)> _visibleStars = new();
        private readonly List<(BoxelStar Star, bool IsVisited, Point Screen)> _scratchCurrent = new();
        private readonly List<(BoxelStar Star, bool IsVisited, Point Screen)> _scratchVisited = new();
        private readonly List<(BoxelStar Star, bool IsVisited, Point Screen)> _scratchUnvisited = new();
        private bool _visibleValid;
        private double _visibleScale;
        private Point _visiblePan;

        private BoxelStar? _cachedCurrentStar;
        private BoxelProgress? _cachedCurrentStarBoxel;

        private HeatmapCache? _heatmapCache;
        private double _heatmapCellPixelSize;
        private readonly Dictionary<Color, SolidColorBrush> _heatmapBrushes = new();
        private RouteCache? _routeCache;

        // Label collision grid (replaces an O(n^2) List.Any scan).
        private const double LabelGridCell = 64.0;
        private List<Rect>?[] _labelGrid = [];
        private int _labelGridCols, _labelGridRows;
        private readonly List<int> _labelGridUsed = new();

        private sealed class HeatCol
        {
            public int Ix, Iz;
            public double MinX, MaxX, MinZ, MaxZ;
            public Brush Fill = null!;
            public string? Label;
        }

        private sealed class HeatmapCache
        {
            public BoxelProgress? Boxel;
            public int Visited, Unvisited;
            public BoxelHeatmapMode Mode;
            public char MassCode;
            public IReadOnlyList<BoxelProgress>? Neighbours;
            public long NeighbourStars;
            public bool UseYSlice;
            public double TargetY, Thickness;
            public int Revision;
            public double CellSizeLy;
            public readonly List<HeatCol> Cols = new();
            public readonly Dictionary<(int Ix, int Iz), SubOctantHoverInfo> Hover = new();
            public readonly Dictionary<(int Ix, int Iz), HeatCol> Index = new();
        }

        private sealed class RouteCache
        {
            public BoxelProgress? Boxel;
            public IReadOnlyDictionary<ulong, DateTime>? Timestamps;
            public int Visited, TimestampCount, Revision;
            public Point[] World = [];      // star positions in map space (x, flipped z), in visit order
            public byte[] LegBucket = [];   // pen bucket of the leg that ends at World[i + 1]
        }

        /// <summary>Many filled/stroked circles collected into one StreamGeometry = one draw call.</summary>
        private sealed class CircleBatch
        {
            private readonly StreamGeometry _geometry = new();
            private StreamGeometryContext? _ctx;

            public void Add(Point c, double r)
            {
                _ctx ??= _geometry.Open();
                var size = new Size(r, r);
                _ctx.BeginFigure(new Point(c.X - r, c.Y), true, true);
                _ctx.ArcTo(new Point(c.X + r, c.Y), size, 0, false, SweepDirection.Clockwise, true, false);
                _ctx.ArcTo(new Point(c.X - r, c.Y), size, 0, false, SweepDirection.Clockwise, true, false);
            }

            public void Draw(DrawingContext dc, Brush? fill, Pen? pen)
            {
                if (_ctx is null)
                    return;
                _ctx.Close();
                _geometry.Freeze();
                dc.DrawGeometry(fill, pen, _geometry);
            }
        }

        /// <summary>Many independent line segments collected into one StreamGeometry = one draw call.</summary>
        private sealed class LineBatch
        {
            private readonly StreamGeometry _geometry = new();
            private StreamGeometryContext? _ctx;

            public void Add(Point a, Point b)
            {
                _ctx ??= _geometry.Open();
                _ctx.BeginFigure(a, false, false);
                _ctx.LineTo(b, true, false);
            }

            public void Draw(DrawingContext dc, Pen pen)
            {
                if (_ctx is null)
                    return;
                _ctx.Close();
                _geometry.Freeze();
                dc.DrawGeometry(null, pen, _geometry);
            }
        }

        private static readonly Pen RulerPen = CreateDashedFrozenPen(Color.FromArgb(200, 0, 255, 136), 1.5);
        private static readonly Brush RulerPillFill = CreateFrozenBrush(Color.FromArgb(230, 12, 16, 22));
        private static readonly Pen StarHoverPen = CreateFrozenPen(Colors.White, 1.6);
        private static readonly Brush BackgroundBrush = CreateFrozenBrush(Color.FromRgb(7, 9, 13));
        private static readonly Brush BoxelFillLow = CreateFrozenBrush(Color.FromArgb(28, 255, 113, 0));
        private static readonly Brush BoxelFillMid = CreateFrozenBrush(Color.FromArgb(45, 0, 216, 255));
        private static readonly Brush BoxelFillDone = CreateFrozenBrush(Color.FromArgb(65, 0, 255, 136));
        private static readonly Brush StarBrush = CreateFrozenBrush(Color.FromRgb(230, 245, 255));
        private static readonly Brush HudAccentBrush = CreateFrozenBrush(Color.FromRgb(255, 113, 0));
        private static readonly Pen NeighbourBoxelPen = CreateFrozenPen(Color.FromArgb(95, 255, 176, 32), 1.0);
        private static readonly Brush NeighbourSelectedBoxelBrush = CreateFrozenBrush(Color.FromArgb(45, 0, 150, 255));
        private static readonly Pen GridPen = CreateFrozenPen(Color.FromArgb(30, 255, 255, 255), 1.0);
        private static readonly Pen AxisPen = CreateFrozenPen(Color.FromArgb(80, 0, 216, 255), 1.2);
        private static readonly Pen UnvisitedStarPen = CreateFrozenPen(Color.FromArgb(140, 160, 175, 195), 1.2);
        private static readonly Brush UnvisitedTextBrush = CreateFrozenBrush(Color.FromArgb(150, 160, 175, 195));
        private static readonly Brush JumpRangeFillBrush = CreateFrozenBrush(Color.FromArgb(18, 0, 210, 255));
        private static readonly Pen JumpRangeRingPen = CreateDashedFrozenPen(Color.FromArgb(120, 0, 210, 255), 1.2);
        private static readonly Brush DimmedStarBrush = CreateFrozenBrush(Color.FromArgb(60, 230, 245, 255));
        private static readonly Pen DimmedUnvisitedStarPen = CreateFrozenPen(Color.FromArgb(55, 160, 175, 195), 1.2);
        private static readonly Brush DimmedTextBrush = CreateFrozenBrush(Color.FromArgb(65, 230, 232, 236));
        private static readonly Brush NeighbourStarBrush = CreateFrozenBrush(Color.FromArgb(145, 255, 205, 110));
        private static readonly Pen NeighbourUnvisitedPen = CreateFrozenPen(Color.FromArgb(115, 255, 176, 32), 1.0);
        private static readonly Pen HeatmapCellBorderPen = CreateFrozenPen(Color.FromArgb(45, 255, 255, 255), 0.75);

        #endregion

        #region Dependency Properties and Property Callbacks
        public static readonly DependencyProperty PixelsPerLyProperty =
            DependencyProperty.Register(
                nameof(PixelsPerLy),
                typeof(double),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

        public double PixelsPerLy
        {
            get => (double)GetValue(PixelsPerLyProperty);
            set => SetValue(PixelsPerLyProperty, value);
        }


        public static readonly DependencyProperty BoxelBorderBrushProperty =
            DependencyProperty.Register(nameof(BoxelBorderBrush),
                                        typeof(Brush),
                                        typeof(Boxel2DMapControl),
                                        new FrameworkPropertyMetadata(CreateFrozenBrush(Color.FromArgb(150, 255, 113, 0)), FrameworkPropertyMetadataOptions.AffectsRender, OnBoxelBorderBrushChanged));

        public Brush BoxelBorderBrush
        {
            get => (Brush)GetValue(BoxelBorderBrushProperty);
            set => SetValue(BoxelBorderBrushProperty, value);
        }

        private Pen _boxelBorderPen = CreatePenFromBrush(CreateFrozenBrush(Color.FromArgb(150, 255, 113, 0)), 1.0);

        private static void OnBoxelBorderBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Boxel2DMapControl control && e.NewValue is Brush brush)
            {
                control._boxelBorderPen = CreatePenFromBrush(brush, 1.0);
            }
        }

        private static Pen CreatePenFromBrush(Brush brush, double thickness)
        {
            var pen = new Pen(brush, thickness);
            if (pen.CanFreeze)
                pen.Freeze();
            return pen;
        }

        public static readonly DependencyProperty HudTextBrushProperty =
            DependencyProperty.Register(nameof(HudTextBrush),
                                        typeof(Brush),
                                        typeof(Boxel2DMapControl),
                                        new FrameworkPropertyMetadata(CreateFrozenBrush(Color.FromRgb(230, 232, 236)), FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush HudTextBrush
        {
            get => (Brush)GetValue(HudTextBrushProperty);
            set => SetValue(HudTextBrushProperty, value);
        }

        public static readonly DependencyProperty HudBgBrushProperty =
            DependencyProperty.Register(nameof(HudBgBrush),
                                        typeof(Brush),
                                        typeof(Boxel2DMapControl),
                                        new FrameworkPropertyMetadata(CreateFrozenBrush(Color.FromArgb(215, 20, 24, 32)), FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush HudBgBrush
        {
            get => (Brush)GetValue(HudBgBrushProperty);
            set => SetValue(HudBgBrushProperty, value);
        }

        public static readonly DependencyProperty CurrentBoxelProperty =
            DependencyProperty.Register(nameof(CurrentBoxel), typeof(BoxelProgress), typeof(Boxel2DMapControl), new PropertyMetadata(null, OnCurrentBoxelChanged));

        public BoxelProgress? CurrentBoxel
        {
            get => (BoxelProgress?)GetValue(CurrentBoxelProperty);
            set => SetValue(CurrentBoxelProperty, value);
        }

        public static readonly DependencyProperty RenderRevisionProperty =
            DependencyProperty.Register(nameof(RenderRevision), typeof(int), typeof(Boxel2DMapControl), new PropertyMetadata(0, (d, _) => (d as Boxel2DMapControl)?.InvalidateVisual()));

        public int RenderRevision
        {
            get => (int)GetValue(RenderRevisionProperty);
            set => SetValue(RenderRevisionProperty, value);
        }
        public static readonly DependencyProperty EnabledMassCodesProperty =
            DependencyProperty.Register(
                nameof(EnabledMassCodes),
                typeof(IEnumerable<char>),
                typeof(Boxel2DMapControl),
                new PropertyMetadata(null, OnEnabledMassCodesChanged));

        public IEnumerable<char>? EnabledMassCodes
        {
            get => (IEnumerable<char>?)GetValue(EnabledMassCodesProperty);
            set => SetValue(EnabledMassCodesProperty, value);
        }

        private static void OnEnabledMassCodesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Boxel2DMapControl ctrl)
                return;

            if (e.OldValue is INotifyCollectionChanged oldObs)
                oldObs.CollectionChanged -= ctrl.OnMassCodesCollectionChanged;

            if (e.NewValue is INotifyCollectionChanged newObs)
                newObs.CollectionChanged += ctrl.OnMassCodesCollectionChanged;

            ctrl.SyncMassCodes();
        }

        private void OnMassCodesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
            => SyncMassCodes();

        private static void OnCurrentBoxelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Boxel2DMapControl ctrl)
                return;

            ctrl._hoveredSubOctant = null;
            ctrl._pendingCenterWorld = null;
            if (e.NewValue is BoxelProgress boxel)
            {
                ctrl.SetBoxel(boxel, zoomToFit: true);
                return;
            }
            ctrl._currentBoxel = null;
            ctrl.InvalidateVisual();
        }

        public static readonly DependencyProperty ShowVisitedStarsProperty =
            DependencyProperty.Register(
                nameof(ShowVisitedStars),
                typeof(bool),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool ShowVisitedStars
        {
            get => (bool)GetValue(ShowVisitedStarsProperty);
            set => SetValue(ShowVisitedStarsProperty, value);
        }

        public static readonly DependencyProperty ShowUnvisitedStarsProperty =
            DependencyProperty.Register(
                nameof(ShowUnvisitedStars),
                typeof(bool),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool ShowUnvisitedStars
        {
            get => (bool)GetValue(ShowUnvisitedStarsProperty);
            set => SetValue(ShowUnvisitedStarsProperty, value);
        }

        public static readonly DependencyProperty ShowStarLabelsProperty =
            DependencyProperty.Register(
                nameof(ShowStarLabels),
                typeof(bool),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool ShowStarLabels
        {
            get => (bool)GetValue(ShowStarLabelsProperty);
            set => SetValue(ShowStarLabelsProperty, value);
        }

        public static readonly DependencyProperty VisitTimestampsProperty =
            DependencyProperty.Register(nameof(VisitTimestamps), typeof(IReadOnlyDictionary<ulong, DateTime>), typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public IReadOnlyDictionary<ulong, DateTime>? VisitTimestamps
        {
            get => (IReadOnlyDictionary<ulong, DateTime>?)GetValue(VisitTimestampsProperty);
            set => SetValue(VisitTimestampsProperty, value);
        }

        public static readonly DependencyProperty ShowRouteLinesProperty =
            DependencyProperty.Register(nameof(ShowRouteLines), typeof(bool), typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool ShowRouteLines
        {
            get => (bool)GetValue(ShowRouteLinesProperty);
            set => SetValue(ShowRouteLinesProperty, value);
        }

        public static readonly DependencyProperty ShowGridLinesProperty =
            DependencyProperty.Register(
                nameof(ShowGridLines),
                typeof(bool),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool ShowGridLines
        {
            get => (bool)GetValue(ShowGridLinesProperty);
            set => SetValue(ShowGridLinesProperty, value);
        }

        public static readonly DependencyProperty ShowJumpRangeSphereProperty =
            DependencyProperty.Register(
                nameof(ShowJumpRangeSphere),
                typeof(bool),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool ShowJumpRangeSphere
        {
            get => (bool)GetValue(ShowJumpRangeSphereProperty);
            set => SetValue(ShowJumpRangeSphereProperty, value);
        }

        public static readonly DependencyProperty JumpRangeLyProperty =
            DependencyProperty.Register(
                nameof(JumpRangeLy),
                typeof(double),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double JumpRangeLy
        {
            get => (double)GetValue(JumpRangeLyProperty);
            set => SetValue(JumpRangeLyProperty, value);
        }

        private bool _suppressAutoCenter;

        public static readonly DependencyProperty SelectedStarAddressProperty =
            DependencyProperty.Register(
                nameof(SelectedStarAddress),
                typeof(ulong?),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(
                    null,
                    FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                    OnSelectedStarChanged));

        public static readonly DependencyProperty CopyStarCommandProperty =
            DependencyProperty.Register(
                nameof(CopyStarCommand),
                typeof(ICommand),
                typeof(Boxel2DMapControl),
                new PropertyMetadata(null));

        public static readonly DependencyProperty NeighbourBoxelsProperty =
            DependencyProperty.Register(
                nameof(NeighbourBoxels),
                typeof(IEnumerable<BoxelProgress>),
                typeof(Boxel2DMapControl),
                new PropertyMetadata(null, OnNeighbourBoxelsChanged));

        public IEnumerable<BoxelProgress>? NeighbourBoxels
        {
            get => (IEnumerable<BoxelProgress>?)GetValue(NeighbourBoxelsProperty);
            set => SetValue(NeighbourBoxelsProperty, value);
        }

        public static readonly DependencyProperty ShowNeighbourBoxelsProperty =
            DependencyProperty.Register(
                nameof(ShowNeighbourBoxels),
                typeof(bool),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty OnlyShowContainedNeighbourBoxelsProperty =
            DependencyProperty.Register(
                nameof(OnlyShowContainedNeighbourBoxels),
                typeof(bool),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool OnlyShowContainedNeighbourBoxels
        {
            get => (bool)GetValue(OnlyShowContainedNeighbourBoxelsProperty);
            set => SetValue(OnlyShowContainedNeighbourBoxelsProperty, value);
        }

        public static readonly DependencyProperty UseYSliceProperty =
            DependencyProperty.Register(
                nameof(UseYSlice),
                typeof(bool),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool UseYSlice
        {
            get => (bool)GetValue(UseYSliceProperty);
            set => SetValue(UseYSliceProperty, value);
        }

        public static readonly DependencyProperty TargetYProperty =
            DependencyProperty.Register(
                nameof(TargetY),
                typeof(double),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double TargetY
        {
            get => (double)GetValue(TargetYProperty);
            set => SetValue(TargetYProperty, value);
        }

        public static readonly DependencyProperty YSliceThicknessLyProperty =
            DependencyProperty.Register(
                nameof(YSliceThicknessLy),
                typeof(double),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double YSliceThicknessLy
        {
            get => (double)GetValue(YSliceThicknessLyProperty);
            set => SetValue(YSliceThicknessLyProperty, value);
        }

        public bool ShowNeighbourBoxels
        {
            get => (bool)GetValue(ShowNeighbourBoxelsProperty);
            set => SetValue(ShowNeighbourBoxelsProperty, value);
        }

        public static readonly DependencyProperty HeatmapModeProperty =
            DependencyProperty.Register(
                nameof(HeatmapMode),
                typeof(BoxelHeatmapMode),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(BoxelHeatmapMode.None, FrameworkPropertyMetadataOptions.AffectsRender, OnHeatMapChanged));

        private static void OnHeatMapChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Boxel2DMapControl control)
                return;
            control._hoveredSubOctant = null;
        }

        public BoxelHeatmapMode HeatmapMode
        {
            get => (BoxelHeatmapMode)GetValue(HeatmapModeProperty);
            set => SetValue(HeatmapModeProperty, value);
        }

        public static readonly DependencyProperty OverlayMassCodeProperty =
            DependencyProperty.Register(
                nameof(OverlayMassCode),
                typeof(char),
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata('a', FrameworkPropertyMetadataOptions.AffectsRender));

        public char OverlayMassCode
        {
            get => (char)GetValue(OverlayMassCodeProperty);
            set => SetValue(OverlayMassCodeProperty, value);
        }

        private static void OnNeighbourBoxelsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Boxel2DMapControl ctrl)
                return;

            ctrl.UnsubscribeNeighbourItems(ctrl._neighbourBoxels);

            ctrl._neighbourBoxels = e.NewValue is IEnumerable<BoxelProgress> items
             ? items.ToList()
             : [];

            ctrl.SubscribeNeighbourItems(ctrl._neighbourBoxels);
            ctrl._heatmapCache = null;
            ctrl.InvalidateVisual();
        }

        private void SubscribeNeighbourItems(IEnumerable<BoxelProgress> items)
        {
            foreach (var item in items)
            {
                if (item is INotifyPropertyChanged npc)
                    npc.PropertyChanged += OnNeighbourItemPropertyChanged;
            }
        }

        private void UnsubscribeNeighbourItems(IEnumerable<BoxelProgress> items)
        {
            foreach (var item in items)
            {
                if (item is INotifyPropertyChanged npc)
                    npc.PropertyChanged -= OnNeighbourItemPropertyChanged;
            }
        }

        private void OnNeighbourItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is not (null or "" or nameof(BoxelProgress.IsHidden) or nameof(BoxelProgress.IsSelected)))
                return;

            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(() => OnNeighbourItemPropertyChanged(sender, e));
                return;
            }

            _heatmapCache = null;
            InvalidateVisual();
        }


        public ICommand? CopyStarCommand
        {
            get => (ICommand?)GetValue(CopyStarCommandProperty);
            set => SetValue(CopyStarCommandProperty, value);
        }

        public ulong? SelectedStarAddress
        {
            get => (ulong?)GetValue(SelectedStarAddressProperty);
            set => SetValue(SelectedStarAddressProperty, value);
        }

        private static void OnSelectedStarChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Boxel2DMapControl control || control._currentBoxel is null || e.NewValue is not ulong addr)
                return;

            // Don't snap camera if the user clicked the star directly on the map
            if (control._suppressAutoCenter)
                return;


            BoxelStar? target = control._currentBoxel.VisitedStars.TryGetValue(addr, out var v) ? v
                              : control._currentBoxel.KnownUnvisitedStars.TryGetValue(addr, out var u) ? u
                              : null;

            if (target is not null)
            {
                if (!control.IsVisible || control.ActualWidth <= 0 || control.ActualHeight <= 0)
                    control._pendingCenterWorld = new Point(target.StarPos.X, target.StarPos.Z);
                else
                    control.CenterOn(target.StarPos.X, target.StarPos.Z);
            }
        }

        public static readonly DependencyProperty FontFamilyProperty =
            TextElement.FontFamilyProperty.AddOwner(
                typeof(Boxel2DMapControl),
                new FrameworkPropertyMetadata(
                    SystemFonts.MessageFontFamily,
                    FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender,
                    OnFontFamilyChanged));

        public FontFamily FontFamily
        {
            get => (FontFamily)GetValue(FontFamilyProperty);
            set => SetValue(FontFamilyProperty, value);
        }

        private Typeface _hudTypeface = new(
            SystemFonts.MessageFontFamily,
            FontStyles.Normal,
            FontWeights.SemiBold,
            FontStretches.Normal);

        private static void OnFontFamilyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Boxel2DMapControl ctrl && e.NewValue is FontFamily family)
            {
                ctrl._hudTypeface = new Typeface(
                    family,
                    FontStyles.Normal,
                    FontWeights.SemiBold,
                    FontStretches.Normal);
                ctrl._textCache.Clear();
            }
        }
        #endregion

        #region Initialization and Camera Navigation
        public Boxel2DMapControl()
        {
            ClipToBounds = true;
            Focusable = true;
            FocusVisualStyle = null;
            AddVisualChild(_overlayVisual);
            MouseEnter += (_, _) => { if (!IsKeyboardFocused) Focus(); };
            MouseLeftButtonDown += (_, _) => Focus();
            LostKeyboardFocus += (_, _) => StopMovementLoop();

            Loaded += (_, _) => dpiScale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            IsVisibleChanged += (_, e) =>
            {
                if (e.NewValue is true && _currentBoxel is not null)
                {
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
                    {
                        if (_currentBoxel is null || ActualWidth <= 0 || ActualHeight <= 0)
                            return;

                        if (_needsInitialFit)
                            ZoomToBoxel(_currentBoxel);

                        if (_pendingCenterWorld is { } pt)
                        {
                            _pendingCenterWorld = null;
                            CenterOn(pt.X, pt.Y);
                        }
                    });
                }
                if (e.NewValue is false)
                    StopMovementLoop();
            };
        }

        protected override int VisualChildrenCount => 1;

        protected override Visual GetVisualChild(int index) =>
            index == 0 ? _overlayVisual : throw new ArgumentOutOfRangeException(nameof(index));

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            dpiScale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        }
        public void SetBoxel(BoxelProgress boxel, bool zoomToFit = true)
        {
            _currentBoxel = boxel;
            _textCache.Clear();
            _visibleValid = false;
            _heatmapCache = null;
            _routeCache = null;
            if (zoomToFit)
            {
                if (ActualWidth > 0 && ActualHeight > 0)
                {
                    ZoomToBoxel(boxel);
                    _needsInitialFit = false;
                }
                else
                {
                    _needsInitialFit = true;
                    InvalidateVisual();
                }
            }
            else
            {
                InvalidateVisual();
            }
        }

        public void ZoomToBoxel(BoxelProgress boxel, double paddingFraction = 0.8)
        {
            if (ActualWidth <= 0 || ActualHeight <= 0)
            {
                _needsInitialFit = true;
                return;
            }

            _needsInitialFit = false;
            double minViewport = Math.Min(ActualWidth, ActualHeight);

            _pixelsPerLy = Math.Clamp((minViewport * paddingFraction) / boxel.SideLengthLy, 0.02, 80.0);
            if (Math.Abs(PixelsPerLy - _pixelsPerLy) > 0.001)
                SetCurrentValue(PixelsPerLyProperty, _pixelsPerLy);
            CenterOn(boxel.Center.X, boxel.Center.Z);
        }

        public void CenterOn(double galX, double galZ)
        {
            double w = ActualWidth > 0 ? ActualWidth : 800;
            double h = ActualHeight > 0 ? ActualHeight : 600;

            _panOffset = new Point(
                (w / 2.0) - (galX * _pixelsPerLy),
                (h / 2.0) + (galZ * _pixelsPerLy));

            InvalidateVisual();
        }

        #endregion

        #region Drawing Resource Factories
        private static (Pen Dashed, Pen Solid)[] CreateRoutePenBuckets()
        {
            const int buckets = 8;
            var result = new (Pen Dashed, Pen Solid)[buckets];
            var dashStyle = new DashStyle([4.0, 3.0], 0);
            dashStyle.Freeze();

            for (int i = 0; i < buckets; i++)
            {
                double t = (double)i / (buckets - 1);
                byte alpha = (byte)(45 + (175 * t));
                var brush = new SolidColorBrush(Color.FromArgb(alpha, 0, 216, 255));
                brush.Freeze();

                var dashedPen = new Pen(brush, 1.2) { DashStyle = dashStyle };
                dashedPen.Freeze();

                var solidPen = new Pen(brush, 1.6)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                solidPen.Freeze();

                result[i] = (dashedPen, solidPen);
            }

            return result;
        }

        private static Pen CreateDashedFrozenPen(Color color, double thickness)
        {
            var pen = new Pen(CreateFrozenBrush(color), thickness)
            {
                DashStyle = new DashStyle(new double[] { 4, 4 }, 0)
            };
            pen.Freeze();
            return pen;
        }

        private static SolidColorBrush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Pen CreateFrozenPen(Color brush, double thickness)
        {
            var pen = new Pen(CreateFrozenBrush(brush), thickness);
            pen.Freeze();
            return pen;
        }

        #endregion

        #region Keyboard and Mouse Interaction
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);

            if (e.Key is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right)
            {
                _pressedKeys.Add(e.Key);
                StartMovementLoop();
                e.Handled = true;
            }
        }

        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            base.OnPreviewKeyUp(e);
            _pressedKeys.Remove(e.Key);
            if (_pressedKeys.Count == 0)
                StopMovementLoop();
        }

        private void StartMovementLoop()
        {
            if (_isMovementLoopHooked) return;
            _lastRenderTime = DateTime.UtcNow;
            CompositionTarget.Rendering += OnMovementFrame;
            _isMovementLoopHooked = true;
        }

        private void StopMovementLoop()
        {
            _pressedKeys.Clear();
            if (!_isMovementLoopHooked) return;
            CompositionTarget.Rendering -= OnMovementFrame;
            _isMovementLoopHooked = false;
        }

        private void OnMovementFrame(object? sender, EventArgs e)
        {
            if (_pressedKeys.Count == 0)
            {
                StopMovementLoop();
                return;
            }

            var now = DateTime.UtcNow;
            double dt = Math.Clamp((now - _lastRenderTime).TotalSeconds, 0.001, 0.05);
            _lastRenderTime = now;

            // 450 px/sec normal, 1800 px/sec (4x) when Shift is held at any point
            double speed = 450.0 * ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 4.0 : 1.0);
            double dx = 0, dy = 0;

            if (_pressedKeys.Contains(Key.W) || _pressedKeys.Contains(Key.Up)) dy += speed * dt;
            if (_pressedKeys.Contains(Key.S) || _pressedKeys.Contains(Key.Down)) dy -= speed * dt;
            if (_pressedKeys.Contains(Key.A) || _pressedKeys.Contains(Key.Left)) dx += speed * dt;
            if (_pressedKeys.Contains(Key.D) || _pressedKeys.Contains(Key.Right)) dx -= speed * dt;

            if (dx != 0 || dy != 0)
            {
                _panOffset = new Point(_panOffset.X + dx, _panOffset.Y + dy);
                InvalidateVisual();
            }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Point cursor = e.GetPosition(this);

            double galXBefore = (cursor.X - _panOffset.X) / _pixelsPerLy;
            double galZBefore = (_panOffset.Y - cursor.Y) / _pixelsPerLy;

            double zoomFactor = e.Delta > 0 ? 1.25 : 1.0 / 1.25;
            _pixelsPerLy = Math.Clamp(_pixelsPerLy * zoomFactor, 0.02, 80.0);
            if (Math.Abs(PixelsPerLy - _pixelsPerLy) > 0.001)
                SetCurrentValue(PixelsPerLyProperty, _pixelsPerLy);
            _panOffset = new Point(
                cursor.X - (galXBefore * _pixelsPerLy),
                cursor.Y + (galZBefore * _pixelsPerLy));

            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Point pos = e.GetPosition(this);
            _lastDragPoint = pos;
            _mouseDownPos = pos;
            CaptureMouse();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            Point pos = e.GetPosition(this);

            // Only treat as a click if the mouse moved less than 4 pixels (not a pan drag)
            if (_mouseDownPos.HasValue && (pos - _mouseDownPos.Value).Length < 4.0)
            {
                _suppressAutoCenter = true;
                try
                {
                    // Selects the clicked star, or sets null if clicking empty space
                    SelectedStarAddress = _hoveredStar?.SystemAddress;
                }
                finally
                {
                    _suppressAutoCenter = false;
                }
            }

            _lastDragPoint = null;
            _mouseDownPos = null;
            ReleaseMouseCapture();
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonDown(e);
            _rightDownPos = e.GetPosition(this);
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            Point pos = e.GetPosition(this);

            if (_rightDownPos.HasValue && (pos - _rightDownPos.Value).Length < 4.0)
            {
                // Hit-test at click position in case _hoveredStar wasn't updated yet
                BoxelStar? target = _hoveredStar ?? FindClosestStar(pos, maxPixelRadius: 10.0);
                if (target is not null && CopyStarCommand?.CanExecute(target.Name) == true)
                {
                    CopyStarCommand.Execute(target.Name);
                    e.Handled = true;
                }
            }

            _rightDownPos = null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point pos = e.GetPosition(this);
            _lastMousePos = pos;

            if (_lastDragPoint.HasValue)
            {
                Vector delta = pos - _lastDragPoint.Value;
                _panOffset = new Point(_panOffset.X + delta.X, _panOffset.Y + delta.Y);
                _lastDragPoint = pos;
                InvalidateVisual();
                return;
            }

            bool overlayDirty = false;
            BoxelStar? hit = FindClosestStar(pos, maxPixelRadius: 10.0);
            if (!ReferenceEquals(hit, _hoveredStar))
            {
                _hoveredStar = hit;
                Cursor = hit is not null ? Cursors.Hand : Cursors.Arrow;
                overlayDirty = true;
            }
            else if (_hoveredStar is not null)
            {
                // Keep tooltip tracking smoothly with the cursor
                overlayDirty = true;
            }

            SubOctantHoverInfo? newHoveredCell = null;
            if (_hoveredStar is null && HeatmapMode != BoxelHeatmapMode.None && _currentBoxel is { } boxel && _heatmapColumns.Count > 0)
            {
                double worldX = (pos.X - _panOffset.X) / _pixelsPerLy;
                double worldZ = (_panOffset.Y - pos.Y) / _pixelsPerLy;

                if (worldX >= boxel.MinCorner.X && worldX <= boxel.MaxCorner.X &&
                    worldZ >= boxel.MinCorner.Z && worldZ <= boxel.MaxCorner.Z)
                {
                    int rawDepth = char.ToUpperInvariant(boxel.MassCode) - char.ToUpperInvariant(OverlayMassCode);
                    int gridCount = 1 << Math.Clamp(rawDepth, 1, 4);
                    double cellSize = boxel.SideLengthLy / gridCount;

                    int ix = Math.Clamp((int)((worldX - boxel.MinCorner.X) / cellSize), 0, gridCount - 1);
                    int iz = Math.Clamp((int)((worldZ - boxel.MinCorner.Z) / cellSize), 0, gridCount - 1);
                    _heatmapColumns.TryGetValue((ix, iz), out newHoveredCell);
                }
            }

            if (!Equals(_hoveredSubOctant, newHoveredCell))
            {
                _hoveredSubOctant = newHoveredCell;
                overlayDirty = true;
            }
            else if (_hoveredSubOctant is not null)
            {
                overlayDirty = true; // heatmap tooltip follows the cursor
            }

            // Hover only touches the small overlay layer; the scene itself is not re-rendered.
            if (overlayDirty)
                UpdateOverlay();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hoveredSubOctant = null;
            UpdateOverlay();
        }

        private BoxelStar? FindClosestStar(Point cursor, double maxPixelRadius)
        {
            if (_currentBoxel is null)
                return null;

            BoxelStar? best = null;
            double bestDistSq = maxPixelRadius * maxPixelRadius;

            // Fast path: the last render already projected + filtered every on-screen star.
            if (_visibleValid && _visibleScale == _pixelsPerLy && _visiblePan == _panOffset)
            {
                foreach (var (star, _, screen) in _visibleStars)
                {
                    double dx = screen.X - cursor.X;
                    double dy = screen.Y - cursor.Y;
                    double distSq = (dx * dx) + (dy * dy);
                    if (distSq <= bestDistSq)
                    {
                        bestDistSq = distSq;
                        best = star;
                    }
                }
                return best;
            }

            // Slow path (view changed since the last render, which will refresh the cache momentarily).
            void Consider(BoxelStar star)
            {
                if (!IsInYSlice(star.StarPos.Y) && !star.IsCurrent && star.SystemAddress != SelectedStarAddress)
                    return;
                Point screenPt = ToScreen(star.StarPos);
                double dx = screenPt.X - cursor.X;
                double dy = screenPt.Y - cursor.Y;
                double distSq = (dx * dx) + (dy * dy);
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    best = star;
                }
            }

            foreach (var star in _currentBoxel.VisitedStars.Values)
            {
                if (ShowVisitedStars || star.IsCurrent)
                    Consider(star);
            }

            if (ShowUnvisitedStars)
            {
                foreach (var star in _currentBoxel.KnownUnvisitedStars.Values)
                    Consider(star);
            }

            return best;
        }

        /// <summary>Cached lookup of the current system (was a LINQ scan over every visited star, several times per frame).</summary>
        private BoxelStar? GetCurrentStar(BoxelProgress boxel)
        {
            var c = _cachedCurrentStar;
            if (c is not null && c.IsCurrent && ReferenceEquals(_cachedCurrentStarBoxel, boxel)
                && boxel.VisitedStars.TryGetValue(c.SystemAddress, out var same) && ReferenceEquals(same, c))
                return c;

            c = null;
            foreach (var s in boxel.VisitedStars.Values)
            {
                if (s.IsCurrent)
                {
                    c = s;
                    break;
                }
            }

            _cachedCurrentStar = c;
            _cachedCurrentStarBoxel = boxel;
            return c;
        }

        private static readonly double[] GridSteps = [10, 20, 40, 80, 160, 320, 640, 1280, 2560, 5120];

        #endregion

        #region Rendering
        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            if (_currentBoxel is not null)
                ZoomToBoxel(_currentBoxel);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;

            if (w <= 0 || h <= 0)
                return;

            if (DesignerProperties.GetIsInDesignMode(this) || CurrentBoxel is not { } boxel)
            {
                dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, ActualWidth, ActualHeight));
                _visibleValid = false;
                UpdateOverlay();
                return;
            }
            try
            {
                dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, w, h));

                double minVisX = (0 - _panOffset.X) / _pixelsPerLy;
                double maxVisX = (w - _panOffset.X) / _pixelsPerLy;
                double minVisZ = (_panOffset.Y - h) / _pixelsPerLy;
                double maxVisZ = (_panOffset.Y - 0) / _pixelsPerLy;

                if (ShowGridLines)
                {
                    DrawCoordinateGrid(dc, w, h, minVisX, maxVisX, minVisZ, maxVisZ);
                }
                DrawCurrentBoxel(dc, minVisX, maxVisX, minVisZ, maxVisZ);
                DrawHeatmap(dc, boxel, minVisX, maxVisX, minVisZ, maxVisZ);
                if (ShowNeighbourBoxels)
                {
                    DrawNeighbourBoxels(dc);
                }
                DrawSelectionRuler(dc, _currentBoxel);
                if (_currentBoxel is not null)
                {
                    BoxelStar? anchorStar = GetJumpAnchorStar(_currentBoxel);
                    DrawJumpRange(dc, _currentBoxel, anchorStar);

                    if (ShowRouteLines && ShowVisitedStars && VisitTimestamps is { Count: > 1 } timestamps)
                    {
                        DrawRouteLines(dc, _currentBoxel, timestamps);
                    }
                    DrawStars(dc, _currentBoxel, w, h, anchorStar);
                }
            }
            catch (Exception ex) when (DesignerProperties.GetIsInDesignMode(this))
            {
                var err = MakeText($"Design-time render error: {ex.Message}", 12, HudAccentBrush);
                dc.DrawText(err, new Point(16, 16));
            }

            UpdateOverlay();
        }

        /// <summary>
        /// Redraws only the hover layer: hover ring, hovered heatmap cell and tooltips. Cheap, so it can run on every mouse move.
        /// </summary>
        private void UpdateOverlay()
        {
            double w = ActualWidth;
            double h = ActualHeight;

            using var odc = _overlayVisual.RenderOpen();
            if (w <= 0 || h <= 0 || DesignerProperties.GetIsInDesignMode(this) || _currentBoxel is null)
                return;

            double baseRadius = Math.Clamp(_pixelsPerLy * 0.35, 3.0, 6.0);

            if (_hoveredStar is { } star)
            {
                // A selected star already gets its ring in the scene.
                if (!(SelectedStarAddress.HasValue && star.SystemAddress == SelectedStarAddress.Value))
                    odc.DrawEllipse(null, StarHoverPen, ToScreen(star.StarPos), baseRadius + 4.5, baseRadius + 4.5);
            }
            else if (_hoveredSubOctant is { } cell && HeatmapMode != BoxelHeatmapMode.None
                     && _heatmapCache is { } cache && _heatmapCellPixelSize >= 2.0
                     && cache.Index.TryGetValue((cell.Ix, cell.Iz), out var col))
            {
                odc.DrawRectangle(null, StarHoverPen, new Rect(
                    _panOffset.X + (col.MinX * _pixelsPerLy),
                    _panOffset.Y - (col.MaxZ * _pixelsPerLy),
                    _heatmapCellPixelSize,
                    _heatmapCellPixelSize));
            }

            DrawStarTooltip(odc, w, h);
            DrawSubOctantTooltip(odc, w, h);
        }

        private void DrawSubOctantTooltip(DrawingContext dc, double w, double h)
        {
            if (_hoveredStar is not null || _hoveredSubOctant is not { } cell || HeatmapMode == BoxelHeatmapMode.None)
                return;

            string line1 = Loc.Format($"Sub-Octant [{cell.Ix}, {cell.Iz}]  |  Visited: {cell.VisitedCount}/{cell.KnownTotal} ({cell.CompletionPercent:F0}%)\nUnvisited: {cell.UnvisitedCount}");
            var text = MakeText(line1, 14, HudTextBrush);

            double boxW = text.Width + 20;
            double boxH = text.Height + 16;

            double x = Math.Clamp(_lastMousePos.X + 14, 12, Math.Max(12, w - boxW - 12));
            double y = Math.Clamp(_lastMousePos.Y + 14, 12, Math.Max(12, h - boxH - 12));

            dc.DrawRoundedRectangle(HudBgBrush, _boxelBorderPen, new Rect(x, y, boxW, boxH), 4, 4);
            dc.DrawText(text, new Point(x + 10, y + 6));
        }


        private void DrawNeighbourBoxels(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            double padLy = 12.0 / Math.Max(_pixelsPerLy, 0.001);
            double visMinX = (-_panOffset.X / _pixelsPerLy) - padLy;
            double visMaxX = ((w - _panOffset.X) / _pixelsPerLy) + padLy;
            double visMinZ = ((_panOffset.Y - h) / _pixelsPerLy) - padLy;
            double visMaxZ = (_panOffset.Y / _pixelsPerLy) + padLy;

            var neighbourVisited = new CircleBatch();
            var neighbourUnvisited = new CircleBatch();

            foreach (var neighbour in _neighbourBoxels)
            {
                if (neighbour.MaxCorner.X < visMinX || neighbour.MinCorner.X > visMaxX ||
                    neighbour.MaxCorner.Z < visMinZ || neighbour.MinCorner.Z > visMaxZ)
                    continue;

                if (CurrentBoxel is not null && neighbour.BoxelId == CurrentBoxel.BoxelId)
                    continue;


                if (CurrentBoxel is not null && !neighbour.ShouldRenderAsNeighbour(CurrentBoxel, _enabledMassCodes, OnlyShowContainedNeighbourBoxels)
                    || !neighbour.IntersectsYSlice(UseYSlice, TargetY, YSliceThicknessLy))
                    continue;

                Point topLeft = ToScreen(new Position(neighbour.MinCorner.X, neighbour.MinCorner.Y, neighbour.MaxCorner.Z));
                Point bottomRight = ToScreen(new Position(neighbour.MaxCorner.X, neighbour.MinCorner.Y, neighbour.MinCorner.Z));
                var pen = neighbour.IsSelected ? NeighbourSelectedBoxelBrush : null;
                dc.DrawRectangle(pen, NeighbourBoxelPen, new Rect(topLeft, bottomRight));

                // Draw visited stars in this neighbour boxel
                if (ShowVisitedStars)
                {
                    foreach (var star in neighbour.VisitedStars.Values)
                    {
                        if (star.StarPos.X < visMinX || star.StarPos.X > visMaxX ||
                                star.StarPos.Z < visMinZ || star.StarPos.Z > visMaxZ)
                            continue;
                        if (!IsInYSlice(star.StarPos.Y) && !star.IsCurrent && star.SystemAddress != SelectedStarAddress)
                            continue;

                        Point pt = ToScreen(star.StarPos);
                        neighbourVisited.Add(pt, 2.2);
                    }
                }

                // Draw unvisited Spansh stars in this neighbour boxel
                if (ShowUnvisitedStars)
                {
                    foreach (var star in neighbour.KnownUnvisitedStars.Values)
                    {
                        if (star.StarPos.X < visMinX || star.StarPos.X > visMaxX ||
                              star.StarPos.Z < visMinZ || star.StarPos.Z > visMaxZ)
                            continue;

                        if (!IsInYSlice(star.StarPos.Y) && !star.IsCurrent && star.SystemAddress != SelectedStarAddress)
                            continue;

                        Point pt = ToScreen(star.StarPos);
                        neighbourUnvisited.Add(pt, 2.0);
                    }
                }
            }

            neighbourUnvisited.Draw(dc, null, NeighbourUnvisitedPen);
            neighbourVisited.Draw(dc, NeighbourStarBrush, null);
        }

        private BoxelStar? GetJumpAnchorStar(BoxelProgress boxel)
        {
            if (SelectedStarAddress is { } selAddr)
            {
                if (boxel.VisitedStars.TryGetValue(selAddr, out var visited))
                    return visited;
                if (boxel.KnownUnvisitedStars.TryGetValue(selAddr, out var unvisited))
                    return unvisited;
            }

            return GetCurrentStar(boxel);
        }

        private void DrawJumpRange(DrawingContext dc, BoxelProgress boxel, BoxelStar? anchor)
        {
            if (!ShowJumpRangeSphere || JumpRangeLy <= 0 || anchor is null)
                return;

            double effectiveRadiusLy = JumpRangeLy;

            // Cross-section radius if Y-slice filter is active: r = sqrt(R² - ΔY²)
            if (UseYSlice)
            {
                double dy = Math.Abs(anchor.StarPos.Y - TargetY);
                if (dy >= JumpRangeLy)
                    return;

                effectiveRadiusLy = Math.Sqrt((JumpRangeLy * JumpRangeLy) - (dy * dy));
            }

            Point center = ToScreen(anchor.StarPos);
            double radiusPx = effectiveRadiusLy * _pixelsPerLy;

            dc.DrawEllipse(JumpRangeFillBrush, JumpRangeRingPen, center, radiusPx, radiusPx);
        }

        private void DrawRouteLines(DrawingContext dc, BoxelProgress boxel, IReadOnlyDictionary<ulong, DateTime> timestamps)
        {
            // The time-ordered visit list only depends on the data, not on pan/zoom, so it is built once and
            // re-projected each frame (it used to be re-filtered and re-sorted on every pan/zoom/hover frame).
            var cache = _routeCache;
            if (cache is null || !ReferenceEquals(cache.Boxel, boxel) || !ReferenceEquals(cache.Timestamps, timestamps)
                || cache.Visited != boxel.VisitedStars.Count || cache.TimestampCount != timestamps.Count
                || cache.Revision != RenderRevision)
            {
                cache = _routeCache = BuildRouteCache(boxel, timestamps);
            }

            var world = cache.World;
            if (world.Length < 2)
                return;

            double w = ActualWidth, h = ActualHeight;
            const double margin = 24.0;
            double ox = _panOffset.X, oy = _panOffset.Y, scale = _pixelsPerLy;

            var dashed = new LineBatch?[RoutePenBuckets.Length];
            var chevrons = new LineBatch?[RoutePenBuckets.Length];

            Point p2 = new(ox + (world[0].X * scale), oy + (world[0].Y * scale));
            for (int i = 0; i < world.Length - 1; i++)
            {
                Point p1 = p2;
                p2 = new Point(ox + (world[i + 1].X * scale), oy + (world[i + 1].Y * scale));

                // Skip legs that are entirely off one side of the viewport.
                if ((p1.X < -margin && p2.X < -margin) || (p1.X > w + margin && p2.X > w + margin) ||
                    (p1.Y < -margin && p2.Y < -margin) || (p1.Y > h + margin && p2.Y > h + margin))
                    continue;

                int bucket = cache.LegBucket[i];
                (dashed[bucket] ??= new LineBatch()).Add(p1, p2);

                // Directional chevron at 58% along the segment if long enough
                Vector dir = p2 - p1;
                double len = dir.Length;
                if (len > 16.0)
                {
                    dir /= len;
                    Vector perp = new(-dir.Y, dir.X);
                    Point tip = p1 + (dir * (len * 0.58));
                    const double wingLen = 9.0;
                    const double wingSpread = 5.2;

                    var batch = chevrons[bucket] ??= new LineBatch();
                    batch.Add(tip, tip - (dir * wingLen) + (perp * wingSpread));
                    batch.Add(tip, tip - (dir * wingLen) - (perp * wingSpread));
                }
            }

            // One draw call per pen bucket (oldest, faintest bucket first, so newer legs sit on top).
            for (int b = 0; b < RoutePenBuckets.Length; b++)
            {
                dashed[b]?.Draw(dc, RoutePenBuckets[b].Dashed);
                chevrons[b]?.Draw(dc, RoutePenBuckets[b].Solid);
            }
        }

        private RouteCache BuildRouteCache(BoxelProgress boxel, IReadOnlyDictionary<ulong, DateTime> timestamps)
        {
            var cache = new RouteCache
            {
                Boxel = boxel,
                Timestamps = timestamps,
                Visited = boxel.VisitedStars.Count,
                TimestampCount = timestamps.Count,
                Revision = RenderRevision
            };

            var ordered = boxel.VisitedStars.Values
                .Where(s => timestamps.ContainsKey(s.SystemAddress))
                .Select(s =>
                {
                    var f = s.StarPos.FlipZ;
                    return (Pos: new Point(f.X, f.Z), Time: timestamps[s.SystemAddress]);
                })
                .OrderBy(x => x.Time)
                .ToList();

            if (ordered.Count < 2)
                return cache;

            long minTicks = ordered[0].Time.Ticks;
            long spanTicks = Math.Max(1L, ordered[^1].Time.Ticks - minTicks);

            cache.World = new Point[ordered.Count];
            cache.LegBucket = new byte[ordered.Count - 1];
            for (int i = 0; i < ordered.Count; i++)
            {
                cache.World[i] = ordered[i].Pos;
                if (i < ordered.Count - 1)
                {
                    double t = (double)(ordered[i + 1].Time.Ticks - minTicks) / spanTicks;
                    cache.LegBucket[i] = (byte)Math.Clamp((int)(t * (RoutePenBuckets.Length - 1)), 0, RoutePenBuckets.Length - 1);
                }
            }

            return cache;
        }

        private void DrawSelectionRuler(DrawingContext dc, BoxelProgress? boxel)
        {
            if (!SelectedStarAddress.HasValue || boxel == null)
                return;

            BoxelStar? current = GetCurrentStar(boxel);
            if (current is null || current.SystemAddress == SelectedStarAddress.Value)
                return;

            BoxelStar? target = boxel.VisitedStars.TryGetValue(SelectedStarAddress.Value, out var v) ? v
                              : boxel.KnownUnvisitedStars.TryGetValue(SelectedStarAddress.Value, out var u) ? u
                              : null;

            if (target is null)
                return;

            Point p1 = ToScreen(current.StarPos);
            Point p2 = ToScreen(target.StarPos);

            dc.DrawLine(RulerPen, p1, p2);

            // Compute true 3D distance and vertical Y delta
            double dist3D = current.StarPos.DistanceFrom(target.StarPos);
            double deltaY = target.StarPos.Y - current.StarPos.Y;
            string sign = deltaY >= 0 ? "+" : "";

            string labelText = $"{dist3D:F1} ly  (ΔY {sign}{deltaY:F1} ly)";
            var text = MakeText(labelText, 13.5, CurrentStarBrush);

            Point mid = new((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5);
            Rect pill = new(
                mid.X - (text.Width * 0.5) - 6,
                mid.Y - (text.Height * 0.5) - 3,
                text.Width + 12,
                text.Height + 6);

            dc.DrawRoundedRectangle(RulerPillFill, CurrentStarRingPen, pill, 3, 3);
            dc.DrawText(text, new Point(pill.X + 6, pill.Y + 3));
        }

        private void DrawStarTooltip(DrawingContext dc, double w, double h)
        {
            if (_hoveredStar is not { } star || _currentBoxel is null)
                return;

            string status = star.IsCurrent
                ? Loc.Get("CURRENT SYSTEM")
                : _currentBoxel.VisitedStars.ContainsKey(star.SystemAddress) ? Loc.Get("VISITED") :
                star.IsFromNavRoute ? Loc.Get("UNVISITED (NAV ROUTE)") : Loc.Get("UNVISITED (SPANSH)");

            BoxelStar? currentStar = GetCurrentStar(_currentBoxel);
            string distText = currentStar is not null && !star.IsCurrent
                ? Loc.Format($"  |  DIST: {star.StarPos.DistanceFrom(currentStar.StarPos):F1} ly")
                : string.Empty;

            string line1 = Loc.Format($"{star.Name}  [#{star.SystemIndex}]\n{status}  |  Y: {star.StarPos.Y:F1} ly{distText}\nLeft-click: Ruler  |  Right-click: Copy name");

            var text1 = MakeText(line1, 15, HudTextBrush);

            double boxW = text1.Width + 20;
            double boxH = text1.Height + 16;

            // Keep tooltip inside viewport edges
            double x = Math.Min(_lastMousePos.X + 14, w - boxW - 12);
            double y = Math.Min(_lastMousePos.Y + 14, h - boxH - 12);
            x = Math.Max(12, x);
            y = Math.Max(12, y);

            dc.DrawRoundedRectangle(HudBgBrush, _boxelBorderPen, new Rect(x, y, boxW, boxH), 4, 4);
            dc.DrawText(text1, new Point(x + 10, y + 6));
        }

        private Point ToScreen(Position galPos)
        {
            Position flipped = galPos.FlipZ;
            return new Point(
                _panOffset.X + (flipped.X * _pixelsPerLy),
                _panOffset.Y + (flipped.Z * _pixelsPerLy));
        }

        private bool TryGetVisibleScreenPoint(BoxelStar star, double w, double h,
            double visMinX, double visMaxX, double visMinZ, double visMaxZ, ulong? selectedAddr, out Point screen)
        {
            screen = default;
            var p = star.StarPos;

            if (p.X < visMinX || p.X > visMaxX || p.Z < visMinZ || p.Z > visMaxZ)
                return false;

            if (!IsInYSlice(p.Y) && !star.IsCurrent && star.SystemAddress != selectedAddr)
                return false;

            screen = ToScreen(p);
            return !(screen.X < -20 || screen.X > w + 20 || screen.Y < -20 || screen.Y > h + 20);
        }

        private void DrawStars(DrawingContext dc, BoxelProgress boxel, double w, double h, BoxelStar? anchorStar)
        {
            double padLy = 12.0 / Math.Max(_pixelsPerLy, 0.001);
            double visMinX = (-_panOffset.X / _pixelsPerLy) - padLy;
            double visMaxX = ((w - _panOffset.X) / _pixelsPerLy) + padLy;
            double visMinZ = ((_panOffset.Y - h) / _pixelsPerLy) - padLy;
            double visMaxZ = (_panOffset.Y / _pixelsPerLy) + padLy;
            double baseRadius = Math.Clamp(_pixelsPerLy * 0.35, 3.0, 6.0);
            ulong? selectedAddr = SelectedStarAddress;

            bool filterByRange = ShowJumpRangeSphere && JumpRangeLy > 0 && anchorStar is not null;
            bool IsInRange(BoxelStar s) =>
                !filterByRange || s.IsCurrent || s.SystemAddress == selectedAddr || s.StarPos.DistanceFrom(anchorStar!.StarPos) <= JumpRangeLy;

            // ---- One pass: filter + project every star once. Order is Current -> Visited -> Unvisited.
            var currents = _scratchCurrent;
            var visited = _scratchVisited;
            var unvisited = _scratchUnvisited;
            currents.Clear();
            visited.Clear();
            unvisited.Clear();

            foreach (var star in boxel.VisitedStars.Values)
            {
                bool isCurrent = star.IsCurrent;
                if (!isCurrent && !ShowVisitedStars)
                    continue;
                if (!TryGetVisibleScreenPoint(star, w, h, visMinX, visMaxX, visMinZ, visMaxZ, selectedAddr, out var pt))
                    continue;
                (isCurrent ? currents : visited).Add((star, true, pt));
            }

            if (ShowUnvisitedStars)
            {
                foreach (var star in boxel.KnownUnvisitedStars.Values)
                {
                    if (!TryGetVisibleScreenPoint(star, w, h, visMinX, visMaxX, visMinZ, visMaxZ, selectedAddr, out var pt))
                        continue;
                    unvisited.Add((star, false, pt));
                }
            }

            _visibleStars.Clear();
            _visibleStars.AddRange(currents);
            _visibleStars.AddRange(visited);
            _visibleStars.AddRange(unvisited);
            _visiblePan = _panOffset;
            _visibleScale = _pixelsPerLy;
            _visibleValid = true;

            // ---- Dots: batched per style (one draw call each) instead of one DrawEllipse per star.
            var unvisitedIn = new CircleBatch();
            var unvisitedDim = new CircleBatch();
            var visitedIn = new CircleBatch();
            var visitedDim = new CircleBatch();
            double selectedRingRadius = baseRadius + 4.5;

            foreach (var (star, _, pt) in unvisited)
            {
                if (selectedAddr.HasValue && star.SystemAddress == selectedAddr.Value)
                    dc.DrawEllipse(null, StarHoverPen, pt, selectedRingRadius, selectedRingRadius);
                (IsInRange(star) ? unvisitedIn : unvisitedDim).Add(pt, baseRadius);
            }

            foreach (var (star, _, pt) in visited)
            {
                if (selectedAddr.HasValue && star.SystemAddress == selectedAddr.Value)
                    dc.DrawEllipse(null, StarHoverPen, pt, selectedRingRadius, selectedRingRadius);
                (IsInRange(star) ? visitedIn : visitedDim).Add(pt, baseRadius);
            }

            unvisitedDim.Draw(dc, null, DimmedUnvisitedStarPen);
            unvisitedIn.Draw(dc, null, UnvisitedStarPen);
            visitedDim.Draw(dc, DimmedStarBrush, null);
            visitedIn.Draw(dc, StarBrush, null);

            // Current system last so it sits on top.
            foreach (var (star, _, pt) in currents)
            {
                if (selectedAddr.HasValue && star.SystemAddress == selectedAddr.Value)
                    dc.DrawEllipse(null, StarHoverPen, pt, selectedRingRadius, selectedRingRadius);
                dc.DrawEllipse(null, CurrentStarRingPen, pt, baseRadius + 4.5, baseRadius + 4.5);
                dc.DrawEllipse(CurrentStarBrush, null, pt, baseRadius + 1.0, baseRadius + 1.0);
            }

            // ---- Labels in priority order with grid-accelerated collision avoidance.
            if (!ShowStarLabels)
                return;

            LabelGridReset(w, h);

            foreach (var (star, isVisited, screenPt) in _visibleStars)
            {
                // Only show unvisited labels once zoomed in past 0.8 px/ly; always allow current/visited
                if (!isVisited && _pixelsPerLy < 0.8)
                    continue;
                if (isVisited && !star.IsCurrent && _pixelsPerLy < 0.5)
                    continue;

                string tag = star.IsCurrent ? $"#{star.SystemIndex} ({star.Name})" : $"#{star.SystemIndex}";
                double fontSize = isVisited ? 12.0 : 11.5;
                Brush brush = star.IsCurrent ? CurrentStarBrush
                    : !IsInRange(star) ? DimmedTextBrush
                    : isVisited ? HudTextBrush
                    : UnvisitedTextBrush;

                var label = MakeText(tag, fontSize, brush);
                double pad = baseRadius + 5.0;

                // Candidate positions around the dot: Right, Left, Above, Below
                for (int candidate = 0; candidate < 4; candidate++)
                {
                    double px, py;
                    switch (candidate)
                    {
                        case 0: px = screenPt.X + pad; py = screenPt.Y - (label.Height * 0.5); break;
                        case 1: px = screenPt.X - pad - label.Width; py = screenPt.Y - (label.Height * 0.5); break;
                        case 2: px = screenPt.X - (label.Width * 0.5); py = screenPt.Y - pad - label.Height; break;
                        default: px = screenPt.X - (label.Width * 0.5); py = screenPt.Y + pad; break;
                    }

                    Rect bounds = new(px - 2, py - 1, label.Width + 4, label.Height + 2);

                    // Keep clear of top HUD (y < 52) and bottom toolbar (y > h - 56)
                    if (bounds.Top < 52 || bounds.Bottom > h - 56 || bounds.Left < 8 || bounds.Right > w - 8)
                        continue;

                    if (LabelGridIntersects(bounds))
                        continue;

                    LabelGridAdd(bounds);
                    dc.DrawText(label, new Point(px, py));
                    break;
                }
            }
        }

        private void LabelGridReset(double w, double h)
        {
            int cols = Math.Max(1, (int)(w / LabelGridCell) + 2);
            int rows = Math.Max(1, (int)(h / LabelGridCell) + 2);

            if (cols != _labelGridCols || rows != _labelGridRows)
            {
                _labelGrid = new List<Rect>?[cols * rows];
                _labelGridCols = cols;
                _labelGridRows = rows;
                _labelGridUsed.Clear();
                return;
            }

            foreach (int i in _labelGridUsed)
                _labelGrid[i]!.Clear();
            _labelGridUsed.Clear();
        }

        private bool LabelGridIntersects(Rect r)
        {
            int x0 = Math.Clamp((int)(r.Left / LabelGridCell), 0, _labelGridCols - 1);
            int x1 = Math.Clamp((int)(r.Right / LabelGridCell), 0, _labelGridCols - 1);
            int y0 = Math.Clamp((int)(r.Top / LabelGridCell), 0, _labelGridRows - 1);
            int y1 = Math.Clamp((int)(r.Bottom / LabelGridCell), 0, _labelGridRows - 1);

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    var list = _labelGrid[(y * _labelGridCols) + x];
                    if (list is null)
                        continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i].IntersectsWith(r))
                            return true;
                    }
                }
            }

            return false;
        }

        private void LabelGridAdd(Rect r)
        {
            int x0 = Math.Clamp((int)(r.Left / LabelGridCell), 0, _labelGridCols - 1);
            int x1 = Math.Clamp((int)(r.Right / LabelGridCell), 0, _labelGridCols - 1);
            int y0 = Math.Clamp((int)(r.Top / LabelGridCell), 0, _labelGridRows - 1);
            int y1 = Math.Clamp((int)(r.Bottom / LabelGridCell), 0, _labelGridRows - 1);

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    int idx = (y * _labelGridCols) + x;
                    var list = _labelGrid[idx] ??= new List<Rect>();
                    if (list.Count == 0)
                        _labelGridUsed.Add(idx);
                    list.Add(r);
                }
            }
        }

        private void ClearHeatmapColumns()
        {
            _heatmapCellPixelSize = 0;
            if (_heatmapColumns.Count != 0)
                _heatmapColumns = [];
        }

        private HeatmapCache GetHeatmapCache(BoxelProgress boxel)
        {
            long neighbourStars = 0;
            foreach (var n in _neighbourBoxels)
                neighbourStars += n.VisitedStars.Count + n.KnownUnvisitedStars.Count;

            var c = _heatmapCache;
            if (c is not null
                && ReferenceEquals(c.Boxel, boxel)
                && c.Visited == boxel.VisitedStars.Count
                && c.Unvisited == boxel.KnownUnvisitedStars.Count
                && c.Mode == HeatmapMode
                && c.MassCode == OverlayMassCode
                && ReferenceEquals(c.Neighbours, _neighbourBoxels)
                && c.NeighbourStars == neighbourStars
                && c.UseYSlice == UseYSlice
                && c.TargetY == TargetY
                && c.Thickness == YSliceThicknessLy
                && c.Revision == RenderRevision)
            {
                return c;
            }

            c = new HeatmapCache
            {
                Boxel = boxel,
                Visited = boxel.VisitedStars.Count,
                Unvisited = boxel.KnownUnvisitedStars.Count,
                Mode = HeatmapMode,
                MassCode = OverlayMassCode,
                Neighbours = _neighbourBoxels,
                NeighbourStars = neighbourStars,
                UseYSlice = UseYSlice,
                TargetY = TargetY,
                Thickness = YSliceThicknessLy,
                Revision = RenderRevision
            };

            var grid = BoxelHeatmapCalculator.BuildGrid(
                boxel,
                OverlayMassCode,
                HeatmapMode,
                _neighbourBoxels,
                UseYSlice,
                TargetY,
                YSliceThicknessLy);

            c.CellSizeLy = grid.CellSizeLy;
            if (grid.Cells.Count == 0)
                return _heatmapCache = c;

            // Collapse vertical Iy layers into 2D (Ix, Iz) columns
            var columns = new Dictionary<(int Ix, int Iz), (int Visited, int Unvisited, double MinX, double MaxX, double MinZ, double MaxZ, int estimated)>();

            foreach (var cell in grid.Cells)
            {
                var key = (cell.Ix, cell.Iz);
                if (columns.TryGetValue(key, out var existing))
                {
                    columns[key] = (
                        existing.Visited + cell.VisitedCount,
                        existing.Unvisited + cell.UnvisitedCount,
                        existing.MinX, existing.MaxX, existing.MinZ, existing.MaxZ, existing.estimated + cell.EstimatedSystems);
                }
                else
                {
                    columns[key] = (cell.VisitedCount, cell.UnvisitedCount, cell.MinCorner.X, cell.MaxCorner.X, cell.MinCorner.Z, cell.MaxCorner.Z, cell.EstimatedSystems);
                }
            }

            int maxKnownCol = columns.Values.Max(col => col.Visited + col.Unvisited);
            int maxUnvisitedCol = columns.Values.Max(col => col.Unvisited);

            if (_heatmapBrushes.Count > 512)
                _heatmapBrushes.Clear();

            foreach (var kvp in columns)
            {
                var (Visited, Unvisited, MinX, MaxX, MinZ, MaxZ, estimated) = kvp.Value;
                c.Hover.TryAdd(kvp.Key, new SubOctantHoverInfo(kvp.Key.Ix, 0, kvp.Key.Iz, new(MinX, 0, MinZ), new(MaxX, 0, MaxZ), Visited, Unvisited, estimated));

                int known = Visited + Unvisited;
                double intensity = HeatmapMode switch
                {
                    BoxelHeatmapMode.StarDensity => maxKnownCol > 0 ? (double)known / maxKnownCol : 0.0,
                    BoxelHeatmapMode.SurveyCompletion => known > 0 ? (double)Visited / known : 0.0,
                    BoxelHeatmapMode.UnvisitedYield => maxUnvisitedCol > 0 ? (double)Unvisited / maxUnvisitedCol : 0.0,
                    _ => 0.0
                };

                Color baseColor = BoxelHeatmapCalculator.EvaluateHeatmapColor(HeatmapMode, intensity);
                byte alpha = (byte)(32 + intensity * 78);
                var fillColor = Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B);
                if (!_heatmapBrushes.TryGetValue(fillColor, out var fill))
                    _heatmapBrushes[fillColor] = fill = CreateFrozenBrush(fillColor);

                var col = new HeatCol
                {
                    Ix = kvp.Key.Ix,
                    Iz = kvp.Key.Iz,
                    MinX = MinX,
                    MaxX = MaxX,
                    MinZ = MinZ,
                    MaxZ = MaxZ,
                    Fill = fill,
                    Label = known > 0
                        ? (HeatmapMode == BoxelHeatmapMode.SurveyCompletion
                            ? $"{(int)Math.Round((double)Visited / known * 100)}%"
                            : $"{Visited}/{known}")
                        : null
                };
                c.Cols.Add(col);
                c.Index[kvp.Key] = col;
            }

            return _heatmapCache = c;
        }

        private void DrawHeatmap(DrawingContext dc, BoxelProgress boxel, double minVisX, double maxVisX, double minVisZ, double maxVisZ)
        {
            if (HeatmapMode == BoxelHeatmapMode.None)
            {
                _hoveredSubOctant = null;
                ClearHeatmapColumns();
                return;
            }

            // BuildGrid scans every star, so it is only re-run when its inputs change, not on every pan/zoom/hover frame.
            var cache = GetHeatmapCache(boxel);
            if (cache.Cols.Count == 0)
            {
                ClearHeatmapColumns();
                return;
            }

            double cellPixelSize = cache.CellSizeLy * _pixelsPerLy;
            if (cellPixelSize < 2.0)
            {
                ClearHeatmapColumns();
                return;
            }

            _heatmapColumns = cache.Hover;
            _heatmapCellPixelSize = cellPixelSize;

            foreach (var col in cache.Cols)
            {
                if (col.MaxX < minVisX || col.MinX > maxVisX || col.MaxZ < minVisZ || col.MinZ > maxVisZ)
                    continue;

                double left = _panOffset.X + (col.MinX * _pixelsPerLy);
                double top = _panOffset.Y - (col.MaxZ * _pixelsPerLy);
                var rect = new Rect(left, top, cellPixelSize, cellPixelSize);

                // The hovered-cell highlight is drawn on the overlay layer.
                dc.DrawRectangle(col.Fill, HeatmapCellBorderPen, rect);

                if (cellPixelSize >= 46 && col.Label is { } label)
                {
                    var ft = MakeText(label, 11.0, HudTextBrush);
                    if (ft.Width + 6 < cellPixelSize && ft.Height + 4 < cellPixelSize)
                    {
                        dc.DrawText(ft, new Point(left + (cellPixelSize - ft.Width) * 0.5, top + (cellPixelSize - ft.Height) * 0.5));
                    }
                }
            }
        }

        private void DrawCoordinateGrid(DrawingContext dc,
                                        double w,
                                        double h,
                                        double minX,
                                        double maxX,
                                        double minZ,
                                        double maxZ)
        {
            double step = GridSteps.FirstOrDefault(s => s * _pixelsPerLy >= 60);
            if (step == 0) step = 5000;

            for (double x = Math.Floor(minX / step) * step; x <= maxX; x += step)
            {
                double sx = _panOffset.X + (x * _pixelsPerLy);
                Pen pen = Math.Abs(x) < 0.01 ? AxisPen : GridPen;
                dc.DrawLine(pen, new Point(sx, 0), new Point(sx, h));
            }

            for (double z = Math.Floor(minZ / step) * step; z <= maxZ; z += step)
            {
                double sy = _panOffset.Y - (z * _pixelsPerLy);
                Pen pen = Math.Abs(z) < 0.01 ? AxisPen : GridPen;
                dc.DrawLine(pen, new Point(0, sy), new Point(w, sy));
            }
        }

        private void DrawCurrentBoxel(DrawingContext dc, double minVisX, double maxVisX, double minVisZ, double maxVisZ)
        {
            if (_currentBoxel is not { } boxel)
                return;

            if (boxel.MaxCorner.X < minVisX || boxel.MinCorner.X > maxVisX ||
                boxel.MaxCorner.Z < minVisZ || boxel.MinCorner.Z > maxVisZ)
                return;

            double left = _panOffset.X + (boxel.MinCorner.X * _pixelsPerLy);
            double top = _panOffset.Y - (boxel.MaxCorner.Z * _pixelsPerLy);
            double size = boxel.SideLengthLy * _pixelsPerLy;

            if (size < 1.5)
                return;

            Brush fill = boxel.CompletionRatio >= 1.0 ? BoxelFillDone
                : boxel.CompletionRatio >= 0.5 ? BoxelFillMid
                : BoxelFillLow;

            dc.DrawRectangle(fill, _boxelBorderPen, new Rect(left, top, size, size));

            if (size >= 55)
            {
                string text = $"{boxel.DisplayName} ({boxel.VisitedStars.Count}/{boxel.EstimatedTotalSystems})";
                var label = MakeText(text, 13.5, HudTextBrush);
                if (label.Width + 8 < size)
                    dc.DrawText(label, new Point(left + 4, top + 3));
            }
        }

        #endregion

        #region Text and State Helpers
        private FormattedText MakeText(string text, double size, Brush brush)
        {
            int sizeKey = (int)Math.Round(size * 10);
            var key = (text, brush, sizeKey);

            if (!_textCache.TryGetValue(key, out var ft))
            {
                if (_textCache.Count > 8000)
                    _textCache.Clear();

                ft = new FormattedText(
                    text,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    _hudTypeface,
                    size,
                    brush,
                    dpiScale);

                _textCache[key] = ft;
            }

            return ft;
        }

        private void SyncMassCodes()
        {
            _enabledMassCodes.Clear();
            if (EnabledMassCodes is not null)
            {
                foreach (char c in EnabledMassCodes)
                    _enabledMassCodes.Add(char.ToUpperInvariant(c));
            }
            else
            {
                foreach (char c in new[] { 'A', 'B', 'C', 'D', 'E', 'F', 'G', 'H' })
                    _enabledMassCodes.Add(c);
            }

            _heatmapCache = null; // neighbour filtering depends on the enabled mass codes
            InvalidateVisual();
        }

        private bool IsInYSlice(double y) => !UseYSlice || Math.Abs(y - TargetY) <= YSliceThicknessLy;
        #endregion
    }
}
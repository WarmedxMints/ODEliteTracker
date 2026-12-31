using HelixToolkit.Wpf.SharpDX;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Services;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
// Scene maths stays in WPF's double-precision Media3D structs; they are converted to
// System.Numerics at the moment geometry is handed to the SharpDX elements.
using Point3D = System.Windows.Media.Media3D.Point3D;
using Point3DCollection = System.Windows.Media.Media3D.Point3DCollection;
using Rect3D = System.Windows.Media.Media3D.Rect3D;
using Vector3D = System.Windows.Media.Media3D.Vector3D;
using Vector3 = System.Numerics.Vector3;
using Color4 = HelixToolkit.Maths.Color4;
// Aliased individually (rather than importing the namespaces) so HelixToolkit's own Colour / HitTestResult
// types can't become ambiguous with System.Windows.Media.
using Vector3Collection = HelixToolkit.Vector3Collection;
using IntCollection = HelixToolkit.IntCollection;
using LineGeometry3D = HelixToolkit.SharpDX.LineGeometry3D;
using PointGeometry3D = HelixToolkit.SharpDX.PointGeometry3D;
using MeshGeometry3D = HelixToolkit.SharpDX.MeshGeometry3D;
using DefaultEffectsManager = HelixToolkit.SharpDX.DefaultEffectsManager;

namespace ODEliteTracker.Controls.Exploration.Boxel
{
    public sealed class Boxel3DMapControl : UserControl
    {
        #region Dependency Properties
        public static readonly DependencyProperty PixelsPerLyProperty =
            DependencyProperty.Register(
                nameof(PixelsPerLy),
                typeof(double),
                typeof(Boxel3DMapControl),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

        public double PixelsPerLy
        {
            get => (double)GetValue(PixelsPerLyProperty);
            set => SetValue(PixelsPerLyProperty, value);
        }

        public static readonly DependencyProperty CurrentBoxelProperty =
            DependencyProperty.Register(nameof(CurrentBoxel), typeof(BoxelProgress), typeof(Boxel3DMapControl),
                new PropertyMetadata(null, OnBoxelDataChanged));

        public BoxelProgress? CurrentBoxel
        {
            get => (BoxelProgress?)GetValue(CurrentBoxelProperty);
            set => SetValue(CurrentBoxelProperty, value);
        }

        public static readonly DependencyProperty RenderRevisionProperty =
            DependencyProperty.Register(nameof(RenderRevision), typeof(int), typeof(Boxel3DMapControl),
                new PropertyMetadata(0, OnScenePropertyChanged));

        public int RenderRevision
        {
            get => (int)GetValue(RenderRevisionProperty);
            set => SetValue(RenderRevisionProperty, value);
        }

        public static readonly DependencyProperty BoxelBorderBrushProperty =
            DependencyProperty.Register(nameof(BoxelBorderBrush), typeof(Brush), typeof(Boxel3DMapControl),
                new PropertyMetadata(new SolidColorBrush(Color.FromRgb(255, 113, 0)), OnScenePropertyChanged));

        public Brush BoxelBorderBrush
        {
            get => (Brush)GetValue(BoxelBorderBrushProperty);
            set => SetValue(BoxelBorderBrushProperty, value);
        }

        public static readonly DependencyProperty HudTextBrushProperty =
            DependencyProperty.Register(nameof(HudTextBrush), typeof(Brush), typeof(Boxel3DMapControl),
                new PropertyMetadata(new SolidColorBrush(Color.FromRgb(220, 232, 245)), OnOverlayPropertyChanged));

        public Brush HudTextBrush
        {
            get => (Brush)GetValue(HudTextBrushProperty);
            set => SetValue(HudTextBrushProperty, value);
        }

        public static readonly DependencyProperty HudBgBrushProperty =
            DependencyProperty.Register(nameof(HudBgBrush), typeof(Brush), typeof(Boxel3DMapControl),
                new PropertyMetadata(new SolidColorBrush(Color.FromArgb(205, 11, 15, 22)), OnOverlayPropertyChanged));

        public Brush HudBgBrush
        {
            get => (Brush)GetValue(HudBgBrushProperty);
            set => SetValue(HudBgBrushProperty, value);
        }

        public static readonly DependencyProperty ShowVisitedStarsProperty =
            DependencyProperty.Register(nameof(ShowVisitedStars), typeof(bool), typeof(Boxel3DMapControl),
                new PropertyMetadata(true, OnScenePropertyChanged));

        public bool ShowVisitedStars
        {
            get => (bool)GetValue(ShowVisitedStarsProperty);
            set => SetValue(ShowVisitedStarsProperty, value);
        }

        public static readonly DependencyProperty ShowUnvisitedStarsProperty =
            DependencyProperty.Register(nameof(ShowUnvisitedStars), typeof(bool), typeof(Boxel3DMapControl),
                new PropertyMetadata(true, OnScenePropertyChanged));

        public bool ShowUnvisitedStars
        {
            get => (bool)GetValue(ShowUnvisitedStarsProperty);
            set => SetValue(ShowUnvisitedStarsProperty, value);
        }

        public static readonly DependencyProperty ShowStarLabelsProperty =
            DependencyProperty.Register(nameof(ShowStarLabels), typeof(bool), typeof(Boxel3DMapControl),
                new PropertyMetadata(true, OnOverlayPropertyChanged));

        public bool ShowStarLabels
        {
            get => (bool)GetValue(ShowStarLabelsProperty);
            set => SetValue(ShowStarLabelsProperty, value);
        }

        public static readonly DependencyProperty SelectedStarAddressProperty =
            DependencyProperty.Register(nameof(SelectedStarAddress), typeof(ulong?), typeof(Boxel3DMapControl),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedStarAddressChanged));

        public ulong? SelectedStarAddress
        {
            get => (ulong?)GetValue(SelectedStarAddressProperty);
            set => SetValue(SelectedStarAddressProperty, value);
        }

        public static readonly DependencyProperty CopyStarCommandProperty =
            DependencyProperty.Register(nameof(CopyStarCommand), typeof(ICommand), typeof(Boxel3DMapControl),
                new PropertyMetadata(null));

        public static readonly DependencyProperty VisitTimestampsProperty =
            DependencyProperty.Register(nameof(VisitTimestamps), typeof(IReadOnlyDictionary<ulong, DateTime>), typeof(Boxel3DMapControl),
                new PropertyMetadata(null, OnScenePropertyChanged));

        public IReadOnlyDictionary<ulong, DateTime>? VisitTimestamps
        {
            get => (IReadOnlyDictionary<ulong, DateTime>?)GetValue(VisitTimestampsProperty);
            set => SetValue(VisitTimestampsProperty, value);
        }

        public static readonly DependencyProperty ShowRouteLinesProperty =
            DependencyProperty.Register(nameof(ShowRouteLines), typeof(bool), typeof(Boxel3DMapControl),
                new PropertyMetadata(true, OnScenePropertyChanged));

        public bool ShowRouteLines
        {
            get => (bool)GetValue(ShowRouteLinesProperty);
            set => SetValue(ShowRouteLinesProperty, value);
        }

        public static readonly DependencyProperty ShowGridLinesProperty = DependencyProperty.Register(
            nameof(ShowGridLines),
            typeof(bool),
            typeof(Boxel3DMapControl),
            new PropertyMetadata(true, (d, _) => ((Boxel3DMapControl)d).UpdateRearFaceGrids()));

        public bool ShowGridLines
        {
            get => (bool)GetValue(ShowGridLinesProperty);
            set => SetValue(ShowGridLinesProperty, value);
        }

        public static readonly DependencyProperty ShowJumpRangeSphereProperty = DependencyProperty.Register(
            nameof(ShowJumpRangeSphere),
            typeof(bool),
            typeof(Boxel3DMapControl),
            new PropertyMetadata(false, OnJumpRangeSphereVisibilityChanged));

        public bool ShowJumpRangeSphere
        {
            get => (bool)GetValue(ShowJumpRangeSphereProperty);
            set => SetValue(ShowJumpRangeSphereProperty, value);
        }

        private static void OnJumpRangeSphereVisibilityChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Boxel3DMapControl ctrl)
            {
                ctrl.UpdateJumpRangeVisuals();
                ctrl.RebuildOverlay();
            }
        }

        public static readonly DependencyProperty JumpRangeLyProperty = DependencyProperty.Register(
            nameof(JumpRangeLy),
            typeof(double),
            typeof(Boxel3DMapControl),
            new PropertyMetadata(0.0, OnJumpRangeChanged));

        public double JumpRangeLy
        {
            get => (double)GetValue(JumpRangeLyProperty);
            set => SetValue(JumpRangeLyProperty, value);
        }

        private static void OnJumpRangeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Boxel3DMapControl ctrl || !ctrl.ShowJumpRangeSphere)
                return;

            double oldVal = (double)e.OldValue;
            double newVal = (double)e.NewValue;

            // Ignore micro-fluctuations during fuel scooping until the range shifts by >= 0.05 Ly
            if (Math.Abs(newVal - oldVal) >= 0.05 || newVal <= 0)
            {
                ctrl.UpdateJumpRangeVisuals();
                ctrl.RebuildOverlay();
            }
        }

        public static readonly DependencyProperty ShowMassCodeOverlayProperty = DependencyProperty.Register(
            nameof(ShowMassCodeOverlay),
            typeof(bool),
            typeof(Boxel3DMapControl),
            new PropertyMetadata(false, (d, _) => ((Boxel3DMapControl)d).RebuildMassCodeOverlay3D()));

        public bool ShowMassCodeOverlay
        {
            get => (bool)GetValue(ShowMassCodeOverlayProperty);
            set => SetValue(ShowMassCodeOverlayProperty, value);
        }

        public static readonly DependencyProperty OverlayMassCodeProperty = DependencyProperty.Register(
            nameof(OverlayMassCode),
            typeof(char),
            typeof(Boxel3DMapControl),
            new PropertyMetadata('c', (d, _) =>
            {
                if (d is Boxel3DMapControl ctrl)
                {
                    ctrl.RebuildMassCodeOverlay3D();
                    if (ctrl.CurrentBoxel != null)
                        ctrl.RebuildHeatmap(ctrl.CurrentBoxel);
                }
            }));

        public char OverlayMassCode
        {
            get => (char)GetValue(OverlayMassCodeProperty);
            set => SetValue(OverlayMassCodeProperty, value);
        }

        public static readonly DependencyProperty EnabledMassCodesProperty =
            DependencyProperty.Register(
                nameof(EnabledMassCodes),
                typeof(IEnumerable<char>),
                typeof(Boxel3DMapControl),
                new PropertyMetadata(null, OnEnabledMassCodesChanged));

        public static readonly DependencyProperty NeighbourBoxelsProperty =
            DependencyProperty.Register(
                nameof(NeighbourBoxels),
                typeof(IEnumerable<BoxelProgress>),
                typeof(Boxel3DMapControl),
                new PropertyMetadata(null, OnNeighbourBoxelsPropertyChanged));

        public IReadOnlyList<BoxelProgress>? NeighbourBoxels
        {
            get => (IReadOnlyList<BoxelProgress>?)GetValue(NeighbourBoxelsProperty);
            set => SetValue(NeighbourBoxelsProperty, value);
        }
        public static readonly DependencyProperty ShowNeighbourBoxelsProperty =
            DependencyProperty.Register(
                nameof(ShowNeighbourBoxels),
                typeof(bool),
                typeof(Boxel3DMapControl),
                new PropertyMetadata(true, (d, _) =>
                {
                    var ctrl = (Boxel3DMapControl)d;
                    if (ctrl.CurrentBoxel is { } boxel)
                        ctrl.RebuildNeighbourBoxels(boxel);
                }));
        public bool ShowNeighbourBoxels
        {
            get => (bool)GetValue(ShowNeighbourBoxelsProperty);
            set => SetValue(ShowNeighbourBoxelsProperty, value);
        }

        public static readonly DependencyProperty OnlyShowContainedNeighbourBoxelsProperty =
            DependencyProperty.Register(
                nameof(OnlyShowContainedNeighbourBoxels),
                typeof(bool),
                typeof(Boxel3DMapControl),
                new PropertyMetadata(false, (d, _) =>
                {
                    var ctrl = (Boxel3DMapControl)d;
                    if (ctrl.CurrentBoxel is { } boxel)
                    {
                        ctrl.RebuildNeighbourBoxels(boxel);
                        ctrl.UpdateSelectedNeighbourHighlight();
                    }
                }));

        public bool OnlyShowContainedNeighbourBoxels
        {
            get => (bool)GetValue(OnlyShowContainedNeighbourBoxelsProperty);
            set => SetValue(OnlyShowContainedNeighbourBoxelsProperty, value);
        }

        public static readonly DependencyProperty HeatmapModeProperty =
            DependencyProperty.Register(
                nameof(HeatmapMode),
                typeof(BoxelHeatmapMode),
                typeof(Boxel3DMapControl),
                new PropertyMetadata(BoxelHeatmapMode.None, (d, _) =>
                {
                    var ctrl = (Boxel3DMapControl)d;
                    if (ctrl.CurrentBoxel is { } boxel)
                    {
                        ctrl.RebuildHeatmap(boxel);
                    }
                }));

        public BoxelHeatmapMode HeatmapMode
        {
            get => (BoxelHeatmapMode)GetValue(HeatmapModeProperty);
            set => SetValue(HeatmapModeProperty, value);
        }


        private static void OnNeighbourBoxelsPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Boxel3DMapControl ctrl)
                return;

            ctrl.UnsubscribeNeighbourItems(ctrl._neighbourBoxels);

            ctrl._neighbourBoxels = e.NewValue is IEnumerable<BoxelProgress> items
                ? items.ToList()
                : [];

            ctrl.SubscribeNeighbourItems(ctrl._neighbourBoxels);
            ctrl.RequestSceneRebuild(resetCamera: false);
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

            if (e.PropertyName == nameof(BoxelProgress.IsSelected))
            {
                UpdateSelectedNeighbourHighlight();
                return;
            }

            if (CurrentBoxel is { } boxel)
                RebuildNeighbourBoxels(boxel);
        }

        private void UpdateSelectedNeighbourHighlight()
        {
            var selected = _neighbourBoxels.FirstOrDefault(n => n.IsSelected);

            if (_viewport is null || CurrentBoxel is not { } activeBoxel || selected is null
                || !ShowNeighbourBoxels || selected.IsHidden || selected.BoxelId == activeBoxel.BoxelId
                || (!selected.ShouldRenderAsNeighbour(activeBoxel, _enabledMassCodes, OnlyShowContainedNeighbourBoxels)))
            {
                _selectedNeighbourWireframe.BoundingBox = new Rect3D();
                return;
            }

            Point3D minPt = ToScenePoint(selected.MinCorner, activeBoxel.Center);
            Point3D maxPt = ToScenePoint(selected.MaxCorner, activeBoxel.Center);

            double sizeX = Math.Abs(maxPt.X - minPt.X);
            double sizeY = Math.Abs(maxPt.Y - minPt.Y);
            double sizeZ = Math.Abs(maxPt.Z - minPt.Z);

            double x = Math.Min(minPt.X, maxPt.X);
            double y = Math.Min(minPt.Y, maxPt.Y);
            double z = Math.Min(minPt.Z, maxPt.Z);

            _selectedNeighbourWireframe.BoundingBox = new Rect3D(x, y, z, sizeX, sizeY, sizeZ);
        }
        public static readonly DependencyProperty UseYSliceProperty = DependencyProperty.Register(
            nameof(UseYSlice),
            typeof(bool),
            typeof(Boxel3DMapControl),
            new PropertyMetadata(false, OnYSlicePropertyChanged));

        public bool UseYSlice
        {
            get => (bool)GetValue(UseYSliceProperty);
            set => SetValue(UseYSliceProperty, value);
        }

        public static readonly DependencyProperty TargetYProperty = DependencyProperty.Register(
            nameof(TargetY),
            typeof(double),
            typeof(Boxel3DMapControl),
            new PropertyMetadata(0.0, OnYSlicePropertyChanged));

        public double TargetY
        {
            get => (double)GetValue(TargetYProperty);
            set => SetValue(TargetYProperty, value);
        }

        public static readonly DependencyProperty YSliceThicknessLyProperty = DependencyProperty.Register(
            nameof(YSliceThicknessLy),
            typeof(double),
            typeof(Boxel3DMapControl),
            new PropertyMetadata(10.0, OnYSlicePropertyChanged));

        public double YSliceThicknessLy
        {
            get => (double)GetValue(YSliceThicknessLyProperty);
            set => SetValue(YSliceThicknessLyProperty, value);
        }

        private static void OnYSlicePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Boxel3DMapControl ctrl)
            {
                ctrl.RequestSceneRebuild(resetCamera: false);
                if (ctrl.CurrentBoxel != null)
                    ctrl.RebuildHeatmap(ctrl.CurrentBoxel);
            }
        }

        public IEnumerable<char>? EnabledMassCodes
        {
            get => (IEnumerable<char>?)GetValue(EnabledMassCodesProperty);
            set => SetValue(EnabledMassCodesProperty, value);
        }

        private static void OnEnabledMassCodesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Boxel3DMapControl ctrl)
                return;

            if (e.OldValue is INotifyCollectionChanged oldObs)
                oldObs.CollectionChanged -= ctrl.OnMassCodesCollectionChanged;

            if (e.NewValue is INotifyCollectionChanged newObs)
                newObs.CollectionChanged += ctrl.OnMassCodesCollectionChanged;

            ctrl.SyncMassCodes();
        }

        private void OnMassCodesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
            => SyncMassCodes();

        public ICommand? CopyStarCommand
        {
            get => (ICommand?)GetValue(CopyStarCommandProperty);
            set => SetValue(CopyStarCommandProperty, value);
        }

        #endregion

        #region Fields & 3D Visual Layers
        private long _lastHitTestMs;
        private long _lastCameraUpdateTicks;
        private BoxelStar? _cachedCurrentStar;
        private readonly List<(BoxelStar Star, bool IsVisited, Point3D ScenePos, Point ScreenPos, bool Priority, double DistanceSquared)> _labelCandidates = new();
        // Stopwatch ticks, ~12 ms. (Environment.TickCount64 only advances in ~15 ms steps on Windows, which halved the real rate.)
        private static readonly long CameraUpdateGapTicks = System.Diagnostics.Stopwatch.Frequency * 12 / 1000;
        private System.Windows.Threading.DispatcherTimer? _cameraTrailingTimer;
        private int _lastRearGridMask = -1;
        private static readonly TimeSpan FrameInterval = MapFrameRateLimiter.MovementFrameInterval;
        private TimeSpan _lastMovementFrame;

        private const int MaxProjectedLabels3D = 80;
        private readonly List<TextBlock> _labelPool = [];
        private readonly HashSet<Key> _pressedKeys = [];
        private DateTime _lastRenderTime = DateTime.UtcNow;
        private bool _isMovementLoopHooked;
        private readonly Viewport3DX? _viewport;
        private readonly Grid? _rootGrid;
        private bool _renderFailed;
        private readonly Canvas? _overlayCanvas;
        private bool _sceneRebuildQueued;
        private bool _pendingCameraReset;
        private bool _suppressCameraFocus;
        // 3D Geometry Layers
        private List<BoxelProgress> _neighbourBoxels = [];
        private LineLayer? _neighbourBoxelLines;
        private PointLayer? _neighbourVisitedStarsVisual;
        private PointLayer? _neighbourUnvisitedStarsVisual;
        private SubOctantCell? _hoveredSubOctant;
        // Cell bounds kept on the CPU so hover can be a ray/AABB test instead of a GPU-mesh FindHits over every cell.
        private readonly List<(SubOctantCell Cell, Vector3 Min, Vector3 Max)> _heatmapCells = new();
        private readonly LineLayer _hoveredSubOctantWireframe = new()
        {
            Color = Colors.White,
            Thickness = 1.5
        };
        private readonly BoxWireframeLayer _boxelCube = new() { Thickness = 2.0, Fill = new SolidColorBrush(Color.FromArgb(180, 255, 113, 0)) };
        private readonly LineLayer _floorGridLines = new() { Color = Color.FromArgb(90, 255, 255, 255), Thickness = 1.0 }; // was 40 / 0.75 under WPF; sub-pixel + low alpha vanishes in SharpDX
        private readonly LineLayer[] _routeFadeLayers = CreateRouteFadeLayers();
        private readonly PointLayer _unvisitedStarsVisual = new() { Color = Color.FromArgb(165, 160, 175, 195), Size = 4.5 };
        private readonly PointLayer _visitedStarsVisual = new() { Color = Color.FromRgb(230, 245, 255), Size = 5.5 };
        private readonly PointLayer _currentStarVisual = new() { Color = Color.FromRgb(0, 255, 136), Size = 8.5 };
        private readonly LineLayer _selectionMarkerLines = new() { Color = Color.FromRgb(0, 255, 136), Thickness = 1.6 };
        private readonly LineLayer _hoverMarkerLines = new() { Color = Color.FromArgb(200, 0, 216, 255), Thickness = 1.4 };
        private readonly LineLayer _rulerLines = new() { Color = Color.FromRgb(0, 255, 136), Thickness = 1.5 };
        private readonly LineLayer? _jumpRangeRings;
        private readonly LineLayer? _jumpRangeEquator;
        private readonly LineLayer? _jumpRangeMeridians;

        private readonly BoxWireframeLayer _ySliceSlabWireframe = new()
        {
            Thickness = 1.5,
            Fill = new SolidColorBrush(Color.FromArgb(145, 0, 216, 255))
        };

        private readonly BoxWireframeLayer _selectedNeighbourWireframe = new()
        {
            Thickness = 2.0,
            Fill = CreateFrozenBrush(Color.FromArgb(230, 0, 216, 255))
        };

        private LineLayer? _massCodeGridLines;
        private Point3D? _anchorScenePos;
        private readonly PointLayer? _dimmedUnvisitedStarsVisual;
        private readonly PointLayer? _dimmedVisitedStarsVisual;
        // Interaction & Cache State
        private readonly List<(BoxelStar Star, bool IsVisited, Point3D ScenePos)> _visibleStars = [];
        // Screen-space projections are rebuilt only when the camera, viewport size,
        // or visible-star set changes; mouse movement reads this cache only.
        private readonly List<(BoxelStar Star, bool IsVisited, Point3D ScenePos, Point ScreenPos)> _projectedStars = [];
        private readonly GroupModel3D _heatmapContainer = new();
        private BoxelStar? _hoveredStar;
        private Point _mouseDownPos;
        private bool _isMouseDown;
        private bool _wasDragged;
        private Border? _rulerPillBorder;
        private TextBlock? _rulerPillText;
        private Border? _tooltipBorder;
        private TextBlock? _tooltipText;

        // One DirectX effects manager (shader cache) shared by every map instance. Created lazily so the
        // XAML designer / design-mode path never touches the GPU.
        private static readonly Lazy<DefaultEffectsManager> SharedEffectsManager = new(CreateEffectsManager);

        private static DefaultEffectsManager CreateEffectsManager()
        {
            var manager = new DefaultEffectsManager();
            // Release the DirectX device/shader cache at app exit. ShutdownFinished fires after every window's
            // viewport has been disposed (see DisposeScene), so nothing is still using it.
            if (Application.Current?.Dispatcher is { } appDispatcher)
            {
                appDispatcher.ShutdownFinished += (_, _) =>
                {
                    try { manager.Dispose(); } catch { /* exiting anyway */ }
                };
            }
            return manager;
        }

        private static readonly Brush CurrentLabelBrush = CreateFrozenBrush(Color.FromRgb(0, 255, 136));
        private static readonly Brush UnvisitedLabelBrush = CreateFrozenBrush(Color.FromArgb(150, 160, 175, 195));

        private static SolidColorBrush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        #endregion

        #region Control Initialization
        public Boxel3DMapControl()
        {
            ClipToBounds = true;
            Focusable = true;
            FocusVisualStyle = null;

            MapFrameRateLimiter.Apply(60); // process-wide 60 fps cap (safe to call from every instance)

            if (DesignerProperties.GetIsInDesignMode(this))
            {
                Content = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(7, 9, 13)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(60, 80, 100)),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock
                    {
                        Text = "3D Boxel Map (Design Mode)",
                        Foreground = Brushes.Gray,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                return;
            }

            var root = new Grid
            {
                Background = new SolidColorBrush(Color.FromRgb(7, 9, 13))
            };
            _rootGrid = root;

            _viewport = new BoxelViewport
            {
                EffectsManager = SharedEffectsManager.Value,
                // The DirectX surface is opaque, so the colour that used to come from the Grid behind a
                // transparent HelixViewport3D is now the viewport's own clear colour.
                BackgroundColor = Color.FromRgb(7, 9, 13),
                // Viewport3DX has no implicit default camera; ResetCamera() repositions this once a boxel is set.
                Camera = new PerspectiveCamera
                {
                    Position = new Point3D(0, -100, 50),
                    LookDirection = new Vector3D(0, 100, -50),
                    UpDirection = new Vector3D(0, 0, 1),
                    FieldOfView = 45,
                    NearPlaneDistance = 0.1,
                    FarPlaneDistance = 100000
                },
                ShowCoordinateSystem = true,
                CoordinateSystemHorizontalPosition = 0.9, // top-right (offsets are relative to viewport centre)
                CoordinateSystemVerticalPosition = 0.8,
                CoordinateSystemSize = 1.5,
                ShowViewCube = false,
                EnableRenderFrustum = true, // skip models fully outside the view
                // This is an information view (boxes and points), so anti-aliasing is switched off: it's a large share of
                // GPU cost at full-screen resolution. Use MSAALevel.Two (or an FXAALevel) if edges ever look too rough.
                MSAA = HelixToolkit.SharpDX.MSAALevel.Disable,
                FXAALevel = HelixToolkit.SharpDX.FXAALevel.None,
                // Helix renders at least this many frames for EVERY invalidation (docs: "render at least N frames for each
                // InvalidateRenderer", default 6). Each camera move / hover update was costing N full frames.
                MinimumUpdateCount = 1,
                EnableCursorPosition = false, // don't unproject the cursor on every mouse move
                // Helix's docs: "Increase swapchain fps by speed up the wpf composition target frame rate... Default is enabled."
                // That fights the 60 fps cap (MapFrameRateLimiter) and renders far above the display's refresh rate.
                IncreaseSwapchainFPS = false,
                CameraInertiaFactor = 0.75, // Settles faster so GPU drops back to 0% idle sooner
                ModelUpDirection = new Vector3D(0, 0, 1),
                Focusable = true,
            };

            // Left-drag rotates, middle-drag pans (v3 has no RotateGesture/PanGesture properties; gestures are InputBindings).
            _viewport.InputBindings.Add(new MouseBinding(ViewportCommands.Rotate!, new MouseGesture(MouseAction.LeftClick)));
            _viewport.InputBindings.Add(new MouseBinding(ViewportCommands.Pan!, new MouseGesture(MouseAction.MiddleClick)));

            _viewport.MouseEnter += (_, _) => { if (!_viewport.IsKeyboardFocusWithin) _viewport.Focus(); };

            _viewport.PreviewMouseDown += (_, _) => _viewport.Focus();

            // Mouse moves can arrive at 125-1000 Hz; every one that reaches Helix moves the camera and queues a render.
            // Pass at most ~80 per second to the viewport. Our own hover/hit-testing handler sits on this control's
            // PreviewMouseMove (earlier in the tunnelling route) so hover stays fully responsive, and pan/rotate use
            // absolute positions so no drag distance is lost by dropping intermediate events.
            long lastViewportMove = 0;
            long minMoveGap = System.Diagnostics.Stopwatch.Frequency / 80;
            _viewport.PreviewMouseMove += (_, e) =>
            {
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                if (now - lastViewportMove < minMoveGap)
                    e.Handled = true;
                else
                    lastViewportMove = now;
            };
            _viewport.PreviewKeyDown += OnViewportPreviewKeyDown;
            _viewport.PreviewKeyUp += OnViewportPreviewKeyUp;
            LostKeyboardFocus += (_, _) => StopMovementLoop();

            // SharpDX owns a DirectX device + render thread that keep the process alive unless the viewport is
            // disposed. Unloaded fires on tab switches too, so dispose when the host window closes (or the app shuts down).
            Loaded += OnControlLoadedHookWindow;
            Dispatcher.ShutdownStarted += OnDispatcherShutdownStarted;
            IsVisibleChanged += (_, e) => { if (e.NewValue is false) StopMovementLoop(); };

            _viewport.Loaded += (s, e) =>
            {
                // The SharpDX axis gizmo is a CoordinateSystemModel3D with real colour properties, so the
                // old "dig the arrows out of the visual tree" hack is no longer needed.
                if (_viewport.Template.FindName("PART_CoordinateView", _viewport) is CoordinateSystemModel3D coordSystem)
                {
                    coordSystem.AxisXColor = Color.FromRgb(150, 75, 75); // muted red   (scene X)
                    coordSystem.AxisYColor = Color.FromRgb(75, 75, 150); // muted blue  (scene Y - forward)
                    coordSystem.AxisZColor = Color.FromRgb(75, 150, 75); // muted green (scene Z - Elite Y / up)
                    coordSystem.CoordinateSystemLabelX = "X";
                    coordSystem.CoordinateSystemLabelY = "Z"; // scene Y (forward) is Elite Z
                    coordSystem.CoordinateSystemLabelZ = "Y"; // scene Z (up) is Elite Y
                }


                if (CurrentBoxel != null)
                    ResetCamera(animationTimeMs: 300.0);
            };

            _viewport.AddHandler(Viewport3DX.CameraChangedEvent, new RoutedEventHandler((_, _) => OnViewportCameraChanged()));

            // DirectX start-up/render failures (e.g. Wine/Proton's d3dcompiler_47 not implementing shader reflection)
            // are relayed here instead of crashing; Helix would otherwise paint the raw stack trace over the map.
            _viewport.RenderExceptionOccurred += OnViewportRenderException;

            // Everything is flat-shaded (translucent cells + lines + points), so a single full-strength
            // ambient light replaces WPF's DefaultLights.
            _viewport.Items.Add(new AmbientLight3D { Color = Colors.White });

            _viewport.Items.Add(_ySliceSlabWireframe);
            _viewport.Items.Add(_floorGridLines);
            _viewport.Items.Add(_boxelCube);
            foreach (var layer in _routeFadeLayers)
                _viewport.Items.Add(layer);
            _viewport.Items.Add(_unvisitedStarsVisual);
            _viewport.Items.Add(_visitedStarsVisual);
            _viewport.Items.Add(_currentStarVisual);
            _viewport.Items.Add(_heatmapContainer);
            _viewport.Items.Add(_selectionMarkerLines);
            _viewport.Items.Add(_rulerLines);
            _viewport.Items.Add(_hoverMarkerLines);
            _viewport.Items.Add(_hoveredSubOctantWireframe);
            _viewport.Items.Add(_selectedNeighbourWireframe);


            _jumpRangeRings = new LineLayer
            {
                Thickness = 1.0,
                // Subtle cyan to match route line
                Color = Color.FromArgb(95, 0, 210, 255)
            };
            _viewport.Items.Add(_jumpRangeRings);

            _jumpRangeEquator = new LineLayer
            {
                Thickness = 1.2,
                Color = Color.FromArgb(120, 0, 210, 255) // Crisp horizontal equator
            };

            _jumpRangeMeridians = new LineLayer
            {
                Thickness = 1.0,
                Color = Color.FromArgb(100, 0, 210, 255) // Faint vertical depth rings (was 45 / 0.8 under WPF)
            };

            _viewport.Items.Add(_jumpRangeEquator);
            _viewport.Items.Add(_jumpRangeMeridians);

            _dimmedVisitedStarsVisual = new PointLayer
            {
                Size = _visitedStarsVisual.Size,
                Color = Color.FromArgb(60, _visitedStarsVisual.Color.R, _visitedStarsVisual.Color.G, _visitedStarsVisual.Color.B)
            };

            _dimmedUnvisitedStarsVisual = new PointLayer
            {
                Size = _unvisitedStarsVisual.Size,
                Color = Color.FromArgb(55, _unvisitedStarsVisual.Color.R, _unvisitedStarsVisual.Color.G, _unvisitedStarsVisual.Color.B)
            };

            _viewport.Items.Add(_dimmedVisitedStarsVisual);
            _viewport.Items.Add(_dimmedUnvisitedStarsVisual);

            _overlayCanvas = new Canvas
            {
                IsHitTestVisible = false,
                Background = Brushes.Transparent
            };
            root.Children.Add(_viewport);
            root.Children.Add(_overlayCanvas);

#if DEBUG
            // Counts frames Helix actually finished rendering (Viewport3DX.OnRendered), once per second.
            // Idle reads 0. Helix's own ShowFrameRate figure is not a render count, and a
            // CompositionTarget.Rendering counter just measures WPF's tick, so neither is used here.
            var vp = _viewport;
                var fpsText = new TextBlock
                {
                    FontSize = 28,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0, 255, 136)),
                    Margin = new Thickness(16, 0, 0, 70),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    IsHitTestVisible = false
                };

                int renderedFrames = 0;
                vp.OnRendered += (_, _) => System.Threading.Interlocked.Increment(ref renderedFrames);

                var fpsTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                var fpsClock = System.Diagnostics.Stopwatch.StartNew();
                fpsTimer.Tick += (_, _) =>
                {
                    int frames = System.Threading.Interlocked.Exchange(ref renderedFrames, 0);
                    double seconds = fpsClock.Elapsed.TotalSeconds;
                    fpsClock.Restart();
                    fpsText.Text = $"{frames / Math.Max(seconds, 0.001):F0} renders/s  [{MapFrameRateLimiter.Status}]";
                };
                // Only tick while the control is on screen so the readout never keeps a hidden map alive.
                IsVisibleChanged += (_, args) => { if (args.NewValue is true) fpsTimer.Start(); else fpsTimer.Stop(); };
                if (IsVisible) fpsTimer.Start();
                root.Children.Add(fpsText);
#endif

            Content = root;

            SizeChanged += (_, _) =>
            {
                UpdateProjectedStars();
                RebuildOverlay();
            };

            PreviewMouseLeftButtonDown += OnPreviewMouseButtonDown;
            PreviewMouseRightButtonDown += OnPreviewMouseButtonDown;
            PreviewMouseMove += OnPreviewMouseMove;
            PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;
            PreviewMouseRightButtonUp += OnPreviewMouseRightButtonUp;
            MouseLeave += (_, _) =>
            {
                bool changed = _hoveredStar != null || _hoveredSubOctant != null;
                _hoveredStar = null;
                _hoveredSubOctant = null;
                if (changed)
                {
                    UpdateHoverMarker();
                    UpdateHoveredSubOctantVisuals();
                    RebuildOverlay();
                }
            };
        }

        #endregion

        #region Renderer Failure Fallback
        /// <summary>
        /// Raised (on the UI thread, once) when the DirectX renderer fails. The host should switch to the 2D map.
        /// </summary>
        public event EventHandler<Exception>? RenderFailed;

        public bool IsRendererFailed => _renderFailed;

        private void OnViewportRenderException(object? sender, HelixToolkit.SharpDX.Utilities.RelayExceptionEventArgs e)
        {
            e.Handled = true;
            var exception = e.Exception;
            // May be raised from Helix's render thread, so marshal to the UI thread.
            Dispatcher.BeginInvoke(() => HandleRenderFailure(exception));
        }

        private void HandleRenderFailure(Exception exception)
        {
            if (_renderFailed)
                return;
            _renderFailed = true;

            System.Diagnostics.Debug.WriteLine($"Boxel 3D renderer failed: {exception}");

            StopMovementLoop();
            if (_viewport != null)
            {
                _viewport.Visibility = Visibility.Collapsed;
                _viewport.IsHitTestVisible = false;
            }
            if (_overlayCanvas != null)
                _overlayCanvas.Visibility = Visibility.Collapsed;

            _rootGrid?.Children.Add(BuildRenderFailedMessage(exception));

            RenderFailed?.Invoke(this, exception);
        }

        private UIElement BuildRenderFailedMessage(Exception exception)
        {
            const string fixCommand = "protontricks 359320 d3dcompiler_47";

            var panel = new StackPanel { MaxWidth = 640 };

            var title = new TextBlock
            {
                Text = Loc.Get("3D map unavailable"),
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            };
            title.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(HudTextBrush)) { Source = this });
            panel.Children.Add(title);

            var body = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Text = Loc.Get("The DirectX 11 renderer could not start, so the map has switched to 2D.") + "\n\n" +
                       Loc.Get("If you are running on Linux via Proton/Wine, install Microsoft's shader compiler into the prefix Elite Tracker runs in, then restart OD Elite Tracker:"),
                Margin = new Thickness(0, 0, 0, 8)
            };
            body.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(HudTextBrush)) { Source = this });
            panel.Children.Add(body);

            // Read-only TextBox so the command can be selected and copied.
            panel.Children.Add(new System.Windows.Controls.TextBox
            {
                Text = fixCommand,
                IsReadOnly = true,
                FontFamily = new FontFamily("Consolas"),
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(4)
            });

            var detail = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.6,
                FontSize = 11,
                Text = $"{exception.GetType().Name}: {exception.Message}"
            };
            detail.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(HudTextBrush)) { Source = this });
            panel.Children.Add(detail);

            var border = new Border
            {
                Child = panel,
                Padding = new Thickness(20),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(HudBgBrush)) { Source = this });
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding(nameof(BoxelBorderBrush)) { Source = this });
            return border;
        }
        #endregion

        #region Heatmap and Scene Geometry
        private bool _extraRenderQueued;

        /// <summary>
        /// Helix applies added/removed models during its update step. With MinimumUpdateCount = 1 the single frame
        /// that follows an invalidation can still show the OLD scene graph, and nothing renders again until the
        /// camera or mouse moves. Queue exactly one more render after structural scene changes.
        /// </summary>
        private void InvalidateSceneSoon()
        {
            if (_viewport is not { } vp)
                return;

            vp.InvalidateRender();
            if (_extraRenderQueued)
                return;

            _extraRenderQueued = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
            {
                _extraRenderQueued = false;
                _viewport?.InvalidateRender();
            });
        }

        private void RebuildHeatmap(BoxelProgress activeBoxel)
        {
            RebuildHeatmapCore(activeBoxel);
            InvalidateSceneSoon(); // also covers the early-return paths (mode None, no cells)
        }

        private void RebuildHeatmapCore(BoxelProgress activeBoxel)
        {
            ClearHeatmap();
            if (HeatmapMode == BoxelHeatmapMode.None)
                return;

            var grid = BoxelHeatmapCalculator.BuildGrid(
                activeBoxel,
                OverlayMassCode,
                HeatmapMode,
                _neighbourBoxels,
                UseYSlice,
                TargetY,
                YSliceThicknessLy);

            if (grid.Cells.Count == 0)
                return;

            var boxelCenter = new Position(
                (activeBoxel.MinCorner.X + activeBoxel.MaxCorner.X) * 0.5,
                (activeBoxel.MinCorner.Y + activeBoxel.MaxCorner.Y) * 0.5,
                (activeBoxel.MinCorner.Z + activeBoxel.MaxCorner.Z) * 0.5);

            // Cells that resolve to the same colour are batched into ONE mesh/model (one draw call per colour,
            // not one per cell). Alpha is quantised to steps of 4 so the number of batches stays small.
            var batches = new Dictionary<Color, (Vector3Collection Pos, Vector3Collection Nrm, IntCollection Idx)>();

            foreach (var cell in grid.Cells)
            {
                if (cell.Intensity <= 0.01)
                    continue;

                // Scale alpha from 22 (sparse) to 85 (hotspot) so stars inside remain easy to see
                byte alpha = (byte)(((int)(22 + cell.Intensity * 63)) & ~3);
                var color = Color.FromArgb(alpha, cell.FillColor.R, cell.FillColor.G, cell.FillColor.B);

                if (!batches.TryGetValue(color, out var batch))
                {
                    batch = (new Vector3Collection(), new Vector3Collection(), new IntCollection());
                    batches[color] = batch;
                }

                // Slightly inset by 0.25 Ly so adjacent sub-octant cubes don't z-fight on shared faces
                const double inset = 0.25;
                var min = ToScenePoint(new Position(cell.MinCorner.X, cell.MinCorner.Y, cell.MinCorner.Z), boxelCenter);
                var max = ToScenePoint(new Position(cell.MaxCorner.X, cell.MaxCorner.Y, cell.MaxCorner.Z), boxelCenter);

                AppendBox(batch.Pos, batch.Nrm, batch.Idx, min, max, inset);

                _heatmapCells.Add((cell,
                    new Vector3((float)Math.Min(min.X, max.X), (float)Math.Min(min.Y, max.Y), (float)Math.Min(min.Z, max.Z)),
                    new Vector3((float)Math.Max(min.X, max.X), (float)Math.Max(min.Y, max.Y), (float)Math.Max(min.Z, max.Z))));
            }

            foreach (var (color, batch) in batches)
            {
                _heatmapContainer.Children.Add(new MeshGeometryModel3D
                {
                    Geometry = new MeshGeometry3D { Positions = batch.Pos, Normals = batch.Nrm, TriangleIndices = batch.Idx },
                    Material = CreateTranslucentMaterial(color),
                    IsTransparent = true, // alpha-blended pass, drawn after the opaque lines/points
                    IsHitTestVisible = false // hover is resolved on the CPU (see FindHeatmapCellUnderMouse)
                });
            }
        }

        private void ClearHeatmap()
        {
            _heatmapCells.Clear();
            if (_heatmapContainer.Children.Count == 0)
                return;

            var old = _heatmapContainer.Children.ToList();
            _heatmapContainer.Children.Clear();
            foreach (var model in old)
                model.Dispose(); // releases the GPU buffers of the replaced cells
        }

        private static PhongMaterial CreateTranslucentMaterial(Color color) => new()
        {
            // With only an ambient light in the scene the cell renders as its flat colour;
            // alpha comes from the diffuse/ambient colour once the model is in the transparent pass.
            AmbientColor = ToColor4(color),
            DiffuseColor = ToColor4(color)
        };

        // v3 materials take HelixToolkit.Maths.Color4 (0..1 floats), not System.Windows.Media.Color.
        private static Color4 ToColor4(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);

        private static void AddBoxEdges(Point3DCollection pts, Point3D min, Point3D max)
        {
            double x0 = Math.Min(min.X, max.X);
            double x1 = Math.Max(min.X, max.X);
            double y0 = Math.Min(min.Y, max.Y);
            double y1 = Math.Max(min.Y, max.Y);
            double z0 = Math.Min(min.Z, max.Z);
            double z1 = Math.Max(min.Z, max.Z);

            var p000 = new Point3D(x0, y0, z0);
            var p100 = new Point3D(x1, y0, z0);
            var p110 = new Point3D(x1, y1, z0);
            var p010 = new Point3D(x0, y1, z0);
            var p001 = new Point3D(x0, y0, z1);
            var p101 = new Point3D(x1, y0, z1);
            var p111 = new Point3D(x1, y1, z1);
            var p011 = new Point3D(x0, y1, z1);

            // Bottom face (-Z)
            pts.Add(p000); pts.Add(p100);
            pts.Add(p100); pts.Add(p110);
            pts.Add(p110); pts.Add(p010);
            pts.Add(p010); pts.Add(p000);

            // Top face (+Z)
            pts.Add(p001); pts.Add(p101);
            pts.Add(p101); pts.Add(p111);
            pts.Add(p111); pts.Add(p011);
            pts.Add(p011); pts.Add(p001);

            // Vertical pillars
            pts.Add(p000); pts.Add(p001);
            pts.Add(p100); pts.Add(p101);
            pts.Add(p110); pts.Add(p111);
            pts.Add(p010); pts.Add(p011);
        }

        private static void AppendBox(Vector3Collection positions, Vector3Collection normals, IntCollection indices,
            Point3D min, Point3D max, double inset)
        {
            double halfInset = inset * 0.5;
            float x0 = (float)(Math.Min(min.X, max.X) + halfInset);
            float x1 = (float)(Math.Max(min.X, max.X) - halfInset);
            float y0 = (float)(Math.Min(min.Y, max.Y) + halfInset);
            float y1 = (float)(Math.Max(min.Y, max.Y) - halfInset);
            float z0 = (float)(Math.Min(min.Z, max.Z) + halfInset);
            float z1 = (float)(Math.Max(min.Z, max.Z) - halfInset);

            int b = positions.Count;
            Span<Vector3> corners =
            [
                new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0),
                new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1)
            ];

            // Corner normals point away from the cell centre (lighting is ambient-only, so this is cosmetic).
            var centre = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
            foreach (var c in corners)
            {
                positions.Add(c);
                normals.Add(Vector3.Normalize(c - centre));
            }

            // Every triangle is emitted with both windings. This replaces WPF's BackMaterial: the cell stays
            // visible from outside *and* when the camera is flown inside the boxel, without needing a cull-mode switch.
            ReadOnlySpan<int> tri =
            [
                0, 2, 1, 0, 3, 2, // Bottom (-Z)
                4, 5, 6, 4, 6, 7, // Top (+Z)
                0, 1, 5, 0, 5, 4, // Front (-Y)
                2, 3, 7, 2, 7, 6, // Back (+Y)
                0, 4, 7, 0, 7, 3, // Left (-X)
                1, 2, 6, 1, 6, 5  // Right (+X)
            ];
            for (int i = 0; i < tri.Length; i += 3)
            {
                indices.Add(b + tri[i]); indices.Add(b + tri[i + 1]); indices.Add(b + tri[i + 2]);
                indices.Add(b + tri[i]); indices.Add(b + tri[i + 2]); indices.Add(b + tri[i + 1]);
            }
        }


        private static void OnBoxelDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Boxel3DMapControl ctrl)
                return;

            ctrl._hoveredStar = null;

            if (e.NewValue is BoxelProgress newBoxel)
            {
                ctrl._lastRearGridMask = -1;
                bool resetCam = e.OldValue is not BoxelProgress oldBoxel || oldBoxel.BoxelId != newBoxel.BoxelId;
                ctrl.RequestSceneRebuild(resetCam);
                return;
            }
            ctrl.RequestSceneRebuild(resetCamera: false);
        }

        private static void OnSelectedStarAddressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var ctrl = (Boxel3DMapControl)d;
            if (!ctrl._suppressCameraFocus && e.NewValue is ulong addr)
            {
                ctrl.FocusCameraOnStar(addr);
            }
            ctrl.RequestSceneRebuild(resetCamera: false);
        }

        private static void OnScenePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Boxel3DMapControl ctrl)
                ctrl.RequestSceneRebuild(resetCamera: false);
        }

        private static void OnOverlayPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Boxel3DMapControl ctrl)
                ctrl.RebuildOverlay();
        }

        private static Point3D ToScenePoint(Position pos, Position boxelCenter)
        {
            return new Point3D(
                pos.X - boxelCenter.X,  // Red:   Elite X (East/West)
                pos.Z - boxelCenter.Z,  // Blue:  Elite Z (North/South - Forward into screen)
                pos.Y - boxelCenter.Y   // Green: Elite Y (Galactic Height - Up)
            );
        }

        private static LineLayer[] CreateRouteFadeLayers()
        {
            const int buckets = 5;
            var layers = new LineLayer[buckets];
            for (int i = 0; i < buckets; i++)
            {
                double t = (double)i / (buckets - 1);
                byte alpha = (byte)(45 + (175 * t));
                layers[i] = new LineLayer
                {
                    Color = Color.FromArgb(alpha, 0, 216, 255),
                    Thickness = 1.2
                };
            }
            return layers;
        }

        private void RequestSceneRebuild(bool resetCamera = false)
        {
            if (resetCamera)
                _pendingCameraReset = true;

            if (_sceneRebuildQueued)
                return;

            _sceneRebuildQueued = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                _sceneRebuildQueued = false;
                bool shouldReset = _pendingCameraReset;
                _pendingCameraReset = false;
                RebuildScene(shouldReset);
            });
        }

        private void RebuildScene(bool resetCamera)
        {
            if (DesignerProperties.GetIsInDesignMode(this) || _viewport is null || _overlayCanvas is null)
                return;

            _visibleStars.Clear();
            _projectedStars.Clear();

            if (_dimmedUnvisitedStarsVisual is not null)
                _dimmedUnvisitedStarsVisual.Points = [];
            if (_dimmedVisitedStarsVisual is not null)
                _dimmedVisitedStarsVisual.Points = [];
            _anchorScenePos = null;
            _unvisitedStarsVisual.Points = [];
            _visitedStarsVisual.Points = [];
            _currentStarVisual.Points = [];
            _selectionMarkerLines.Points = [];
            _hoverMarkerLines.Points = [];
            _rulerLines.Points = [];
            foreach (var layer in _routeFadeLayers)
                layer.Points = [];

            var boxel = CurrentBoxel;
            if (boxel == null)
            {
                _lastRearGridMask = -1;
                _boxelCube.BoundingBox = new Rect3D();
                _floorGridLines.Points = [];
                _overlayCanvas.Children.Clear();
                _ySliceSlabWireframe.BoundingBox = new Rect3D();
                _neighbourBoxelLines = null;
                _neighbourVisitedStarsVisual = null;
                _neighbourUnvisitedStarsVisual = null;
                return;
            }

            RebuildMassCodeOverlay3D();

            if (ShowRouteLines && ShowVisitedStars)
            {
                Build3DRouteLines(boxel);
            }

            double half = boxel.SideLengthLy * 0.5;
            _boxelCube.BoundingBox = new Rect3D(-half, -half, -half, boxel.SideLengthLy, boxel.SideLengthLy, boxel.SideLengthLy);
            // Match 2D completion colors
            if (boxel.CompletionRatio >= 1.0)
                _boxelCube.Fill = new SolidColorBrush(Color.FromArgb(200, 0, 255, 136));
            else if (boxel.CompletionRatio >= 0.5)
                _boxelCube.Fill = new SolidColorBrush(Color.FromArgb(200, 0, 216, 255));
            else
                _boxelCube.Fill = BoxelBorderBrush;

            UpdateRearFaceGrids();
            UpdateYSlicePlane(boxel);
            BoxelStar? selectedStar = null;
            if (SelectedStarAddress is { } selAddr)
            {
                boxel.VisitedStars.TryGetValue(selAddr, out selectedStar);
                if (selectedStar is null)
                    boxel.KnownUnvisitedStars.TryGetValue(selAddr, out selectedStar);
            }

            BoxelStar? currentStar = boxel.VisitedStars.Values.FirstOrDefault(s => s.IsCurrent);
            _cachedCurrentStar = currentStar;
            BoxelStar? anchorStar = selectedStar ?? currentStar;

            bool filterByRange = ShowJumpRangeSphere && anchorStar is not null && JumpRangeLy > 0;
            if (filterByRange && anchorStar is not null)
            {
                _anchorScenePos = ToScenePoint(anchorStar.StarPos, boxel.Center);
            }

            double jumpRangeSquared = JumpRangeLy * JumpRangeLy;
            bool IsInRange(Point3D pt) =>
                !filterByRange || _anchorScenePos is not { } anchor ||
                (pt - anchor).LengthSquared <= jumpRangeSquared;

            // Bucket stars into normal vs. dimmed collections
            var unvisitedPts = new Point3DCollection();
            var dimmedUnvisitedPts = new Point3DCollection();
            var visitedPts = new Point3DCollection();
            var dimmedVisitedPts = new Point3DCollection();
            var currentPts = new Point3DCollection();

            foreach (var star in boxel.VisitedStars.Values)
            {
                if (!star.IsCurrent && !ShowVisitedStars)
                    continue;
                if (!star.IsStarInYSlice(UseYSlice, TargetY, YSliceThicknessLy, SelectedStarAddress))
                    continue;
                var scenePos = ToScenePoint(star.StarPos, boxel.Center);
                _visibleStars.Add((star, true, scenePos));

                if (star.IsCurrent)
                    currentPts.Add(scenePos);
                else if (IsInRange(scenePos))
                    visitedPts.Add(scenePos);
                else
                    dimmedVisitedPts.Add(scenePos);
            }

            if (ShowUnvisitedStars)
            {
                foreach (var star in boxel.KnownUnvisitedStars.Values)
                {
                    if (!star.IsStarInYSlice(UseYSlice, TargetY, YSliceThicknessLy, SelectedStarAddress))
                        continue;
                    var scenePos = ToScenePoint(star.StarPos, boxel.Center);
                    _visibleStars.Add((star, false, scenePos));

                    if (IsInRange(scenePos))
                        unvisitedPts.Add(scenePos);
                    else
                        dimmedUnvisitedPts.Add(scenePos);
                }
            }

            _unvisitedStarsVisual.Points = unvisitedPts;
            if (_dimmedUnvisitedStarsVisual is not null)
                _dimmedUnvisitedStarsVisual.Points = dimmedUnvisitedPts;
            _visitedStarsVisual.Points = visitedPts;
            if (_dimmedVisitedStarsVisual is not null)
                _dimmedVisitedStarsVisual.Points = dimmedVisitedPts;
            _currentStarVisual.Points = currentPts;

            if (selectedStar != null)
            {
                var selPos = ToScenePoint(selectedStar.StarPos, boxel.Center);
                double markerRadius = Math.Max(0.35, boxel.SideLengthLy * 0.018);
                _selectionMarkerLines.Points = BuildOctahedronPoints(selPos, markerRadius);

                if (currentStar != null && currentStar.SystemAddress != selectedStar.SystemAddress)
                {
                    var curPos = ToScenePoint(currentStar.StarPos, boxel.Center);
                    _rulerLines.Points = [curPos, selPos];
                }
            }

            UpdateHoverMarker();
            UpdateProjectedStars();

            if (resetCamera && _viewport.Camera is ProjectionCamera cam)
            {
                ResetCamera();
            }

            RebuildOverlay();
            UpdateJumpRangeSphere();
            RebuildHeatmap(boxel);
            RebuildNeighbourBoxels(boxel);
            InvalidateSceneSoon();
        }

        private void RebuildNeighbourBoxels(BoxelProgress activeBoxel)
        {
            if (_neighbourBoxelLines is not null)
            {
                _viewport?.Items.Remove(_neighbourBoxelLines);
                _neighbourBoxelLines.Dispose();
                _neighbourBoxelLines = null;
            }
            if (_neighbourVisitedStarsVisual is not null)
            {
                _viewport?.Items.Remove(_neighbourVisitedStarsVisual);
                _neighbourVisitedStarsVisual.Dispose();
                _neighbourVisitedStarsVisual = null;
            }
            if (_neighbourUnvisitedStarsVisual is not null)
            {
                _viewport?.Items.Remove(_neighbourUnvisitedStarsVisual);
                _neighbourUnvisitedStarsVisual.Dispose();
                _neighbourUnvisitedStarsVisual = null;
            }

            if (!ShowNeighbourBoxels || _viewport is null || _neighbourBoxels.Count == 0)
                return;

            var center = activeBoxel.Center;
            var boxPoints = new Point3DCollection();
            var edgeMerger = new AxisEdgeMerger();
            var visitedPts = new Point3DCollection();
            var unvisitedPts = new Point3DCollection();

            foreach (var neighbour in _neighbourBoxels)
            {
                if (!neighbour.ShouldRenderAsNeighbour(activeBoxel, _enabledMassCodes, OnlyShowContainedNeighbourBoxels))
                    continue;

                // Convert MinCorner and MaxCorner using ToScenePoint so Elite Y maps to scene Z
                Point3D minPt = ToScenePoint(neighbour.MinCorner, center);
                Point3D maxPt = ToScenePoint(neighbour.MaxCorner, center);

                double x0 = minPt.X, x1 = maxPt.X;
                double y0 = minPt.Y, y1 = maxPt.Y;
                double z0 = minPt.Z, z1 = maxPt.Z;

                // 12 edges of the neighbour boxel wireframe. They go through a merger so edges shared by touching
                // boxels, or lying along a larger boxel's edge, are drawn once instead of once per boxel.
                edgeMerger.AddBox(x0, y0, z0, x1, y1, z1);

                if (ShowVisitedStars)
                {
                    foreach (var star in neighbour.VisitedStars.Values)
                    {
                        if (!star.IsStarInYSlice(UseYSlice, TargetY, YSliceThicknessLy, SelectedStarAddress))
                            continue;

                        visitedPts.Add(ToScenePoint(star.StarPos, center));
                    }
                }

                if (ShowUnvisitedStars)
                {
                    foreach (var star in neighbour.KnownUnvisitedStars.Values)
                    {
                        if (!star.IsStarInYSlice(UseYSlice, TargetY, YSliceThicknessLy, SelectedStarAddress))
                            continue;

                        unvisitedPts.Add(ToScenePoint(star.StarPos, center));
                    }
                }
            }

            edgeMerger.WriteTo(boxPoints);

            if (boxPoints.Count > 0)
            {
                _neighbourBoxelLines = new LineLayer
                {
                    Points = boxPoints,
                    Color = Color.FromArgb(85, 255, 176, 32),
                    Thickness = 1.0
                };
                _viewport.Items.Add(_neighbourBoxelLines);
            }

            if (visitedPts.Count > 0)
            {
                _neighbourVisitedStarsVisual = new PointLayer
                {
                    Points = visitedPts,
                    Color = Color.FromArgb(180, 255, 205, 110),
                    Size = 4.5
                };
                _viewport.Items.Add(_neighbourVisitedStarsVisual);
            }

            if (unvisitedPts.Count > 0)
            {
                _neighbourUnvisitedStarsVisual = new PointLayer
                {
                    Points = unvisitedPts,
                    Color = Color.FromArgb(120, 255, 176, 32),
                    Size = 3.5
                };
                _viewport.Items.Add(_neighbourUnvisitedStarsVisual);
            }

            UpdateSelectedNeighbourHighlight();
        }


        /// <summary>
        /// Collects axis-aligned box edges and writes them out with duplicates and overlaps merged. Every edge of an
        /// axis-aligned box lies on a line fixed by (axis, the other two coordinates), so edges on the same line are
        /// unioned as 1D intervals. Nested or touching boxels (up to ~300 on screen) share a lot of edges, which
        /// otherwise get drawn several times, brighter where the translucent lines stack.
        /// </summary>
        private sealed class AxisEdgeMerger
        {
            private sealed class EdgeLine
            {
                public int Axis;
                public double A, B;                       // the two fixed coordinates (in axis order x,y,z minus the axis)
                public readonly List<(double Lo, double Hi)> Spans = new();
            }

            private const double Quantum = 1000.0;        // 0.001 ly: coordinates closer than this are the same line
            private const double Epsilon = 0.001;
            private readonly Dictionary<(int Axis, long A, long B), EdgeLine> _lines = new();

            public void AddBox(double xa, double ya, double za, double xb, double yb, double zb)
            {
                double x0 = Math.Min(xa, xb), x1 = Math.Max(xa, xb);
                double y0 = Math.Min(ya, yb), y1 = Math.Max(ya, yb);
                double z0 = Math.Min(za, zb), z1 = Math.Max(za, zb);

                // Edges parallel to X are fixed by (y, z); parallel to Y by (x, z); parallel to Z by (x, y).
                Add(0, y0, z0, x0, x1); Add(0, y1, z0, x0, x1); Add(0, y0, z1, x0, x1); Add(0, y1, z1, x0, x1);
                Add(1, x0, z0, y0, y1); Add(1, x1, z0, y0, y1); Add(1, x0, z1, y0, y1); Add(1, x1, z1, y0, y1);
                Add(2, x0, y0, z0, z1); Add(2, x1, y0, z0, z1); Add(2, x0, y1, z0, z1); Add(2, x1, y1, z0, z1);
            }

            private void Add(int axis, double a, double b, double lo, double hi)
            {
                var key = (axis, (long)Math.Round(a * Quantum), (long)Math.Round(b * Quantum));
                if (!_lines.TryGetValue(key, out var line))
                    _lines[key] = line = new EdgeLine { Axis = axis, A = a, B = b };
                line.Spans.Add((lo, hi));
            }

            public void WriteTo(Point3DCollection pts)
            {
                foreach (var line in _lines.Values)
                {
                    line.Spans.Sort(static (p, q) => p.Lo.CompareTo(q.Lo));

                    double lo = line.Spans[0].Lo, hi = line.Spans[0].Hi;
                    for (int i = 1; i < line.Spans.Count; i++)
                    {
                        var span = line.Spans[i];
                        if (span.Lo <= hi + Epsilon)
                        {
                            if (span.Hi > hi)
                                hi = span.Hi; // overlapping or touching: extend the current segment
                        }
                        else
                        {
                            Emit(pts, line, lo, hi);
                            lo = span.Lo;
                            hi = span.Hi;
                        }
                    }
                    Emit(pts, line, lo, hi);
                }
            }

            private static void Emit(Point3DCollection pts, EdgeLine line, double lo, double hi)
            {
                switch (line.Axis)
                {
                    case 0: // along X; A = y, B = z
                        pts.Add(new Point3D(lo, line.A, line.B));
                        pts.Add(new Point3D(hi, line.A, line.B));
                        break;
                    case 1: // along Y; A = x, B = z
                        pts.Add(new Point3D(line.A, lo, line.B));
                        pts.Add(new Point3D(line.A, hi, line.B));
                        break;
                    default: // along Z; A = x, B = y
                        pts.Add(new Point3D(line.A, line.B, lo));
                        pts.Add(new Point3D(line.A, line.B, hi));
                        break;
                }
            }
        }

        #endregion

        #region Jump Range Visuals
        private void UpdateJumpRangeVisuals()
        {
            if (_viewport is null || CurrentBoxel is not { } boxel)
                return;

            // Fast-path when toggled off: clear sphere & restore all stars to normal brightness
            if (!ShowJumpRangeSphere || JumpRangeLy <= 0)
            {
                _anchorScenePos = null;
                UpdateJumpRangeSphere(); // Clears _jumpSphereVisual.Points

                var allUnvisited = new Point3DCollection();
                var allVisited = new Point3DCollection();
                var current = new Point3DCollection();

                foreach (var (star, isVisited, scenePos) in _visibleStars)
                {
                    if (star.IsCurrent)
                        current.Add(scenePos);
                    else if (isVisited)
                        allVisited.Add(scenePos);
                    else
                        allUnvisited.Add(scenePos);
                }

                _unvisitedStarsVisual.Points = allUnvisited;
                if (_dimmedUnvisitedStarsVisual is not null)
                    _dimmedUnvisitedStarsVisual.Points = new Point3DCollection();
                _visitedStarsVisual.Points = allVisited;
                if (_dimmedVisitedStarsVisual is not null)
                    _dimmedVisitedStarsVisual.Points = new Point3DCollection();
                _currentStarVisual.Points = current;
                return;
            }

            // Resolve anchor star (selected or current)
            BoxelStar? anchorStar = null;
            if (SelectedStarAddress is { } selAddr)
            {
                boxel.VisitedStars.TryGetValue(selAddr, out anchorStar);
                anchorStar ??= boxel.KnownUnvisitedStars.GetValueOrDefault(selAddr);
            }
            anchorStar ??= boxel.VisitedStars.Values.FirstOrDefault(s => s.IsCurrent);

            bool filterByRange = ShowJumpRangeSphere && anchorStar is not null && JumpRangeLy > 0;
            _anchorScenePos = filterByRange && anchorStar is not null
                ? ToScenePoint(anchorStar.StarPos, boxel.Center)
                : null;

            double jumpRangeSquared = JumpRangeLy * JumpRangeLy;
            bool IsInRange(Point3D pt) =>
                !filterByRange || _anchorScenePos is not { } anchor ||
                (pt - anchor).LengthSquared <= jumpRangeSquared;

            // Re-bucket already cached _visibleStars (no need to recalculate ToScenePoint)
            var unvisitedPts = new Point3DCollection();
            var dimmedUnvisitedPts = new Point3DCollection();
            var visitedPts = new Point3DCollection();
            var dimmedVisitedPts = new Point3DCollection();
            var currentPts = new Point3DCollection();

            foreach (var (star, isVisited, scenePos) in _visibleStars)
            {
                if (star.IsCurrent)
                    currentPts.Add(scenePos);
                else if (isVisited)
                    (IsInRange(scenePos) ? visitedPts : dimmedVisitedPts).Add(scenePos);
                else
                    (IsInRange(scenePos) ? unvisitedPts : dimmedUnvisitedPts).Add(scenePos);
            }

            _unvisitedStarsVisual.Points = unvisitedPts;
            if (_dimmedUnvisitedStarsVisual is not null)
                _dimmedUnvisitedStarsVisual.Points = dimmedUnvisitedPts;
            _visitedStarsVisual.Points = visitedPts;
            if (_dimmedVisitedStarsVisual is not null)
                _dimmedVisitedStarsVisual.Points = dimmedVisitedPts;
            _currentStarVisual.Points = currentPts;

            // Update the 3D sphere rings
            UpdateJumpRangeSphere();
        }

        private void UpdateJumpRangeSphere()
        {
            if (_jumpRangeEquator is null || _jumpRangeMeridians is null)
                return;

            if (!ShowJumpRangeSphere || _anchorScenePos is not { } center || JumpRangeLy <= 0)
            {
                _jumpRangeEquator.Points = [];
                _jumpRangeMeridians.Points = [];
                return;
            }

            var (equator, meridians) = BuildSplitJumpRings(center, JumpRangeLy);
            _jumpRangeEquator.Points = equator;
            _jumpRangeMeridians.Points = meridians;
        }

        private static (Point3DCollection Equator, Point3DCollection Meridians) BuildSplitJumpRings(
                Point3D center,
                double radius,
                int segments = 96)
        {
            var equator = new Point3DCollection();
            var meridians = new Point3DCollection();

            for (int i = 0; i < segments; i++)
            {
                double a1 = (2.0 * Math.PI * i) / segments;
                double a2 = (2.0 * Math.PI * (i + 1)) / segments;

                double c1 = radius * Math.Cos(a1);
                double s1 = radius * Math.Sin(a1);
                double c2 = radius * Math.Cos(a2);
                double s2 = radius * Math.Sin(a2);

                // Horizontal Equator (XY plane)
                equator.Add(new Point3D(center.X + c1, center.Y + s1, center.Z));
                equator.Add(new Point3D(center.X + c2, center.Y + s2, center.Z));

                // Vertical Front/Back Meridian (XZ plane)
                meridians.Add(new Point3D(center.X + c1, center.Y, center.Z + s1));
                meridians.Add(new Point3D(center.X + c2, center.Y, center.Z + s2));

                // Vertical Left/Right Meridian (YZ plane)
                meridians.Add(new Point3D(center.X, center.Y + c1, center.Z + s1));
                meridians.Add(new Point3D(center.X, center.Y + c2, center.Z + s2));
            }

            return (equator, meridians);
        }

        #endregion

        #region Route, Slice, and Selection Visuals
        private void RebuildMassCodeOverlay3D()
        {
            if (_massCodeGridLines is not null)
            {
                _viewport?.Items.Remove(_massCodeGridLines);
                _massCodeGridLines.Dispose();
                _massCodeGridLines = null;
            }

            if (!ShowMassCodeOverlay || CurrentBoxel is not { } boxel || _viewport is null)
                return;

            char code = char.ToLowerInvariant(OverlayMassCode);
            if (code < 'a' || code > 'h')
                return;

            // Elite Dangerous boxel side length: 10 * 2^(code - 'a')
            double subSize = 10.0 * (1 << (code - 'a'));
            double halfBox = boxel.SideLengthLy * 0.5;

            // Only subdivide if the overlay mass code is smaller than the current boxel
            if (subSize >= boxel.SideLengthLy)
                return;

            int divisions = (int)Math.Round(boxel.SideLengthLy / subSize);
            if (divisions > 16) // Safety cap to keep 3D line count smooth (16^3 = 4096 cells max)
                return;

            var points = new Point3DCollection();

            // Draw interior axis-aligned grid lines across X, Y, and Z
            for (int i = 1; i < divisions; i++)
            {
                double offset = -halfBox + (i * subSize);

                for (int j = 0; j <= divisions; j++)
                {
                    double edge = -halfBox + (j * subSize);

                    // Lines parallel to Z
                    points.Add(new Point3D(offset, edge, -halfBox));
                    points.Add(new Point3D(offset, edge, halfBox));

                    // Lines parallel to X
                    points.Add(new Point3D(-halfBox, edge, offset));
                    points.Add(new Point3D(halfBox, edge, offset));

                    // Lines parallel to Y
                    points.Add(new Point3D(offset, -halfBox, edge));
                    points.Add(new Point3D(offset, halfBox, edge));
                }
            }

            _massCodeGridLines = new LineLayer
            {
                Points = points,
                Color = Color.FromArgb(45, 255, 190, 60), // Subtle amber matching 2D mass code overlay
                Thickness = 0.8
            };

            _viewport.Items.Add(_massCodeGridLines);
        }


        private void Build3DRouteLines(BoxelProgress boxel)
        {
            var buckets = new Point3DCollection[_routeFadeLayers.Length];
            for (int i = 0; i < buckets.Length; i++)
                buckets[i] = [];

            if (ShowRouteLines && ShowVisitedStars && VisitTimestamps is { Count: > 1 } timestamps)
            {
                var ordered = boxel.VisitedStars.Values
                    .Where(s => timestamps.ContainsKey(s.SystemAddress))
                    .Select(s => (Pos: ToScenePoint(s.StarPos, boxel.Center), Time: timestamps[s.SystemAddress],
                        InSlice: s.IsStarInYSlice(UseYSlice, TargetY, YSliceThicknessLy, SelectedStarAddress)))
                    .OrderBy(x => x.Time)
                    .ToList();

                if (ordered.Count > 1)
                {
                    long minTicks = ordered[0].Time.Ticks;
                    long spanTicks = Math.Max(1L, ordered[^1].Time.Ticks - minTicks);

                    double dashLen = boxel.SideLengthLy * 0.028;
                    double gapLen = boxel.SideLengthLy * 0.018;
                    double stepLen = dashLen + gapLen;

                    for (int i = 0; i < ordered.Count - 1; i++)
                    {
                        // Y-slice: the full visit order is kept (so the route never links non-consecutive stars),
                        // but a leg is only drawn when both of its endpoints are inside the slice.
                        if (!ordered[i].InSlice || !ordered[i + 1].InSlice)
                            continue;

                        Point3D p1 = ordered[i].Pos;
                        Point3D p2 = ordered[i + 1].Pos;
                        Vector3D delta = p2 - p1;
                        double dist = delta.Length;
                        if (dist < 1e-4)
                            continue;

                        double t = (double)(ordered[i + 1].Time.Ticks - minTicks) / spanTicks;
                        int bucketIdx = Math.Clamp((int)(t * (buckets.Length - 1)), 0, buckets.Length - 1);
                        var pts = buckets[bucketIdx];

                        Vector3D dir = delta / dist;

                        // Subdivide segment into 3D dashes
                        for (double d = 0; d < dist; d += stepLen)
                        {
                            double end = Math.Min(d + dashLen, dist);
                            pts.Add(p1 + (dir * d));
                            pts.Add(p1 + (dir * end));
                        }

                        // Add 3D directional chevron at 60% along the jump
                        if (dist > stepLen * 1.5)
                        {
                            Vector3D refUp = Math.Abs(dir.Y) > 0.95 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0);
                            Vector3D side = Vector3D.CrossProduct(dir, refUp);
                            side.Normalize();

                            Point3D tip = p1 + (dir * (dist * 0.6));
                            double wingBack = dashLen * 1.1;
                            double wingWidth = dashLen * 0.65;

                            pts.Add(tip);
                            pts.Add(tip - (dir * wingBack) + (side * wingWidth));
                            pts.Add(tip);
                            pts.Add(tip - (dir * wingBack) - (side * wingWidth));
                        }
                    }
                }
            }

            for (int i = 0; i < _routeFadeLayers.Length; i++)
                _routeFadeLayers[i].Points = buckets[i];
        }

        private void UpdateYSlicePlane(BoxelProgress boxel)
        {
            if (!UseYSlice)
            {
                _ySliceSlabWireframe.BoundingBox = new Rect3D();
                return;
            }

            double half = boxel.SideLengthLy * 0.5;
            double zMin = Math.Clamp((TargetY - YSliceThicknessLy) - boxel.Center.Y, -half, half);
            double zMax = Math.Clamp((TargetY + YSliceThicknessLy) - boxel.Center.Y, -half, half);

            if (zMax <= zMin)
            {
                _ySliceSlabWireframe.BoundingBox = new Rect3D();
                return;
            }

            _ySliceSlabWireframe.BoundingBox = new Rect3D(
                -half,
                -half,
                zMin,
                boxel.SideLengthLy,
                boxel.SideLengthLy,
                zMax - zMin);
        }

        private void UpdateHoverMarker()
        {
            if (DesignerProperties.GetIsInDesignMode(this) || _viewport is null || _overlayCanvas is null)
                return;

            if (_hoveredStar == null || CurrentBoxel == null)
            {
                _hoverMarkerLines.Points = [];
                return;
            }

            var pos = ToScenePoint(_hoveredStar.StarPos, CurrentBoxel.Center);
            double markerRadius = Math.Max(0.4, CurrentBoxel.SideLengthLy * 0.02);
            _hoverMarkerLines.Points = BuildOctahedronPoints(pos, markerRadius);
        }

        #endregion

        #region Camera and HUD Overlay
        private void OnViewportCameraChanged()
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (now - _lastCameraUpdateTicks < CameraUpdateGapTicks)
            {
                // Too soon after the last update. Make sure the final camera position is still processed once
                // input settles, otherwise labels and hit-testing stay one step behind the stars.
                if (_cameraTrailingTimer is null)
                {
                    _cameraTrailingTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
                    _cameraTrailingTimer.Tick += (_, _) =>
                    {
                        _cameraTrailingTimer!.Stop();
                        OnViewportCameraChanged();
                    };
                }
                if (!_cameraTrailingTimer.IsEnabled)
                    _cameraTrailingTimer.Start();
                return;
            }

            _lastCameraUpdateTicks = now;
            UpdateRearFaceGrids();
            UpdateProjectedStars();
            RebuildOverlay();
        }

        public void ResetCamera(double yawDegrees = 42.0, double pitchDegrees = 20.0, double distanceMultiplier = 3, double animationTimeMs = 300.0)
        {
            if (DesignerProperties.GetIsInDesignMode(this) || _viewport is null || _overlayCanvas is null)
                return;

            if (CurrentBoxel is not { } boxel || _viewport.Camera is not ProjectionCamera cam)
                return;

            double dist = boxel.SideLengthLy * distanceMultiplier;

            double clampedPitch = Math.Clamp(pitchDegrees, -89.9, 89.9);
            double yawRad = yawDegrees * Math.PI / 180.0;
            double pitchRad = clampedPitch * Math.PI / 180.0;

            double horizDist = dist * Math.Cos(pitchRad);
            double x = -horizDist * Math.Sin(yawRad); // Left (-X)
            double y = -horizDist * Math.Cos(yawRad); // Front (-Y)
            double z = dist * Math.Sin(pitchRad);   // Elevated (+Z)

            var pos = new Point3D(x, y, z);
            var look = new Vector3D(-x, -y, -z);

            Vector3D up;
            if (Math.Abs(clampedPitch) >= 85.0)
            {
                // Preserve the camera's current horizontal forward direction as "Up" so it never spins 180°
                var flatLook = new Vector3D(cam.LookDirection.X, cam.LookDirection.Y, 0);
                if (flatLook.LengthSquared > 1e-6)
                {
                    flatLook.Normalize();
                    up = clampedPitch > 0 ? flatLook : -flatLook;
                }
                else
                {
                    // Fallback if already looking straight down/up
                    up = new Vector3D(Math.Sin(yawRad), Math.Cos(yawRad), 0);
                }
            }
            else
            {
                up = new Vector3D(0, 0, 1);
            }

            // Camera.AnimateTo replaces HelixViewport3D.SetView(..., animationTime).
            if (animationTimeMs > 0)
            {
                cam.AnimateTo(pos, look, up, animationTimeMs);
            }
            else
            {
                cam.StopAnimation();
                cam.Position = pos;
                cam.LookDirection = look;
                cam.UpDirection = up;
            }
            UpdateRearFaceGrids();
        }

        private void UpdateRearFaceGrids()
        {
            if (_floorGridLines is null)
                return;

            if (!ShowGridLines || CurrentBoxel is not { } boxel || _viewport?.Camera is not ProjectionCamera cam)
            {
                if (_lastRearGridMask != 0)
                {
                    _floorGridLines.Points = [];
                    _lastRearGridMask = 0;
                }
                return;
            }

            var look = cam.LookDirection;
            int mask = (look.X > 0 ? 1 : look.X < 0 ? 2 : 0)
                     | (look.Y > 0 ? 4 : look.Y < 0 ? 8 : 0)
                     | (look.Z > 0 ? 16 : look.Z < 0 ? 32 : 0);

            // Exit immediately if the camera is still facing the same octant
            if (mask == _lastRearGridMask)
                return;

            _lastRearGridMask = mask;

            double half = boxel.SideLengthLy / 2.0;
            const int divisions = 4;
            double step = (half * 2.0) / divisions;
            var pts = new Point3DCollection();

            // Helper to add a 2D grid onto a specific face plane
            void AddFaceGrid(int fixedAxis, double fixedVal)
            {
                for (int i = 1; i < divisions; i++)
                {
                    double offset = -half + (i * step);
                    if (fixedAxis == 0) // X face (YZ plane)
                    {
                        pts.Add(new Point3D(fixedVal, offset, -half));
                        pts.Add(new Point3D(fixedVal, offset, half));
                        pts.Add(new Point3D(fixedVal, -half, offset));
                        pts.Add(new Point3D(fixedVal, half, offset));
                    }
                    else if (fixedAxis == 1) // Y face (XZ plane)
                    {
                        pts.Add(new Point3D(offset, fixedVal, -half));
                        pts.Add(new Point3D(offset, fixedVal, half));
                        pts.Add(new Point3D(-half, fixedVal, offset));
                        pts.Add(new Point3D(half, fixedVal, offset));
                    }
                    else // Z face (XY plane)
                    {
                        pts.Add(new Point3D(offset, -half, fixedVal));
                        pts.Add(new Point3D(offset, half, fixedVal));
                        pts.Add(new Point3D(-half, offset, fixedVal));
                        pts.Add(new Point3D(half, offset, fixedVal));
                    }
                }
            }

            // Check which of the 6 faces point away from the camera (rear of the view)
            if (look.X > 0) AddFaceGrid(0, half);   // +X face is at the back
            if (look.X < 0) AddFaceGrid(0, -half);  // -X face is at the back

            if (look.Y > 0) AddFaceGrid(1, half);   // +Y face is at the back
            if (look.Y < 0) AddFaceGrid(1, -half);  // -Y face is at the back

            if (look.Z > 0) AddFaceGrid(2, half);   // +Z face is at the back
            if (look.Z < 0) AddFaceGrid(2, -half);  // -Z face is at the back

            _floorGridLines.Points = pts;
        }

        private static Point3DCollection BuildOctahedronPoints(Point3D c, double r)
        {
            var top = new Point3D(c.X, c.Y + r, c.Z);
            var bot = new Point3D(c.X, c.Y - r, c.Z);
            var n = new Point3D(c.X, c.Y, c.Z - r);
            var s = new Point3D(c.X, c.Y, c.Z + r);
            var e = new Point3D(c.X + r, c.Y, c.Z);
            var w = new Point3D(c.X - r, c.Y, c.Z);

            return
            [
                top, n, top, s, top, e, top, w,
                bot, n, bot, s, bot, e, bot, w,
                n, e, e, s, s, w, w, n
            ];
        }

        private void RebuildOverlay()
        {
            if (_overlayCanvas == null || CurrentBoxel is not { } boxel || _viewport?.Camera is not ProjectionCamera cam || ActualWidth <= 0)
            {
                //if (_hudBorder is not null) _hudBorder.Visibility = Visibility.Collapsed;
                if (_rulerPillBorder is not null) _rulerPillBorder.Visibility = Visibility.Collapsed;
                if (_tooltipBorder is not null) _tooltipBorder.Visibility = Visibility.Collapsed;
                foreach (var tb in _labelPool) tb.Visibility = Visibility.Collapsed;
                return;
            }

            double scale = GetPixelsPerLyAtCenter();
            if (Math.Abs(PixelsPerLy - scale) > 0.001)
                SetCurrentValue(PixelsPerLyProperty, scale);
            EnsureHudInitialized();

            // 3D Ruler Distance Pill. This runs every camera frame, so the current star is cached by the scene
            // rebuild instead of scanning every visited star each time (re-scanned only if the cache went stale).
            BoxelStar? currentStar = _cachedCurrentStar;
            if (currentStar is null || !currentStar.IsCurrent || !boxel.VisitedStars.ContainsKey(currentStar.SystemAddress))
                _cachedCurrentStar = currentStar = boxel.VisitedStars.Values.FirstOrDefault(s => s.IsCurrent);
            BoxelStar? selectedStar = SelectedStarAddress is { } selAddr
                ? (boxel.VisitedStars.GetValueOrDefault(selAddr) ?? boxel.KnownUnvisitedStars.GetValueOrDefault(selAddr))
                : null;

            var center = boxel.Center;
            BuildStarLabels(cam, center);
            if (currentStar is not null && selectedStar is not null && currentStar.SystemAddress != selectedStar.SystemAddress)
            {
                var p1 = ToScenePoint(currentStar.StarPos, center);
                var p2 = ToScenePoint(selectedStar.StarPos, center);
                var mid2D = _viewport.Project(new Point3D((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5, (p1.Z + p2.Z) * 0.5));

                if (!double.IsNaN(mid2D.X) && !double.IsNaN(mid2D.Y))
                {
                    double dy = selectedStar.StarPos.Y - currentStar.StarPos.Y;
                    double dist3D = selectedStar.StarPos.DistanceFrom(currentStar.StarPos);
                    _rulerPillText!.Text = $"{dist3D:F1} ly  (ΔY {(dy >= 0 ? "+" : "")}{dy:F1} ly)";
                    _rulerPillBorder!.Visibility = Visibility.Visible;
                    _rulerPillBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Canvas.SetLeft(_rulerPillBorder, mid2D.X - _rulerPillBorder.DesiredSize.Width * 0.5);
                    Canvas.SetTop(_rulerPillBorder, mid2D.Y - _rulerPillBorder.DesiredSize.Height - 6);
                }
                else
                {
                    _rulerPillBorder!.Visibility = Visibility.Collapsed;
                }
            }
            else if (_rulerPillBorder is not null)
            {
                _rulerPillBorder.Visibility = Visibility.Collapsed;
            }

            // Hovered Star Tooltip
            if (_hoveredStar is not null)
            {
                var screenPt = _viewport.Project(ToScenePoint(_hoveredStar.StarPos, center));
                if (!double.IsNaN(screenPt.X) && !double.IsNaN(screenPt.Y))
                {
                    string status = _hoveredStar.IsCurrent ? Loc.Get("CURRENT SYSTEM")
                                  : boxel.VisitedStars.ContainsKey(_hoveredStar.SystemAddress) ? Loc.Get("VISITED")
                                  : _hoveredStar.IsFromNavRoute ? Loc.Get("UNVISITED (NAV ROUTE)")
                                  : Loc.Get("UNVISITED (SPANSH)");
                    _tooltipText!.Text = Loc.Format($"{_hoveredStar.Name}\n{status}  •  ({_hoveredStar.StarPos.X:F1}, {_hoveredStar.StarPos.Y:F1}, {_hoveredStar.StarPos.Z:F1})\nLeft-click: Ruler  |  Right-click: Copy name");
                    _tooltipBorder!.Visibility = Visibility.Visible;
                    _tooltipBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Canvas.SetLeft(_tooltipBorder, Math.Min(screenPt.X + 14, ActualWidth - _tooltipBorder.DesiredSize.Width - 10));
                    Canvas.SetTop(_tooltipBorder, Math.Max(10, Math.Min(screenPt.Y - _tooltipBorder.DesiredSize.Height * 0.5, ActualHeight - _tooltipBorder.DesiredSize.Height - 10)));
                }
                else
                {
                    _tooltipBorder!.Visibility = Visibility.Collapsed;
                }
            }
            else if (_hoveredSubOctant is { } cell && HeatmapMode != BoxelHeatmapMode.None)
            {
                var mousePos = Mouse.GetPosition(_overlayCanvas);
                double pct = cell.KnownTotal > 0 ? (double)cell.VisitedCount / cell.KnownTotal * 100.0 : 0.0;
                _tooltipText!.Text =
                    Loc.Format($"Sub-Octant [{cell.Ix}, {cell.Iy}, {cell.Iz}]  |  Visited: {cell.VisitedCount}/{cell.KnownTotal} ({pct:F0}%)\nUnvisited: {cell.UnvisitedCount}") +
                    (cell.EstimatedSystems > 0 ? Loc.Format($"  |  Est: ~{cell.EstimatedSystems}") : string.Empty);

                _tooltipBorder!.Visibility = Visibility.Visible;
                _tooltipBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(_tooltipBorder, Math.Clamp(mousePos.X + 14, 10, Math.Max(10, ActualWidth - _tooltipBorder.DesiredSize.Width - 10)));
                Canvas.SetTop(_tooltipBorder, Math.Clamp(mousePos.Y + 14, 10, Math.Max(10, ActualHeight - _tooltipBorder.DesiredSize.Height - 10)));
            }
            else if (_tooltipBorder is not null)
            {
                _tooltipBorder.Visibility = Visibility.Collapsed;
            }
        }

        private void BuildStarLabels(ProjectionCamera cam, Position center)
        {
            if (!ShowStarLabels || _visibleStars.Count == 0 || _viewport == null)
            {
                foreach (var tb in _labelPool)
                    tb.Visibility = Visibility.Collapsed;
                return;
            }

            var camPos = cam.Position;
            var selectedAddress = SelectedStarAddress;
            var hoveredAddress = _hoveredStar?.SystemAddress;

            // Reuse the same screen-space projections as hit-testing (_projectedStars already excludes stars behind
            // the camera). Off-screen stars are dropped here, before the sort, so the per-frame sort only sees what
            // can actually get a label, and the list is reused rather than reallocated every frame.
            var candidates = _labelCandidates;
            candidates.Clear();
            double maxX = ActualWidth + 40, maxY = ActualHeight + 20;
            foreach (var entry in _projectedStars)
            {
                if (!entry.IsVisited && !ShowUnvisitedStars)
                    continue;

                var sp = entry.ScreenPos;
                if (sp.X < -40 || sp.X > maxX || sp.Y < -20 || sp.Y > maxY)
                    continue;

                var star = entry.Star;
                bool priority = star.IsCurrent || star.SystemAddress == selectedAddress || star.SystemAddress == hoveredAddress;
                candidates.Add((star, entry.IsVisited, entry.ScenePos, sp, priority,
                    (entry.ScenePos - camPos).LengthSquared));
            }

            candidates.Sort(static (a, b) =>
            {
                int priorityOrder = b.Priority.CompareTo(a.Priority);
                return priorityOrder != 0 ? priorityOrder : a.DistanceSquared.CompareTo(b.DistanceSquared);
            });

            var placedRects = new List<Rect>(MaxProjectedLabels3D);
            int poolIndex = 0;

            int candidateCount = Math.Min(candidates.Count, MaxProjectedLabels3D);
            for (int candidateIndex = 0; candidateIndex < candidateCount; candidateIndex++)
            {
                var entry = candidates[candidateIndex];
                var star = entry.Star;
                Point3D scenePt = entry.ScenePos;

                // Skip stars behind the camera plane
                if (Vector3D.DotProduct(scenePt - camPos, cam.LookDirection) <= 0)
                    continue;

                Point screenPt = entry.ScreenPos;
                if (double.IsNaN(screenPt.X) || screenPt.X < -40 || screenPt.X > ActualWidth + 40 ||
                    screenPt.Y < -20 || screenPt.Y > ActualHeight + 20)
                    continue;

                double estWidth = star.Name.Length * 6.5 + 8;
                var rect = new Rect(screenPt.X + 8, screenPt.Y - 7, estWidth, 15);

                bool overlaps = false;
                for (int i = 0; i < placedRects.Count; i++)
                {
                    if (placedRects[i].IntersectsWith(rect))
                    {
                        overlaps = true;
                        break;
                    }
                }
                if (overlaps) continue;

                placedRects.Add(rect);

                bool inRange = !ShowJumpRangeSphere
                    || _anchorScenePos is not { } anchor
                    || JumpRangeLy <= 0
                    || star.IsCurrent
                    || star.SystemAddress == SelectedStarAddress
                    || (scenePt - anchor).LengthSquared <= JumpRangeLy * JumpRangeLy;

                var label = GetPooledLabel(poolIndex++);
                label.Text = star.IsCurrent ? $"#{star.SystemIndex} ({star.Name})" : $"#{star.SystemIndex}";
                label.Foreground = star.IsCurrent ? CurrentLabelBrush
                                 : entry.IsVisited ? HudTextBrush
                                 : UnvisitedLabelBrush;
                label.Opacity = inRange ? 1.0 : 0.25;
                Canvas.SetLeft(label, rect.X);
                Canvas.SetTop(label, rect.Y);
            }

            // Hide any remaining pooled TextBlocks not used this frame
            for (int i = poolIndex; i < _labelPool.Count; i++)
            {
                _labelPool[i].Visibility = Visibility.Collapsed;
            }
        }

        private void EnsureHudInitialized()
        {
            if (_tooltipBorder is not null || _overlayCanvas == null)
                return;

            _rulerPillText = new TextBlock
            {
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0, 255, 136))
            };
            _rulerPillBorder = new Border
            {
                Background = HudBgBrush,
                BorderBrush = new SolidColorBrush(Color.FromArgb(160, 0, 255, 136)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 2, 5, 2),
                Child = _rulerPillText,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            Panel.SetZIndex(_rulerPillBorder, 50);
            _overlayCanvas.Children.Add(_rulerPillBorder);

            _tooltipText = new TextBlock
            {
                FontSize = 15,
                Foreground = HudTextBrush
            };
            _tooltipBorder = new Border
            {
                Background = HudBgBrush,
                BorderBrush = BoxelBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 5, 8, 5),
                Child = _tooltipText,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            Panel.SetZIndex(_tooltipBorder, 100);
            _overlayCanvas.Children.Add(_tooltipBorder);

        }

        private TextBlock GetPooledLabel(int index)
        {
            while (_labelPool.Count <= index)
            {
                var tb = new TextBlock
                {
                    FontSize = 10.5,
                    IsHitTestVisible = false
                };
                _labelPool.Add(tb);
                _overlayCanvas?.Children.Add(tb);
            }

            var label = _labelPool[index];
            label.Visibility = Visibility.Visible;
            return label;
        }


        #endregion

        #region Keyboard and Mouse Interaction
        private void OnViewportPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is Key.W or Key.A or Key.S or Key.D or Key.Q or Key.E or Key.Up or Key.Down or Key.Left or Key.Right)
            {
                _pressedKeys.Add(e.Key);
                StartMovementLoop();
                e.Handled = true;
            }
        }

        private void OnViewportPreviewKeyUp(object sender, KeyEventArgs e)
        {
            _pressedKeys.Remove(e.Key);
            if (_pressedKeys.Count == 0)
                StopMovementLoop();
        }

        #region Disposal
        private bool _sceneDisposed;
        private Window? _hostWindow;

        private void OnControlLoadedHookWindow(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is not { } window || ReferenceEquals(window, _hostWindow))
                return;

            if (_hostWindow is not null)
                _hostWindow.Closed -= OnHostWindowClosed;

            _hostWindow = window;
            window.Closed += OnHostWindowClosed;
        }

        private void OnHostWindowClosed(object? sender, EventArgs e) => DisposeScene();

        private void OnDispatcherShutdownStarted(object? sender, EventArgs e) => DisposeScene();

        private void DisposeScene()
        {
            if (_sceneDisposed)
                return;
            _sceneDisposed = true;

            StopMovementLoop();
            _cameraTrailingTimer?.Stop();
            Dispatcher.ShutdownStarted -= OnDispatcherShutdownStarted;
            if (_hostWindow is not null)
            {
                _hostWindow.Closed -= OnHostWindowClosed;
                _hostWindow = null;
            }

            if (_viewport is not { } viewport)
                return;

            try
            {
                // Release every layer's GPU buffers, then the viewport (render host / swap chain).
                var items = viewport.Items.ToList();
                viewport.Items.Clear();
                foreach (var item in items)
                    item.Dispose();
                viewport.Dispose();
            }
            catch
            {
                // Never let teardown errors block the window from closing.
            }
        }
        #endregion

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
            if (e is not RenderingEventArgs args)
                return;

            TimeSpan renderingTime = args.RenderingTime;

            // Ignore duplicate or excessively frequent callbacks.
            if (_lastMovementFrame != TimeSpan.Zero &&
                renderingTime - _lastMovementFrame < FrameInterval)
                return;

            _lastMovementFrame = renderingTime;

            if (_pressedKeys.Count == 0 || _viewport?.Camera is not ProjectionCamera cam || CurrentBoxel is not { } boxel)
            {
                if (_pressedKeys.Count == 0) StopMovementLoop();
                return;
            }

            var now = DateTime.UtcNow;
            double dt = Math.Clamp((now - _lastRenderTime).TotalSeconds, 0.001, 0.05);
            _lastRenderTime = now;

            // Cross the entire boxel in ~1.8 seconds normally, or ~0.45 seconds (4x) with Shift held
            double baseSpeed = Math.Max(boxel.SideLengthLy * 0.55, 15.0);
            double speed = baseSpeed * ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 4.0 : 1.0);

            Vector3D forward = cam.LookDirection;
            if (forward.LengthSquared < 1e-6) return;
            forward.Normalize();

            Vector3D right = Vector3D.CrossProduct(forward, cam.UpDirection);
            if (right.LengthSquared < 1e-6) return;
            right.Normalize();

            Vector3D up = new(0, 0, 1);
            Vector3D move = new(0, 0, 0);

            if (_pressedKeys.Contains(Key.W) || _pressedKeys.Contains(Key.Up)) move += forward;
            if (_pressedKeys.Contains(Key.S) || _pressedKeys.Contains(Key.Down)) move -= forward;
            if (_pressedKeys.Contains(Key.D) || _pressedKeys.Contains(Key.Right)) move += right;
            if (_pressedKeys.Contains(Key.A) || _pressedKeys.Contains(Key.Left)) move -= right;
            if (_pressedKeys.Contains(Key.E)) move += up;
            if (_pressedKeys.Contains(Key.Q)) move -= up;

            if (move.LengthSquared > 1e-6)
            {
                move.Normalize(); // Keeps diagonal movement from moving 1.41x faster
                cam.Position += move * (speed * dt);
                OnViewportCameraChanged(); // belt-and-braces: keeps labels/hit-testing in step even if no CameraChanged is raised
            }
        }


        private void OnPreviewMouseButtonDown(object sender, MouseButtonEventArgs e)
        {
            _mouseDownPos = e.GetPosition(this);
            _isMouseDown = true;
            _wasDragged = false;
            Focus();
        }

        private void OnPreviewMouseMove(object sender, MouseEventArgs e)
        {
            var pos = e.GetPosition(this);

            if (_isMouseDown)
            {
                if ((pos - _mouseDownPos).Length > 4.0)
                    _wasDragged = true;
                //UpdateRearFaceGrids();
                return;
            }

            var hit = HitTestStar(pos, maxPixelDistance: 12.0);
            if (hit?.SystemAddress != _hoveredStar?.SystemAddress)
            {
                _hoveredStar = hit;
                Cursor = hit != null ? Cursors.Hand : Cursors.Arrow;
                UpdateHoverMarker();
                RebuildOverlay();
            }

            SubOctantCell? newHoveredCell = null;

            if (_hoveredStar is null && HeatmapMode != BoxelHeatmapMode.None && _heatmapCells.Count > 0 && _viewport is { } viewport)
            {
                long nowMs = Environment.TickCount64;
                if (nowMs - _lastHitTestMs < 16)
                    return;
                _lastHitTestMs = nowMs;

                newHoveredCell = FindHeatmapCellUnderMouse(viewport, e.GetPosition(viewport));
            }

            if (!Equals(_hoveredSubOctant, newHoveredCell))
            {
                _hoveredSubOctant = newHoveredCell;
                UpdateHoveredSubOctantVisuals();
            }

        }

        // Slab test of the mouse ray against every cell's AABB; returns the nearest cell the ray enters.
        // Cheap (a few thousand float compares) and independent of mesh size.
        private SubOctantCell? FindHeatmapCellUnderMouse(Viewport3DX viewport, Point mouse)
        {
            var ray = viewport.UnProject(mouse);
            Vector3 o = ray.Position, d = ray.Direction;
            float ix = 1f / d.X, iy = 1f / d.Y, iz = 1f / d.Z; // infinities are fine for the slab method

            SubOctantCell? best = null;
            float bestT = float.MaxValue;

            foreach (var (cell, min, max) in _heatmapCells)
            {
                float tx1 = (min.X - o.X) * ix, tx2 = (max.X - o.X) * ix;
                float tmin = MathF.Min(tx1, tx2), tmax = MathF.Max(tx1, tx2);

                float ty1 = (min.Y - o.Y) * iy, ty2 = (max.Y - o.Y) * iy;
                tmin = MathF.Max(tmin, MathF.Min(ty1, ty2));
                tmax = MathF.Min(tmax, MathF.Max(ty1, ty2));

                float tz1 = (min.Z - o.Z) * iz, tz2 = (max.Z - o.Z) * iz;
                tmin = MathF.Max(tmin, MathF.Min(tz1, tz2));
                tmax = MathF.Min(tmax, MathF.Max(tz1, tz2));

                if (tmax < 0f || tmin > tmax)
                    continue;

                float tEnter = MathF.Max(tmin, 0f); // camera inside a cell counts as t = 0
                if (tEnter < bestT)
                {
                    bestT = tEnter;
                    best = cell;
                }
            }

            return best;
        }

        private void UpdateHoveredSubOctantVisuals()
        {
            if (_hoveredSubOctant is not { } cell || CurrentBoxel is not { } activeBoxel)
            {
                _hoveredSubOctantWireframe.Points = [];
                RebuildOverlay();
                return;
            }

            var min = ToScenePoint(new Position(cell.MinCorner.X, cell.MinCorner.Y, cell.MinCorner.Z), activeBoxel.Center);
            var max = ToScenePoint(new Position(cell.MaxCorner.X, cell.MaxCorner.Y, cell.MaxCorner.Z), activeBoxel.Center);

            var pts = new Point3DCollection();
            AddBoxEdges(pts, min, max);
            _hoveredSubOctantWireframe.Points = pts;

            RebuildOverlay();
        }

        private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            bool wasDragged = _wasDragged;
            _isMouseDown = false;
            _wasDragged = false;

            if (wasDragged)
                return;

            var hit = HitTestStar(e.GetPosition(this), maxPixelDistance: 12.0);
            if (hit != null)
            {
                _suppressCameraFocus = true;
                try
                {
                    SelectedStarAddress = SelectedStarAddress == hit.SystemAddress ? null : hit.SystemAddress;
                }
                finally
                {
                    _suppressCameraFocus = false;
                }
            }
            else if (SelectedStarAddress.HasValue)
            {
                SelectedStarAddress = null;
            }
        }

        private void OnPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            bool wasDragged = _wasDragged;
            _isMouseDown = false;
            _wasDragged = false;

            if (wasDragged)
                return;

            var hit = HitTestStar(e.GetPosition(this), maxPixelDistance: 12.0);
            if (hit != null && CopyStarCommand?.CanExecute(hit.Name) == true)
            {
                CopyStarCommand.Execute(hit.Name);
            }
        }

        private void UpdateProjectedStars()
        {
            _projectedStars.Clear();

            if (_viewport is null || _viewport.ActualWidth <= 0 || _viewport.ActualHeight <= 0 ||
                _visibleStars.Count == 0 || _viewport.Camera is not ProjectionCamera cam)
                return;

            var camPos = cam.Position;
            var look = cam.LookDirection;
            var toScreen = _viewport.GetScreenViewProjectionMatrix3D(); // computed once per update, not once per star

            _projectedStars.EnsureCapacity(_visibleStars.Count);
            foreach (var (star, isVisited, scenePos) in _visibleStars)
            {
                // Project() does not clip, so drop anything at or behind the camera plane
                // (otherwise a star behind you can be hovered/selected at a mirrored screen position).
                if (Vector3D.DotProduct(scenePos - camPos, look) <= 0)
                    continue;

                var sp = toScreen.Transform(scenePos); // Matrix3D.Transform(Point3D) performs the perspective divide
                Point screenPos = new(sp.X, sp.Y);
                if (double.IsNaN(screenPos.X) || double.IsNaN(screenPos.Y) ||
                    double.IsInfinity(screenPos.X) || double.IsInfinity(screenPos.Y))
                    continue;

                _projectedStars.Add((star, isVisited, scenePos, screenPos));
            }
        }

        private BoxelStar? HitTestStar(Point mousePos, double maxPixelDistance)
        {
            if (_projectedStars.Count == 0)
                return null;

            BoxelStar? closest = null;
            double bestDistSq = maxPixelDistance * maxPixelDistance;

            // No 3D-to-2D projection here: this is a cheap screen-space scan.
            foreach (var (star, _, _, screenPos) in _projectedStars)
            {
                double dx = screenPos.X - mousePos.X;
                double dy = screenPos.Y - mousePos.Y;
                double distSq = dx * dx + dy * dy;

                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    closest = star;
                }
            }

            return closest;
        }

        private double GetPixelsPerLyAtCenter()
        {
            if (_viewport?.Camera is not ProjectionCamera cam || ActualWidth <= 0)
                return 0;

            // Find a unit vector perpendicular to the camera's view direction (camera right)
            Vector3D right = Vector3D.CrossProduct(cam.LookDirection, cam.UpDirection);
            if (right.LengthSquared < 1e-6)
                return 0;

            right.Normalize();

            // Project the boxel center (0,0,0) and a point 1 ly to the right into 2D screen space
            Point pCenter = _viewport.Project(new Point3D(0, 0, 0));
            Point pOffset = _viewport.Project(new Point3D(right.X, right.Y, right.Z));

            if (double.IsNaN(pCenter.X) || double.IsNaN(pOffset.X))
                return 0;

            // The 2D distance between those two points is your pixels-per-lightyear scale
            return (pOffset - pCenter).Length;
        }

        private readonly HashSet<char> _enabledMassCodes = ['A', 'B', 'C', 'D', 'E', 'F', 'G', 'H'];

        private void SyncMassCodes()
        {
            // Avoid rebuilding the 3D scene when the effective set has not changed.
            Span<char> defaults = stackalloc char[] { 'A', 'B', 'C', 'D', 'E', 'F', 'G', 'H' };
            var updated = new HashSet<char>();
            if (EnabledMassCodes is not null)
            {
                foreach (char c in EnabledMassCodes)
                    updated.Add(char.ToUpperInvariant(c));
            }
            else
            {
                foreach (char c in defaults)
                    updated.Add(c);
            }

            if (_enabledMassCodes.SetEquals(updated))
                return;

            _enabledMassCodes.Clear();
            _enabledMassCodes.UnionWith(updated);
            RequestSceneRebuild(resetCamera: false);
        }

        private void FocusCameraOnStar(ulong address)
        {
            if (_viewport?.Camera is not ProjectionCamera cam || CurrentBoxel is not { } boxel)
                return;

            BoxelStar? target = null;
            if (boxel.VisitedStars.TryGetValue(address, out var visited))
                target = visited;
            else if (boxel.KnownUnvisitedStars.TryGetValue(address, out var unvisited))
                target = unvisited;

            if (target is null)
                return;

            Point3D sceneTarget = ToScenePoint(target.StarPos, boxel.Center);
            Vector3D currentTarget = (Vector3D)cam.Position + cam.LookDirection;
            Vector3D delta = (Vector3D)sceneTarget - currentTarget;

            cam.Position += delta;
            OnViewportCameraChanged();
        }
        #endregion

        #region SharpDX Layer Adapters
        // Small adapters that keep the surface the rest of this control was written against
        // (Points / Color / Thickness / Size / BoundingBox / Fill, as on HelixToolkit.Wpf's
        // LinesVisual3D, PointsVisual3D and BoundingBoxVisual3D) on top of the SharpDX elements,
        // so the scene-building code above is unchanged. All three are non-hit-testable on purpose:
        // Viewport3DX.FindHits then only ever considers the heatmap cells.

        private static Vector3 ToVector3(Point3D p) => new((float)p.X, (float)p.Y, (float)p.Z);

        private static Vector3Collection ToVector3Collection(Point3DCollection points)
        {
            var result = new Vector3Collection(points.Count);
            foreach (var p in points)
                result.Add(ToVector3(p));
            return result;
        }

        private static IntCollection SequentialIndices(int count)
        {
            var indices = new IntCollection(count);
            for (int i = 0; i < count; i++)
                indices.Add(i);
            return indices;
        }

        /// <summary>Line list: consecutive point pairs are segments. Thickness is in screen pixels.</summary>
        private sealed class LineLayer : LineGeometryModel3D
        {
            private Point3DCollection _points = [];

            public LineLayer() => IsHitTestVisible = false;

            public Point3DCollection Points
            {
                get => _points;
                set
                {
                    _points = value ?? [];
                    int count = _points.Count & ~1; // a dangling odd point can't form a segment
                    Geometry = count >= 2
                        ? new LineGeometry3D { Positions = ToVector3Collection(_points), Indices = SequentialIndices(count) }
                        : null;
                }
            }
        }

        /// <summary>Square screen-space points (Size is in pixels, like PointsVisual3D.Size).</summary>
        private sealed class PointLayer : PointGeometryModel3D
        {
            private Point3DCollection _points = [];

            public PointLayer() => IsHitTestVisible = false;

            public Point3DCollection Points
            {
                get => _points;
                set
                {
                    _points = value ?? [];
                    Geometry = _points.Count > 0
                        ? new PointGeometry3D { Positions = ToVector3Collection(_points), Indices = SequentialIndices(_points.Count) }
                        : null;
                }
            }

            public new double Size
            {
                get => base.Size.Width;
                set => base.Size = new System.Windows.Size(value, value);
            }
        }

        /// <summary>
        /// 12-edge box outline from a Rect3D. Replaces BoundingBoxVisual3D, which drew world-space tubes;
        /// the outline is now a fixed pixel-width line, so it no longer fattens as you zoom in.
        /// </summary>
        private sealed class BoxWireframeLayer : LineGeometryModel3D
        {
            private Rect3D _boundingBox;
            private Brush? _fill;

            public BoxWireframeLayer() => IsHitTestVisible = false;

            public Rect3D BoundingBox
            {
                get => _boundingBox;
                set
                {
                    _boundingBox = value;
                    RebuildGeometry();
                }
            }

            /// <summary>Only the colour (and alpha) of a SolidColorBrush is used.</summary>
            public Brush? Fill
            {
                get => _fill;
                set
                {
                    _fill = value;
                    if (value is SolidColorBrush solid)
                    {
                        var c = solid.Color;
                        c.A = (byte)Math.Round(c.A * solid.Opacity);
                        Color = c;
                    }
                }
            }

            private void RebuildGeometry()
            {
                var box = _boundingBox;
                if (box.IsEmpty || box.SizeX <= 0 || box.SizeY <= 0 || box.SizeZ <= 0)
                {
                    Geometry = null;
                    return;
                }

                var pts = new Point3DCollection();
                AddBoxEdges(pts,
                    new Point3D(box.X, box.Y, box.Z),
                    new Point3D(box.X + box.SizeX, box.Y + box.SizeY, box.Z + box.SizeZ));

                Geometry = new LineGeometry3D
                {
                    Positions = ToVector3Collection(pts),
                    Indices = SequentialIndices(pts.Count)
                };
            }
        }
        #endregion
    }
}
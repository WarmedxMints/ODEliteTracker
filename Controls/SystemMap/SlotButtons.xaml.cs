using ODEliteTracker.Localisation;
using ODMVVM.SystemMap;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace ODEliteTracker.Controls.SystemMap
{
    /// <param name="Number">Null for not known, or for the estimate.</param>
    public sealed class SlotsChosenEventArgs(int bodyId, bool isSurface, int? number) : EventArgs
    {
        public int BodyId { get; } = bodyId;
        public bool IsSurface { get; } = isSurface;
        public int? Number { get; } = number;
    }

    /// <summary>
    /// Shows how many slots a body has while the mouse is over it on the map, with a number pad to change that.
    /// Goes in a canvas that covers the map.
    /// </summary>
    public partial class SlotButtons : UserControl
    {
        private const int Columns = 4;
        private const int LastNumber = 7;

        private readonly DispatcherTimer timer = new();
        private SystemMapControl? map;
        private MapBody? body;
        /// <summary>Which pad is open. Null when neither is.</summary>
        private bool? surfacePad;

        public SlotButtons()
        {
            InitializeComponent();
            timer.Tick += (_, _) => OnTimer();
            MouseLeave += (_, _) => StartTimer();
            SizeChanged += (_, _) => Place();
            Unloaded += (_, _) => Hide();
        }

        public event EventHandler<SlotsChosenEventArgs>? SlotsChosen;

        public SystemMapControl? Map
        {
            get => map;
            set
            {
                if (map is not null)
                {
                    map.HoveredBodyChanged -= OnHoveredBodyChanged;
                    map.ViewChanged -= OnViewChanged;
                    map.SizeChanged -= OnMapSizeChanged;
                }
                map = value;
                if (map is not null)
                {
                    map.HoveredBodyChanged += OnHoveredBodyChanged;
                    map.ViewChanged += OnViewChanged;
                    map.SizeChanged += OnMapSizeChanged;
                }
            }
        }

        public void Hide()
        {
            timer.Stop();
            body = null;
            ClosePad();
            Visibility = Visibility.Collapsed;
        }

        #region Showing
        private void OnHoveredBodyChanged(object? sender, EventArgs e) => StartTimer();

        /// <summary>A short wait, so nothing flashes by on the way to something else and there is time to get from the body to the buttons.</summary>
        private void StartTimer()
        {
            timer.Stop();
            timer.Interval = TimeSpan.FromMilliseconds(body is null ? 120 : surfacePad is null ? 300 : 600);
            timer.Start();
        }

        private void OnTimer()
        {
            timer.Stop();
            if (IsMouseOver || map?.HoveredBody is { } same && same.Id == body?.Id)
                return;

            if (map?.HoveredBody is { } hovered)
                Show(hovered);
            else
                Hide();
        }

        private void Show(MapBody shown)
        {
            ClosePad();
            body = shown;
            UpdateText();
            Visibility = Visibility.Visible;
            Place();
        }

        private void OnMapSizeChanged(object sender, SizeChangedEventArgs e) => Place();

        private void OnViewChanged(object? sender, EventArgs e)
        {
            if (body is null || map is null)
                return;

            body = map.Bodies?.FirstOrDefault(x => x.Id == body.Id);
            if (body is null || map.GetTop(body.Id) is null)
            {
                Hide();
                return;
            }

            UpdateText();
            // It shouldn't move away from under the mouse when a slot more makes the map a bit smaller
            if (!IsMouseOver)
            {
                Place();
                StartTimer();
            }
        }

        private void Place()
        {
            if (body is null || map?.GetTop(body.Id) is not { } top)
                return;

            Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(this, Math.Clamp(top.X - (DesiredSize.Width / 2), 0, Math.Max(map.ActualWidth - DesiredSize.Width, 0)));
            Canvas.SetTop(this, Math.Clamp(top.Y - DesiredSize.Height, 0, Math.Max(map.ActualHeight - DesiredSize.Height, 0)));
        }

        private void UpdateText()
        {
            if (body is null)
                return;

            OrbitalText.Text = body.OrbitalSlots?.ToString() ?? "?";
            SurfaceText.Text = body.SurfaceSlots.ToString();
            SurfaceButton.Visibility = body.Landable || body.SurfaceSlots > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (surfacePad is { } surface)
                FillPad(surface);
        }
        #endregion

        #region Pad
        private void Orbital_Click(object sender, RoutedEventArgs e) => TogglePad(false);
        private void Surface_Click(object sender, RoutedEventArgs e) => TogglePad(true);

        private void TogglePad(bool surface)
        {
            if (body is null || surfacePad == surface)
            {
                ClosePad();
                return;
            }
            surfacePad = surface;
            FillPad(surface);
            Pad.Visibility = Visibility.Visible;
            Place();
        }

        private void ClosePad()
        {
            surfacePad = null;
            OrbitalButton.IsChecked = false;
            SurfaceButton.IsChecked = false;
            Pad.Visibility = Visibility.Collapsed;
        }

        private void FillPad(bool surface)
        {
            var chosen = surface ? body!.KnownSurfaceSlots : body!.OrbitalSlots;
            OrbitalButton.IsChecked = !surface;
            SurfaceButton.IsChecked = surface;
            PadTitle.Text = (surface ? Loc.Get("Surface slots:") : Loc.Get("Orbital slots:")) + (chosen > LastNumber ? $" {chosen}" : string.Empty);

            PadGrid.Children.Clear();
            PadGrid.ColumnDefinitions.Clear();
            PadGrid.RowDefinitions.Clear();
            for (var i = 0; i < Columns; i++)
                PadGrid.ColumnDefinitions.Add(new());
            for (var i = 0; i < 3; i++)
                PadGrid.RowDefinitions.Add(new() { Height = GridLength.Auto });

            var cell = 0;
            Add(Loc.Get("None"), 2, chosen == 0, () => Choose(0));
            for (var i = 1; i <= LastNumber; i++)
            {
                var number = i;
                Add($"{i}", 1, chosen == i, () => Choose(number));
            }
            if (surface)
            {
                Add(Loc.Format($"Estimate ({ConstructionSlots.GetSurfaceSlots(body)})"), 3, chosen is null, () => Choose(null));
            }
            else
            {
                // Stays open, so it can be pressed again
                Add("+", 1, chosen > LastNumber, () => Choose(Math.Max(chosen ?? 0, LastNumber) + 1, false));
                Add(Loc.Get("Unknown"), 2, chosen is null, () => Choose(null));
            }

            void Add(string text, int width, bool isChosen, Action choose)
            {
                var button = new ToggleButton { Content = text, IsChecked = isChosen, Style = (Style)FindResource("PadButton") };
                button.Click += (_, _) => choose();
                Grid.SetRow(button, cell / Columns);
                Grid.SetColumn(button, cell % Columns);
                Grid.SetColumnSpan(button, width);
                PadGrid.Children.Add(button);
                cell += width;
            }
        }

        private void Choose(int? number, bool close = true)
        {
            if (body is null || surfacePad is not { } surface)
                return;

            var id = body.Id;
            if (close)
                ClosePad();
            SlotsChosen?.Invoke(this, new(id, surface, number));

            // The map takes a moment to draw it, and the next press can come before that
            body = map?.Bodies?.FirstOrDefault(x => x.Id == id) ?? body;
            UpdateText();
        }
        #endregion
    }
}

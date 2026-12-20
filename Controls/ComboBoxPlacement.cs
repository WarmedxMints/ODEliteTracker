using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Controls
{
    /// <summary>Opens a combo box upwards when there isn't room for its list below, and lets its arrow show which way that will be.</summary>
    public static class ComboBoxPlacement
    {
        //The border and margin around the list, and the gap between it and the combo box
        private const double ListPadding = 20;

        public static readonly DependencyProperty IsAutomaticProperty =
            DependencyProperty.RegisterAttached("IsAutomatic", typeof(bool), typeof(ComboBoxPlacement), new PropertyMetadata(false, OnIsAutomaticChanged));

        public static bool GetIsAutomatic(ComboBox comboBox) => (bool)comboBox.GetValue(IsAutomaticProperty);
        public static void SetIsAutomatic(ComboBox comboBox, bool value) => comboBox.SetValue(IsAutomaticProperty, value);

        private static readonly DependencyPropertyKey opensUpKey =
            DependencyProperty.RegisterAttachedReadOnly("OpensUp", typeof(bool), typeof(ComboBoxPlacement), new PropertyMetadata(false));

        public static readonly DependencyProperty OpensUpProperty = opensUpKey.DependencyProperty;

        public static bool GetOpensUp(ComboBox comboBox) => (bool)comboBox.GetValue(OpensUpProperty);

        private static readonly DependencyProperty trackerProperty =
            DependencyProperty.RegisterAttached("Tracker", typeof(Tracker), typeof(ComboBoxPlacement));

        private static void OnIsAutomaticChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is not ComboBox comboBox)
                return;

            (comboBox.GetValue(trackerProperty) as Tracker)?.Dispose();
            comboBox.SetValue(trackerProperty, (bool)e.NewValue ? new Tracker(comboBox) : null);
        }

        /// <summary>Follows where a combo box is on the screen.</summary>
        private sealed class Tracker : IDisposable
        {
            private readonly ComboBox comboBox;
            private Window? window;
            private (Point Position, double Height, int Items) last;

            public Tracker(ComboBox comboBox)
            {
                this.comboBox = comboBox;
                comboBox.Loaded += OnLoaded;
                comboBox.Unloaded += OnUnloaded;

                if (comboBox.IsLoaded)
                    Start();
            }

            public void Dispose()
            {
                comboBox.Loaded -= OnLoaded;
                comboBox.Unloaded -= OnUnloaded;
                Stop();
                comboBox.ClearValue(opensUpKey);
            }

            private void OnLoaded(object sender, RoutedEventArgs e) => Start();
            private void OnUnloaded(object sender, RoutedEventArgs e) => Stop();
            private void OnMoved(object? sender, EventArgs e) => Update();
            private void OnMouseEnter(object sender, MouseEventArgs e) => Update();

            private void Start()
            {
                //It can be loaded twice without being unloaded
                Stop();
                //Scrolling and resizing both cause this
                comboBox.LayoutUpdated += OnMoved;
                comboBox.MouseEnter += OnMouseEnter;
                window = Window.GetWindow(comboBox);

                if (window != null)
                    window.LocationChanged += OnMoved;

                Update();
            }

            private void Stop()
            {
                comboBox.LayoutUpdated -= OnMoved;
                comboBox.MouseEnter -= OnMouseEnter;

                if (window != null)
                    window.LocationChanged -= OnMoved;

                window = null;
                last = default;
            }

            private void Update()
            {
                //An open list must not jump to the other side
                if (comboBox.IsDropDownOpen || !comboBox.IsVisible || comboBox.ActualHeight <= 0 || PresentationSource.FromVisual(comboBox) == null)
                    return;

                var top = comboBox.PointToScreen(new Point(0, 0));
                var now = (top, comboBox.ActualHeight, comboBox.Items.Count);

                if (now == last)
                    return;

                last = now;

                //Screens are measured in pixels
                var bottom = comboBox.PointToScreen(new Point(0, comboBox.ActualHeight));
                var scale = (bottom.Y - top.Y) / comboBox.ActualHeight;
                var screen = System.Windows.Forms.Screen.FromPoint(new((int)top.X, (int)top.Y)).WorkingArea;

                //Each item is a little shorter than the combo box, so this is never too small
                var needed = (Math.Min(comboBox.Items.Count * comboBox.ActualHeight, comboBox.MaxDropDownHeight) + ListPadding) * scale;
                var below = screen.Bottom - bottom.Y;
                var opensUp = needed > below && top.Y - screen.Top > below;

                if (opensUp != GetOpensUp(comboBox))
                    comboBox.SetValue(opensUpKey, opensUp);
            }
        }
    }
}

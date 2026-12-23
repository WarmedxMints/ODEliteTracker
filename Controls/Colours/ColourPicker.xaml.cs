using ODEliteTracker.Themes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ODEliteTracker.Controls.Colours
{
    /// <summary>Picks a colour with the mouse, or from its code.</summary>
    public partial class ColourPicker : UserControl
    {
        public ColourPicker()
        {
            InitializeComponent();
            Show();
        }

        public static readonly DependencyProperty ColourProperty = DependencyProperty.Register(nameof(Colour), typeof(Color), typeof(ColourPicker),
            new FrameworkPropertyMetadata(Colors.Red, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((ColourPicker)d).OnColourChanged()));

        public Color Colour
        {
            get => (Color)GetValue(ColourProperty);
            set => SetValue(ColourProperty, value);
        }

        // Kept apart from the colour, as greys have no hue and black has neither
        private double hue;
        private double saturation = 1;
        private double value = 1;
        private bool isPicking;

        private void OnColourChanged()
        {
            if (ColourMaths.FromHsv(hue, saturation, value) != Colour)
            {
                var (newHue, newSaturation, newValue) = ColourMaths.ToHsv(Colour);
                if (newSaturation > 0 && newValue > 0)
                    hue = newHue;
                saturation = newSaturation;
                value = newValue;
            }
            Show();
        }

        private void Pick()
        {
            isPicking = true;
            SetCurrentValue(ColourProperty, ColourMaths.FromHsv(hue, saturation, value));
            isPicking = false;
            Show();
        }

        private void Show()
        {
            HueFill.Fill = new SolidColorBrush(ColourMaths.FromHsv(hue, 1, 1));
            Current.Background = new SolidColorBrush(Colour);
            Canvas.SetLeft(SquareMark, saturation * Square.ActualWidth);
            Canvas.SetTop(SquareMark, (1 - value) * Square.ActualHeight);
            Canvas.SetTop(StripMark, hue / 360 * Strip.ActualHeight);
            // Not while somebody is typing in it
            if (isPicking || !HexBox.IsKeyboardFocused)
                HexBox.Text = GetCode();
        }

        private string GetCode() => $"#{Colour.R:X2}{Colour.G:X2}{Colour.B:X2}";

        private void PickFromSquare(Point point)
        {
            if (Square.ActualWidth <= 0 || Square.ActualHeight <= 0)
                return;
            saturation = Math.Clamp(point.X / Square.ActualWidth, 0, 1);
            value = 1 - Math.Clamp(point.Y / Square.ActualHeight, 0, 1);
            Pick();
        }

        private void PickFromStrip(Point point)
        {
            if (Strip.ActualHeight <= 0)
                return;
            hue = Math.Clamp(point.Y / Strip.ActualHeight, 0, 1) * 360;
            Pick();
        }

        private void Square_MouseDown(object sender, MouseButtonEventArgs e)
        {
            Square.CaptureMouse();
            PickFromSquare(e.GetPosition(Square));
        }

        private void Square_MouseMove(object sender, MouseEventArgs e)
        {
            if (Square.IsMouseCaptured)
                PickFromSquare(e.GetPosition(Square));
        }

        private void Strip_MouseDown(object sender, MouseButtonEventArgs e)
        {
            Strip.CaptureMouse();
            PickFromStrip(e.GetPosition(Strip));
        }

        private void Strip_MouseMove(object sender, MouseEventArgs e)
        {
            if (Strip.IsMouseCaptured)
                PickFromStrip(e.GetPosition(Strip));
        }

        private void Any_MouseUp(object sender, MouseButtonEventArgs e) => ((UIElement)sender).ReleaseMouseCapture();

        private void Any_SizeChanged(object sender, SizeChangedEventArgs e) => Show();

        private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            var text = HexBox.Text.Trim().TrimStart('#');
            if (HexBox.IsKeyboardFocused && text.Length == 6 && text.All(char.IsAsciiHexDigit))
                SetCurrentValue(ColourProperty, (Color)ColorConverter.ConvertFromString($"#{text}"));
        }

        private void HexBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => HexBox.Text = GetCode();
    }
}

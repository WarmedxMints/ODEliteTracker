using ODEliteTracker.Controls.TextBox;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ODEliteTracker.Controls.Sliders
{
    public enum TextBoxOrientation
    {
        Left,
        Right
    }
    public sealed class SliderWithTextBox : Slider
    {
        /// <summary>
        /// Allow decimal places (Default : True)
        /// </summary>
        public bool AllowDecimals
        {
            get { return (bool)GetValue(AllowDecimalsProperty); }
            set { SetValue(AllowDecimalsProperty, value); }
        }

        // Using a DependencyProperty as the backing store for AllowDecimals.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty AllowDecimalsProperty =
            DependencyProperty.Register(nameof(AllowDecimals), typeof(bool), typeof(SliderWithTextBox), new PropertyMetadata(true));

        public double TextBoxHeight
        {
            get { return (double)GetValue(TextBoxHeightProperty); }
            set { SetValue(TextBoxHeightProperty, value); }
        }

        // Using a DependencyProperty as the backing store for TextBoxHeight.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TextBoxHeightProperty =
            DependencyProperty.Register(nameof(TextBoxHeight), typeof(double), typeof(SliderWithTextBox), new PropertyMetadata(30d));

        public double TextBoxWidth
        {
            get { return (double)GetValue(TextBoxWidthProperty); }
            set { SetValue(TextBoxWidthProperty, value); }
        }

        // Using a DependencyProperty as the backing store for TextBoxWidth.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TextBoxWidthProperty =
            DependencyProperty.Register(nameof(TextBoxWidth), typeof(double), typeof(SliderWithTextBox), new PropertyMetadata(100d));

        public Thickness TextMargin
        {
            get { return (Thickness)GetValue(TextMarginProperty); }
            set { SetValue(TextMarginProperty, value); }
        }

        // Using a DependencyProperty as the backing store for TextMargin.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TextMarginProperty =
            DependencyProperty.Register(nameof(TextMargin), typeof(Thickness), typeof(SliderWithTextBox), new PropertyMetadata(new Thickness(5d)));

        public string ZeroDisplayText
        {
            get { return (string)GetValue(ZeroDisplayTextProperty); }
            set { SetValue(ZeroDisplayTextProperty, value); }
        }

        // Using a DependencyProperty as the backing store for ZeroDisplayText.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ZeroDisplayTextProperty =
            DependencyProperty.Register(nameof(ZeroDisplayText), typeof(string), typeof(SliderWithTextBox), new PropertyMetadata(null));

        public string HeaderText
        {
            get { return (string)GetValue(HeaderTextProperty); }
            set { SetValue(HeaderTextProperty, value); }
        }

        // Using a DependencyProperty as the backing store for HeaderText.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty HeaderTextProperty =
            DependencyProperty.Register(nameof(HeaderText), typeof(string), typeof(SliderWithTextBox), new PropertyMetadata(string.Empty));

        public SolidColorBrush HeaderFontColour
        {
            get { return (SolidColorBrush)GetValue(HeaderFontColourProperty); }
            set { SetValue(HeaderFontColourProperty, value); }
        }

        // Using a DependencyProperty as the backing store for HeaderFontColour.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty HeaderFontColourProperty =
            DependencyProperty.Register(nameof(HeaderFontColour), typeof(SolidColorBrush), typeof(SliderWithTextBox), new PropertyMetadata(Brushes.White));



        public DecimalPlaces TextBoxDecimalPlaces
        {
            get { return (DecimalPlaces)GetValue(TextBoxDecimalPlacesProperty); }
            set { SetValue(TextBoxDecimalPlacesProperty, value); }
        }

        // Using a DependencyProperty as the backing store for TextBoxDecimalPlaces.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TextBoxDecimalPlacesProperty =
            DependencyProperty.Register(nameof(TextBoxDecimalPlaces), typeof(DecimalPlaces), typeof(SliderWithTextBox), new PropertyMetadata(DecimalPlaces.Two));




        public TextBoxOrientation TextBoxOrientation
        {
            get { return (TextBoxOrientation)GetValue(TextBoxOrientationProperty); }
            set { SetValue(TextBoxOrientationProperty, value); }
        }

        // Using a DependencyProperty as the backing store for TextBoxOrientation.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TextBoxOrientationProperty =
            DependencyProperty.Register(nameof(TextBoxOrientation), typeof(TextBoxOrientation), typeof(SliderWithTextBox), new PropertyMetadata(TextBoxOrientation.Right));

    }
}

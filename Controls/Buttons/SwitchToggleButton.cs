using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ODEliteTracker.Controls.Buttons
{
    public sealed class SwitchToggleButton : ToggleButton
    {
        public SwitchToggleButton()
        {
            if (DesignerProperties.GetIsInDesignMode(this))
                return;

            SetResourceReference(OffBrushProperty, "PersonalColourBrush");
            SetResourceReference(OnBrushProperty, "SquadronColourBrush");
        }
        public string OffText
        {
            get { return (string)GetValue(OffTextProperty); }
            set { SetValue(OffTextProperty, value); }
        }

        // Using a DependencyProperty as the backing store for OffText.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty OffTextProperty =
            DependencyProperty.Register(nameof(OffText), typeof(string), typeof(SwitchToggleButton), new PropertyMetadata("Off"));

        public string OnText
        {
            get { return (string)GetValue(OnTextProperty); }
            set { SetValue(OnTextProperty, value); }
        }

        // Using a DependencyProperty as the backing store for OnText.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty OnTextProperty =
            DependencyProperty.Register(nameof(OnText), typeof(string), typeof(SwitchToggleButton), new PropertyMetadata("On"));

        public Brush OffBrush
        {
            get { return (Brush)GetValue(OffBrushProperty); }
            set { SetValue(OffBrushProperty, value); }
        }

        // Using a DependencyProperty as the backing store for OffBrush.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty OffBrushProperty =
            DependencyProperty.Register(nameof(OffBrush), typeof(Brush), typeof(SwitchToggleButton), new PropertyMetadata(null));

        public Brush OnBrush
        {
            get { return (Brush)GetValue(OnBrushProperty); }
            set { SetValue(OnBrushProperty, value); }
        }

        // Using a DependencyProperty as the backing store for OnBrush.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty OnBrushProperty =
            DependencyProperty.Register(nameof(OnBrush), typeof(Brush), typeof(SwitchToggleButton), new PropertyMetadata(null));
    }
}
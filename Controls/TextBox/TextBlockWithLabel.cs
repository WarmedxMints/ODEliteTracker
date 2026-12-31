using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.TextBox
{
    /// <summary>A label with its value on the right, which takes the rest of the width and wraps if it is too long for it.</summary>
    public partial class TextBlockWithLabel : ItemsControl
    {
        public string Label
        {
            get { return (string)GetValue(LabelProperty); }
            set { SetValue(LabelProperty, value); }
        }
        // Using a DependencyProperty as the backing store for Label.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty LabelProperty =
            DependencyProperty.Register(nameof(Label), typeof(string), typeof(TextBlockWithLabel), new PropertyMetadata(null));

        public string Text
        {
            get { return (string)GetValue(TextProperty); }
            set { SetValue(TextProperty, value); }
        }
        // Using a DependencyProperty as the backing store for Text.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register(nameof(Text), typeof(string), typeof(TextBlockWithLabel), new PropertyMetadata(null));

    }
}
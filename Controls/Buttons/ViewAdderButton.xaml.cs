using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ODEliteTracker.Controls.Buttons
{
    /// <summary>
    /// Interaction logic for ViewAdderButton.xaml
    /// </summary>
    public partial class ViewAdderButton : UserControl
    {
        public ViewAdderButton()
        {
            InitializeComponent();
        }

        public string Text
        {
            get { return (string)GetValue(TextProperty); }
            set { SetValue(TextProperty, value); }
        }

        // Using a DependencyProperty as the backing store for Text.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register(nameof(Text), typeof(string), typeof(ViewAdderButton), new PropertyMetadata("PlaceHolder"));



        public Geometry ButtonIconGeometry
        {
            get { return (Geometry)GetValue(ButtonIconGeometryProperty); }
            set { SetValue(ButtonIconGeometryProperty, value); }
        }

        // Using a DependencyProperty as the backing store for ButtonIconGeometry.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ButtonIconGeometryProperty =
            DependencyProperty.Register(nameof(ButtonIconGeometry), typeof(Geometry), typeof(ViewAdderButton), new PropertyMetadata());


        public ImageSource ImageSource
        {
            get { return (ImageSource)GetValue(ImageSourceProperty); }
            set { SetValue(ImageSourceProperty, value); }
        }

        // Using a DependencyProperty as the backing store for ImageSource.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ImageSourceProperty =
            DependencyProperty.Register(nameof(ImageSource), typeof(ImageSource), typeof(ViewAdderButton), new PropertyMetadata(null));

        public object CommandParameter
        {
            get { return (object)GetValue(CommandParameterProperty); }
            set { SetValue(CommandParameterProperty, value); }
        }

        // Using a DependencyProperty as the backing store for CommandParameter.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty CommandParameterProperty =
            DependencyProperty.Register(nameof(CommandParameter), typeof(object), typeof(ViewAdderButton), new PropertyMetadata(null));

        public Visibility SideBarButtnVisibilty
        {
            get { return (Visibility)GetValue(SideBarButtnVisibiltyProperty); }
            set { SetValue(SideBarButtnVisibiltyProperty, value); }
        }

        // Using a DependencyProperty as the backing store for SideBarButtnVisibilty.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty SideBarButtnVisibiltyProperty =
            DependencyProperty.Register(nameof(SideBarButtnVisibilty), typeof(Visibility), typeof(ViewAdderButton), new PropertyMetadata(Visibility.Visible));


    }
}

using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for MiniBodyInfoControl.xaml
    /// </summary>
    public partial class MiniBodyInfoControl : UserControl
    {
        public MiniBodyInfoControl()
        {
            InitializeComponent();
        }

        public SystemBodyVM BodyVM
        {
            get { return (SystemBodyVM)GetValue(BodyVMProperty); }
            set { SetValue(BodyVMProperty, value); }
        }

        // Using a DependencyProperty as the backing store for BodyVM.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty BodyVMProperty =
            DependencyProperty.Register(nameof(BodyVM), typeof(SystemBodyVM), typeof(MiniBodyInfoControl), new PropertyMetadata());
    }
}

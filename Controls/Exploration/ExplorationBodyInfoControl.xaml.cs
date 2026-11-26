using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for ExplorationBodyInfoControl.xaml
    /// </summary>
    public partial class ExplorationBodyInfoControl : UserControl
    {
        public ExplorationBodyInfoControl()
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
            DependencyProperty.Register(nameof(BodyVM), typeof(SystemBodyVM), typeof(ExplorationBodyInfoControl), new PropertyMetadata());
    }
}

using ODEliteTracker.ViewModels.ModelViews.Engineering;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Controls.Engineering
{
    /// <summary>
    /// Interaction logic for EngineeringLookupControl.xaml
    /// </summary>
    public partial class EngineeringLookupControl : UserControl
    {
        public EngineeringLookupControl()
        {
            InitializeComponent();
        }

        // The back button on the side of a mouse closes the page, as it does in a web browser
        protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseUp(e);

            if (e.ChangedButton != MouseButton.XButton1 || DataContext is not EngineeringLookupVM { Page: not null } lookup)
                return;

            lookup.BackCommand.Execute(null);
            e.Handled = true;
        }
    }
}

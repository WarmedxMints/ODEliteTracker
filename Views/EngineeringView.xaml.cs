using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for EngineeringView.xaml
    /// </summary>
    public partial class EngineeringView : UserControl
    {
        public EngineeringView()
        {
            InitializeComponent();
            //So that typing works straight away
            Loaded += (_, _) => SearchBox.Focus();
        }

        private void ListName_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;

            //The name is saved when the box loses focus
            SearchBox.Focus();
            e.Handled = true;
        }
    }
}

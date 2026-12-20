using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Controls.Engineering
{
    public partial class FootWishlistControl : UserControl
    {
        public FootWishlistControl()
        {
            InitializeComponent();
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

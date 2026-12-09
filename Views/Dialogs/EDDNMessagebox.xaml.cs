using System.Windows;

namespace ODEliteTracker.Views.Dialogs
{
    /// <summary>
    /// Interaction logic for EDDNMessagebox.xaml
    /// </summary>
    public partial class EDDNMessagebox : Window
    {
        public EDDNMessagebox(string commanderName)
        {
            InitializeComponent();
            CommanderNameRun.Text = commanderName.ToUpperInvariant();
        }

        private void EnableEddn_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void NoThanks_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}

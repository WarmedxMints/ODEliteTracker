using ODMVVM.Views;
using System.Windows;

namespace ODEliteTracker.Views.Dialogs
{
    /// <summary>Where to add a build from a link.</summary>
    [Flags]
    public enum BuildDestination
    {
        None = 0,
        Wishlist = 1,
        ShipEditor = 2,
        Both = Wishlist | ShipEditor
    }

    public partial class BuildImportDialog : ODWindowBase
    {
        public BuildImportDialog(string buildName)
        {
            InitializeComponent();
            BuildName.Text = buildName;
        }

        /// <summary>None if it was cancelled.</summary>
        public BuildDestination Destination { get; private set; }

        private void Wishlist_Click(object sender, RoutedEventArgs e) => Choose(BuildDestination.Wishlist);
        private void ShipEditor_Click(object sender, RoutedEventArgs e) => Choose(BuildDestination.ShipEditor);
        private void Both_Click(object sender, RoutedEventArgs e) => Choose(BuildDestination.Both);

        private void Choose(BuildDestination destination)
        {
            Destination = destination;
            Close();
        }
    }
}

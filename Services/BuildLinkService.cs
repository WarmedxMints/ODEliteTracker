using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation.Planner;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.ViewModels;
using ODEliteTracker.Views.Dialogs;
using ODMVVM.Helpers;
using ODMVVM.Services.MessageBox;
using ODMVVM.SharedInstance;
using System.ComponentModel;
using System.Windows;

namespace ODEliteTracker.Services
{
    /// <summary>Adds builds from links on websites to the ship editor, a wishlist or both, and colony plans to the planner. Any website can have one, so it always asks first.</summary>
    public sealed class BuildLinkService(MainViewModel main, NavigationService navigation, ISharedInstancePool pool, ShortLinkService shortLinks)
    {
        private static string Title => Loc.Get("Import Build");
        private static string PlanTitle => Loc.Get("Import Colony Plan");
        private const int MaxNameLength = 60;

        private string? link;
        private bool isBusy;

        public void Open(string newLink)
        {
            //A website could send any number of them
            if (isBusy)
                return;

            if (main.UiEnabled)
            {
                Import(newLink);
                return;
            }

            //Still starting, or changing commander
            if (link == null)
                main.PropertyChanged += OnMainChanged;

            link = newLink;
        }

        private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(MainViewModel.UiEnabled) || !main.UiEnabled)
                return;

            main.PropertyChanged -= OnMainChanged;

            //Lets the view that was loading open first
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                if (link is not { } waiting)
                    return;

                link = null;
                Open(waiting);
            });
        }

        private async void Import(string newLink)
        {
            isBusy = true;
            string? waiting = null;

            try
            {
                if (ShortLinkService.HasLink(newLink))
                {
                    var (full, linkError) = await shortLinks.ExpandAsync(newLink);

                    if (full == null)
                    {
                        Show(linkError!);
                        return;
                    }

                    newLink = full;

                    //The commander was changed while it was fetched
                    if (!main.UiEnabled)
                    {
                        waiting = newLink;
                        return;
                    }
                }

                if (ColonyShare.IsLink(newLink))
                {
                    ImportPlan(newLink);
                    return;
                }

                if (ShipDesign.Read(newLink, out var error) is not { } design)
                {
                    Show(error!);
                    return;
                }

                if (!main.IsJournalLive)
                {
                    Show(Loc.Get("Elite Tracker needs to read your journals before it can import a build."));
                    return;
                }

                var ship = EliteHelpers.ConvertShipName(design.Ship);
                var name = GetName(design.Name);
                var dialog = new BuildImportDialog(name.Length == 0 || name == ship ? ship : $"{name} ({ship})") { Owner = Application.Current.MainWindow };
                dialog.ShowDialog();

                if (dialog.Destination != BuildDestination.None)
                    AddBuild(newLink, dialog.Destination);
            }
            finally
            {
                isBusy = false;

                if (waiting != null)
                    Open(waiting);
            }
        }

        private void ImportPlan(string newLink)
        {
            if (!main.IsJournalLive)
            {
                Show(Loc.Get("Elite Tracker needs to read your journals before it can import a plan."), PlanTitle);
                return;
            }

            //The same one that the view uses
            var lease = pool.Acquire<ColonyPlannerViewModel>();

            try
            {
                if (lease.Instance.ImportPlan(newLink))
                    navigation.NavigateTo<ColonyPlannerViewModel>();
            }
            finally
            {
                lease.Dispose();
            }
        }

        private void AddBuild(string newLink, BuildDestination destination)
        {
            //The same one that the view uses
            var lease = pool.Acquire<EngineeringViewModel>();
            var engineering = lease.Instance;

            navigation.NavigateTo<EngineeringViewModel>();
            engineering.SelectedTab = destination.HasFlag(BuildDestination.ShipEditor) ? EngineeringViewModel.ShipEditorTab : EngineeringViewModel.WishlistTab;

            if (engineering.IsLive)
            {
                Add();
                return;
            }

            engineering.ModelLive.Subscribe(OnLive);

            void OnLive(object? sender, bool live)
            {
                if (!live)
                    return;

                engineering.ModelLive.Unsubscribe(OnLive);
                //It says that it is live just before loading the commander's ships
                Application.Current.Dispatcher.BeginInvoke(Add);
            }

            void Add()
            {
                var messages = new List<string?>();

                if (destination.HasFlag(BuildDestination.ShipEditor))
                    messages.Add(engineering.ShipEditor.Import(newLink));

                if (destination.HasFlag(BuildDestination.Wishlist))
                    messages.Add(engineering.Import(newLink));

                lease.Dispose();

                if (string.Join("\n\n", messages.Where(x => x != null).Distinct()) is { Length: > 0 } message)
                    Show(message);
            }
        }

        private static void Show(string message, string? title = null) => ODDialogService.ShowWithOwner(Application.Current.MainWindow, title ?? Title, message);

        /// <summary>The name is someone else's, so keep it to one short line.</summary>
        private static string GetName(string name)
        {
            name = string.Concat(name.Where(x => !char.IsControl(x))).Trim();
            return name.Length > MaxNameLength ? $"{name[..MaxNameLength].TrimEnd()}…" : name;
        }
    }
}

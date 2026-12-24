using ODEliteTracker.Controls;
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class ShoppingListPopOutVM : PopOutViewModel
    {
        public ShoppingListPopOutVM(ColonisationStore store, SettingsStore settings, ISharedInstancePool pool)
        {
            colonisationStore = store;
            this.settings = settings;
            //Must come before subscribing to StoreLive so the shared list is rebuilt first
            depotsLease = pool.Acquire<ColonisationDepotsContainer>();
            depotsContainer = depotsLease.Instance;

            this.settings.ColonisationSettings.ShoppingListSortingChanged += ColonisationSettings_ShoppingListSortingChanged;
            depotsContainer.ShoppingListUpdated.Subscribe(OnShoppingListUpdated);
            colonisationStore.StoreLive += OnColonisationStoreLive;

            if (colonisationStore.IsLive)
            {
                OnColonisationStoreLive(colonisationStore, true);
            }
        }

        protected override void Dispose()
        {
            this.settings.ColonisationSettings.ShoppingListSortingChanged -= ColonisationSettings_ShoppingListSortingChanged;
            depotsContainer.ShoppingListUpdated.Unsubscribe(OnShoppingListUpdated);
            colonisationStore.StoreLive -= OnColonisationStoreLive;
            depotsLease.Dispose();
        }

        private readonly ColonisationStore colonisationStore;
        private readonly SettingsStore settings;
        private readonly InstanceLease<ColonisationDepotsContainer> depotsLease;
        private readonly ColonisationDepotsContainer depotsContainer;
        public override string Name => Loc.Get("Shopping List");

        public override bool IsLive => colonisationStore.IsLive;

        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.ShoppingCart);

        public ColonisationPopOutSettingsVM Settings { get; } = new();
        public ColonisationShoppingList ShoppingList => depotsContainer.ShoppingList;

        public CommoditySorting ShoppingListCommoditySorting
        {
            get => settings.ColonisationSettings.ShoppingListSorting;
            set
            {
                settings.ColonisationSettings.ShoppingListSorting = value;
                OnPropertyChanged(nameof(ShoppingListResources));
            }
        }

        public IEnumerable<ConstructionResourceVM>? ShoppingListResources
        {
            get
            {
                if (ShoppingList.Depots.Count == 0)
                    return null;

                return ShoppingListCommoditySorting switch
                {
                    CommoditySorting.ShowAll => ShoppingList.Resources,
                    CommoditySorting.Category => ShoppingList.Resources.Where(x => x.RemainingCount > 0).OrderBy(x => x.Category).ThenBy(x => x.LocalName),
                    CommoditySorting.Remaining => ShoppingList.Resources.Where(x => x.RemainingCount > 0).OrderByDescending(x => x.RemainingCount),
                    _ => ShoppingList.Resources.Where(x => x.RemainingCount > 0).OrderBy(x => x.LocalName),
                };
            }
        }

        protected override void ParamsUpdated()
        {
            var settings = AdditionalSettings?.ToObject<ColonisationPopOutSettings>();
            Settings.LoadSettings(settings ?? new());
        }

        internal override JObject? GetAdditionalSettings()
        {
            return JObject.FromObject(Settings.GetSettings());
        }

        private void OnColonisationStoreLive(object? sender, bool e)
        {
            if (e == false)
                return;

            OnPropertyChanged(nameof(ShoppingListResources));
            OnModelLive();
        }

        private void OnShoppingListUpdated(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(ShoppingListResources));
        }

        private void ColonisationSettings_ShoppingListSortingChanged(object? sender, CommoditySorting e)
        {
            OnPropertyChanged(nameof(ShoppingListResources));
        }

        internal override void OnResetPosition(object? obj)
        {
            ODWindowPosition.ResetWindowPosition(Position, 1000, 450);
        }
    }
}
using ODEliteTracker.Controls;
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODMVVM.Extensions;
using ODMVVM.SharedInstance;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class ColonisationPopOut : PopOutViewModel
    {
        public ColonisationPopOut(ColonisationStore store, SettingsStore settings, ISharedInstancePool pool)
        {
            this.colonisationStore = store;
            this.settings = settings;
            //Must come before subscribing to StoreLive so the shared depots are rebuilt first
            depotsLease = pool.Acquire<ColonisationDepotsContainer>();
            depotsContainer = depotsLease.Instance;

            depotsContainer.DepotsChanged.Subscribe(OnDepotsChanged);
            depotsContainer.DepotAdded.Subscribe(OnDepotUpdated);
            depotsContainer.DepotUpdated.Subscribe(OnDepotUpdated);
            this.colonisationStore.StoreLive.Subscribe(OnStoreLive);

            if (this.colonisationStore.IsLive)
            {
                OnStoreLive(null, true);
            }

            this.settings.ColonisationSettings.CommoditySortingChanged.Subscribe(ColonisationSettings_CommoditySortingChanged);
        }

        protected override void Dispose()
        {
            depotsContainer.DepotsChanged.Unsubscribe(OnDepotsChanged);
            depotsContainer.DepotAdded.Unsubscribe(OnDepotUpdated);
            depotsContainer.DepotUpdated.Unsubscribe(OnDepotUpdated);
            this.colonisationStore.StoreLive.Unsubscribe(OnStoreLive);
            this.settings.ColonisationSettings.CommoditySortingChanged.Unsubscribe(ColonisationSettings_CommoditySortingChanged);
            depotsLease.Dispose();
        }

        private readonly ColonisationStore colonisationStore;
        private readonly SettingsStore settings;
        private readonly InstanceLease<ColonisationDepotsContainer> depotsLease;
        private readonly ColonisationDepotsContainer depotsContainer;
        public override string Name => Loc.Get("Colonisation Overlay");

        public override bool IsLive => colonisationStore.IsLive;

        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Colonisation);

        public ColonisationPopOutSettingsVM Settings { get; } = new();
        /// <summary>
        /// Active depots only. A collection of its own so the overlay's selection survives depots coming and going
        /// </summary>
        public ObservableCollection<ConstructionDepotVM> Depots { get; } = [];

        private ConstructionDepotVM? selectedDepot;
        public ConstructionDepotVM? SelectedDepot
        {
            get => selectedDepot;
            set
            {
                if (selectedDepot == value)
                {
                    OnPropertyChanged(nameof(SelectedDepotResources));
                    return;
                }
                selectedDepot = value;
                OnPropertyChanged(nameof(SelectedDepot));
                OnPropertyChanged(nameof(SelectedDepotResources));
            }
        }

        public IEnumerable<ConstructionResourceVM>? SelectedDepotResources
        {
            get
            {
                if (SelectedDepot == null)
                    return null;

                return CommoditySorting switch
                {
                    CommoditySorting.ShowAll => SelectedDepot.Resources,
                    CommoditySorting.Category => SelectedDepot.Resources.Where(x => x.RemainingCount > 0).OrderBy(x => x.Category).ThenBy(x => x.LocalName),
                    CommoditySorting.Remaining => SelectedDepot.Resources.Where(x => x.RemainingCount > 0).OrderByDescending(x => x.RemainingCount),
                    _ => SelectedDepot.Resources.Where(x => x.RemainingCount > 0).OrderBy(x => x.LocalName),
                };
            }
        }

        public CommoditySorting CommoditySorting
        {
            get => settings.ColonisationSettings.ColonisationCommoditySorting;
            set
            {
                settings.ColonisationSettings.ColonisationCommoditySorting = value;
                OnPropertyChanged(nameof(SelectedDepotResources));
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

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                UpdateDepots();
                SelectedDepot = Depots.LastOrDefault();
                OnModelLive();
            }
        }

        private void OnDepotsChanged(object? sender, EventArgs e)
        {
            UpdateDepots();
        }

        private void OnDepotUpdated(object? sender, ConstructionDepotVM e)
        {
            if (Depots.Contains(e))
                SelectedDepot = e;
        }

        private void UpdateDepots()
        {
            var active = depotsContainer.Depots.Where(x => x.Inactive == false && x.Complete == false).ToList();

            foreach (var depot in Depots.Except(active).ToList())
            {
                Depots.RemoveItem(depot);
            }

            for (var i = 0; i < active.Count; i++)
            {
                if (i >= Depots.Count || Depots[i] != active[i])
                    Depots.Insert(i, active[i]);
            }

            if (SelectedDepot == null || Depots.Contains(SelectedDepot) == false)
                SelectedDepot = Depots.FirstOrDefault();
        }

        private void ColonisationSettings_CommoditySortingChanged(object? sender, CommoditySorting e)
        {
            OnPropertyChanged(nameof(CommoditySorting));
            OnPropertyChanged(nameof(SelectedDepotResources));
        }
    }
}
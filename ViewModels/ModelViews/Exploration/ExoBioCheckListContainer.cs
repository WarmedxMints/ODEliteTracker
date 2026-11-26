using EliteJournalReader;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Stores;
using ODExobiology;
using ODMVVM.Helpers;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Windows;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public sealed class ExoBioCheckListContainer : ODObservableObject, ISharedInstance, IDisposable
    {
        private readonly ExplorationCodexStore codexStore;
        private readonly SettingsStore settingsStore;

        public IEnumerable<GalacticRegions> GalacticRegionsList => [.. Enum.GetValues<GalacticRegions>()
                                                                           .OrderByDescending(x => x.GetEnumDescription() == "All")
                                                                           .ThenBy(x => x.GetEnumDescription())];
        public GalacticRegions SelectedRegion
        {
            get => settingsStore.ExplorationViewSettings.ExoCheckListRegion;
            set
            {
                if (settingsStore.ExplorationViewSettings.ExoCheckListRegion == value)
                    return;
                settingsStore.ExplorationViewSettings.ExoCheckListRegion = value;
                SelectedRegionList = [value];
                SelectedRegionText = $"{SelectedRegion.GetEnumDescription()} Selected";
                OnPropertyChanged(nameof(SelectedRegionList));
                OnPropertyChanged(nameof(SelectedRegionText));
                CheckListDataStore_OnOrganicScanDetailsUpdated(null, EventArgs.Empty);
            }
        }

        private OrganicCheckListItemViewModel? selectedItem;
        public OrganicCheckListItemViewModel? SelectedItem
        {
            get => selectedItem;
            set
            {
                selectedItem = value;
                OnPropertyChanged(nameof(SelectedItem));

                if (selectedItem != null)
                {
                    ExoData.SpeciesRegions.TryGetValue(selectedItem.CodexValue, out var regions);
                    SelectedRegionList = regions ?? [];
                    var names = ExoData.GetNamesFromSpecies(selectedItem.CodexValue);

                    SelectedRegionText = regions == null ? string.Empty :
                        names is not null ? $"{names.Genus} {names.Species} Is Found In Highlighted Regions" : $"{selectedItem.Name} Is Found In Highlighted Regions";
                    OnPropertyChanged(nameof(SelectedRegionList));
                    OnPropertyChanged(nameof(SelectedRegionText));
                    return;
                }

                SelectedRegionList = [SelectedRegion];
                SelectedRegionText = $"{SelectedRegion.GetEnumDescription()} Selected";
                OnPropertyChanged(nameof(SelectedRegionList));
                OnPropertyChanged(nameof(SelectedRegionText));
            }
        }

        public List<GalacticRegions> SelectedRegionList { get; private set; }

        public IReadOnlyList<OrganicCheckListItemViewModel> Aleoida => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Aleoids_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Bacterium => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Bacterial_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Cactoida => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Cactoid_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Clypeus => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Clypeus_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Concha => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Conchas_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Electricae => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Electricae_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Fonticulua => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Fonticulus_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Fumerola => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Fumerolas_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Fungoida => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Fungoids_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Osseus => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Osseus_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Recepta => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Recepta_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Frutexa => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Shrubs_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Stratum => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Stratum_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Tubus => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Tubus_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Tussock => CheckInRegion(codexStore.OrganicScanItems["$Codex_Ent_Tussocks_Genus_Name;"]);
        public IReadOnlyList<OrganicCheckListItemViewModel> Other => CheckInRegion(codexStore.OrganicScanItems["Other"]);

        public string SelectedRegionText { get; private set; } = string.Empty;
        public string SelectedRegionSpeciesCount { get; private set; } = string.Empty;
        public string SelectedRegionVariantCount { get; private set; } = string.Empty;

        public Visibility OthersVisibility { get => Other.Count > 0 ? Visibility.Visible : Visibility.Collapsed; }

        public ExoBioCheckListContainer(ExplorationCodexStore codexStore, SettingsStore settingsStore)
        {
            this.codexStore = codexStore;
            this.settingsStore = settingsStore;
            codexStore.OnOrganicScanDetailsUpdated.Subscribe(CheckListDataStore_OnOrganicScanDetailsUpdated);
            codexStore.OnSpeciesUpdated.Subscribe(CheckListDataStore_OnSpeciesUpdated);

            SelectedRegionText = $"{SelectedRegion.GetEnumDescription()} Selected";
            SelectedRegionList = [SelectedRegion];

            CountBios();
        }

        public void Dispose()
        {
            codexStore.OnOrganicScanDetailsUpdated.Unsubscribe(CheckListDataStore_OnOrganicScanDetailsUpdated);
            codexStore.OnSpeciesUpdated.Unsubscribe(CheckListDataStore_OnSpeciesUpdated);

        }

        private List<OrganicCheckListItemViewModel> CheckInRegion(List<OrganicChecklistItem> items)
        {
            if (items is null || items.Count == 0)
                return [];

            if (SelectedRegion == GalacticRegions.Unknown)
            {
                var ret = items.Select(x => new OrganicCheckListItemViewModel()
                {
                    CodexValue = x.SpeciesCodex,
                    Name = x.Name,
                    State = x.Region.Max(x => x.Value),
                    Variants = [.. x.Variants.Values
                                .Where(x => x.Any(x => x.State > OrganicScanState.Unavailable))
                                .SelectMany(x => x)
                                .Where(x => x.State > OrganicScanState.Unavailable)
                                .GroupBy(x => x.LocalName)
                                .Select(x => x.MaxBy(y => y.State))
                                .Select(x => new OrganicCheckListVariantViewModel(x))
                                .OrderBy(x => x.LocalName)]
                }).OrderBy(x => x.Name).ToList();

                return ret;
            }

            if (items.Any(x => x.Region.ContainsKey(SelectedRegion)))
            {
                return [.. items.Where(x => x.Region.ContainsKey(SelectedRegion)).Select(x => new OrganicCheckListItemViewModel()
                {
                    CodexValue = x.SpeciesCodex,
                    Name = x.Name,
                    State = x.Region[SelectedRegion],
                    Variants = x.Variants.TryGetValue(SelectedRegion, out var list) ?
                                    [.. list.Select(x => new OrganicCheckListVariantViewModel(x)).OrderBy(x => x.LocalName)] : []
                }).OrderBy(x => x.Name)];
            }
            return [];
        }

        private void CheckListDataStore_OnSpeciesUpdated(object? sender, string e)
        {
            FireUpdatePropertyChanged(e);
        }

        private void CheckListDataStore_OnOrganicScanDetailsUpdated(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(Aleoida));
            OnPropertyChanged(nameof(Bacterium));
            OnPropertyChanged(nameof(Cactoida));
            OnPropertyChanged(nameof(Clypeus));
            OnPropertyChanged(nameof(Concha));
            OnPropertyChanged(nameof(Electricae));
            OnPropertyChanged(nameof(Fonticulua));
            OnPropertyChanged(nameof(Fumerola));
            OnPropertyChanged(nameof(Fungoida));
            OnPropertyChanged(nameof(Osseus));
            OnPropertyChanged(nameof(Recepta));
            OnPropertyChanged(nameof(Frutexa));
            OnPropertyChanged(nameof(Stratum));
            OnPropertyChanged(nameof(Tubus));
            OnPropertyChanged(nameof(Tussock));
            OnPropertyChanged(nameof(Other));
            OnPropertyChanged(nameof(OthersVisibility));

            CountBios();
        }

        private void CountBios()
        {
            var species = 0;
            var speciesFound = 0;
            var variants = 0;
            var variantsFound = 0;

            var allSpecies = new List<OrganicCheckListItemViewModel>();
            allSpecies.AddRange(Aleoida);
            allSpecies.AddRange(Bacterium);
            allSpecies.AddRange(Cactoida);
            allSpecies.AddRange(Clypeus);
            allSpecies.AddRange(Concha);
            allSpecies.AddRange(Electricae);
            allSpecies.AddRange(Fonticulua);
            allSpecies.AddRange(Fumerola);
            allSpecies.AddRange(Fungoida);
            allSpecies.AddRange(Osseus);
            allSpecies.AddRange(Fumerola);
            allSpecies.AddRange(Recepta);
            allSpecies.AddRange(Frutexa);
            allSpecies.AddRange(Stratum);
            allSpecies.AddRange(Tubus);
            allSpecies.AddRange(Tussock);
            allSpecies.AddRange(Other);

            foreach (var specie in allSpecies)
            {
                if (specie.State == OrganicScanState.Unavailable)
                    continue;

                species++;

                if (specie.State >= OrganicScanState.Analysed)
                    speciesFound++;
                variants += specie.Variants.Count;

                variantsFound += specie.Variants.Count(x => x.StageValue >= OrganicScanState.Analysed);
            }

            SelectedRegionSpeciesCount = $"{speciesFound} / {species}";
            SelectedRegionVariantCount = $"{variantsFound} / {variants}";

            OnPropertyChanged(nameof(SelectedRegionSpeciesCount));
            OnPropertyChanged(nameof(SelectedRegionVariantCount));
        }

        private void FireUpdatePropertyChanged(string key)
        {
            switch (key)
            {
                case "$Codex_Ent_Aleoids_Genus_Name;":
                    UpdateSpeciesCounts(Aleoida);
                    OnPropertyChanged(nameof(Aleoida));
                    break;
                case "$Codex_Ent_Bacterial_Genus_Name;":
                    UpdateSpeciesCounts(Bacterium);
                    OnPropertyChanged(nameof(Bacterium));
                    break;
                case "$Codex_Ent_Cactoid_Genus_Name;":
                    UpdateSpeciesCounts(Cactoida);
                    OnPropertyChanged(nameof(Cactoida));
                    break;
                case "$Codex_Ent_Clypeus_Genus_Name;":
                    UpdateSpeciesCounts(Clypeus);
                    OnPropertyChanged(nameof(Clypeus));
                    break;
                case "$Codex_Ent_Conchas_Genus_Name;":
                    UpdateSpeciesCounts(Concha);
                    OnPropertyChanged(nameof(Concha));
                    break;
                case "$Codex_Ent_Electricae_Genus_Name":
                    UpdateSpeciesCounts(Electricae);
                    OnPropertyChanged(nameof(Electricae));
                    break;
                case "$Codex_Ent_Fonticulus_Genus_Name":
                    UpdateSpeciesCounts(Fonticulua);
                    OnPropertyChanged(nameof(Fonticulua));
                    break;
                case "$Codex_Ent_Fumerolas_Genus_Name;":
                    UpdateSpeciesCounts(Fumerola);
                    OnPropertyChanged(nameof(Fumerola));
                    break;
                case "$Codex_Ent_Fungoids_Genus_Name;":
                    UpdateSpeciesCounts(Fungoida);
                    OnPropertyChanged(nameof(Fungoida));
                    break;
                case "$Codex_Ent_Osseus_Genus_Name;":
                    UpdateSpeciesCounts(Osseus);
                    OnPropertyChanged(nameof(Osseus));
                    break;
                case "$Codex_Ent_Recepta_Genus_Name;":
                    UpdateSpeciesCounts(Recepta);
                    OnPropertyChanged(nameof(Recepta));
                    break;
                case "$Codex_Ent_Shrubs_Genus_Name;":
                    UpdateSpeciesCounts(Frutexa);
                    OnPropertyChanged(nameof(Frutexa));
                    break;
                case "$Codex_Ent_Stratum_Genus_Name;":
                    UpdateSpeciesCounts(Stratum);
                    OnPropertyChanged(nameof(Stratum));
                    break;
                case "$Codex_Ent_Tubus_Genus_Name;":
                    UpdateSpeciesCounts(Tubus);
                    OnPropertyChanged(nameof(Tubus));
                    break;
                case "$Codex_Ent_Tussocks_Genus_Name;":
                    UpdateSpeciesCounts(Tussock);
                    OnPropertyChanged(nameof(Tussock));
                    break;
                case "Other":
                    UpdateSpeciesCounts(Other);
                    OnPropertyChanged(nameof(Other));
                    break;
            }

            CountBios();
        }

        private static void UpdateSpeciesCounts(IReadOnlyList<OrganicCheckListItemViewModel> list)
        {
            foreach (var item in list)
            {
                item.UpdateCounts();
            }
        }
    }
}

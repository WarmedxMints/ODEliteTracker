using ODMVVM.Services.GalaxyApi;
using EliteJournalReader;
using NLog;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODExobiology;
using ODMVVM.Events;
using ODMVVM.Helpers;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Windows;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public sealed class ExoBioCheckListContainer : ODObservableObject, ISharedInstance, IDisposable
    {
        private readonly CancellationTokenSource initCts = new();
        private readonly record struct GenusStats(int DiscoveredSpecies, int AvailableSpecies, int DiscoveredVariants, int TotalVariants);
        private readonly ExplorationCodexStore codexStore;
        private readonly SettingsStore settingsStore;
        private readonly Func<BioFindsVM> createFinds;

        private readonly Dictionary<string, IReadOnlyList<OrganicCheckListItemViewModel>> genusCache = [];
        private readonly Dictionary<string, GenusStats> genusCounts = [];
        private IReadOnlyList<OrganicCheckListItemViewModel> GetGenus(string genusKey) =>
                                                genusCache.TryGetValue(genusKey, out var list) ? list : [];

        public ExoBioCheckListContainer(ExplorationCodexStore codexStore,
                                        SettingsStore settingsStore,
                                        GalaxyApiClient findsService,
                                        SharedDataStore sharedData,
                                        NotificationService notifications,
                                        AppLogService appLog)
        {
            this.codexStore = codexStore;
            this.settingsStore = settingsStore;
            createFinds = () => new(findsService, sharedData, notifications, appLog);
            SelectedRegionText = Loc.Format($"{SelectedRegion.GetText()} Selected");
            SelectedRegionList = [SelectedRegion];

            _ = SafeInitializeAsync();
        }

        public void Dispose()
        {
            initCts.Cancel();
            initCts.Dispose();
            codexStore.OnOrganicScanDetailsUpdated.Unsubscribe(CheckListDataStore_OnOrganicScanDetailsUpdated);
            codexStore.OnSpeciesUpdated.Unsubscribe(OnCodexSpeciesUpdated);
            Codex?.Dispose();
        }

        public bool SharedIsLive => IsLive;
        public ODEventHandler<bool> SharedInstanceLive { get; } = new();
        private bool isLive;
        public bool IsLive { get => isLive; set { isLive = value; OnPropertyChanged(nameof(IsLive)); } }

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
                SelectedRegionText = Loc.Format($"{SelectedRegion.GetText()} Selected");
                OnPropertyChanged(nameof(SelectedRegionList));
                OnPropertyChanged(nameof(SelectedRegionText));
                OnPropertyChanged(nameof(MarkingText));
                UpdateAllGenera(value);
                RecalculateRegionTotals();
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
                        names is not null ? Loc.Format($"{names.FullName} Is Found In Highlighted Regions") : Loc.Format($"{selectedItem.Name} Is Found In Highlighted Regions");
                    OnPropertyChanged(nameof(SelectedRegionList));
                    OnPropertyChanged(nameof(SelectedRegionText));
                    return;
                }

                SelectedRegionList = [SelectedRegion];
                SelectedRegionText = Loc.Format($"{SelectedRegion.GetText()} Selected");
                OnPropertyChanged(nameof(SelectedRegionList));
                OnPropertyChanged(nameof(SelectedRegionText));
            }
        }

        public List<GalacticRegions> SelectedRegionList { get; private set; }

        private bool isMarking;
        /// <summary>Shows the boxes for ticking finds that the journals don't have</summary>
        public bool IsMarking
        {
            get => isMarking;
            set
            {
                if (isMarking == value)
                    return;
                isMarking = value;
                OnPropertyChanged(nameof(IsMarking));
            }
        }

        public string MarkingText => SelectedRegion == GalacticRegions.Unknown
            ? Loc.Get("Tick what you have found, or choose a region first to say where")
            : Loc.Format($"Tick what you have found in {SelectedRegion.GetText()}");

        private void SetMarked(string species, string? variant, bool isMarked) => codexStore.SetMarked(species, variant, SelectedRegion, isMarked);

        /// <summary>Null until the checklist has loaded</summary>
        public ExoCodexVM? Codex { get; private set; }

        public IReadOnlyList<OrganicCheckListItemViewModel> Aleoida => GetGenus("$Codex_Ent_Aleoids_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Bacterium => GetGenus("$Codex_Ent_Bacterial_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Cactoida => GetGenus("$Codex_Ent_Cactoid_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Clypeus => GetGenus("$Codex_Ent_Clypeus_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Concha => GetGenus("$Codex_Ent_Conchas_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Electricae => GetGenus("$Codex_Ent_Electricae_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Fonticulua => GetGenus("$Codex_Ent_Fonticulus_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Frutexa => GetGenus("$Codex_Ent_Shrubs_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Fumerola => GetGenus("$Codex_Ent_Fumerolas_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Fungoida => GetGenus("$Codex_Ent_Fungoids_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Osseus => GetGenus("$Codex_Ent_Osseus_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Recepta => GetGenus("$Codex_Ent_Recepta_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Stratum => GetGenus("$Codex_Ent_Stratum_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Tubus => GetGenus("$Codex_Ent_Tubus_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Tussock => GetGenus("$Codex_Ent_Tussocks_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Radicoida => GetGenus("$Codex_Ent_Ingensradices_Genus_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> BrainTrees => GetGenus("$Codex_Ent_Brancae_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> SinuousTubers => GetGenus("$Codex_Ent_Tube_Name;");
        public IReadOnlyList<OrganicCheckListItemViewModel> Anemones => GetGenus("$Codex_Ent_Sphere_Name;");
        /// <summary>The Horizons ones with a single species each</summary>
        public List<OrganicCheckListItemViewModel> OtherHorizons { get; private set; } = [];
        public IReadOnlyList<OrganicCheckListItemViewModel> Other => GetGenus("Other");

        public string SelectedRegionText { get; private set; } = string.Empty;
        private string selectedRegionSpeciesCount = "0 / 0";
        public string SelectedRegionSpeciesCount
        {
            get => selectedRegionSpeciesCount;
            private set
            {
                if (selectedRegionSpeciesCount != value)
                {
                    selectedRegionSpeciesCount = value;
                    OnPropertyChanged(nameof(SelectedRegionSpeciesCount));
                }
            }
        }
        private string selectedRegionVariantCount = "0 / 0";
        public string SelectedRegionVariantCount
        {
            get => selectedRegionVariantCount;
            private set
            {
                if (selectedRegionVariantCount != value)
                {
                    selectedRegionVariantCount = value;
                    OnPropertyChanged(nameof(SelectedRegionVariantCount));
                }
            }
        }

        public Visibility OthersVisibility { get => Other.Count > 0 ? Visibility.Visible : Visibility.Collapsed; }

        private async Task SafeInitializeAsync()
        {
            try
            {
                while (true)
                {
                    //Its lists are cleared and filled again while the journals load
                    while (!codexStore.IsLive)
                        await Task.Delay(100, initCts.Token);

                    try
                    {
                        await InitializeFromCodexStoreAsync(initCts.Token);
                        return;
                    }
                    catch (InvalidOperationException) when (!codexStore.IsLive)
                    {
                        //The journals started loading again part way through
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected if disposed before initialization finished
            }
            catch (Exception ex)
            {
                LogManager.GetCurrentClassLogger().Error($"Checklist initialization failed: {ex}");
            }
        }

        public async Task InitializeFromCodexStoreAsync(CancellationToken ct)
        {
            var initialRegion = SelectedRegion;

            var (builtCache, builtCounts, speciesText, variantText) = await Task.Run(() =>
            {
                var cache = new Dictionary<string, IReadOnlyList<OrganicCheckListItemViewModel>>(
                    codexStore.OrganicScanItems.Count, StringComparer.Ordinal);
                var counts = new Dictionary<string, GenusStats>(
                    codexStore.OrganicScanItems.Count, StringComparer.Ordinal);

                int totalDiscoveredSpecies = 0;
                int totalAvailableSpecies = 0;
                int totalDiscoveredVariants = 0;
                int totalAvailableVariants = 0;

                foreach (var (genusKey, items) in codexStore.OrganicScanItems)
                {
                    ct.ThrowIfCancellationRequested();

                    var vmList = new List<OrganicCheckListItemViewModel>(items.Count);
                    int discoveredSpecies = 0;
                    int availableSpecies = 0;
                    int discoveredVariants = 0;
                    int totalVariants = 0;

                    foreach (var item in items)
                    {
                        var distinctVariants = item.Variants.Values
                            .SelectMany(v => v)
                            .DistinctBy(v => v.LocalName)
                            .OrderBy(v => v.LocalName, StringComparer.Ordinal)
                            .Select(v => new OrganicCheckListVariantViewModel(v, x => SetMarked(item.SpeciesCodex, v.VariantCodex, x)))
                            .ToList();

                        var vm = new OrganicCheckListItemViewModel(item, distinctVariants, x => SetMarked(item.SpeciesCodex, null, x));

                        // Compute initial region state while still on the background thread
                        vm.RefreshForRegion(initialRegion);

                        if (vm.IsAvailableInRegion)
                        {
                            availableSpecies++;
                            if (vm.State >= OrganicScanState.Marked)
                                discoveredSpecies++;

                            discoveredVariants += vm.VariantCount;
                            totalVariants += vm.TotalVariants;
                        }

                        vmList.Add(vm);
                    }

                    vmList.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));

                    cache[genusKey] = vmList;
                    counts[genusKey] = new GenusStats(discoveredSpecies, availableSpecies, discoveredVariants, totalVariants);

                    totalDiscoveredSpecies += discoveredSpecies;
                    totalAvailableSpecies += availableSpecies;
                    totalDiscoveredVariants += discoveredVariants;
                    totalAvailableVariants += totalVariants;
                }

                return (cache, counts, $"{totalDiscoveredSpecies} / {totalAvailableSpecies}", $"{totalDiscoveredVariants} / {totalAvailableVariants}");
            }, ct);

            genusCache.Clear();
            foreach (var kvp in builtCache)
                genusCache[kvp.Key] = kvp.Value;

            OtherHorizons =
            [
                .. GetGenus("$Codex_Ent_Vents_Name;"),
                .. GetGenus("$Codex_Ent_Cone_Name;"),
                .. GetGenus("$Codex_Ent_Ground_Struct_Ice_Name;"),
            ];

            genusCounts.Clear();
            foreach (var kvp in builtCounts)
                genusCounts[kvp.Key] = kvp.Value;

            SelectedRegionSpeciesCount = speciesText;
            SelectedRegionVariantCount = variantText;

            Codex = new(codexStore, settingsStore, createFinds());
            IsLive = true;

            OnPropertyChanged(string.Empty);

            codexStore.OnSpeciesUpdated.Subscribe(OnCodexSpeciesUpdated);
            codexStore.OnOrganicScanDetailsUpdated.Subscribe(CheckListDataStore_OnOrganicScanDetailsUpdated);
            SharedInstanceLive.Invoke(this, true);
        }

        private void RecalculateRegionTotals()
        {
            int totalDiscoveredSpecies = 0;
            int totalAvailableSpecies = 0;
            int totalDiscoveredVariants = 0;
            int totalAvailableVariants = 0;

            foreach (var stats in genusCounts.Values)
            {
                totalDiscoveredSpecies += stats.DiscoveredSpecies;
                totalAvailableSpecies += stats.AvailableSpecies;
                totalDiscoveredVariants += stats.DiscoveredVariants;
                totalAvailableVariants += stats.TotalVariants;
            }

            SelectedRegionSpeciesCount = $"{totalDiscoveredSpecies} / {totalAvailableSpecies}";
            SelectedRegionVariantCount = $"{totalDiscoveredVariants} / {totalAvailableVariants}";
        }

        private void OnCodexSpeciesUpdated(object? sender, (string genusCodex, GalacticRegions region) genusData)
        {
            // Whatever region it was in, as All shows every region and data can be sold in a different one
            UpdateSingleGenus(genusData.genusCodex, SelectedRegion);
            RecalculateRegionTotals();
            Codex?.Refresh();
        }

        private void CheckListDataStore_OnOrganicScanDetailsUpdated(object? sender, EventArgs e)
        {
            UpdateAllGenera(SelectedRegion);
            RecalculateRegionTotals();
            Codex?.Refresh();
        }

        private void UpdateAllGenera(GalacticRegions region)
        {
            foreach (var genusKey in genusCache.Keys)
            {
                UpdateSingleGenus(genusKey, region);
            }
        }

        private void UpdateSingleGenus(string genusCodex, GalacticRegions region)
        {
            if (!genusCache.TryGetValue(genusCodex, out var vmList))
                return;

            int discoveredSpecies = 0;
            int availableSpecies = 0;
            int discoveredVariants = 0;
            int totalVariants = 0;

            foreach (var vm in vmList)
            {
                vm.RefreshForRegion(region);

                if (vm.IsAvailableInRegion)
                {
                    availableSpecies++;
                    if (vm.State >= OrganicScanState.Marked)
                        discoveredSpecies++;

                    discoveredVariants += vm.VariantCount;
                    totalVariants += vm.TotalVariants;
                }
            }

            genusCounts[genusCodex] = new GenusStats(discoveredSpecies, availableSpecies, discoveredVariants, totalVariants);
        }

        public override string ToString()
        {
            return Loc.Get("Exobiology Checklist");
        }
    }
}
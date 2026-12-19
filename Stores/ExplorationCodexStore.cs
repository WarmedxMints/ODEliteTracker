using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Services.GalacticRegion;
using ODExobiology;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;

namespace ODEliteTracker.Stores
{
    public sealed class ExplorationCodexStore : LogProcessorBase
    {
        private readonly Dictionary<GalacticRegions, List<string>> codexEntries = [];
        private readonly Dictionary<GalacticRegions, List<string>> speciesEntries = [];
        //The day before odyssey release
        private readonly DateTime historicAge = new(2021, 05, 18);
        private GalacticRegions currentRegion;
        private bool inOperation;
        public readonly Dictionary<string, List<OrganicChecklistItem>> OrganicScanItems = [];
        private readonly IManageJournalEvents journalManager;
        private readonly SettingsStore settings;
        public ODEventHandler OnOrganicScanDetailsUpdated = new();
        public ODEventHandler<(string genus, GalacticRegions region)> OnSpeciesUpdated = new();

        public ExplorationCodexStore(IManageJournalEvents journalManager, SettingsStore settings)
        {
            this.journalManager = journalManager;
            this.settings = settings;
            ExoData.Initialise();
            this.journalManager.RegisterLogProcessor(this);
            BuildDictionary();
        }

        #region LogProcessor Implementation
        public override string StoreName => "Exploration";
        public override Dictionary<JournalTypeEnum, bool> EventsToParse
        {
            get => new()
            {
                { JournalTypeEnum.ScanOrganic, true },
                { JournalTypeEnum.SellOrganicData, true },
                { JournalTypeEnum.FSDJump, true },
                { JournalTypeEnum.CodexEntry, true },
                { JournalTypeEnum.Died, true },
                { JournalTypeEnum.GameModeChange, true },
            };
        }

        public override DateTime GetJournalAge(DateTime defaultAge)
        {
            return historicAge;
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (EventsToParse.ContainsKey(evt.EventType) == false)
                return;

            switch (evt.EventData)
            {
                case FSDJumpEvent.FSDJumpEventArgs fsdJump:
                    currentRegion = (GalacticRegions)RegionMap.FindRegion(fsdJump.StarPos.X, fsdJump.StarPos.Z).Id;
                    break;
                case CodexEntryEvent.CodexEntryEventArgs codex:
                    currentRegion = codex.Region;

                    if (codex.Category != "$Codex_Category_Biology;")
                        break;

                    if (string.IsNullOrEmpty(codex.Name))
                        break;

                    AddCodex(codex.Name);

                    var bioNames = ExoData.GetNames(codex.Name);

                    if (bioNames == null)
                        break;

                    if (OrganicScanItems.TryGetValue(bioNames.GenusCodex, out var items))
                    {
                        var item = items.FirstOrDefault(x => x.SpeciesCodex == bioNames.SpeciesCodex);

                        if (item is null)
                            return;

                        item.AddRegion(currentRegion, OrganicScanState.Discovered);

                        if (item.Variants.TryGetValue(currentRegion, out var variants))
                        {
                            var knownVariant = variants.FirstOrDefault(x => x.VariantCodex == codex.Name);

                            if (knownVariant == null)
                            {
                                knownVariant = new(codex.Name, codex.Name_Localised, currentRegion, OrganicScanState.Discovered);
                                variants.Add(knownVariant);
                            }

                            if (knownVariant.State < OrganicScanState.Discovered)
                                knownVariant.State = OrganicScanState.Discovered;

                            if (IsLive)
                                OnSpeciesUpdated?.Invoke(this, (bioNames.GenusCodex, currentRegion));
                        }
                    }
                    break;
                case ScanOrganicEvent.ScanOrganicEventArgs scanOrganic:
                    AddBioScan(scanOrganic);
                    if (string.IsNullOrEmpty(scanOrganic.Species) == false)
                        AddSpecies(scanOrganic.Species);
                    if (string.IsNullOrEmpty(scanOrganic.Variant) == false)
                        AddCodex(scanOrganic.Variant);
                    break;
                case SellOrganicDataEvent.SellOrganicDataEventArgs sellOrganic:
                    foreach (var organic in sellOrganic.BioData)
                    {
                        MarkBioSold(organic);
                    }
                    break;
                case GameModeChangeEvent.GameModeChangeEventArgs mode:
                    inOperation = string.Equals(mode.GameMode, "Operation", StringComparison.OrdinalIgnoreCase);
                    break;
                //Nothing is lost by dying in an operation
                case DiedEvent.DiedEventArgs when !inOperation:
                    MarkUnsoldLost();
                    break;
            }
        }

        public override void ClearData()
        {
            OrganicScanItems.Clear();
            speciesEntries.Clear();
            codexEntries.Clear();
            inOperation = false;
            BuildDictionary();
        }

        public override void Dispose()
        {
            this.journalManager.UnregisterLogProcessor(this);
        }
        #endregion

        private void BuildDictionary()
        {
            OrganicScanItems.Clear();

            var genus = ExoData.AllGenus;
            var regions = Enum.GetValues<GalacticRegions>();
            foreach (var item in genus)
            {
                var speciesToAdd = new List<OrganicChecklistItem>();

                foreach (var value in item.Species)
                {
                    var species = new OrganicChecklistItem(value.SpeciesCodex, value.SpeciesName);

                    foreach (var region in regions)
                    {
                        if (region is GalacticRegions.Unknown)
                        {
                            continue;
                        }

                        var available = value.Regions.Contains(region);
                        species.AddRegion(region, available ? OrganicScanState.None : OrganicScanState.Unavailable);

                        if (available == false)
                            continue;

                        foreach (var variant in value.Variants)
                        {
                            species.AddVariant(variant.Codex, variant.Colour.ToString(), region, OrganicScanState.None);
                        }
                    }
                    speciesToAdd.Add(species);
                }
                OrganicScanItems.TryAdd(item.Codex, speciesToAdd);
            }

            OrganicScanItems.TryAdd("Other", []);
        }

        private void AddBioScan(ScanOrganicEvent.ScanOrganicEventArgs scanOrganic)
        {
            if (string.IsNullOrEmpty(scanOrganic.Genus) || string.IsNullOrEmpty(scanOrganic.Species) || string.IsNullOrEmpty(scanOrganic.Variant))
                return;

            var state = scanOrganic.ScanType == OrganicScanStage.Analyse ? OrganicScanState.Analysed : OrganicScanState.Discovered;

            if (OrganicScanItems.TryGetValue(scanOrganic.Genus, out var items))
            {
                var item = items.FirstOrDefault(x => x.SpeciesCodex == scanOrganic.Species);

                if (item is null)
                    return;

                item.AddRegion(currentRegion, state);
                if (string.IsNullOrEmpty(scanOrganic.Variant) == false)
                {
                    var names = ExoData.GetNames(scanOrganic.Variant);

                    if (names is not null)
                    {
                        item.AddVariant(scanOrganic.Variant, names.Variant, currentRegion, state);
                    }
                    else
                    {
                        item.AddVariant(scanOrganic.Variant, scanOrganic.Variant_Localised, currentRegion, state);
                    }
                }

                if (IsLive)
                    OnSpeciesUpdated?.Invoke(this, (scanOrganic.Genus, currentRegion));

                return;
            }

            var other = OrganicScanItems["Other"];

            var known = other.FirstOrDefault(x => x.SpeciesCodex == scanOrganic.Species);

            if (known is null)
            {
                known = new(scanOrganic.Species, scanOrganic.Species_Localised);
                OrganicScanItems["Other"].Add(known);
                OrganicScanItems["Other"].Sort((x, y) => string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase));
            }

            known.AddRegion(currentRegion, state);
        }

        private void MarkBioSold(BioData data)
        {
            if (OrganicScanItems.TryGetValue(data.Genus, out var items))
            {
                var item = items.FirstOrDefault(x => x.SpeciesCodex == data.Species);

                if (item is null)
                    return;

                var analysedItem = item.Region.FirstOrDefault(x => x.Value == OrganicScanState.Analysed);

                if (analysedItem.Value == OrganicScanState.Analysed)
                {
                    item.Region[analysedItem.Key] = OrganicScanState.Sold;
                }

                foreach (var variants in item.Variants)
                {
                    foreach (var variant in variants.Value)
                    {
                        if (variant.VariantCodex == data.Variant && variant.State == OrganicScanState.Analysed)
                        {
                            variant.State = OrganicScanState.Sold;
                            if (IsLive)
                                OnSpeciesUpdated?.Invoke(this, (data.Genus, currentRegion));
                            return;
                        }
                    }
                }

                if (IsLive)
                    OnSpeciesUpdated?.Invoke(this, (data.Genus, currentRegion));
            }
        }

        private void MarkUnsoldLost()
        {
            foreach (var items in OrganicScanItems.Values)
            {
                if (items == null) continue;
                foreach (var item in items)
                {
                    foreach (var region in item.Region)
                    {
                        if (region.Value == OrganicScanState.Analysed)
                            item.Region[region.Key] = OrganicScanState.Discovered;
                    }

                    foreach (var variant in item.Variants)
                    {
                        foreach (var vari in variant.Value)
                        {
                            if (vari.State == OrganicScanState.Analysed)
                                vari.State = OrganicScanState.Discovered;
                        }
                    }
                }
            }

            if (IsLive)
                OnOrganicScanDetailsUpdated?.Invoke(this, EventArgs.Empty);
        }

        private void AddCodex(string codexValue)
        {
            if (codexEntries.TryGetValue(currentRegion, out List<string>? value))
            {
                var known = value.FirstOrDefault(x => x == codexValue);

                if (known == null)
                {
                    codexEntries[currentRegion].Add(codexValue);
                }
                return;
            }

            codexEntries.TryAdd(currentRegion, [codexValue]);
        }

        public bool IsNewCodex(string codexValue)
        {
            switch (settings.ExoViewSettings.CodexEntryHistory)
            {
                case CodexEntryHistory.Global:
                    var knownGlobal = codexEntries.Values.FirstOrDefault(x => x.Contains(codexValue));

                    if (knownGlobal == null)
                    {
                        return true;
                    }
                    return false;
                default:
                case CodexEntryHistory.Regional:
                    if (codexEntries.TryGetValue(currentRegion, out List<string>? value))
                    {
                        var known = value.FirstOrDefault(x => x == codexValue);

                        if (known == null)
                        {
                            return true;
                        }
                        return false;
                    }
                    return true;
            }
        }

        private void AddSpecies(string species)
        {
            if (speciesEntries.TryGetValue(currentRegion, out List<string>? value))
            {
                var known = value.FirstOrDefault(x => x == species);

                if (known == null)
                {
                    speciesEntries[currentRegion].Add(species);
                }
                return;
            }

            speciesEntries.TryAdd(currentRegion, [species]);
        }

        public bool IsNewSpecies(string codexValue)
        {
            switch (settings.ExoViewSettings.CodexEntryHistory)
            {
                case CodexEntryHistory.Global:
                    var knownGlobal = speciesEntries.Values.FirstOrDefault(x => x.Contains(codexValue));

                    if (knownGlobal == null)
                    {
                        return true;
                    }
                    return false;
                default:
                case CodexEntryHistory.Regional:
                    if (speciesEntries.TryGetValue(currentRegion, out List<string>? value))
                    {
                        var known = value.FirstOrDefault(x => x == codexValue);

                        if (known == null)
                        {
                            return true;
                        }
                        return false;
                    }
                    return true;
            }
        }
    }
}
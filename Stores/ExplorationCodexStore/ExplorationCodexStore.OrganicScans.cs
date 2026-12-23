using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODExobiology;

namespace ODEliteTracker.Stores
{
    public sealed partial class ExplorationCodexStore
    {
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
    }
}

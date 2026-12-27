using EliteJournalReader;
using ODEliteTracker.Database.DTOs;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using System.Collections.Immutable;

namespace ODEliteTracker.Stores
{
    //Finds the commander has ticked themselves, as the journals of them are missing
    public sealed partial class ExplorationCodexStore
    {
        private int commanderId;
        //Replaced and never changed, as the journals are read on another thread
        private ImmutableHashSet<(GalacticRegions Region, string Codex)> marks = [];

        private void LoadMarks(int currentCmdrId)
        {
            commanderId = currentCmdrId;
            marks = [.. databaseProvider.GetMarkedOrganics(currentCmdrId).Select(x => ((GalacticRegions)x.Region, x.Codex))];

            if (marks.IsEmpty)
                return;

            foreach (var item in OrganicScanItems.Values.SelectMany(x => x))
                ShowMarks(item);
        }

        /// <param name="variantCodex">Null for the species itself</param>
        /// <param name="region">Unknown to not say where, or when removing, for every region</param>
        public void SetMarked(string speciesCodex, string? variantCodex, GalacticRegions region, bool isMarked)
        {
            if (IsLive == false)
                return;

            var (genus, items) = OrganicScanItems.FirstOrDefault(x => x.Value.Exists(y => y.SpeciesCodex == speciesCodex));

            if (items is null)
                return;

            var item = items.First(x => x.SpeciesCodex == speciesCodex);
            var variants = item.Variants.Values.SelectMany(x => x).Select(x => x.VariantCodex).Distinct().ToList();
            var known = marks;

            if (isMarked)
            {
                HashSet<string> codexes = [speciesCodex];

                if (variantCodex is not null)
                    codexes.Add(variantCodex);
                else if (variants.Count == 1)
                    codexes.Add(variants[0]);

                marks = known.Union(codexes.Select(x => (region, x)));
            }
            else
            {
                HashSet<string> codexes = variantCodex is null ? [speciesCodex, .. variants] : [variantCodex];
                marks = known.Except(known.Where(x => codexes.Contains(x.Codex) && (region == GalacticRegions.Unknown || x.Region == region)));
            }

            try
            {
                databaseProvider.UpdateMarkedOrganics(ToDtos(marks.Except(known)), ToDtos(known.Except(marks)));
            }
            catch
            {
                marks = known;
                throw;
            }

            ClearMarks(item);
            ShowMarks(item);
            OnSpeciesUpdated?.Invoke(this, (genus, region));
        }

        private bool IsMarked(string codex) => settings.ExoViewSettings.CodexEntryHistory == CodexEntryHistory.Global
            ? marks.Any(x => x.Codex == codex)
            : marks.Contains((currentRegion, codex));

        private List<MarkedOrganicDTO> ToDtos(IEnumerable<(GalacticRegions Region, string Codex)> items) =>
            [.. items.Select(x => new MarkedOrganicDTO { CommanderID = commanderId, Region = (int)x.Region, Codex = x.Codex })];

        /// <summary>Anything already found in the journals stays as it is</summary>
        private void ShowMarks(OrganicChecklistItem item)
        {
            foreach (var (region, codex) in marks)
            {
                if (codex == item.SpeciesCodex && item.Region.TryGetValue(region, out var state) && state < OrganicScanState.Marked)
                    item.Region[region] = OrganicScanState.Marked;

                if (item.Variants.TryGetValue(region, out var variants)
                    && variants.Find(x => x.VariantCodex == codex) is { State: < OrganicScanState.Marked } variant)
                    variant.State = OrganicScanState.Marked;
            }
        }

        private static void ClearMarks(OrganicChecklistItem item)
        {
            foreach (var region in item.Region.Where(x => x.Value == OrganicScanState.Marked).Select(x => x.Key).ToList())
                item.Region[region] = OrganicScanState.None;

            foreach (var variant in item.Variants.Values.SelectMany(x => x).Where(x => x.State == OrganicScanState.Marked))
                variant.State = OrganicScanState.None;
        }
    }
}

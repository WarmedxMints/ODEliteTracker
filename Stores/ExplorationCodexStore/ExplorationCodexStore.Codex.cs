using ODEliteTracker.Models;

namespace ODEliteTracker.Stores
{
    public sealed partial class ExplorationCodexStore
    {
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
            if (IsMarked(codexValue))
                return false;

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
            if (IsMarked(codexValue))
                return false;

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

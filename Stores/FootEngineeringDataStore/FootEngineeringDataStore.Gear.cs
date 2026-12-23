using EliteJournalReader;
using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Stores
{
    public sealed partial class FootEngineeringDataStore
    {
        private static int? GetGrade(string? grade) => int.TryParse(grade, out var parsed) ? parsed : null;

        /// <param name="grade">Null to use the one in the name, or the last one known.</param>
        /// <param name="modifications">Null if the event doesn't list them.</param>
        private void SetGear(long id, string? fdevName, int? grade, IReadOnlyList<string>? modifications)
        {
            //Leaves out the flight suit, which can't be upgraded
            if (FootEngineering.GetGear(fdevName) is not { } known)
                return;

            var previous = gear.GetValueOrDefault(id);
            gear[id] = new(id, known.FDEVName, grade ?? FootEngineering.SplitClass(fdevName).Grade ?? previous?.Grade ?? 1, modifications ?? previous?.Modifications ?? []);
        }

        private void SetLoadout(long id, string? name, long suitId, string? suitName, IReadOnlyList<string>? suitMods, IReadOnlyList<SuitModule>? modules)
        {
            SetGear(suitId, suitName, null, suitMods);

            foreach (var module in modules ?? [])
                SetGear(module.SuitModuleID, module.ModuleName, GetGrade(module.Class), module.WeaponMods);

            //Nothing in the flight suit can be engineered
            if (gear.ContainsKey(suitId))
                loadouts[id] = new(id, name ?? string.Empty, suitId, [suitId, .. (modules ?? []).Select(x => x.SuitModuleID)]);
        }

        private void SetCurrentLoadout(long id)
        {
            CurrentLoadoutId = loadouts.ContainsKey(id) ? id : null;
            OnGearUpdated();
        }

        private void OnGearUpdated()
        {
            if (IsLive)
                GearUpdated.Invoke(this, EventArgs.Empty);
        }
    }
}

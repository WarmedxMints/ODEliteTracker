using ODEliteTracker.Models.BGS;
using ODEliteTracker.Models.Galaxy;

namespace ODEliteTracker.Stores
{
    public sealed partial class BGSDataStore
    {
        private void TryAddSystem(BGSStarSystem system, DateTime eventTime)
        {
            if (systems.TryGetValue(system.Address, out var bgsSystem))
            {
                bgsSystem.AddTickData(system, eventTime);
                currentSystem = bgsSystem;
                UpdateSystemIfLive(currentSystem);
                return;
            }

            if (systems.TryAdd(system.Address, system))
            {
                currentSystem = system;
                if (IsLive)
                {
                    SystemAdded?.Invoke(this, system);
                }
            }
        }

        private void UpdateSystemIfLive(BGSStarSystem system)
        {
            if (IsLive)
            {
                SystemUpdated?.Invoke(this, system);
            }
        }

        private void UpdateStationIfLive(Station? currentStation)
        {
            if (IsLive)
            {
                CurrentStationUpdated?.Invoke(this, currentStation);
            }
        }

        private void CheckCurrentSystemVisited()
        {
            if (CurrentSystem == null)
                return;

            var tick = tickContainer.GetTick(DateTime.UtcNow);

            if (tick == null)
                return;

            var hasData = CurrentSystem.GetBGSTickSystem(tick);

            if (hasData)
                return;

            CurrentSystem.TickData.LastOrDefault()?.VisitedTimes.Add(DateTime.UtcNow);
            SystemUpdated?.Invoke(this, CurrentSystem);
            return;
        }

        internal void AddIgnoredSystem(ulong address, string name, bool add)
        {
            var known = bGSIgnoredSystems.FirstOrDefault(x => x.Address == address);
            if (add)
            {
                if (known != null)
                    return;

                bGSIgnoredSystems.Add(new(address, name));
                return;
            }

            if (known != null)
            {
                bGSIgnoredSystems.Remove(known);
            }
        }
    }
}

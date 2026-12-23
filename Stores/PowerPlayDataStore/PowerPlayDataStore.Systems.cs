using ODEliteTracker.Models.PowerPlay;

namespace ODEliteTracker.Stores
{
    public sealed partial class PowerPlayDataStore
    {
        private void UpdateSystemIfLive(PowerPlaySystem system)
        {
            if (IsLive)
                SystemUpdated?.Invoke(this, system);
        }

        private void Add_UpdateSystem(PowerPlaySystem newSystem, DateTime cycle)
        {
            currentSystemAddress = newSystem.Address;
            if (systems.TryGetValue(newSystem.Address, out var nSystem))
            {
                nSystem.Add_UpdateCycle(cycle, newSystem);
                if (IsLive)
                    SystemCycleUpdated?.Invoke(this, newSystem);
                return;
            }
            if (systems.TryAdd(newSystem.Address, newSystem))
            {
                if (IsLive)
                    SystemAdded?.Invoke(this, newSystem);
                return;
            }
        }
    }
}

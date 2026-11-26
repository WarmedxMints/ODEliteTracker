using ODEliteTracker.Models.PowerPlay;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.PowerPlay
{
    public sealed class PowerPlaySystemVM : ODObservableObject
    {
        private readonly PowerPlaySystem system;


        public PowerPlaySystemVM(PowerPlaySystem system, PowerPlayCycleDataVM data)
        {
            this.system = system;
            Data = data;
            //foreach (var kvp in system.CycleData)
            //{
            //    _ = Data.TryAdd(kvp.Key, new(kvp.Value));
            //}
        }
        public ulong Address => system.Address;
        public string NonUpperName => system.Name;
        public string Name => system.Name.ToUpper();
        public string Power => system.ControllingPower ?? string.Empty;
        public PowerPlayCycleDataVM Data { get; set; }
        public string? ControllingPower => system.ControllingPower;
        public string PowerState => system.PowerState.ToString();
        public string? ControllingFaction => system.ControllingFaction;
        public string? SystemAllegiance => system.SystemAllegiance;
        public string MeritsEarnedString => $"{Data.MeritsEarnedValue:N0}"; 
        public bool MeritsEarned(DateTime cycle)
        {
            return Data.MeritsEarnedValue > 0;
        }
    }
}

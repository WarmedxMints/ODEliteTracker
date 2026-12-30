using ODMVVM.Helpers.Mining;

namespace ODEliteTracker.Models.Settings
{
    /// <summary>What mining is for, which decides where to mine and sell.</summary>
    public enum MiningGoal
    {
        /// <summary>Powerplay doesn't matter.</summary>
        None,
        /// <summary>Mine and sell in a system of the commander's power.</summary>
        Reinforce,
        /// <summary>Mine and sell in a system of another power.</summary>
        Undermine,
        /// <summary>Mine in a fortified system or stronghold of the commander's power, and sell in an unoccupied one in range.</summary>
        Acquire
    }

    public enum HotspotSort
    {
        Distance,
        Price,
        Hotspots,
        /// <summary>To the ring and then to where it is sold.</summary>
        Trip
    }

    public sealed class MiningViewSettings
    {
        public int SelectedTab { get; set; }
        /// <summary>The symbol of what to find hotspots of.</summary>
        public string Mineral { get; set; } = "platinum";
        public MiningMethods Method { get; set; } = MiningMethods.Laser;
        /// <summary>Null for the best ones for the mineral and method.</summary>
        public List<RingKind>? Rings { get; set; }
        /// <summary>The worst reserve to list, from 1 for pristine to 5 for depleted. 0 for any, even if it isn't known.</summary>
        public int Reserve { get; set; }
        /// <summary>In light seconds. 0 for any.</summary>
        public int MaxArrival { get; set; }
        public int MinHotspots { get; set; } = 1;
        public MiningGoal Goal { get; set; }
        /// <summary>Null for the one that the commander is pledged to.</summary>
        public string? Power { get; set; }
        /// <summary>The power to undermine. Null for any other.</summary>
        public string? Target { get; set; }
        /// <summary>How far to go from the ring for a better price, in light years. 0 for only its own system. A Powerplay goal decides it instead.</summary>
        public int SellWithin { get; set; } = 100;
        public int MinDemand { get; set; } = 100;
        public bool LargePadOnly { get; set; }
        /// <summary>Selling to a fleet carrier is for credits only, so this is ignored with a Powerplay goal.</summary>
        public bool IncludeCarriers { get; set; }
        /// <summary>For a Powerplay goal, leave out those with nowhere to sell it.</summary>
        public bool HideUnsellable { get; set; } = true;
        public HotspotSort Sort { get; set; }
    }
}

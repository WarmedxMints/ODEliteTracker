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

    /// <summary>The rigs that are out, so they are still marked if the app is restarted.</summary>
    /// <param name="Rhinos">The ID of each Rhino that is out, whose rigs are 1 to 6, 7 to 12 and so on. Null if it is gone.</param>
    /// <param name="Driven">The one being driven, or last driven.</param>
    /// <param name="Locations">The mining location each Rhino is at.</param>
    /// <param name="RigLocations">The mining location each rig is at, by its number.</param>
    /// <param name="Commander">The ID of whose they are. Null if saved before it was kept.</param>
    public sealed record RigsLeftOut(string Body, int Location, DateTime Time, List<Rig> Rigs, List<long?>? Rhinos = null, long? Driven = null, Dictionary<long, int>? Locations = null, Dictionary<int, int>? RigLocations = null, int? Commander = null);

    /// <summary>The number of a mining location. The game only gives it while it is targeted from the ship, or when landing there.</summary>
    public sealed record MiningLocationSeen(string Body, int Number, DateTime Time);

    /// <summary>Where the ship dropped the Rhino, or where the commander said to.</summary>
    /// <param name="IsByHand">So dropping another nearby doesn't move it.</param>
    public sealed record RhinoLanding(string Body, double Latitude, double Longitude, bool IsByHand, DateTime Time, int Commander);

    public sealed class MiningViewSettings
    {
        public RhinoLanding? Landing { get; set; }
        public MiningLocationSeen? LastLocation { get; set; }
        public RigsLeftOut? RigsOut { get; set; }
        public int SelectedTab { get; set; }
        /// <summary>How to use the Rhino radar, which is open until the commander folds it.</summary>
        public bool HideRigHelp { get; set; }
        /// <summary>For when the Rhino gets too far from a rig. The card for it is one of the <see cref="NotificationOptions"/>.</summary>
        public bool PlayFarRigSound { get; set; }
        /// <summary>Null for the system's beep.</summary>
        public string? FarRigSound { get; set; }
        public float FarRigVolume { get; set; } = 1f;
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

using Newtonsoft.Json;
using ODMVVM.Helpers.Engineering;
using System.Windows;

namespace ODEliteTracker.Models.Settings
{
    /// <summary>What to list on the foot materials tab. Everything if there are none.</summary>
    [Flags]
    public enum FootMaterialFilter
    {
        None = 0,
        /// <summary>Narrows down the others.</summary>
        InStock = 1,
        Blueprints = 2,
        Unlocks = 4,
        Powerplay = 8,
        Other = 16
    }

    /// <summary>The lines of figures in the ship editor.</summary>
    [Flags]
    public enum ShipStatLines
    {
        None = 0,
        Jump = 1,
        Speed = 2,
        Handling = 4,
        Weapons = 8,
        Shields = 16,
        Armour = 32,
        Ship = 64
    }

    /// <summary>When to show the rows for choosing a ship in the ship editor.</summary>
    public enum ShipControlsMode
    {
        Shown,
        Hidden,
        /// <summary>Only while the mouse is on the ship's name or on the rows.</summary>
        AutoHide
    }

    /// <summary>What order to list the engineers in.</summary>
    public enum EngineerSort
    {
        Rank,
        Name,
        Distance
    }

    /// <summary>What to list on the tech brokers tab.</summary>
    public enum BrokerFilter
    {
        Everything,
        Unlocks,
        Purchases
    }

    /// <summary>What to look for on the Guardian sites tab.</summary>
    public enum GuardianSiteFilter
    {
        ModuleBlueprints,
        WeaponBlueprints,
        VesselBlueprints,
        AncientKeys,
        Parts,
        PatternData
    }

    public sealed class EngineerListSettings
    {
        public EngineerSort Sort { get; set; }
        /// <summary>Lowest rank, last name or furthest away first.</summary>
        public bool Reversed { get; set; }
    }

    public sealed class EngineeringViewSettings
    {
        public GridSize GridSize { get; set; } = GetDefaultGridSize();
        [JsonProperty("TabIndex")]
        public int SelectedTab { get; set; }
        //Where it was saved before the tech brokers and Guardian sites tabs were added after the first five. Only ever read
        [JsonProperty("Tab")]
        private int TabBeforeBrokers { set => SelectedTab = value > 4 ? value + 2 : value; }
        //And before the modifications tab was added after the first two
        [JsonProperty("SelectedTab")]
        private int TabBeforeModifications { set => TabBeforeBrokers = value > 1 ? value + 1 : value; }
        public FootMaterialFilter FootMaterialFilter { get; set; }
        /// <summary>Whether importing a ship or build also lists the modules that have no engineering.</summary>
        public bool ImportUnmodified { get; set; }
        /// <summary>Whether Windows opens build links with this app. Null until the user has chosen.</summary>
        public bool? OpenBuildLinks { get; set; }
        public EngineerListSettings EngineerList { get; set; } = new();
        public EngineerListSettings FootEngineerList { get; set; } = new();
        public BrokerFilter BrokerFilter { get; set; }
        public bool HideUnlockedBrokerItems { get; set; }
        public GuardianSiteFilter GuardianSiteFilter { get; set; }
        /// <summary>Those left off the maps.</summary>
        public HashSet<GuardianMarker> HiddenGuardianMarkers { get; set; } = [];
        public bool HideDoneModules { get; set; }
        public bool HideReadyMaterials { get; set; }
        public bool HideDoneFootGear { get; set; }
        public bool HideReadyFootMaterials { get; set; }
        public ShipControlsMode ShipControls { get; set; }
        public bool HideShipStats { get; set; }
        public ShipStatLines ShipStatLines { get; set; } = DefaultShipStatLines;

        public const ShipStatLines DefaultShipStatLines = ShipStatLines.Jump | ShipStatLines.Speed | ShipStatLines.Shields;

        public static GridSize GetDefaultGridSize() => new()
        {
            GridLengths =
            [
                //Wishlist - 0
                new(1, GridUnitType.Star),
                //Materials - 1
                new(1, GridUnitType.Star),
            ]
        };
    }
}

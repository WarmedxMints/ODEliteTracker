using System.Text.RegularExpressions;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>In the order they are shown.</summary>
    public enum ShipSlotGroup
    {
        Hardpoints,
        Utility,
        Core,
        Military,
        Optional
    }

    /// <summary>A place for a module on a ship, worked out from its journal name.</summary>
    /// <param name="Order">Within its group.</param>
    public sealed partial record ShipSlot(ShipSlotGroup Group, string Name, int Order)
    {
        private static readonly (string Slot, string Name)[] core =
        [
            ("Armour", "Armour"),
            ("PowerPlant", "Power plant"),
            ("MainEngines", "Thrusters"),
            ("FrameShiftDrive", "FSD"),
            ("LifeSupport", "Life support"),
            ("PowerDistributor", "Distributor"),
            ("Radar", "Sensors"),
            ("FuelTank", "Fuel tank"),
            ("CargoHatch", "Cargo hatch"),
        ];

        private static readonly string[] sizes = ["Huge", "Large", "Medium", "Small"];

        [GeneratedRegex(@"^(Huge|Large|Medium|Small|Tiny)(Mining)?Hardpoint(\d+)$", RegexOptions.IgnoreCase)]
        private static partial Regex Hardpoint();

        [GeneratedRegex(@"^Slot(\d+)_Size(\d)$", RegexOptions.IgnoreCase)]
        private static partial Regex Optional();

        //Slots that only take some modules. Their names don't have a size
        [GeneratedRegex(@"^(Military|Cargo|Passenger|LimpetController|FighterBay)(\d+)$", RegexOptions.IgnoreCase)]
        private static partial Regex Restricted();

        /// <returns>Null for anything that isn't a module slot, such as paint jobs and the cockpit.</returns>
        public static ShipSlot? Parse(string slot)
        {
            var index = Array.FindIndex(core, x => x.Slot.Equals(slot, StringComparison.OrdinalIgnoreCase));

            if (index >= 0)
                return new(ShipSlotGroup.Core, core[index].Name, index);

            //Outfitting has it last
            if (slot.Equals("PlanetaryApproachSuite", StringComparison.OrdinalIgnoreCase))
                return new(ShipSlotGroup.Optional, "Approach suite", 1000);

            if (Hardpoint().Match(slot) is { Success: true } hardpoint)
            {
                var number = int.Parse(hardpoint.Groups[3].Value);
                var size = Array.FindIndex(sizes, x => x.Equals(hardpoint.Groups[1].Value, StringComparison.OrdinalIgnoreCase));

                return size < 0 ? new(ShipSlotGroup.Utility, $"Utility {number}", number)
                    : new(ShipSlotGroup.Hardpoints, $"{sizes[size]}{(hardpoint.Groups[2].Success ? " mining" : string.Empty)} {number}", size * 100 + number);
            }

            if (Optional().Match(slot) is { Success: true } optional)
                return new(ShipSlotGroup.Optional, $"Size {optional.Groups[2].Value}", int.Parse(optional.Groups[1].Value));

            if (Restricted().Match(slot) is { Success: true } restricted)
            {
                var number = int.Parse(restricted.Groups[2].Value);

                return restricted.Groups[1].Value.ToLowerInvariant() switch
                {
                    "military" => new(ShipSlotGroup.Military, $"Military {number}", number),
                    "cargo" => new(ShipSlotGroup.Optional, $"Cargo {number}", 100 + number),
                    "passenger" => new(ShipSlotGroup.Optional, $"Cabin {number}", 200 + number),
                    "limpetcontroller" => new(ShipSlotGroup.Optional, $"Limpets {number}", 300 + number),
                    _ => new(ShipSlotGroup.Optional, $"Hangar {number}", 400 + number)
                };
            }

            return null;
        }
    }
}

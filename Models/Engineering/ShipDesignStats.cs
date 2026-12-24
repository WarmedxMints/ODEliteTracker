using ODEliteTracker.Localisation;
using ODMVVM.Helpers.ShipModules;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>Whether something in the ship editor has power.</summary>
    public enum PowerState
    {
        /// <summary>It is switched off, or doesn't use power at the moment.</summary>
        None,
        NotEnough,
        Running,
        /// <summary>It keeps running even if the power plant has no health left.</summary>
        Protected
    }

    /// <summary>What a ship in the editor can do. Masses are in tonnes, distances in light years, power in megawatts and times in seconds.</summary>
    /// <param name="UnladenMass">With no fuel or cargo.</param>
    /// <param name="MaxJump">With no cargo, and only the fuel for one jump.</param>
    /// <param name="UnladenJump">With no cargo, and a full tank.</param>
    /// <param name="LadenJump">With full cargo and a full tank.</param>
    /// <param name="UnladenRange">On one tank, with no cargo.</param>
    /// <param name="LadenRange">On one tank, with full cargo.</param>
    /// <param name="PowerRetracted">What each priority uses with the hardpoints retracted, starting with 1.</param>
    /// <param name="PowerDeployed">What each priority uses with the hardpoints deployed, starting with 1.</param>
    /// <param name="Shields">Without the damage that pips stop.</param>
    /// <param name="ShieldReduction">Percent of the damage that pips to systems stop, on top of the resistances.</param>
    /// <param name="ShieldRebuild">For broken shields to come back, at half strength. Null if they never would.</param>
    /// <param name="ShieldRecharge">From half to full strength. Null if they never would.</param>
    /// <param name="ShieldCells">Megajoules that every shield cell adds in all.</param>
    /// <param name="Weapons">Null if it has none.</param>
    /// <param name="ModuleProtection">Percent of the damage to other modules that reinforcements take instead.</param>
    /// <param name="ModuleArmour">The integrity of those reinforcements.</param>
    /// <param name="Cost">The full price in credits. Modules that aren't sold for credits add nothing.</param>
    public sealed record ShipDesignStats(double UnladenMass, double LadenMass, double Cargo, double Fuel,
                                         double MaxJump, double UnladenJump, double LadenJump, double UnladenRange, double LadenRange,
                                         double PowerOutput, IReadOnlyList<double> PowerRetracted, IReadOnlyList<double> PowerDeployed,
                                         ShipSpeed Speed, ShipDefence Shields, double ShieldReduction, double? ShieldRebuild, double? ShieldRecharge, double ShieldCells,
                                         ShipDefence Armour, double ModuleProtection, double ModuleArmour, ShipWeapons? Weapons, ShipHeat Heat, long Cost)
    {
        /// <summary>How much of its output a power plant still supplies with no health left.</summary>
        public const double BrokenPlant = 0.5;
        /// <summary>And what that briefly drops to when it malfunctions.</summary>
        public const double MalfunctioningPlant = 0.4;

        /// <summary>How many power priorities there are.</summary>
        public const int Priorities = 5;

        //Without a stabiliser
        private const int MaxExperimentalWeapons = 4;
        private const string ExperimentalWeapons = "experimental weapons";

        /// <param name="pips">Null for 4 to everything, the same as outfitting.</param>
        /// <returns>Null if the ship is newer than our data.</returns>
        public static ShipDesignStats? Calculate(string ship, IReadOnlyList<ShipDesignModule> modules, ShipPips? pips = null)
        {
            pips ??= ShipPips.Full;

            if (ShipHulls.Get(ship) is not { } hull)
                return null;

            var fitted = modules.Select(x => (Module: x, Info: ShipModuleCatalog.Get(x.Item)!)).Where(x => x.Info != null).ToList();

            var unladen = hull.Mass + modules.Sum(x => x.GetStat(ShipModuleStat.Mass));
            var cargo = modules.Sum(x => x.GetStat(ShipModuleStat.Cargo));
            var fuel = fitted.Sum(x => x.Info.FuelCapacity);
            var drive = new Drive(fitted.Find(x => x.Info.Type == ShipModuleType.FrameShiftDrive).Module,
                                  //A booster that is switched off adds nothing
                                  fitted.Where(x => x.Module.IsOn).Sum(x => x.Info.JumpBonus));
            var full = unladen + fuel + hull.ReserveFuel;

            var powered = fitted.Where(x => x.Module.IsOn).ToList();
            var shields = ShipDefence.GetShields(hull, powered);
            var (rebuild, recharge) = ShipDefence.GetShieldTimes(shields.Strength, powered, pips.Systems);
            var protectors = powered.Where(x => x.Info.GetStat(ShipModuleStat.ModuleProtection) > 0).Select(x => x.Module).ToList();

            var (retracted, deployed) = (GetPower(powered.Where(x => !IsRetracted(x.Info)).Select(x => x.Module)), GetPower(powered.Select(x => x.Module)));
            var weapons = ShipWeapons.Calculate(powered, pips.Weapons);

            return new(unladen, full + cargo, cargo, fuel,
                       drive.GetJump(unladen + Math.Min(drive.MaxFuel, fuel), fuel),
                       drive.GetJump(full, fuel),
                       drive.GetJump(full + cargo, fuel),
                       drive.GetRange(full, fuel),
                       drive.GetRange(full + cargo, fuel),
                       powered.Sum(x => x.Module.GetStat(ShipModuleStat.Output)),
                       retracted,
                       deployed,
                       ShipSpeed.Calculate(hull, powered, unladen + fuel, cargo, pips.Engines),
                       shields, pips.ShieldReduction, rebuild, recharge,
                       powered.Where(x => x.Info.ShieldCells > 0).Sum(x => x.Info.ShieldCells * x.Module.GetStat(ShipModuleStat.ShieldCellRate) * x.Module.GetStat(ShipModuleStat.ShieldCellTime)),
                       ShipDefence.GetArmour(hull, powered),
                       100 - 100 * protectors.Aggregate(1d, (x, module) => x * (1 - module.GetStat(ShipModuleStat.ModuleProtection) / 100)),
                       protectors.Sum(x => x.GetStat(ShipModuleStat.Integrity)),
                       weapons,
                       ShipHeat.Calculate(hull, powered, retracted.Sum(), deployed.Sum(), weapons),
                       hull.Cost + fitted.Where(x => !IsReadyMade(x.Module)).Sum(x => x.Info.Cost));
        }

        /// <summary>Whether a module is running with the hardpoints retracted or deployed.</summary>
        public PowerState GetPowerState(ShipDesignModule module, bool isDeployed)
        {
            if (!module.IsOn || module.GetStat(ShipModuleStat.Power) <= 0 || !isDeployed && ShipModuleCatalog.Get(module.Item) is { } info && IsRetracted(info))
                return PowerState.None;

            return GetPowerState((isDeployed ? PowerDeployed : PowerRetracted).Take(module.Priority).Sum(), PowerOutput);
        }

        private static double[] GetPower(IEnumerable<ShipDesignModule> modules)
        {
            var power = new double[Priorities];

            foreach (var module in modules)
                power[module.Priority - 1] += module.GetStat(ShipModuleStat.Power);

            return power;
        }

        /// <summary>A priority only has power if there is enough for it and all of those before it.</summary>
        /// <param name="used">By it and all of those before it.</param>
        public static PowerState GetPowerState(double used, double output) =>
            used > output + 0.0001 ? PowerState.NotEnough
            : used > output * BrokenPlant + 0.0001 ? PowerState.Running
            : PowerState.Protected;

        /// <summary>What the game wouldn't allow, or that would stop the ship from working.</summary>
        public static IEnumerable<string> GetProblems(string ship, IReadOnlyList<ShipDesignModule> modules)
        {
            var hull = ShipHulls.Get(ship);
            var fitted = modules.Select(x => ShipModuleCatalog.Get(x.Item)).OfType<ShipModuleInfo>().ToList();

            if (hull == null)
                yield return Loc.Get("There is no data for this ship yet, so its empty slots and stats can't be shown.");

            foreach (var slot in modules.Where(x => x.IsEmpty && hull?.Slots.Any(y => y.IsCore && y.Name == x.Slot) == true))
                yield return Loc.Format($"It needs something in the {ShipSlot.Parse(slot.Slot)!.Name.ToLower()} slot.");

            foreach (var unknown in modules.Where(x => !x.IsEmpty && ShipModuleCatalog.Get(x.Item) == null).Select(x => x.Item).Distinct())
                yield return Loc.Format($"There is no data for {unknown} yet, so it isn't in the stats.");

            foreach (var problem in hull == null ? [] : GetMassProblems(hull, modules))
                yield return problem;

            foreach (var group in fitted.Where(x => x.Limit != null).GroupBy(x => x.Limit!))
            {
                if (group.Key == ExperimentalWeapons)
                {
                    var allowed = MaxExperimentalWeapons + fitted.Sum(x => x.ExtraWeapons);

                    if (group.Count() > allowed)
                        yield return Loc.Format($"Only {allowed} experimental weapons can be fitted, and it has {group.Count()}.");
                }
                else if (group.Count() > 1)
                {
                    yield return Loc.Format($"Only one {group.Key} can be fitted, and it has {group.Count()}.");
                }
            }
        }

        private static IEnumerable<string> GetMassProblems(ShipHull hull, IReadOnlyList<ShipDesignModule> modules)
        {
            var fitted = modules.Select(x => (Module: x, Info: ShipModuleCatalog.Get(x.Item)!)).Where(x => x.Info != null).ToList();
            var mass = hull.Mass + modules.Sum(x => x.GetStat(ShipModuleStat.Mass)) + fitted.Sum(x => x.Info.FuelCapacity);
            var laden = mass + modules.Sum(x => x.GetStat(ShipModuleStat.Cargo));

            if (fitted.Find(x => x.Info.Type == ShipModuleType.Thrusters) is { Module: not null } thrusters && ShipDefence.GetMaxMass(thrusters) is var most && laden > most)
                yield return mass > most
                    ? Loc.Format($"It is too heavy for its thrusters. They can move {most:N0} t, and it is {mass:N0} t.")
                    : Loc.Format($"It is too heavy for its thrusters with full cargo. They can move {most:N0} t, and it is {laden:N0} t.");

            if (ShipDefence.GetGenerator(fitted) is { Module: not null } shields && ShipDefence.GetMaxMass(shields) is var largest && hull.Mass > largest)
                yield return Loc.Format($"Its shield generator is too small. It works with hulls up to {largest:N0} t, and this one is {hull.Mass:N0} t.");

            if (fitted.Find(x => x.Info.Type == ShipModuleType.PowerDistributor).Module is { } distributor && distributor.GetStat(ShipModuleStat.EnginesCapacity) < hull.BoostEnergy)
                yield return Loc.Get("Its power distributor is too small to boost.");
        }

        //Uses no power until the hardpoints are deployed
        private static bool IsRetracted(ShipModuleInfo info) =>
            info.Type is ShipModuleType.Weapon or ShipModuleType.MiningTool || info.Type == ShipModuleType.Utility && !info.IsPassive;

        private static bool IsReadyMade(ShipDesignModule module) =>
            module.Lock == ModuleLock.PreEngineered || ReadyMadeModules.Find(module.Item, module.Original.Blueprint) is { IsMerc: true };

        private readonly struct Drive(ShipDesignModule? module, double bonus)
        {
            private readonly ShipModuleInfo? info = ShipModuleCatalog.Get(module?.Item);
            private readonly double optimalMass = module?.GetStat(ShipModuleStat.OptimalMass) ?? 0;

            public double MaxFuel { get; } = module?.GetStat(ShipModuleStat.MaxFuel) ?? 0;

            /// <param name="mass">Including the fuel.</param>
            public double GetJump(double mass, double fuel)
            {
                if (info == null || MaxFuel <= 0 || mass <= 0)
                    return 0;

                var longest = GetDistance(MaxFuel, mass);

                //A booster adds less to a jump that uses less fuel
                return fuel >= MaxFuel ? longest + bonus : GetDistance(fuel, mass) * (longest + bonus) / longest;
            }

            /// <summary>How far one tank goes, with the longest jump each time.</summary>
            public double GetRange(double mass, double fuel)
            {
                var range = 0d;

                while (fuel > 0.001 && MaxFuel > 0 && info != null)
                {
                    var used = Math.Min(fuel, MaxFuel);
                    range += GetJump(mass, fuel);
                    mass -= used;
                    fuel -= used;
                }

                return range;
            }

            private double GetDistance(double fuel, double mass) => Math.Pow(fuel / info!.FuelMultiplier, 1 / info.FuelPower) * optimalMass / mass;
        }
    }
}

using ODMVVM.Helpers.ShipModules;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>How fast a ship goes, in metres per second. Pips make no difference to its boost, only to how often it can.</summary>
    /// <param name="TopSpeed">With 4 pips, a full tank and no cargo, as outfitting lists it.</param>
    /// <param name="Speed">With a full tank and no cargo.</param>
    /// <param name="LadenSpeed">With a full tank and full cargo.</param>
    /// <param name="TopPitch">With 4 pips, as outfitting lists it. Turning is in degrees per second, with a full tank and no cargo.</param>
    /// <param name="BoostInterval">Seconds between boosts. Null if it can't keep boosting.</param>
    public sealed record ShipSpeed(double TopSpeed, double Speed, double Boost, double LadenSpeed, double LadenBoost,
                                   double TopPitch, double Pitch, double Roll, double Yaw, double? BoostInterval)
    {
        internal static ShipSpeed Calculate(ShipHull hull, IReadOnlyList<(ShipDesignModule Module, ShipModuleInfo Info)> running, double mass, double cargo, double pips)
        {
            var curve = ShipDefence.GetCurve(running.FirstOrDefault(x => x.Info.Type == ShipModuleType.Thrusters), x => x.SpeedCurve);
            var (unladen, laden) = (curve?.GetMultiplier(mass) ?? 0, curve?.GetMultiplier(mass + cargo) ?? 0);

            var distributor = running.FirstOrDefault(x => x.Info.Type == ShipModuleType.PowerDistributor).Module;
            var recharge = (distributor?.GetStat(ShipModuleStat.EnginesRecharge) ?? 0) * ShipPips.GetRecharge(pips);
            var canBoost = unladen > 0 && recharge > 0 && distributor!.GetStat(ShipModuleStat.EnginesCapacity) >= hull.BoostEnergy;

            var throttle = (hull.SlowestSpeed + (100 - hull.SlowestSpeed) * pips / ShipPips.Most) / 100;

            var turn = ShipDefence.GetCurve(running.FirstOrDefault(x => x.Info.Type == ShipModuleType.Thrusters), x => x.TurnCurve)?.GetMultiplier(mass) ?? 0;
            var share = pips / ShipPips.Most;

            return new(hull.Speed * unladen, hull.Speed * unladen * throttle, hull.BoostSpeed * unladen, hull.Speed * laden * throttle, hull.BoostSpeed * laden,
                       hull.Pitch * turn, (hull.SlowestPitch + (hull.Pitch - hull.SlowestPitch) * share) * turn, hull.Roll * turn, (hull.SlowestYaw + (hull.Yaw - hull.SlowestYaw) * share) * turn,
                       canBoost ? Math.Max(hull.BoostInterval, hull.BoostEnergy / recharge) : null);
        }
    }

    /// <summary>A ship's shields or armour. Resistances are the percent of the damage that is stopped, and less than 0 takes more.</summary>
    /// <param name="Strength">Megajoules of shield, or the integrity of the armour.</param>
    /// <param name="Caustic">Only for armour.</param>
    public sealed record ShipDefence(double Strength, double Kinetic, double Thermal, double Explosive, double Caustic)
    {
        //Seconds before broken shields start to come back
        private const double RebuildDelay = 16;

        private static readonly ShipDefence none = new(0, 0, 0, 0, 0);

        /// <summary>How much damage of one type it takes before it is gone.</summary>
        public double GetStrength(double resistance) => Strength / (1 - resistance / 100);

        /// <param name="running">Modules that are switched on.</param>
        internal static ShipDefence GetShields(ShipHull hull, IReadOnlyList<(ShipDesignModule Module, ShipModuleInfo Info)> running)
        {
            var generator = GetGenerator(running);

            if (GetCurve(generator, x => x.Curve) is not { } curve || hull.Mass > GetMaxMass(generator))
                return none;

            var boosters = running.Where(x => x.Info.GetStat(ShipModuleStat.ShieldBoost) > 0).Select(x => x.Module).ToList();

            return new(hull.Shields * curve.GetMultiplier(hull.Mass) * (1 + boosters.Sum(x => x.GetStat(ShipModuleStat.ShieldBoost)) / 100) + running.Sum(x => x.Info.ShieldReinforcement),
                       Resist(ShipModuleStat.KineticResistance),
                       Resist(ShipModuleStat.ThermalResistance),
                       Resist(ShipModuleStat.ExplosiveResistance),
                       0);

            double Resist(ShipModuleStat stat)
            {
                var own = 1 - generator.Module.GetStat(stat) / 100;
                var damage = boosters.Aggregate(own, (x, booster) => x * (1 - booster.GetStat(stat) / 100));
                //Boosters that stop more than 30% of what gets past the generator only count for half from there
                var limit = own * 0.7;
                return 100 * (1 - (damage < limit ? (damage + limit) / 2 : damage));
            }
        }

        internal static ShipDefence GetArmour(ShipHull hull, IReadOnlyList<(ShipDesignModule Module, ShipModuleInfo Info)> running)
        {
            var armour = running.FirstOrDefault(x => x.Info.Type == ShipModuleType.Armour).Module;
            var reinforcements = running.Where(x => x.Info.GetStat(ShipModuleStat.HullReinforcement) > 0).Select(x => x.Module).ToList();

            return new(hull.Armour * (1 + (armour?.GetStat(ShipModuleStat.HullBoost) ?? 0) / 100) + reinforcements.Sum(x => x.GetStat(ShipModuleStat.HullReinforcement)),
                       Resist(ShipModuleStat.KineticResistance),
                       Resist(ShipModuleStat.ThermalResistance),
                       Resist(ShipModuleStat.ExplosiveResistance),
                       Resist(ShipModuleStat.CausticResistance));

            //Every reinforcement counts for less once there is 30%, on the way to a limit of 65%. CMDR Jixxed worked this out: math.edomh.nl/pages/ship-resistance
            double Resist(ShipModuleStat stat)
            {
                var total = (armour?.GetStat(stat) ?? 0) / 100;

                foreach (var value in reinforcements.Select(x => x.GetStat(stat) / 100).Order())
                {
                    var from = Math.Max(0.3, total);
                    total = 1 - (1 - total) * (1 - (value > 0.3 ? 2 * value - 0.3 : value));

                    if (total > from)
                        total = from + (total - from) / (1 - from) * (0.65 - from);
                }

                return 100 * Math.Min(0.75, total);
            }
        }

        /// <summary>Seconds, starting with a full capacitor: for broken shields to come back at half strength, and then from half to full.</summary>
        /// <returns>Null if they never would.</returns>
        internal static (double? Rebuild, double? Recharge) GetShieldTimes(double strength, IReadOnlyList<(ShipDesignModule Module, ShipModuleInfo Info)> running, double pips)
        {
            var generator = GetGenerator(running).Module;
            var distributor = running.FirstOrDefault(x => x.Info.Type == ShipModuleType.PowerDistributor).Module;

            if (generator == null || strength <= 0)
                return (null, null);

            return (GetTime(ShipModuleStat.ShieldRebuild) + RebuildDelay, GetTime(ShipModuleStat.ShieldRegen));

            double? GetTime(ShipModuleStat rate)
            {
                var (wanted, perSecond, energy) = (strength / 2, generator.GetStat(rate), generator.GetStat(ShipModuleStat.RegenEnergy));
                var (capacity, recharge) = (distributor?.GetStat(ShipModuleStat.SystemsCapacity) ?? 0, (distributor?.GetStat(ShipModuleStat.SystemsRecharge) ?? 0) * ShipPips.GetRecharge(pips));

                if (perSecond <= 0)
                    return null;

                //The capacitor may run out on the way. After that, it can only use what the distributor supplies
                var shortage = perSecond * energy - recharge;
                var untilEmpty = shortage > 0 ? capacity / shortage : double.PositiveInfinity;

                if (untilEmpty >= wanted / perSecond)
                    return wanted / perSecond;

                return recharge > 0 ? untilEmpty + (wanted - untilEmpty * perSecond) * energy / recharge : null;
            }
        }

        internal static (ShipDesignModule Module, ShipModuleInfo Info) GetGenerator(IEnumerable<(ShipDesignModule Module, ShipModuleInfo Info)> running) =>
            running.FirstOrDefault(x => x.Info.GetStat(ShipModuleStat.ShieldRegen) > 0);

        /// <summary>
        /// The heaviest ship that a shield generator or thrusters work with. Engineering can raise it, but when it lowers the
        /// mass they are made for, they still work with as much as they did before.
        /// </summary>
        internal static double GetMaxMass((ShipDesignModule Module, ShipModuleInfo Info) fitted) =>
            Math.Max(fitted.Info.Curve?.MaxMass ?? 0, GetCurve(fitted, x => x.Curve)?.MaxMass ?? 0);

        /// <summary>A curve with the module's engineering, or null if there is no module.</summary>
        internal static ShipMassCurve? GetCurve((ShipDesignModule Module, ShipModuleInfo Info) fitted, Func<ShipModuleInfo, ShipMassCurve?> get) =>
            fitted.Module == null ? null
            : get(fitted.Info)?.Scale(fitted.Module.GetStat(ShipModuleStat.OptimalMass) / fitted.Info.GetStat(ShipModuleStat.OptimalMass),
                                      fitted.Module.GetStat(ShipModuleStat.Strength) / fitted.Info.GetStat(ShipModuleStat.Strength));
    }
}

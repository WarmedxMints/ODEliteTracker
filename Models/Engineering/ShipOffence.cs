using ODMVVM.Helpers.ShipModules;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>What a ship's weapons do when they are all fired at once. Mining tools aren't included.</summary>
    /// <param name="Burst">Damage a second, without stopping to reload.</param>
    /// <param name="Listed">The same without any weapons that have to be charged, as outfitting lists it.</param>
    /// <param name="Sustained">Damage a second, including the time to reload.</param>
    /// <param name="Thargoid">The same against Thargoids. Outfitting only counts 10% of what some weapons do just to them.</param>
    /// <param name="Types">How much of that is of each type, in percent.</param>
    /// <param name="ArmourPiercing">Of the weapon with the most.</param>
    /// <param name="Draw">Energy used each second, including the time to reload.</param>
    /// <param name="Supplied">Percent of that energy that the distributor supplies, up to 100.</param>
    /// <param name="Lasts">Seconds until the capacitor can't keep up, or <see cref="LongestTime"/> if it is more than that. Null if it always does.</param>
    /// <param name="Heat">Each second, including the time to reload, with a full capacitor.</param>
    public sealed record ShipWeapons(double Burst, double Listed, double Sustained, double Thargoid, ShipDamageTypes Types, double ArmourPiercing, double Draw, double Supplied, double? Lasts, double Heat)
    {
        /// <summary>The most seconds to look for an empty capacitor in. The distributor all but keeps up by then.</summary>
        public const double LongestTime = 600;

        //Weapons make up to this many times more heat as the capacitor empties. It is a straight line: forum tests from 2018
        //with three distributors all fit it to within 1% on the gauge, with the charge that is left after the shot
        private const double MostHeat = 5;

        private IReadOnlyList<Weapon> Fitted { get; init; } = [];
        private double Capacity { get; init; }
        private double Recharge { get; init; }

        /// <summary>One weapon.</summary>
        /// <param name="Damage">Of each shot.</param>
        /// <param name="Rate">Shots a second. 0 for a beam, which has its other stats for each second.</param>
        private readonly record struct Weapon(double Damage, double Rate, double Clip, double Reload, double Draw, double Heat)
        {
            public double Burst => Rate > 0 ? Rate : 1;
            /// <summary>Shots a second, including the time to reload.</summary>
            public double Sustained => Rate <= 0 ? 1 : Clip <= 0 ? Rate : Clip / (GetPause(true) + (Clip - 1) / Rate);

            /// <summary>Seconds until the next shot.</summary>
            public double GetPause(bool isEmpty) =>
                !isEmpty ? 1 / Rate
                //Those with one shot charge again after they reload
                : Clip > 1 ? Math.Max(Reload, 1 / Rate) : Reload + 1 / Rate;
        }

        /// <param name="running">Modules that are switched on.</param>
        /// <returns>Null if it has no weapons.</returns>
        internal static ShipWeapons? Calculate(IReadOnlyList<(ShipDesignModule Module, ShipModuleInfo Info)> running, double pips)
        {
            var armed = running.Where(x => x.Info.Type == ShipModuleType.Weapon && x.Info.GetStat(ShipModuleStat.Damage) > 0).ToList();

            if (armed.Count == 0)
                return null;

            var distributor = running.FirstOrDefault(x => x.Info.Type == ShipModuleType.PowerDistributor).Module;
            var (capacity, recharge) = (distributor?.GetStat(ShipModuleStat.WeaponsCapacity) ?? 0, (distributor?.GetStat(ShipModuleStat.WeaponsRecharge) ?? 0) * ShipPips.GetRecharge(pips));
            var weapons = armed.ConvertAll(x => new Weapon(x.Module.GetStat(ShipModuleStat.Damage) * x.Info.Rounds,
                                                           x.Info.GetStat(ShipModuleStat.FireInterval) > 0 ? x.Module.GetRateOfFire() : 0,
                                                           x.Module.GetStat(ShipModuleStat.ClipSize),
                                                           x.Module.GetStat(ShipModuleStat.ReloadTime),
                                                           x.Module.GetStat(ShipModuleStat.DistributorDraw),
                                                           x.Module.GetStat(ShipModuleStat.Heat)));
            var sustained = weapons.Sum(x => x.Damage * x.Sustained);
            var draw = weapons.Sum(x => x.Draw * x.Sustained);

            return new(weapons.Sum(x => x.Damage * x.Burst),
                       weapons.Where((_, i) => !armed[i].Info.IsCharged).Sum(x => x.Damage * x.Burst),
                       sustained,
                       //Engineering changes both by as much
                       weapons.Select((x, i) => x.Damage * x.Sustained * armed[i].Info.ThargoidDamage / armed[i].Info.GetStat(ShipModuleStat.Damage)).Sum(),
                       new(GetShare(x => x.Absolute), GetShare(x => x.Kinetic), GetShare(x => x.Thermal), GetShare(x => x.Explosive), GetShare(x => x.Caustic)),
                       armed.Max(x => x.Module.GetStat(ShipModuleStat.ArmourPiercing)),
                       draw,
                       draw > recharge ? 100 * recharge / draw : 100,
                       draw > recharge ? GetTime(weapons, capacity, recharge) : null,
                       weapons.Sum(x => x.Heat * x.Sustained * GetHeat(capacity - x.Draw, capacity)))
            {
                Fitted = weapons,
                Capacity = capacity,
                Recharge = recharge
            };

            double GetShare(Func<ShipDamageTypes, double> get) =>
                weapons.Select((x, i) => x.Damage * x.Sustained * (armed[i].Module.GetDamageTypes() is { } types ? get(types) : 0)).Sum() / sustained;
        }

        /// <param name="energy">What is left in the capacitor after the shot.</param>
        /// <returns>What to multiply a weapon's heat by.</returns>
        private static double GetHeat(double energy, double capacity) =>
            capacity > 0 ? 1 + (MostHeat - 1) * (1 - Math.Clamp(energy / capacity, 0, 1)) : MostHeat;

        /// <summary>Fires every weapon whenever there is enough energy for it, until the ship is too hot.</summary>
        /// <param name="heat">What the rest of the ship makes each second.</param>
        /// <returns>Seconds from a full capacitor. Null if it doesn't get that hot.</returns>
        internal double? GetOverheatTime(ShipHull hull, double heat)
        {
            const double step = 0.02;

            var shots = Fitted.Select(x => (Weapon: x, Next: 0d, Left: x.Clip)).ToArray();
            //1 is when it gets rid of the most heat, which is two thirds on the gauge
            var (energy, level) = (Capacity, Math.Min(1, Math.Sqrt(heat / hull.Cooling)));

            for (var time = 0d; time < LongestTime; time += step)
            {
                energy = Math.Min(Capacity, energy + Recharge * step);
                var added = (heat - hull.Cooling * Math.Pow(Math.Min(1, level), 2)) * step;

                for (var i = 0; i < shots.Length; i++)
                {
                    ref var shot = ref shots[i];
                    var share = shot.Weapon.Rate > 0 ? 1 : step;

                    if (shot.Next > time || shot.Weapon.Draw * share > energy)
                        continue;

                    energy -= shot.Weapon.Draw * share;
                    added += shot.Weapon.Heat * share * GetHeat(energy, Capacity);

                    if (shot.Weapon.Rate <= 0)
                        continue;

                    shot.Left--;

                    var isEmpty = shot.Weapon.Clip > 0 && shot.Left <= 0;
                    //Keeps its rate between steps, unless it was waiting for energy
                    shot.Next = (time - shot.Next < step ? shot.Next : time) + shot.Weapon.GetPause(isEmpty);

                    if (isEmpty)
                        shot.Left = shot.Weapon.Clip;
                }

                level += added / hull.HeatCapacity;

                if (level >= ShipHeat.TooHot / ShipHeat.MostCooling)
                    return time + step;
            }

            return null;
        }

        /// <summary>Fires each shot in turn until there isn't enough energy for one of them.</summary>
        private static double? GetTime(List<Weapon> weapons, double capacity, double recharge)
        {
            var shots = weapons.Where(x => x.Rate > 0).Select(x => (Weapon: x, Next: 0d, Left: x.Clip)).ToArray();
            var beams = weapons.Where(x => x.Rate <= 0).Sum(x => x.Draw);
            var (time, energy) = (0d, capacity);

            while (time < LongestTime)
            {
                var next = shots.Length > 0 ? shots.Min(x => x.Next) : LongestTime;
                var change = recharge - beams;

                if (change < 0 && energy + change * (next - time) < 0)
                    return time - energy / change;

                energy = Math.Min(capacity, energy + change * (next - time));
                time = next;

                for (var i = 0; i < shots.Length; i++)
                {
                    ref var shot = ref shots[i];

                    if (shot.Next > time)
                        continue;

                    if (shot.Weapon.Draw > energy)
                        return time;

                    energy -= shot.Weapon.Draw;
                    shot.Left--;

                    var isEmpty = shot.Weapon.Clip > 0 && shot.Left <= 0;
                    shot.Next = time + shot.Weapon.GetPause(isEmpty);

                    if (isEmpty)
                        shot.Left = shot.Weapon.Clip;
                }
            }

            return LongestTime;
        }
    }

    /// <summary>How hot a ship is once its heat has settled. Each is in percent, as the gauge in the cockpit has it.</summary>
    /// <param name="Idle">With the hardpoints retracted.</param>
    /// <param name="Moving">At full speed.</param>
    /// <param name="Charging">At full speed, with the frame shift drive charging. It is cooler than this at first.</param>
    /// <param name="Firing">At full speed, with every weapon firing and a full capacitor. Null if it has none.</param>
    /// <param name="Overheats">Seconds of firing every weapon at full speed, starting with a full capacitor, until it is too hot. Null if it doesn't get that hot.</param>
    public sealed record ShipHeat(double Idle, double Moving, double Charging, double? Firing, double? Overheats)
    {
        /// <summary>For a ship that gets hotter until it is damaged.</summary>
        public const double TooHot = 100;
        /// <summary>Where the gauge is when it gets rid of the most heat.</summary>
        internal const double MostCooling = 200 / 3d;

        /// <param name="running">Modules that are switched on.</param>
        internal static ShipHeat Calculate(ShipHull hull, IReadOnlyList<(ShipDesignModule Module, ShipModuleInfo Info)> running, double retracted, double deployed, ShipWeapons? weapons)
        {
            var plant = Find(ShipModuleType.PowerPlant)?.GetStat(ShipModuleStat.HeatRate) ?? 0;
            var thrusters = Find(ShipModuleType.Thrusters)?.GetStat(ShipModuleStat.Heat) ?? 0;
            var drive = Find(ShipModuleType.FrameShiftDrive)?.GetStat(ShipModuleStat.Heat) ?? 0;

            return new(GetLevel(retracted * plant),
                       GetLevel(retracted * plant + thrusters),
                       GetLevel(retracted * plant + thrusters + drive),
                       weapons == null ? null : GetLevel(deployed * plant + thrusters + weapons.Heat),
                       weapons?.GetOverheatTime(hull, deployed * plant + thrusters));

            ShipDesignModule? Find(ShipModuleType type) => running.FirstOrDefault(x => x.Info.Type == type).Module;

            //A hotter ship gets rid of more, up to two thirds on the gauge. If that isn't enough, nothing stops it from getting hotter
            double GetLevel(double heat) => heat > hull.Cooling ? TooHot : Math.Sqrt(heat / hull.Cooling) * MostCooling;
        }
    }
}

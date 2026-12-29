using EliteJournalReader;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Ship;
using ODMVVM.Helpers.Engineering;
using ODMVVM.Helpers.ShipModules;
using System.Globalization;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>Why a module's engineering can't be changed.</summary>
    public enum ModuleLock
    {
        None,
        /// <summary>It came that way, such as from a technology broker or a community goal.</summary>
        PreEngineered,
        /// <summary>We have no recipe for it.</summary>
        Unknown
    }

    /// <param name="Blueprint">Journal name, or empty for none.</param>
    /// <param name="Effect">Journal name, or null for none.</param>
    public sealed record ModuleEngineering(string Blueprint, int Grade, string? Effect)
    {
        //A new one each time, as loading a saved ship fills in the object that is already there
        public static ModuleEngineering None => new(string.Empty, 0, null);
    }

    /// <summary>What was in a slot before another module was chosen for it.</summary>
    /// <param name="Item">Journal name, or empty if the slot was.</param>
    public sealed record FittedModule(string Item, ModuleEngineering Original, double OriginalQuality, ModuleLock Lock, JArray? Modifiers);

    /// <summary>A slot in the ship editor, and the module in it.</summary>
    public sealed class ShipDesignModule
    {
        /// <summary>Journal name.</summary>
        public string Slot { get; set; } = string.Empty;
        /// <summary>Journal name, in lower case. Empty if there is nothing in the slot.</summary>
        public string Item { get; set; } = string.Empty;
        public ModuleEngineering Engineering { get; set; } = ModuleEngineering.None;
        /// <summary>What it had when the ship was copied or imported, or what it comes with if it was chosen here.</summary>
        public ModuleEngineering Original { get; set; } = ModuleEngineering.None;
        /// <summary>Of the original grade.</summary>
        public double OriginalQuality { get; set; }
        public ModuleLock Lock { get; set; }
        /// <summary>
        /// The stats that engineering changed when the ship was copied or imported. These are used until its engineering is changed,
        /// as the last grade may not have been finished. Null if it had none.
        /// </summary>
        public JArray? Modifiers { get; set; }
        /// <summary>False if its power is switched off.</summary>
        public bool IsOn { get; set; } = true;
        /// <summary>From 1 to 5. If there isn't enough power, 5 is the first to lose it.</summary>
        public int Priority { get; set; } = 1;
        /// <summary>What was here when the ship was copied or imported. Null if that hasn't been changed for another module.</summary>
        public FittedModule? Replaced { get; set; }

        [JsonIgnore]
        public bool IsEmpty => Item.Length == 0;
        [JsonIgnore]
        public EngineeringModule Module => EngineeringModuleHelper.GetModule(Item);
        [JsonIgnore]
        public bool IsChanged => Replaced != null || Engineering != Original;
        /// <summary>Drives are the only modules that engineers can add an effect to when they came ready made.</summary>
        [JsonIgnore]
        public bool CanOnlyChangeEffect => Lock == ModuleLock.PreEngineered && Module == EngineeringModule.FrameShiftDrive;

        /// <summary>Puts another module in the slot.</summary>
        /// <param name="item">Journal name, or empty for none.</param>
        /// <param name="readyMade">What it comes engineered with, or null for an ordinary one.</param>
        public void Fit(string item, ReadyMadeModule? readyMade)
        {
            var replaced = Replaced ?? new(Item, Original, OriginalQuality, Lock, Modifiers);
            var (type, engineering, wasLocked) = (Module, Engineering, Lock != ModuleLock.None);

            Item = item;
            Replaced = replaced;
            Modifiers = null;
            OriginalQuality = 0;
            IsOn = true;
            Lock = readyMade is { IsMerc: false } ? ModuleLock.PreEngineered : ModuleLock.None;
            Original = readyMade == null ? ModuleEngineering.None : new(readyMade.Blueprint, readyMade.Grade, readyMade.Effect);
            Engineering = Original;

            //Another size of the same thing keeps what was wanted for it
            if (readyMade == null && !wasLocked && Module == type && type != EngineeringModule.Unknown
                && EngineeringRecipes.GetBlueprint(engineering.Blueprint) is { IsMercModule: false })
                Engineering = engineering;
        }

        /// <summary>Puts back what was here when the ship was copied or imported.</summary>
        public void Restore()
        {
            if (Replaced is { } replaced)
            {
                (Item, Original, OriginalQuality, Lock, Modifiers) = replaced;
                Replaced = null;
            }

            Engineering = Original;
        }

        /// <summary>The same slot with no changes.</summary>
        public ShipDesignModule AsFitted()
        {
            var copy = (ShipDesignModule)MemberwiseClone();
            copy.Restore();
            return copy;
        }

        /// <summary>A stat with its engineering, or 0 if the module is newer than our data.</summary>
        public double GetStat(ShipModuleStat stat)
        {
            if (IsEmpty)
                return 0;

            var info = ShipModuleCatalog.Get(Item);
            var value = info?.GetStat(stat) ?? 0;

            if (Engineering == ModuleEngineering.None)
                return value;

            //As the game has it
            if (Engineering == Original && Modifiers != null)
            {
                if (ReadModifier(stat) is { } modifier)
                    return modifier;

                if (!HasSomeModifiers)
                    return value;
            }

            if (info == null)
                return 0;

            var readyMade = Lock == ModuleLock.PreEngineered ? ReadyMadeModules.Find(Item, Engineering.Blueprint) : null;

            value = ShipEngineeringStats.Apply(stat, value, readyMade?.GetChange(stat) ?? ShipEngineeringStats.GetChange(Engineering.Blueprint, info.Type, stat, Engineering.Grade));
            value = ShipEngineeringStats.Apply(stat, value, ShipEngineeringStats.GetChange(Engineering.Effect, info.Type, stat, 1));

            return stat switch
            {
                //Racks only hold whole tonnes
                ShipModuleStat.Cargo => Math.Floor(value + 0.001),
                //But a clip has an extra burst instead of part of one
                ShipModuleStat.ClipSize when Math.Max(1, GetStat(ShipModuleStat.BurstSize)) is var burst => Math.Ceiling(value / burst - 0.001) * burst,
                _ => value
            };
        }

        /// <summary>Shots a second, without stopping to reload. 1 for a beam, as its stats are already for each second.</summary>
        public double GetRateOfFire()
        {
            //The journal has this instead of the time between bursts
            if (Engineering == Original && ReadModifier(RateOfFire) is { } rate)
                return rate;

            var burst = Math.Max(1, GetStat(ShipModuleStat.BurstSize));
            var time = GetStat(ShipModuleStat.FireInterval) + (burst > 1 ? (burst - 1) / GetStat(ShipModuleStat.BurstRate) : 0);
            return time > 0 ? burst / time : 1;
        }

        /// <summary>Null if it does no damage.</summary>
        public ShipDamageTypes? GetDamageTypes() =>
            ShipEngineeringStats.GetDamageTypes(Engineering.Effect, 1)
            ?? ShipEngineeringStats.GetDamageTypes(Engineering.Blueprint, Engineering.Grade)
            ?? ShipModuleCatalog.Get(Item)?.DamageTypes;

        /// <summary>The slot as the journal has it, for another commander.</summary>
        internal JObject ToJson()
        {
            //The journal starts from 0
            var json = new JObject { ["Slot"] = Slot, ["Item"] = Item, ["On"] = IsOn, ["Priority"] = Priority - 1 };

            if (Engineering == ModuleEngineering.None && Lock == ModuleLock.None)
                return json;

            var engineering = new JObject
            {
                ["BlueprintName"] = Engineering.Blueprint,
                ["Level"] = Engineering.Grade,
                ["Quality"] = Engineering == Original && OriginalQuality > 0 ? Math.Round(OriginalQuality, 4) : 1,
                //Not in the journal, which needs all of the stats to tell
                ["Lock"] = (int)Lock
            };

            if (Engineering.Effect != null)
                engineering["ExperimentalEffect"] = Engineering.Effect;

            if (AreModifiersNeeded())
            {
                var used = Enum.GetValues<ShipModuleStat>().SelectMany(GetLabels).Append(RateOfFire).Append(SomeModifiers).ToHashSet();
                engineering["Modifiers"] = new JArray(Modifiers!.OfType<JObject>().Where(x => used.Contains(ShipBuild.GetText(x["Label"]))).Select(x => new JObject { ["Label"] = x["Label"], ["Value"] = Shorten(x["Value"]) }));
            }

            json["Engineering"] = engineering;
            return json;
        }

        /// <summary>The slot as another site can read it.</summary>
        internal JObject ToJson(ShipyardWebSite site)
        {
            var json = ToJson();

            if (json["Engineering"] is not JObject engineering)
                return json;

            engineering.Remove("Lock");
            engineering.Remove("Modifiers");
            engineering["BlueprintName"] = ShipBuild.GetSiteName(Engineering.Blueprint, site);

            //Coriolis gets these wrong without the original values, which aren't kept. It works them out from the blueprint instead
            if (site == ShipyardWebSite.EDSY && Engineering == Original && Modifiers != null && !HasSomeModifiers)
                engineering["Modifiers"] = Modifiers.DeepClone();

            return json;
        }

        //They are most of a share code, but a finished grade can be worked out without them
        private bool AreModifiersNeeded()
        {
            if (Modifiers == null || Engineering != Original)
                return false;

            var copy = (ShipDesignModule)MemberwiseClone();
            copy.Modifiers = null;

            return !IsSame(GetRateOfFire(), copy.GetRateOfFire()) || Enum.GetValues<ShipModuleStat>().Any(x => !IsSame(GetStat(x), copy.GetStat(x)));
        }

        private static bool IsSame(double a, double b) => Math.Abs(a - b) <= 0.0005 * Math.Abs(a);

        private static JToken? Shorten(JToken? value) =>
            value is { Type: JTokenType.Float } && value.Value<double>() is var number && double.IsFinite(number)
                ? double.Parse(number.ToString("G6", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) : value;

        private const string RateOfFire = "RateOfFire";
        /// <summary>In the list of modifiers when others may be missing from it. The journal always has all of them.</summary>
        internal const string SomeModifiers = "Some";

        private bool HasSomeModifiers => ReadModifier(SomeModifiers) != null;

        private double? ReadModifier(ShipModuleStat stat) => ReadModifier(GetLabels(stat));

        /// <summary>What the journal calls it.</summary>
        private string[] GetLabels(ShipModuleStat stat) => stat switch
        {
            ShipModuleStat.Mass => ["Mass"],
            ShipModuleStat.Power => ["PowerDraw"],
            ShipModuleStat.Output => ["PowerCapacity"],
            ShipModuleStat.OptimalMass => ["FSDOptimalMass", "EngineOptimalMass", "ShieldGenOptimalMass"],
            ShipModuleStat.MaxFuel => ["MaxFuelPerJump"],
            ShipModuleStat.Cargo => ["CargoCapacity"],
            ShipModuleStat.Integrity => ["Integrity"],
            ShipModuleStat.Strength => ["EngineOptPerformance", "ShieldGenStrength"],
            ShipModuleStat.ShieldBoost => ["DefenceModifierShieldMultiplier"],
            ShipModuleStat.HullBoost => ["DefenceModifierHealthMultiplier"],
            ShipModuleStat.HullReinforcement => ["DefenceModifierHealthAddition"],
            ShipModuleStat.ShieldRegen => ["RegenRate"],
            ShipModuleStat.ShieldRebuild => ["BrokenRegenRate"],
            ShipModuleStat.RegenEnergy => ["EnergyPerRegen"],
            ShipModuleStat.SystemsCapacity => ["SystemsCapacity"],
            ShipModuleStat.SystemsRecharge => ["SystemsRecharge"],
            ShipModuleStat.EnginesCapacity => ["EnginesCapacity"],
            ShipModuleStat.EnginesRecharge => ["EnginesRecharge"],
            ShipModuleStat.KineticResistance => ["KineticResistance"],
            ShipModuleStat.ThermalResistance => ["ThermicResistance"],
            ShipModuleStat.ExplosiveResistance => ["ExplosiveResistance"],
            ShipModuleStat.ModuleProtection => ["ModuleDefenceAbsorption"],
            //It only gives one of them for a beam
            ShipModuleStat.Damage => [ShipModuleCatalog.Get(Item)?.GetStat(ShipModuleStat.FireInterval) > 0 ? "Damage" : "DamagePerSecond"],
            ShipModuleStat.DistributorDraw => ["DistributorDraw"],
            ShipModuleStat.Heat => ["ThermalLoad", "EngineHeatRate", "FSDHeatRate", "ShieldBankHeat"],
            ShipModuleStat.BurstSize => ["BurstSize"],
            ShipModuleStat.BurstRate => ["BurstRateOfFire"],
            ShipModuleStat.ClipSize => ["AmmoClipSize"],
            ShipModuleStat.ReloadTime => ["ReloadTime"],
            ShipModuleStat.ArmourPiercing => ["ArmourPenetration"],
            ShipModuleStat.HeatRate => ["HeatEfficiency"],
            ShipModuleStat.WeaponsCapacity => ["WeaponsCapacity"],
            ShipModuleStat.WeaponsRecharge => ["WeaponsRecharge"],
            ShipModuleStat.ShieldCellRate => ["ShieldBankReinforcement"],
            ShipModuleStat.ShieldCellTime => ["ShieldBankDuration"],
            _ => []
        };

        private double? ReadModifier(params string[] labels) =>
            Modifiers?.OfType<JObject>().FirstOrDefault(x => labels.Contains(ShipBuild.GetText(x["Label"])))?["Value"] is { Type: JTokenType.Float or JTokenType.Integer } value
                ? value.Value<double>() : null;
    }

    /// <summary>A ship in the ship editor.</summary>
    public sealed class ShipDesign
    {
        /// <summary>Journal name of the type of ship.</summary>
        public string Ship { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        /// <summary>The commander's ship that it was copied from, or null for none.</summary>
        public int? ShipId { get; set; }
        public List<ShipDesignModule> Modules { get; set; } = [];

        /// <summary>A new ship, as a shipyard sells it.</summary>
        public static ShipDesign Create(ShipHull hull) => new()
        {
            Ship = hull.Ship,
            Name = hull.Name,
            Modules = [.. hull.Slots.Select(x => new ShipDesignModule { Slot = x.Name, Item = x.Stock ?? string.Empty })]
        };

        /// <summary>Copies one of the commander's own ships.</summary>
        public static ShipDesign Read(ShipInfo ship)
        {
            var design = new ShipDesign { Ship = ship.ShipTypeFDEVName, Name = ship.Name, ShipId = ship.ShipId, Modules = ReadModules(ship.ShipJson["Modules"]) };
            design.AddEmptySlots();
            return design;
        }

        /// <summary>A code that another commander can import. It has nothing about who made it, apart from the name of the ship.</summary>
        public string GetShareCode() => ShareCode.Pack(ToJson().ToString(Formatting.None));

        /// <summary>A link to a web page that shows the build, and can open it in Elite Tracker.</summary>
        public string GetLink()
        {
            var json = ToJson();
            json[Figures] = GetFigures();

            //Most are switched on in the first group, which is what they are without these. Links have to be short
            foreach (var module in json["Modules"]!.OfType<JObject>())
            {
                if (module["On"]!.Value<bool>())
                    module.Remove("On");

                if (module["Priority"]!.Value<int>() == 0)
                    module.Remove("Priority");
            }

            return BuildLink.GetPageLink(json.ToString(Formatting.None));
        }

        //Only in our own links. The page can't work them out
        private const string Figures = "Figures";

        /// <summary>In the order that the page reads them. Empty if the ship is newer than our data.</summary>
        private JArray GetFigures()
        {
            if (ShipDesignStats.Calculate(Ship, Modules) is not { } stats)
                return [];

            double[] figures =
            [
                stats.MaxJump, stats.LadenJump, stats.Speed.TopSpeed, stats.Speed.Boost, stats.Shields.Strength, stats.Armour.Strength,
                stats.Weapons?.Sustained ?? 0, stats.Cargo, stats.Fuel, stats.UnladenMass, stats.Cost
            ];
            return new(figures.Select(x => double.IsFinite(x) ? x < 1000 ? Math.Round(x, 2) : Math.Round(x) : 0));
        }

        private JObject ToJson() => new()
        {
            ["Ship"] = Ship,
            ["ShipName"] = Name,
            ["Modules"] = new JArray(Modules.Where(x => !x.IsEmpty).Select(x => x.ToJson()))
        };

        /// <summary>A Loadout for another site, with any changes.</summary>
        public JObject GetLoadout(ShipyardWebSite site) => new()
        {
            ["event"] = "Loadout",
            ["Ship"] = Ship,
            ["ShipName"] = Name,
            ["ShipIdent"] = string.Empty,
            ["Modules"] = new JArray(Modules.Where(x => !x.IsEmpty).Select(x => x.ToJson(site)))
        };

        /// <summary>Reads a share code, a link, a SLEF export, or a Loadout from the journal.</summary>
        /// <param name="error">What to tell the user, or null if it worked.</param>
        public static ShipDesign? Read(string? text, out string? error)
        {
            if (ShipBuild.Parse(text, out error) is not { } build)
                return null;

            var modules = ReadModules(build["Modules"]);

            if (modules.Count == 0)
            {
                error = Loc.Get("That build has no modules.");
                return null;
            }

            //Links from other sites only have the stats that can't be worked out, as they have to be short
            if (BuildLink.IsLink(text) && build[Figures] == null)
                modules.ForEach(x => x.Modifiers?.Add(new JObject { ["Label"] = ShipDesignModule.SomeModifiers, ["Value"] = 1 }));

            var design = new ShipDesign { Ship = ShipBuild.GetText(build["Ship"]), Name = ShipBuild.GetText(build["ShipName"]), Modules = modules };
            design.AddEmptySlots();
            return design;
        }

        /// <summary>Loadouts only list the slots that are in use.</summary>
        public void AddEmptySlots()
        {
            if (ShipHulls.Get(Ship) is not { } hull)
                return;

            var order = hull.Slots.Select((x, i) => (x.Name, i)).ToDictionary(x => x.Name, x => x.i, StringComparer.OrdinalIgnoreCase);

            //Builds from other programs don't list the cargo hatch or the approach suite
            foreach (var slot in hull.Slots.Where(x => !Modules.Exists(y => y.Slot.Equals(x.Name, StringComparison.OrdinalIgnoreCase))))
                Modules.Add(new() { Slot = slot.Name, Item = slot.Name is "CargoHatch" or "PlanetaryApproachSuite" ? slot.Stock! : string.Empty });

            Modules = [.. Modules.OrderBy(x => order.GetValueOrDefault(x.Slot, int.MaxValue))];
        }

        /// <summary>Whether everything but the name is the same.</summary>
        public bool IsSameBuild(ShipDesign other)
        {
            if (Ship != other.Ship || ShipId != other.ShipId)
                return false;

            var copy = Copy();
            copy.Name = other.Name;
            return JsonConvert.SerializeObject(copy) == JsonConvert.SerializeObject(other.Copy());
        }

        public ShipDesign Copy() => JsonConvert.DeserializeObject<ShipDesign>(JsonConvert.SerializeObject(this))!;

        /// <summary>
        /// All of the engineering, with the same thing on several modules in one row. It has to include what is already done,
        /// or a finished module could be mistaken for an unfinished one of the same type.
        /// </summary>
        public List<EngineeringWishlistItem> GetWishlistItems()
        {
            var items = new List<EngineeringWishlistItem>();

            foreach (var module in Modules)
            {
                var wanted = module.Lock == ModuleLock.None ? module.Engineering
                    : module.CanOnlyChangeEffect ? ModuleEngineering.None with { Effect = module.Engineering.Effect }
                    : ModuleEngineering.None;

                if (wanted == ModuleEngineering.None)
                    continue;

                if (items.Find(x => x.Item == module.Item && new ModuleEngineering(x.Blueprint, x.Grade, x.Effect) == wanted) is { } same)
                    same.Count++;
                else
                    items.Add(new() { Module = module.Module, Item = module.Item, Blueprint = wanted.Blueprint, Grade = wanted.Grade, Effect = wanted.Effect });
            }

            return [.. items.OrderBy(x => EngineeringModuleHelper.GetCategory(x.Module))];
        }

        private static List<ShipDesignModule> ReadModules(JToken? modules) =>
            [.. (modules as JArray ?? []).OfType<JObject>().Select(ReadModule).OfType<ShipDesignModule>()];

        private static ShipDesignModule? ReadModule(JObject json)
        {
            var slot = ShipBuild.GetText(json["Slot"]);
            var item = ShipBuild.GetText(json["Item"]).ToLowerInvariant();

            //Any that have been removed from the game leave an empty slot
            if (item.Length == 0 || ShipSlot.Parse(slot) == null || !EngineeringModuleHelper.IsInGame(EngineeringModuleHelper.GetModule(item)))
                return null;

            var module = new ShipDesignModule { Slot = slot, Item = item, IsOn = json["On"] is not { Type: JTokenType.Boolean } on || on.Value<bool>() };

            //The journal starts from 0
            if (json["Priority"] is { Type: JTokenType.Integer } priority)
                module.Priority = (int)Math.Clamp(priority.Value<long>() + 1, 1, ShipDesignStats.Priorities);

            if (json["Engineering"] is not JObject engineering)
                return module;

            var details = ReadDetails(engineering);
            var known = ShipBuild.ReadEngineering(item, engineering);

            //Only share codes have this
            var isLocked = engineering["Lock"] is { Type: JTokenType.Integer } shared ? shared.Value<long>() == (long)ModuleLock.PreEngineered : (bool?)null;

            module.Lock = isLocked ?? details != null && WishlistMatcher.IsPreEngineered(item, details) ? ModuleLock.PreEngineered
                : known == null ? ModuleLock.Unknown
                : ModuleLock.None;
            module.Original = module.Lock == ModuleLock.None ? known!
                : new(ShipBuild.GetText(engineering["BlueprintName"]), details?.Level ?? 0, ShipBuild.GetText(engineering["ExperimentalEffect"]) is { Length: > 0 } effect ? effect : null);
            module.Engineering = module.Original;
            module.OriginalQuality = details?.Quality ?? 0;

            if (engineering["Modifiers"] is JArray modifiers)
                module.Modifiers = [.. modifiers.OfType<JObject>().Where(x => x["Value"] != null).Select(x => new JObject { ["Label"] = x["Label"], ["Value"] = x["Value"] })];

            return module;
        }

        private static EngineeredModule? ReadDetails(JObject engineering)
        {
            try
            {
                return engineering.ToObject<EngineeredModule>();
            }
            catch (JsonException)
            {
                //Builds from other programs don't always have everything
                return null;
            }
        }
    }

    /// <summary>Everything in the ship editor for one commander.</summary>
    public sealed class ShipDesigns
    {
        public List<ShipDesign> Ships { get; set; } = [];
        public int Selected { get; set; }
    }
}

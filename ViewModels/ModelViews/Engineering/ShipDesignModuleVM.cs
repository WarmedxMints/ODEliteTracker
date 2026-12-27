using ODEliteTracker.Controls.Engineering;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Controls;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using ODMVVM.Helpers.ShipModules;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>A card in the ship editor.</summary>
    /// <param name="Places">The columns it goes in, counted from 0: with two columns and with three. <see cref="CardPanel.Bottom"/> is under all of them.</param>
    public abstract record ShipCardVM(string Name, IReadOnlyList<int> Places);

    /// <summary>The slots of one kind.</summary>
    public sealed record ShipDesignGroupVM(string Name, IReadOnlyList<int> Places, IReadOnlyList<ShipDesignModuleVM> Modules) : ShipCardVM(Name, Places);

    /// <summary>The names over the figures in the power list.</summary>
    public sealed record ShipPowerHeaderVM
    {
        public bool IsHeader => true;
    }

    /// <summary>The power list. Its modules are in the view model, as their order changes.</summary>
    public sealed record ShipPowerCardVM(string Name, IReadOnlyList<int> Places) : ShipCardVM(Name, Places);

    /// <summary>A size, rating and mount of a module.</summary>
    /// <param name="Item">Journal name.</param>
    /// <param name="Name">What sort of module it is, without its size.</param>
    /// <param name="Label">Such as "5A" or "2G Gimballed".</param>
    /// <param name="ReadyMade">What it comes engineered with, or null for an ordinary one.</param>
    public sealed record ModuleChoice(string Item, string Name, string Label, ShipModuleInfo? Info, ReadyMadeModule? ReadyMade)
    {
        /// <summary>The label without how it is engineered, or its mount, which has an icon.</summary>
        public string ShortLabel { get; init; } = Label;
        public ODIconKind MountIcon => Info?.Mount switch
        {
            "F" => ODIconKind.Fixed,
            "G" => ODIconKind.Gimballed,
            "T" => ODIconKind.Turreted,
            _ => ODIconKind.None
        };
    }

    /// <summary>A slot in the ship editor, and the module in it.</summary>
    public sealed class ShipDesignModuleVM : ODObservableObject
    {
        private const string Empty = "Empty";

        /// <summary>Not one of the headers in the power list.</summary>
        public bool IsHeader => false;

        private readonly ShipDesignModule module;
        private readonly Action changed;
        private readonly List<ModuleChoice> choices;
        //A combo box shows nothing if its selection isn't cleared before its choices are replaced
        private bool isReplacingChoices;

        /// <param name="hull">Null if the ship is newer than our data, when modules can't be changed.</param>
        public ShipDesignModuleVM(ShipDesignModule module, ShipSlot slot, ShipHull? hull, Action changed)
        {
            this.module = module;
            this.changed = changed;
            SlotName = slot.Name;

            var hullSlot = hull?.Slots.FirstOrDefault(x => x.Name.Equals(module.Slot, StringComparison.OrdinalIgnoreCase));
            SlotNote = hullSlot == null || slot.Group == ShipSlotGroup.Utility ? null : Loc.Format($"Size {hullSlot.Size}");
            choices = hullSlot == null ? [] : GetChoices(hull!, hullSlot);

            //Always includes what is here now, even if it can't be bought
            var names = choices.Select(x => x.Name).Append(CurrentName).Distinct().Where(x => x != Empty).Order();
            var canBeEmpty = module.IsEmpty || hullSlot?.IsCore == false;
            Names = canBeEmpty ? [Empty, .. names] : [.. names];

            ReadSizes();
            ReadEngineering();
            UndoCommand = new ODRelayCommand(_ => Undo());
        }

        public string SlotName { get; }
        /// <summary>Null if the slot has no size.</summary>
        public string? SlotNote { get; }

        #region Module
        /// <summary>The sorts of module that fit here.</summary>
        public IReadOnlyList<string> Names { get; }
        public bool CanChangeModule => Names.Count > 1 || Sizes.Count > 1;
        public bool IsFixed => !CanChangeModule;
        public string Title => module.IsEmpty ? Empty : ShipModuleCatalog.GetTitle(module.Item);
        private string CurrentName => module.IsEmpty ? Empty : ShipModuleCatalog.Get(module.Item)?.Name ?? ShipModuleCatalog.GetTitle(module.Item);

        public string? Name
        {
            get => CurrentName;
            set
            {
                //The combo box sends null when its row is removed
                if (value == null || value == CurrentName)
                    return;

                if (value == Empty)
                    Fit(string.Empty, null);
                else if (GetClosest(value) is { } choice)
                    Fit(choice.Item, choice.ReadyMade);
            }
        }

        /// <summary>Everything with the same name that fits.</summary>
        public IReadOnlyList<ModuleChoice> Sizes { get; private set; } = [];
        /// <summary>Armour and approach suites only come in one.</summary>
        public bool HasSizes => Sizes.Count > 1 || Sizes.Count == 1 && Sizes[0].Info?.Type is not (ShipModuleType.Armour or ShipModuleType.PlanetaryApproachSuite);

        public ModuleChoice? Size
        {
            get => isReplacingChoices ? null : Sizes.FirstOrDefault(IsCurrent);
            set
            {
                if (value != null && !isReplacingChoices && !IsCurrent(value))
                    Fit(value.Item, value.ReadyMade);
            }
        }

        private bool IsCurrent(ModuleChoice choice) =>
            choice.Item.Equals(module.Item, StringComparison.OrdinalIgnoreCase) && choice.ReadyMade == GetReadyMade(module.Item, module.Original, module.Lock);

        //An engineer's blueprint can have the same name as a ready made one, so the lock decides
        private static ReadyMadeModule? GetReadyMade(string item, ModuleEngineering original, ModuleLock moduleLock) =>
            ReadyMadeModules.Find(item, original.Blueprint) is { } readyMade && readyMade.IsMerc == (moduleLock == ModuleLock.None) ? readyMade : null;

        private void ReadSizes()
        {
            var sizes = choices.Where(x => x.Name == CurrentName).ToList();

            if (!module.IsEmpty && !sizes.Exists(IsCurrent))
                sizes.Insert(0, CreateChoice(module.Item, ShipModuleCatalog.Get(module.Item), GetReadyMade(module.Item, module.Original, module.Lock)));

            Sizes = sizes;
        }

        //The size, mount and rating it has now if there is one, or else the largest and best. Never an engineered one
        private ModuleChoice? GetClosest(string name)
        {
            var now = ShipModuleCatalog.Get(module.Item);

            return choices.Where(x => x.Name == name && x.ReadyMade == null)
                          .OrderByDescending(x => x.Info!.Size == now?.Size)
                          .ThenByDescending(x => x.Info!.Size)
                          .ThenByDescending(x => x.Info!.Mount == now?.Mount)
                          .ThenByDescending(x => x.Info!.Rating == now?.Rating)
                          .ThenBy(x => x.Info!.Rating, StringComparer.Ordinal)
                          .FirstOrDefault();
        }

        private void Fit(string item, ReadyMadeModule? readyMade)
        {
            //Choosing what was there before is the same as undoing it
            if (module.Replaced is { } replaced && replaced.Item.Equals(item, StringComparison.OrdinalIgnoreCase)
                && GetReadyMade(replaced.Item, replaced.Original, replaced.Lock) == readyMade)
                module.Restore();
            else
                module.Fit(item, readyMade);

            OnModuleReplaced();
        }

        private static List<ModuleChoice> GetChoices(ShipHull hull, ShipHullSlot slot) =>
            [.. ShipModuleCatalog.Modules.Where(x => x.IsSold && slot.Fits(x) && hull.Takes(x))
                                         .OrderByDescending(x => x.Size).ThenBy(x => x.Rating, StringComparer.Ordinal).ThenBy(x => x.Mount, StringComparer.Ordinal)
                                         .SelectMany(x => ReadyMadeModules.All.Where(y => y.Item.Equals(x.Item, StringComparison.OrdinalIgnoreCase))
                                                                              .Prepend(null).Select(y => CreateChoice(x.Item, x, y)))];

        private static ModuleChoice CreateChoice(string item, ShipModuleInfo? info, ReadyMadeModule? readyMade)
        {
            if (info == null)
                return new(item, ShipModuleCatalog.GetTitle(item), ShipModuleCatalog.GetTitle(item), null, readyMade);

            var shortLabel = $"{info.Size}{info.Rating}";

            if (info.GetStat(ShipModuleStat.Cargo) is > 0 and var cargo)
                shortLabel += $", {cargo:0} t";
            else if (info.FuelCapacity > 0)
                shortLabel += $", {info.FuelCapacity:0} t";

            var label = $"{shortLabel} {info.MountName}".TrimEnd();

            if (readyMade != null)
                label += $", {(readyMade.IsMerc ? Loc.Get("merc coins") : Loc.Get("pre-engineered"))}: {GetBlueprintName(readyMade.Blueprint)}{(readyMade.SecondBlueprint is { } second ? $" + {GetBlueprintName(second)}" : string.Empty)}";

            return new(item, info.Name, label, info, readyMade) { ShortLabel = shortLabel };
        }
        #endregion

        #region Power
        public double Power => module.GetStat(ShipModuleStat.Power);
        public bool UsesPower => Power > 0;
        public string PowerTip => $"{Title} ({SlotName})";
        public string PowerText => $"{Power:0.00}";
        /// <summary>Of what the power plant supplies. Empty if that isn't known.</summary>
        public string PowerShare { get; private set; } = string.Empty;
        /// <summary>With the hardpoints retracted.</summary>
        public PowerState RetractedPower { get; private set; }
        /// <summary>With the hardpoints deployed.</summary>
        public PowerState DeployedPower { get; private set; }

        /// <param name="stats">Null if the ship is newer than our data.</param>
        public void UpdatePower(ShipDesignStats? stats)
        {
            PowerShare = stats?.PowerOutput > 0 ? (Power / stats.PowerOutput).ToString("P1") : string.Empty;
            RetractedPower = stats?.GetPowerState(module, false) ?? PowerState.None;
            DeployedPower = stats?.GetPowerState(module, true) ?? PowerState.None;
            OnPropertyChanged(nameof(PowerShare));
            OnPropertyChanged(nameof(RetractedPower));
            OnPropertyChanged(nameof(DeployedPower));
        }

        public static IReadOnlyList<int> Priorities { get; } = [.. Enumerable.Range(1, ShipDesignStats.Priorities)];

        public int? Priority
        {
            get => module.Priority;
            set
            {
                //The combo box sends null when its row is removed
                if (value is not { } priority || priority == module.Priority)
                    return;

                module.Priority = priority;
                OnPropertyChanged();
                changed();
            }
        }

        public bool IsOn
        {
            get => module.IsOn;
            set
            {
                if (value == module.IsOn)
                    return;

                module.IsOn = value;
                OnPropertyChanged();
                changed();
            }
        }
        #endregion

        #region Engineering
        private EngineeringBlueprint? CurrentBlueprint => EngineeringRecipes.GetBlueprint(module.Engineering.Blueprint);

        public IReadOnlyList<BlueprintOption> Blueprints { get; private set; } = [];
        public bool HasBlueprints => Blueprints.Any(x => x.FDEVName.Length > 0);
        public IReadOnlyList<EffectOption> Effects { get; private set; } = [];
        /// <summary>Engineers can't put an effect on a module with no modification.</summary>
        public bool HasEffects => Effects.Count > 1 && module.Engineering.Blueprint.Length > 0;
        public bool CanEdit => HasBlueprints || HasEffects;

        private void ReadEngineering()
        {
            var type = module.Module;
            var isMerc = CurrentBlueprint?.IsMercModule == true;

            //Nothing else can go on a merc coin module, and its upgrade can't go on anything else
            Blueprints = module.Lock != ModuleLock.None || module.IsEmpty ? []
                : isMerc ? [new(CurrentBlueprint!.FDEVName, WishlistItemVM.GetBlueprintName(CurrentBlueprint), type)]
                : [new(string.Empty, Loc.Get("No modification"), type), .. EngineeringRecipes.BlueprintsFor(type).Where(x => !x.IsMercModule).OrderBy(x => x.Name).Select(x => new BlueprintOption(x.FDEVName, WishlistItemVM.GetBlueprintName(x), type))];

            Effects = [];

            if (!isMerc && (module.Lock == ModuleLock.None ? HasBlueprints : module.CanOnlyChangeEffect))
            {
                var effects = EngineeringRecipes.EffectsFor(type).Select(x => x.FDEVName);

                //One that engineers no longer offer can be kept
                if (module.Original.Effect is { } original)
                    effects = effects.Append(original).Distinct();

                Effects = [new(null, Loc.Get("No experimental"), type), .. effects.Select(x => new EffectOption(x, GetEffectName(x)!, type)).OrderBy(x => x.Name)];
            }
        }

        public IReadOnlyList<GradeOption> Grades => module.Lock != ModuleLock.None ? []
            : [.. (CurrentBlueprint?.Grades ?? []).Select(x => new GradeOption(x.Grade, x.Grade <= module.Engineering.Grade, new ODRelayCommand(_ => Set(module.Engineering with { Grade = x.Grade }))))];

        public BlueprintOption? Blueprint
        {
            get => isReplacingChoices ? null
                : Blueprints.FirstOrDefault(x => x.FDEVName.Equals(module.Engineering.Blueprint, StringComparison.OrdinalIgnoreCase)) ?? Blueprints.FirstOrDefault();
            set
            {
                //The combo box sends null when its row is removed
                if (value == null || isReplacingChoices || value == Blueprint)
                    return;

                if (value.FDEVName.Length == 0)
                    Set(ModuleEngineering.None);
                else if (value.FDEVName == module.Original.Blueprint)
                    Set(module.Original);
                else
                    Set(new(value.FDEVName, EngineeringRecipes.GetBlueprint(value.FDEVName)!.MaxGrade, module.Engineering.Effect));
            }
        }

        public EffectOption? Effect
        {
            get => isReplacingChoices ? null : Effects.FirstOrDefault(x => x.FDEVName == module.Engineering.Effect) ?? Effects.FirstOrDefault();
            set
            {
                if (value != null && !isReplacingChoices && value.FDEVName != module.Engineering.Effect)
                    Set(module.Engineering with { Effect = value.FDEVName });
            }
        }

        private void Set(ModuleEngineering engineering)
        {
            if (module.Engineering == engineering)
                return;

            module.Engineering = engineering;
            //Nearly everything depends on it
            OnPropertyChanged(string.Empty);
            changed();
        }
        #endregion

        #region Changes
        /// <summary>Null if its engineering can be changed.</summary>
        public string? LockNote => module.Lock switch
        {
            ModuleLock.PreEngineered => Loc.Format($"Pre-engineered: {Describe(module.CanOnlyChangeEffect ? module.Original with { Effect = null } : module.Original, GetReadyMade(module.Item, module.Original, module.Lock))}"),
            ModuleLock.Unknown when module.Original.Blueprint.Length == 0 => Loc.Get("No recipe for its engineering"),
            ModuleLock.Unknown => Loc.Format($"No recipe for its engineering: {Describe(module.Original)}"),
            _ => null
        };

        public bool IsChanged => module.IsChanged;

        public string? ChangeNote => !IsChanged ? null
            : module.Replaced is not { } replaced ? Loc.Format($"Back to: {Describe(module.Original)}")
            : replaced.Item.Length == 0 ? Loc.Get("Back to: empty")
            : Loc.Format($"Back to: {ShipModuleCatalog.GetTitle(replaced.Item)}, {Describe(replaced.Original, GetReadyMade(replaced.Item, replaced.Original, replaced.Lock))}");

        public ICommand UndoCommand { get; }

        public void Undo()
        {
            if (!IsChanged)
                return;

            module.Restore();
            OnModuleReplaced();
        }

        private void OnModuleReplaced()
        {
            isReplacingChoices = true;
            OnPropertyChanged(nameof(Size));
            OnPropertyChanged(nameof(Blueprint));
            OnPropertyChanged(nameof(Effect));
            ReadSizes();
            ReadEngineering();
            OnPropertyChanged(nameof(Sizes));
            OnPropertyChanged(nameof(Blueprints));
            OnPropertyChanged(nameof(Effects));
            isReplacingChoices = false;
            OnPropertyChanged(string.Empty);
            changed();
        }

        private static string? GetEffectName(string? effect) => effect == null ? null : EngineeringRecipes.GetEffect(effect)?.Name ?? effect;

        private static string GetBlueprintName(string blueprint) =>
            EngineeringRecipes.GetBlueprint(blueprint) is { } known ? WishlistItemVM.GetBlueprintName(known)
            //Engineers have nothing like it
            : blueprint == "CargoRack_IncreasedCapacity" ? Loc.Get("Increased capacity")
            : blueprint;

        private static string Describe(ModuleEngineering engineering, ReadyMadeModule? readyMade = null)
        {
            if (engineering == ModuleEngineering.None)
                return Loc.Get("not modified");

            var name = GetBlueprintName(engineering.Blueprint);
            var text = engineering.Grade > 0 ? Loc.Format($"{name} grade {engineering.Grade}") : name;

            if (readyMade?.SecondBlueprint is { } second)
                text += Loc.Format($" + {GetBlueprintName(second)} grade {readyMade.Grade}");

            return GetEffectName(engineering.Effect) is { } effect ? $"{text} + {effect}" : text;
        }
        #endregion
    }
}

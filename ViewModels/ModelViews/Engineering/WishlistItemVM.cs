using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>A grade button. Every grade up to the chosen one is included.</summary>
    public sealed record GradeOption(int Grade, bool IsIncluded, ICommand Command);

    /// <param name="Module">What it goes on.</param>
    public sealed record EffectOption(string? FDEVName, string Name, EngineeringModule Module)
    {
        /// <summary>For the tooltip. Null for no effect.</summary>
        public StatTableVM? Table => StatTableVM.Create(Module, FDEVName);
        public bool HasTable => FDEVName != null;
        //Screen readers read this out
        public override string ToString() => Name;
    }

    /// <param name="FDEVName">Empty for no modification.</param>
    /// <param name="Module">What it goes on.</param>
    public sealed record BlueprintOption(string FDEVName, string Name, EngineeringModule Module)
    {
        /// <summary>For the tooltip. Null for no modification.</summary>
        public StatTableVM? Table => StatTableVM.Create(Module, FDEVName);
        public bool HasTable => FDEVName.Length > 0;
        //Screen readers read this out
        public override string ToString() => Name;
    }

    /// <summary>A row in the search results.</summary>
    public sealed class SearchResultVM
    {
        public SearchResultVM(EngineeringSearchResult result, Action<EngineeringSearchResult, int> add)
        {
            Result = result;
            AddCommand = new ODRelayCommand(_ => add(result, result.Grade));
            Grades = [.. (result.Option.Blueprint?.Grades ?? []).Select(x => new GradeOption(x.Grade, x.Grade <= result.Grade, new ODRelayCommand(_ => add(result, x.Grade))))];
        }

        public EngineeringSearchResult Result { get; }
        public string ModuleName => Result.Option.ModuleName;
        public bool IsEffectOnly => Result.Option.Blueprint == null;
        public string Name => Result.Option.Blueprint is { } blueprint ? WishlistItemVM.GetBlueprintName(blueprint) : Result.Effect?.Name ?? string.Empty;
        public string? EffectName => IsEffectOnly ? Loc.Get("(experimental only)") : Result.Effect is { } effect ? $"+ {effect.Name}" : null;
        public IReadOnlyList<GradeOption> Grades { get; }
        /// <summary>For the tooltip.</summary>
        public StatTableVM? Table => StatTableVM.Create(Result.Option.Module, Result.Option.Blueprint?.FDEVName ?? Result.Effect?.FDEVName);
        public ICommand AddCommand { get; }
    }

    public sealed class WishlistItemVM : ODObservableObject
    {
        private readonly Action changed;
        //Null for a module with no modification chosen
        private EngineeringBlueprint? blueprint;
        private readonly string moduleName;

        public WishlistItemVM(EngineeringWishlistItem item, Action changed, Action<WishlistItemVM> remove)
        {
            Item = item;
            this.changed = changed;
            blueprint = EngineeringRecipes.GetBlueprint(item.Blueprint);
            moduleName = GetModuleName(item, blueprint);

            //Lists saved before the app knew that these can't have one
            if (blueprint?.IsMercModule == true)
                item.Effect = null;

            //Nothing else can go on a merc coin module, and its upgrade can't go on anything else
            Blueprints = blueprint?.IsMercModule == true ? [new(blueprint.FDEVName, GetBlueprintName(blueprint), item.Module)]
                : [new(string.Empty, Loc.Get("No modification"), item.Module), .. EngineeringRecipes.BlueprintsFor(item.Module).Where(x => !x.IsMercModule).OrderBy(x => x.Name).Select(x => new BlueprintOption(x.FDEVName, GetBlueprintName(x), item.Module))];
            Effects = [new(null, Loc.Get("No experimental"), item.Module), .. (blueprint == null ? EngineeringRecipes.EffectsFor(item.Module) : EngineeringRecipes.EffectsFor(item.Module, blueprint)).OrderBy(x => x.Name).Select(x => new EffectOption(x.FDEVName, x.Name, item.Module))];
            RemoveCommand = new ODRelayCommand(_ => remove(this));
            MoreCommand = new ODRelayCommand(_ => Count++);
            FewerCommand = new ODRelayCommand(_ => Count--, _ => Count > 1);
        }

        public EngineeringWishlistItem Item { get; }
        public string ModuleName => moduleName;
        public string Name => Blueprint.Name;
        public IReadOnlyList<BlueprintOption> Blueprints { get; }
        public bool HasBlueprints => Blueprints.Count > 1;
        public IReadOnlyList<EffectOption> Effects { get; }
        public bool HasEffects => Effects.Count > 1;

        public ICommand RemoveCommand { get; }
        public ICommand MoreCommand { get; }
        public ICommand FewerCommand { get; }

        public IReadOnlyList<GradeOption> Grades =>
            [.. (blueprint?.Grades ?? []).Select(x => new GradeOption(x.Grade, x.Grade <= Item.Grade, new ODRelayCommand(_ => SetGrade(x.Grade))))];

        public BlueprintOption Blueprint
        {
            get => Blueprints.FirstOrDefault(x => x.FDEVName.Equals(Item.Blueprint, StringComparison.OrdinalIgnoreCase)) ?? Blueprints[0];
            set
            {
                //The combo box sends null when its row is removed
                if (value == null || value == Blueprint)
                    return;

                blueprint = EngineeringRecipes.GetBlueprint(value.FDEVName);
                Item.Blueprint = value.FDEVName;
                Item.Grade = blueprint?.MaxGrade ?? 0;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Name));
                OnPropertyChanged(nameof(Grades));
                changed();
            }
        }

        public EffectOption Effect
        {
            get => Effects.FirstOrDefault(x => x.FDEVName == Item.Effect) ?? Effects[0];
            set
            {
                //The combo box sends null when its row is removed
                if (value == null || Item.Effect == value.FDEVName)
                    return;

                Item.Effect = value.FDEVName;
                OnPropertyChanged();
                changed();
            }
        }

        public int Count
        {
            get => Item.Count;
            set
            {
                var count = Math.Clamp(value, 1, 99);

                if (Item.Count == count)
                    return;

                Item.Count = count;
                OnPropertyChanged();
                changed();
            }
        }

        private bool isReady;
        /// <summary>Everything for this row alone is in storage.</summary>
        public bool IsReady
        {
            get => isReady;
            private set => SetProperty(ref isReady, value);
        }

        private string status = string.Empty;
        public string Status
        {
            get => status;
            private set => SetProperty(ref status, value);
        }

        private string? shipNote;
        /// <summary>How far the chosen ship has got. Null if there is nothing to say.</summary>
        public string? ShipNote
        {
            get => shipNote;
            private set => SetProperty(ref shipNote, value);
        }

        /// <summary>Nothing is left to do, because the chosen ship has it all.</summary>
        public bool IsDone { get; private set; }
        /// <summary>No engineering has been chosen. It counts as done, as there is nothing to pay for.</summary>
        public bool IsUnchanged => blueprint == null && Item.Effect == null;

        private bool isShown = true;
        /// <summary>False while it is done and the list hides those.</summary>
        public bool IsShown
        {
            get => isShown;
            set => SetProperty(ref isShown, value);
        }

        private string? engineerNote;
        /// <summary>Why this costs more than it could. Null for an engineer at the highest rank.</summary>
        public string? EngineerNote
        {
            get => engineerNote;
            private set => SetProperty(ref engineerNote, value);
        }

        /// <param name="progress">What the chosen ship already has, or with nothing done if there is no ship.</param>
        public void UpdateStatus(Func<string, int> owned, Func<string, EngineerStanding?> getStanding, IReadOnlyList<ModuleProgress> progress, bool hasShip)
        {
            var engineer = EngineerChoice.Find(Item, getStanding);

            var done = progress.Count(x => IsFinished(x, engineer.Rank));
            IsDone = done == progress.Count;
            ShipNote = hasShip && !IsDone ? GetShipNote(progress, done) : null;

            EngineerNote = engineer switch
            {
                _ when IsDone => null,
                { Engineer: null } => blueprint == null ? Loc.Get("No engineer unlocked for this module") : Loc.Get("No engineer unlocked for this grade"),
                //Effects cost the same from everyone
                _ when blueprint == null => null,
                { Rank: EngineeringRecipes.MaxEngineerRank } => null,
                _ when engineer.Rank < Item.Grade => Loc.Format($"{engineer.Engineer.Name} is rank {engineer.Rank}, needs rank {Item.Grade}"),
                _ => Loc.Format($"Takes extra rolls, {engineer.Engineer.Name} is rank {engineer.Rank}")
            };

            var missing = WishlistRequirements.GetCost(Item, progress, engineer.Rank).Materials.Count(x => owned(x.Key) < x.Value);

            IsReady = missing == 0 && !IsUnchanged;
            Status = IsUnchanged ? Loc.Get("No changes") : IsDone ? Loc.Get("Done") : missing == 0 ? Loc.Get("Have the materials") : missing == 1 ? Loc.Get("Short of 1 material") : Loc.Format($"Short of {missing} materials");
        }

        private bool IsFinished(ModuleProgress module, int engineerRank) =>
            WishlistRequirements.GetCost(Item, [module], engineerRank) is { MercCoins: 0, Materials.Count: 0 };

        private string? GetShipNote(IReadOnlyList<ModuleProgress> progress, int done)
        {
            if (progress.Count > 1)
            {
                var missing = progress.Count(x => !x.IsFitted);
                return missing > 0 ? Loc.Format($"{done} of {progress.Count} done, {missing} not fitted") : Loc.Format($"{done} of {progress.Count} done");
            }

            return progress[0] switch
            {
                { IsFitted: false } => Loc.Get("Not fitted"),
                { Grade: 0 } => blueprint == null ? Loc.Get("Needs a modification first") : null,
                _ when blueprint == null => null,
                { HasEffect: false } x when IsFinished(x with { HasEffect = true }, EngineeringRecipes.MaxEngineerRank) => Loc.Get("Needs its experimental effect"),
                var x => Loc.Format($"At grade {x.Grade}, {x.Quality:P0}")
            };
        }

        private void SetGrade(int grade)
        {
            if (Item.Grade == grade)
                return;

            Item.Grade = grade;
            OnPropertyChanged(nameof(Grades));
            changed();
        }

        public static string GetBlueprintName(EngineeringBlueprint blueprint) =>
            blueprint.IsMercModule ? Loc.Format($"{blueprint.Name} (merc coins)") : blueprint.Name;

        private static string GetModuleName(EngineeringWishlistItem item, EngineeringBlueprint? blueprint)
        {
            var name = new EngineeringOption(item.Module, blueprint).ModuleName;

            //Extended racks already have their size in the name
            var details = item.Module == EngineeringModule.CargoRack ? string.Empty : EngineeringModuleHelper.GetDetails(item.Item);
            return details.Length == 0 ? name : $"{name} ({details})";
        }

        /// <summary>For the list of what a material is needed for.</summary>
        public static string GetDescription(WishlistUse use) => use.Broker is { } broker ? broker.Name : GetDescription(use.Item!);

        public static string GetDescription(EngineeringWishlistItem item)
        {
            var blueprint = EngineeringRecipes.GetBlueprint(item.Blueprint);
            var count = item.Count > 1 ? $" x{item.Count}" : string.Empty;
            return $"{GetModuleName(item, blueprint)}{count}, {(blueprint == null ? EngineeringRecipes.GetEffect(item.Effect)?.Name : Loc.Format($"{blueprint.Name} grade {item.Grade}"))}";
        }

        /// <summary>For the list of what to do at an engineer.</summary>
        public static string GetDescription(WishlistWork work)
        {
            var blueprint = EngineeringRecipes.GetBlueprint(work.Item.Blueprint);
            var module = GetModuleName(work.Item, blueprint) + (work.Count > 1 ? $" x{work.Count}" : string.Empty);
            var effect = work.NeedsEffect ? EngineeringRecipes.GetEffect(work.Item.Effect)?.Name : null;

            return blueprint == null || !work.NeedsGrades ? $"{module}, {effect}"
                : $"{module}, {Loc.Format($"{blueprint.Name} grade {work.Item.Grade}")}{(effect == null ? string.Empty : $" + {effect}")}";
        }
    }
}

using ODEliteTracker.Controls;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Commands;
using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Input;
using System.Windows.Media;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>What a modification or an experimental effect does, with a column for each grade.</summary>
    /// <param name="Note">Null if it only changes stats.</param>
    /// <param name="Grades">Empty for an effect, which has no grades.</param>
    public sealed record StatTableVM(string Name, string? Note, IReadOnlyList<int> Grades, IReadOnlyList<StatChanges> Changes)
    {
        public bool HasGrades => Grades.Count > 1;
        public IReadOnlyList<StatCellVM> Headers => [.. Grades.Select(x => new StatCellVM($"Grade{x}", $"{x}", null))];

        /// <summary>Those that are different for each grade.</summary>
        public IReadOnlyList<StatRowVM> Rows => [.. Changes.Where(x => !IsSame(x)).Select(x => new StatRowVM(x.Name, [.. x.Grades.Select(y => new StatCellVM($"Grade{y.Grade}", y.Text ?? "?", y.IsBetter))]))];

        /// <summary>Those that are the same for every grade.</summary>
        public IReadOnlyList<LookupStatVM> Fixed => [.. Changes.Where(IsSame).Select(x => new LookupStatVM(x.Name, x.Grades[0].Text ?? "?", x.Grades[0].IsBetter))];

        private static bool IsSame(StatChanges changes) => changes.Grades.All(x => x.Text == changes.Grades[0].Text);

        /// <returns>Null if there is nothing to say about it.</returns>
        public static StatTableVM? Create(EngineeringModule module, string? fdevName)
        {
            var note = EngineeringChanges.GetNote(fdevName);

            var table = EngineeringRecipes.GetBlueprint(fdevName) is { } blueprint
                    ? new StatTableVM(blueprint.Name, note, [.. Enumerable.Range(1, blueprint.MaxGrade)], EngineeringChanges.Get(module, blueprint))
                : EngineeringRecipes.GetEffect(fdevName) is { } effect ? new(effect.Name, note, [], EngineeringChanges.Get(module, effect))
                : null;

            return table is { Note: null, Changes.Count: 0 } ? null : table;
        }
    }

    /// <param name="Column">Lines it up with the same grade in the other rows.</param>
    public sealed record StatCellVM(string Column, string Text, bool? IsBetter);

    public sealed record StatRowVM(string Name, IReadOnlyList<StatCellVM> Cells);

    /// <summary>One line on a grade's card, such as "Mass +10%".</summary>
    public sealed record LookupStatVM(string Name, string Text, bool? IsBetter);

    /// <summary>A material on a card, or merc coins, and how many the commander has.</summary>
    /// <param name="sources">Where to find it, or empty if there is nothing to say.</param>
    public sealed class LookupCostVM(string name, int count, Geometry? icon, IReadOnlyList<string> sources, Func<long?> getOwned) : ODObservableObject
    {
        public string Name => name;
        public string Count => $"{count:N0}";
        public Geometry? Icon => icon;
        public IReadOnlyList<string> Sources => sources;
        public bool HasSources => sources.Count > 0;

        private long? owned = getOwned();
        /// <summary>Empty if it isn't known.</summary>
        public string Owned => owned is { } number ? $"({number:N0})" : string.Empty;
        public bool IsShort => owned < count;

        public void Update()
        {
            var now = getOwned();

            if (now == owned)
                return;

            owned = now;
            OnPropertyChanged(nameof(Owned));
            OnPropertyChanged(nameof(IsShort));
        }
    }

    /// <summary>An engineer on a card.</summary>
    /// <param name="grade">What they need to be able to do, or null for one on foot, who has no ranks.</param>
    public sealed class LookupEngineerVM(string name, string place, int? grade, Func<string, EngineerStanding?> getStanding) : ODObservableObject
    {
        public string Name => name;
        public string Place => place;

        private EngineerStanding? standing = getStanding(name);
        public bool IsReady => standing?.IsUnlocked == true && (grade == null || standing.Rank >= grade);
        /// <summary>Null if they are locked, or don't have ranks.</summary>
        public int? Rank => standing?.IsUnlocked == true && grade != null ? standing.Rank : null;
        public string Status => standing?.IsUnlocked != true ? Loc.Get("Locked") : grade == null ? Loc.Get("Unlocked") : Loc.Format($"Rank {standing.Rank}");

        public void Update()
        {
            var now = getStanding(name);

            if (now == standing)
                return;

            standing = now;
            OnPropertyChanged(nameof(IsReady));
            OnPropertyChanged(nameof(Rank));
            OnPropertyChanged(nameof(Status));
        }
    }

    /// <summary>A grade, an experimental effect, or a kind of on foot weapon.</summary>
    public sealed class LookupCardVM
    {
        public string Title { get; init; } = string.Empty;
        /// <summary>Such as "3 rolls".</summary>
        public string? Rolls { get; init; }
        public string? Note { get; init; }
        public IReadOnlyList<LookupStatVM> Stats { get; init; } = [];
        public IReadOnlyList<LookupCostVM> Costs { get; init; } = [];
        public bool HasCosts => Costs.Count > 0;
        public string CostTitle { get; init; } = string.Empty;
        public IReadOnlyList<LookupEngineerVM> Engineers { get; init; } = [];
        public bool HasEngineers => Engineers.Count > 0;
        public ICommand? AddCommand { get; init; }
        public string? AddTip { get; init; }
        public bool CanAdd => AddCommand != null;

        public void Update()
        {
            foreach (var cost in Costs)
                cost.Update();

            foreach (var engineer in Engineers)
                engineer.Update();
        }
    }

    /// <summary>A modification in the list of them all, and at the top of its page.</summary>
    public sealed class LookupModificationVM(LookupModuleVM module, string name, EngineeringBlueprint? blueprint, IReadOnlyList<FootModification> foot, Action<LookupModificationVM> select) : ODObservableObject
    {
        public LookupModuleVM Module => module;
        public string Name => name;
        /// <summary>Null for on foot gear.</summary>
        public EngineeringBlueprint? Blueprint => blueprint;
        /// <summary>One for each maker of weapons that it costs something else for. Empty for a ship.</summary>
        public IReadOnlyList<FootModification> Foot => foot;
        public bool IsMercModule => blueprint?.IsMercModule == true;

        private StatTableVM? table;
        public StatTableVM? Table => blueprint == null ? null : table ??= StatTableVM.Create(module.Module, blueprint.FDEVName);
        public bool HasTable => Table != null;

        public ICommand OpenCommand { get; } = new ODRelayCommand<LookupModificationVM>(select);

        private bool isSelected;
        /// <summary>Setting it opens its page.</summary>
        public bool IsSelected
        {
            get => isSelected;
            set
            {
                if (value && !isSelected)
                    select(this);
            }
        }

        public void Mark(bool selected) => SetProperty(ref isSelected, selected, nameof(IsSelected));
    }

    /// <summary>A kind of module, or suits or weapons, and everything that can be done to it.</summary>
    /// <param name="Module">Unknown for on foot gear.</param>
    public sealed record LookupModuleVM(EngineeringModule Module, string Name, int Category)
    {
        public IReadOnlyList<LookupModificationVM> Modifications { get; set; } = [];
    }

    /// <summary>A module's card in the list, with only what the search found.</summary>
    /// <param name="Places">The columns it goes in, counted from 0: with two columns, with three, and so on.</param>
    public sealed record LookupGroupVM(string Name, IReadOnlyList<LookupModificationVM> Modifications, IReadOnlyList<int> Places);

    /// <summary>A button that narrows down the list.</summary>
    public sealed class LookupCategoryVM(int category, string name, Action<LookupCategoryVM> select) : ODObservableObject
    {
        public int Category => category;
        public string Name => name;

        private bool isSelected;
        public bool IsSelected
        {
            get => isSelected;
            set
            {
                if (value && !isSelected)
                    select(this);
            }
        }

        public void Mark(bool selected) => SetProperty(ref isSelected, selected, nameof(IsSelected));
    }

    /// <summary>The page of a modification.</summary>
    /// <param name="Notes">Such as how a merc coin module is bought.</param>
    public sealed record LookupPageVM(string Title, IReadOnlyList<LookupModificationVM> Modifications, string Notes, IReadOnlyList<LookupCardVM> Grades, IReadOnlyList<LookupCardVM> Effects)
    {
        public bool HasEffects => Effects.Count > 0;
    }

    /// <summary>The modifications tab, which looks up what each modification does, costs, and who does it.</summary>
    public sealed class EngineeringLookupVM : ODObservableObject
    {
        /// <summary>After the ones for ships.</summary>
        private const int OnFoot = 4;
        private const int MaxColumns = 4;

        private readonly Func<string, int> getOwned;
        private readonly Func<string, int> getLockerCount;
        private readonly Func<long?> getMercCoins;
        private readonly Func<string, EngineerStanding?> getStanding;
        private readonly Func<EngineeringSearchResult, int, string> add;
        private readonly List<LookupModuleVM> modules;

        /// <param name="add">Adds to the wishlist, and returns the name of the list.</param>
        public EngineeringLookupVM(Func<string, int> getOwned, Func<string, int> getLockerCount, Func<long?> getMercCoins,
                                   Func<string, EngineerStanding?> getStanding, Func<EngineeringSearchResult, int, string> add)
        {
            this.getOwned = getOwned;
            this.getLockerCount = getLockerCount;
            this.getMercCoins = getMercCoins;
            this.getStanding = getStanding;
            this.add = add;

            modules = [.. GetShipModules(), .. GetFootGear()];
            Categories =
            [
                new((int)EngineeringCategory.Hardpoints, Loc.Get("Hardpoints"), Select),
                new((int)EngineeringCategory.UtilityMounts, Loc.Get("Utility Mounts"), Select),
                new((int)EngineeringCategory.CoreInternals, Loc.Get("Core Internals"), Select),
                new((int)EngineeringCategory.OptionalInternals, Loc.Get("Optional Internals"), Select),
                new(OnFoot, Loc.Get("On Foot"), Select),
            ];

            BackCommand = new ODRelayCommand(_ => Close());
            ClearSearchCommand = new ODRelayCommand(_ => SearchText = string.Empty);
            Select(Categories[0]);
        }

        #region List
        public IReadOnlyList<LookupCategoryVM> Categories { get; }
        public IReadOnlyList<LookupGroupVM> Groups { get; private set; } = [];
        public bool NothingFound => Groups.Count == 0;
        public ICommand ClearSearchCommand { get; }

        private string searchText = string.Empty;
        /// <summary>Looks through every category.</summary>
        public string SearchText
        {
            get => searchText;
            set
            {
                if (!SetProperty(ref searchText, value ?? string.Empty))
                    return;

                OnPropertyChanged(nameof(IsSearching));
                Close();
                UpdateGroups();
            }
        }

        public bool IsSearching => !string.IsNullOrWhiteSpace(searchText);

        private void Select(LookupCategoryVM category)
        {
            foreach (var other in Categories)
                other.Mark(other == category);

            searchText = string.Empty;
            OnPropertyChanged(nameof(SearchText));
            OnPropertyChanged(nameof(IsSearching));
            Close();
            UpdateGroups();
        }

        private void UpdateGroups()
        {
            var category = Categories.First(x => x.IsSelected).Category;
            var found = IsSearching ? Search() : [.. modules.Where(x => x.Category == category).Select(x => (x, x.Modifications))];
            var places = GetPlaces([.. found.Select(x => x.Modifications.Count)]);

            Groups = [.. found.Select((x, i) => new LookupGroupVM(x.Module.Name, x.Modifications, places[i]))];
            OnPropertyChanged(nameof(Groups));
            OnPropertyChanged(nameof(NothingFound));
        }

        private List<(LookupModuleVM Module, IReadOnlyList<LookupModificationVM> Modifications)> Search()
        {
            //The same search as the wishlists, so that the same words find the same things
            var ship = EngineeringSearch.Search(searchText, int.MaxValue).Select(x => (x.Option.Module, x.Option.Blueprint?.FDEVName)).ToHashSet();
            var foot = FootEngineering.Search(searchText, int.MaxValue).Where(x => x.Modification != null).Select(x => x.Modification!.FDEVName).ToHashSet();

            //An effect goes with every modification of its module
            return [.. modules.Select(x => (Module: x, Modifications: (IReadOnlyList<LookupModificationVM>)[.. x.Modifications.Where(y =>
                                  y.Blueprint is { } blueprint ? ship.Contains((x.Module, blueprint.FDEVName)) || !blueprint.IsMercModule && ship.Contains((x.Module, null))
                                                               : y.Foot.Any(z => foot.Contains(z.FDEVName)))]))
                              .Where(x => x.Modifications.Count > 0)];
        }

        /// <summary>Puts each card in the shortest column so far, for each number of columns.</summary>
        private static List<int[]> GetPlaces(List<int> rows)
        {
            var places = rows.Select(_ => new int[MaxColumns - 1]).ToList();

            for (var columns = 2; columns <= MaxColumns; columns++)
            {
                var heights = new int[columns];

                for (var i = 0; i < rows.Count; i++)
                {
                    var column = Array.IndexOf(heights, heights.Min());
                    places[i][columns - 2] = column;
                    //The name and the edges take about as much as two rows
                    heights[column] += rows[i] + 2;
                }
            }

            return places;
        }

        private IEnumerable<LookupModuleVM> GetShipModules() =>
            EngineeringSearch.Options.GroupBy(x => x.Module)
                             .Select(options =>
                             {
                                 var module = new LookupModuleVM(options.Key, EngineeringModuleHelper.GetName(options.Key), (int)EngineeringModuleHelper.GetCategory(options.Key));
                                 module.Modifications = [.. options.OrderBy(x => x.Blueprint!.IsMercModule).ThenBy(x => x.Blueprint!.Name, StringComparer.CurrentCulture).ThenBy(x => x.ModuleName, StringComparer.Ordinal)
                                                                   .Select(x => new LookupModificationVM(module, x.Blueprint!.Name + x.ModuleName[module.Name.Length..], x.Blueprint, [], Open))];
                                 return module;
                             })
                             .OrderBy(x => x.Name, StringComparer.CurrentCulture);

        private IEnumerable<LookupModuleVM> GetFootGear() =>
            FootEngineering.Modifications.GroupBy(x => x.Type).OrderBy(x => x.Key)
                           .Select(type =>
                           {
                               var gear = new LookupModuleVM(EngineeringModule.Unknown, type.Key == FootGearType.Suit ? Loc.Get("Suits") : Loc.Get("Weapons"), OnFoot);
                               gear.Modifications = [.. type.GroupBy(x => x.Name).OrderBy(x => x.Key, StringComparer.CurrentCulture)
                                                            .Select(x => new LookupModificationVM(gear, x.Key, null, [.. x.OrderBy(y => y.Maker)], Open))];
                               return gear;
                           });
        #endregion

        #region Page
        private LookupModificationVM? selected;
        public LookupPageVM? Page { get; private set; }
        public bool IsPageOpen => Page != null;
        public ICommand BackCommand { get; }

        private string? added;
        /// <summary>What was added to the wishlist last. Null if nothing has been since the page was opened.</summary>
        public string? Added
        {
            get => added;
            private set => SetProperty(ref added, value);
        }

        private void Close() => Show(null);
        private void Open(LookupModificationVM modification) => Show(modification);

        private void Show(LookupModificationVM? modification)
        {
            if (modification == selected)
                return;

            selected?.Mark(false);
            selected = modification;
            selected?.Mark(true);
            Added = null;
            Page = selected == null ? null : selected.Blueprint is { } blueprint ? CreatePage(selected, blueprint) : CreateFootPage(selected);
            OnPropertyChanged(nameof(Page));
            OnPropertyChanged(nameof(IsPageOpen));
        }

        /// <summary>After materials, merc coins or engineers change.</summary>
        public void Update()
        {
            if (Page == null)
                return;

            foreach (var card in Page.Grades.Concat(Page.Effects))
                card.Update();
        }

        private LookupPageVM CreatePage(LookupModificationVM modification, EngineeringBlueprint blueprint)
        {
            var module = modification.Module.Module;
            var option = new EngineeringOption(module, blueprint);
            var changes = EngineeringChanges.Get(module, blueprint);

            var notes = new List<string>();

            if (EngineeringChanges.GetNote(blueprint.FDEVName) is { } note)
                notes.Add(note);

            if (blueprint.IsMercModule)
                notes.Add(blueprint.MercModulePrice is { } price ? Loc.Format($"Only for the special module that is sold for {price:N0} merc coins. It comes with grade 1, and can't have an experimental effect.")
                                                                : Loc.Get("Only for the special module that is sold for merc coins. It comes with grade 1, and can't have an experimental effect."));

            notes.Add(Loc.Get("Costs are for one roll. An engineer at rank 5 takes as many rolls as the number of the grade."));

            //The first grade of a merc coin module has no recipe
            var grades = Enumerable.Range(1, blueprint.MaxGrade).Select(grade =>
            {
                var recipe = blueprint.Grades.FirstOrDefault(x => x.Grade == grade);
                var rolls = EngineeringRecipes.GetRolls(grade);

                return new LookupCardVM
                {
                    Title = Loc.Format($"Grade {grade}"),
                    Rolls = recipe == null ? null : Loc.Count(rolls, $"{rolls} roll", $"{rolls} rolls"),
                    Note = recipe == null ? Loc.Get("Comes with the module") : null,
                    Stats = GetStats(changes, grade),
                    CostTitle = Loc.Get("Cost of a roll"),
                    Costs = recipe == null ? [] : GetCosts(recipe.Materials, recipe.MercCoins),
                    Engineers = recipe == null ? [] : [.. EngineeringRecipes.EngineersFor(module, grade).OrderBy(x => x.Name, StringComparer.CurrentCulture).Select(x => new LookupEngineerVM(x.Name, GetPlace(x), grade, getStanding))],
                    AddCommand = recipe == null ? null : new ODRelayCommand(_ => Add(new(option, grade, null), grade)),
                    AddTip = Loc.Format($"Adds {blueprint.Name} up to grade {grade} to the wishlist that is open")
                };
            });

            var effects = EngineeringRecipes.EffectsFor(module, blueprint).OrderBy(x => x.Name, StringComparer.CurrentCulture).Select(effect => new LookupCardVM
            {
                Title = effect.Name,
                Note = EngineeringChanges.GetNote(effect.FDEVName),
                Stats = GetStats(EngineeringChanges.Get(module, effect), 1),
                CostTitle = Loc.Get("Cost"),
                Costs = GetCosts(effect.Materials, 0),
                AddCommand = new ODRelayCommand(_ => Add(new(option, blueprint.MaxGrade, effect), blueprint.MaxGrade)),
                AddTip = Loc.Format($"Adds {blueprint.Name} up to grade {blueprint.MaxGrade} with {effect.Name} to the wishlist that is open")
            });

            return new(modification.Module.Name, modification.Module.Modifications, string.Join(" ", notes), [.. grades], [.. effects]);
        }

        private LookupPageVM CreateFootPage(LookupModificationVM modification)
        {
            var cards = modification.Foot.Select(x => new LookupCardVM
            {
                Title = x.Maker?.ToString() ?? modification.Name,
                Note = x.Maker is { } maker ? string.Join(", ", FootEngineering.Gear.Where(y => y.Type == x.Type && y.Maker == maker).Select(y => y.Name)) : null,
                CostTitle = Loc.Get("Cost"),
                Costs = [.. x.Materials.Select(y => new LookupCostVM(FootEngineering.GetMaterial(y.FDEVName)?.Name ?? y.FDEVName, y.Count, null, [], () => getLockerCount(y.FDEVName)))],
                Engineers = [.. FootEngineering.EngineersFor(x.FDEVName).OrderBy(y => y.Name, StringComparer.CurrentCulture).Select(y => new LookupEngineerVM(y.Name, GetPlace(y.Engineer), null, getStanding))]
            });

            return new(modification.Module.Name, modification.Module.Modifications, Loc.Get("It takes a modification slot, and can't be taken off again."), [.. cards], []);
        }

        private static List<LookupStatVM> GetStats(IReadOnlyList<StatChanges> changes, int grade) =>
            [.. changes.Select(x => (x.Name, Change: x.Grades.FirstOrDefault(y => y.Grade == grade)))
                       .Where(x => x.Change is { Text: not "0" })
                       .Select(x => new LookupStatVM(x.Name, x.Change!.Text ?? "?", x.Change.IsBetter))];

        private List<LookupCostVM> GetCosts(MaterialCost[] materials, int mercCoins)
        {
            var costs = materials.Select(x =>
            {
                var material = EliteShipMaterialHelper.GetMaterial(x.FDEVName);
                return new LookupCostVM(material.EnglishName, x.Count, AppIcons.GetMaterialGrade(material.Grade), MaterialSources.GetSources(x.FDEVName), () => getOwned(x.FDEVName));
            }).ToList();

            if (mercCoins > 0)
                costs.Add(new(Loc.Get("Merc coins"), mercCoins, null, [], getMercCoins));

            return costs;
        }

        private static string GetPlace(Engineer engineer) => $"{engineer.System.Name} / {engineer.Base}";

        private void Add(EngineeringSearchResult result, int grade)
        {
            var list = add(result, grade);
            Added = result.Effect is { } effect ? Loc.Format($"{result.Option.Blueprint!.Name} grade {grade} with {effect.Name} added to {list}")
                                                : Loc.Format($"{result.Option.Blueprint!.Name} grade {grade} added to {list}");
        }
        #endregion
    }
}

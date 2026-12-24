using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Stores;
using ODMVVM.Controls;
using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>How many of an item the commander has in each place. Null for a carrier if not known.</summary>
    public sealed record FootItemCounts(int Locker, int Backpack, int? Carrier, int? SquadCarrier)
    {
        public int Total => Locker + Backpack + (Carrier ?? 0) + (SquadCarrier ?? 0);
    }

    /// <summary>The main use of an item. Some for blueprints are also for unlocking engineers.</summary>
    public enum FootItemGroup
    {
        Blueprints,
        Powerplay,
        Unlocks,
        Other
    }

    /// <param name="isForUnlock">Whether any engineer wants some before working with a commander.</param>
    public sealed class FootItemVM(FootItem item, bool isForUnlock) : ODObservableObject
    {
        public FootItem Item => item;
        public bool IsForUnlock => isForUnlock;
        public FootItemGroup Group => item.Use switch
        {
            FootItemUse.Engineering => FootItemGroup.Blueprints,
            FootItemUse.Powerplay => FootItemGroup.Powerplay,
            _ => isForUnlock ? FootItemGroup.Unlocks : FootItemGroup.Other
        };
        public string Name => item.Name;
        public ODIconKind Icon => GetIcon(item);
        public string Details => item.Category == MaterialCategory.None ? GetTypeName(item.Type) : $"{GetTypeName(item.Type)}, {item.Category}";

        public FootItemCounts Counts { get; private set; } = new(0, 0, null, null);
        public int Total => Counts.Total;
        public string Carrier => Describe(Counts.Carrier);
        public string SquadCarrier => Describe(Counts.SquadCarrier);
        /// <summary>By every wishlist.</summary>
        public int Needed { get; private set; }
        public bool IsNeeded => Needed > 0;
        public bool IsShort => Total < Needed;
        public IReadOnlyList<string> Uses { get; private set; } = [];
        /// <summary>Engineers who still want some.</summary>
        public IReadOnlyList<string> Unlocks { get; private set; } = [];
        public bool HasUnlocks => Unlocks.Count > 0;

        public void Update(FootItemCounts counts, IReadOnlyList<MaterialNeed> needs, IReadOnlyList<string> unlocks)
        {
            var uses = needs.Select(x => Loc.Format($"{x.Count} for {x.Wishlist}")).ToList();

            if (counts == Counts && uses.SequenceEqual(Uses) && unlocks.SequenceEqual(Unlocks))
                return;

            Counts = counts;
            Needed = needs.Sum(x => x.Count);
            Uses = uses;
            Unlocks = unlocks;
            //Everything that can change does so together
            OnPropertyChanged(string.Empty);
        }

        private static string Describe(int? count) => count?.ToString("N0") ?? Loc.Get("Not known");

        //The names the game shows
        public static string GetTypeName(FootMaterialType type) => type switch
        {
            FootMaterialType.Item => Loc.Get("Goods"),
            FootMaterialType.Component => Loc.Get("Assets"),
            _ => Loc.Get("Data")
        };

        public static ODIconKind GetIcon(FootMaterialType type) => type switch
        {
            FootMaterialType.Item => ODIconKind.Goods,
            FootMaterialType.Component => ODIconKind.Assets,
            _ => ODIconKind.Data
        };

        public static ODIconKind GetIcon(FootItem item) => item.Category switch
        {
            MaterialCategory.Chemicals => ODIconKind.Chemical,
            MaterialCategory.Circuits => ODIconKind.Circuit,
            MaterialCategory.Tech => ODIconKind.Tech,
            _ => GetIcon(item.Type)
        };
    }

    /// <summary>A button that can be on at the same time as the others.</summary>
    public sealed class FootFilterVM(string name, string details, Func<bool> get, Action<bool> set) : ODObservableObject
    {
        public string Name => name;
        public string Details => details;
        public bool IsOn
        {
            get => get();
            set
            {
                set(value);
                OnPropertyChanged();
            }
        }
    }

    public sealed record FootItemGroupVM(string Name, IReadOnlyList<FootItemVM> Items);

    /// <param name="Kinds">Different items held.</param>
    public sealed record FootUseVM(string Name, int Kinds, int Count);

    public sealed class FootMaterialCardVM(FootMaterialType type) : ODObservableObject
    {
        public FootMaterialType Type => type;
        public string Name => FootItemVM.GetTypeName(type);
        public ODIconKind Icon => FootItemVM.GetIcon(type);
        public string Summary { get; private set; } = string.Empty;
        public IReadOnlyList<FootUseVM> Breakdown { get; private set; } = [];
        public IReadOnlyList<FootItemGroupVM> Groups { get; private set; } = [];
        public bool IsEmpty => Groups.Count == 0;

        /// <param name="items">Every item of this type. The table at the top always counts all of them.</param>
        public void Update(IReadOnlyCollection<FootItemVM> items, Func<FootItemVM, bool> isShown)
        {
            var breakdown = Enum.GetValues<FootItemGroup>()
                                .Select(group => (Group: group, Held: items.Where(x => x.Group == group && x.Total > 0).ToList()))
                                .Select(x => new FootUseVM(GetGroupName(x.Group), x.Held.Count, x.Held.Sum(y => y.Total)))
                                .ToList();

            if (!breakdown.SequenceEqual(Breakdown))
            {
                Breakdown = breakdown;
                Summary = Loc.Format($"{breakdown.Sum(x => x.Count):N0} held");
                OnPropertyChanged(nameof(Breakdown));
                OnPropertyChanged(nameof(Summary));
            }

            var groups = items.Where(isShown)
                              .GroupBy(x => (x.Group, x.Item.Category))
                              .OrderBy(x => x.Key)
                              .Select(x => new FootItemGroupVM(x.Key.Category == MaterialCategory.None ? GetGroupName(x.Key.Group) : x.Key.Category.ToString(),
                                                               [.. x.OrderBy(y => y.Name, StringComparer.CurrentCultureIgnoreCase)]))
                              .ToList();

            //Only when there is something different to show, so that the list doesn't jump
            if (groups.Count == Groups.Count && groups.Zip(Groups).All(x => x.First.Name == x.Second.Name && x.First.Items.SequenceEqual(x.Second.Items)))
                return;

            Groups = groups;
            OnPropertyChanged(nameof(Groups));
            OnPropertyChanged(nameof(IsEmpty));
        }

        private static string GetGroupName(FootItemGroup group) => group == FootItemGroup.Unlocks ? Loc.Get("Engineer unlocks") : group.ToString();
    }

    /// <summary>The foot materials tab.</summary>
    public sealed class FootMaterialsVM
    {
        private readonly SettingsStore settings;
        private readonly Func<string, bool> isForUnlock;
        private readonly Dictionary<string, FootItemVM> items;

        /// <param name="isForUnlock">Whether any engineer wants an item before working with a commander, by its name.</param>
        public FootMaterialsVM(SettingsStore settings, Func<string, bool> isForUnlock)
        {
            this.settings = settings;
            this.isForUnlock = isForUnlock;
            //The game uses another name for Biological Sample, which is also on the list
            items = FootItems.All.Where(x => !x.FDEVName.Equals("biologicalsample", StringComparison.OrdinalIgnoreCase))
                                 .Select(CreateItem)
                                 .Where(x => x.Group != FootItemGroup.Other)
                                 .ToDictionary(x => x.Item.FDEVName, StringComparer.OrdinalIgnoreCase);

            Filters =
            [
                CreateFilter(Loc.Get("In stock"), Loc.Get("Leave out what you have none of"), FootMaterialFilter.InStock),
                CreateFilter(Loc.Get("Blueprints"), Loc.Get("Used for upgrades and modifications"), FootMaterialFilter.Blueprints),
                CreateFilter(Loc.Get("Engineer unlocks"), Loc.Get("Wanted by an engineer before they will work with you"), FootMaterialFilter.Unlocks),
                CreateFilter(Loc.Get("Powerplay"), Loc.Get("Handed in for Powerplay"), FootMaterialFilter.Powerplay),
                CreateFilter(Loc.Get("Other"), Loc.Get("Not used for anything above. Only lists what you have"), FootMaterialFilter.Other),
            ];
        }

        public IReadOnlyList<FootFilterVM> Filters { get; }

        private FootMaterialFilter Filter
        {
            get => settings.EngineeringViewSettings.FootMaterialFilter;
            set => settings.EngineeringViewSettings.FootMaterialFilter = value;
        }

        private FootItemVM CreateItem(FootItem item) => new(item, isForUnlock(item.Name));

        private FootFilterVM CreateFilter(string name, string details, FootMaterialFilter filter) => new(name, details, () => Filter.HasFlag(filter), on =>
        {
            Filter = on ? Filter | filter : Filter & ~filter;
            UpdateCards();
        });

        private bool IsShown(FootItemVM item)
        {
            if (Filter.HasFlag(FootMaterialFilter.InStock) && item.Total == 0)
                return false;

            //With no use chosen, everything for engineering is listed, and anything else only while there are some
            if ((Filter & ~FootMaterialFilter.InStock) == FootMaterialFilter.None)
                return item.Group == FootItemGroup.Blueprints || item.Total > 0;

            return Filter.HasFlag(FootMaterialFilter.Blueprints) && item.Group == FootItemGroup.Blueprints
                   || Filter.HasFlag(FootMaterialFilter.Unlocks) && item.IsForUnlock
                   || Filter.HasFlag(FootMaterialFilter.Powerplay) && item.Group == FootItemGroup.Powerplay
                   || Filter.HasFlag(FootMaterialFilter.Other) && item.Group == FootItemGroup.Other && item.Total > 0;
        }

        private void UpdateCards()
        {
            foreach (var card in Cards)
                card.Update([.. items.Values.Where(x => x.Item.Type == card.Type)], IsShown);
        }

        public IReadOnlyList<FootMaterialCardVM> Cards { get; } = [new(FootMaterialType.Item), new(FootMaterialType.Component), new(FootMaterialType.Data)];

        /// <param name="carrier">Null if not known.</param>
        /// <param name="squadCarrier">Null if not known.</param>
        /// <param name="getUnlocks">What locked engineers want an item for, by its name.</param>
        public void Update(IReadOnlyDictionary<string, int> locker, IReadOnlyDictionary<string, int> backpack,
                           IReadOnlyDictionary<string, int>? carrier, IReadOnlyDictionary<string, int>? squadCarrier,
                           IReadOnlyDictionary<string, IReadOnlyList<MaterialNeed>> needed, Func<string, IReadOnlyList<string>> getUnlocks)
        {
            foreach (var name in new[] { locker, backpack, carrier, squadCarrier }.SelectMany(x => x?.Keys ?? []))
            {
                if (!items.ContainsKey(name) && FootItems.Get(name) is { } item)
                    items[name] = CreateItem(item);
            }

            foreach (var (name, item) in items)
            {
                item.Update(new(locker.GetValueOrDefault(name), backpack.GetValueOrDefault(name), carrier == null ? null : carrier.GetValueOrDefault(name),
                                squadCarrier == null ? null : squadCarrier.GetValueOrDefault(name)),
                            needed.GetValueOrDefault(name, []), getUnlocks(item.Name));
            }

            UpdateCards();
        }
    }
}

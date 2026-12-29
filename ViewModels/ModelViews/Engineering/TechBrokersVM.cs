using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    public sealed record BrokerFilterVM(BrokerFilter Filter, string Name)
    {
        public override string ToString() => Name;
    }

    /// <summary>What technology brokers sell, with the one whose details are shown.</summary>
    public sealed class TechBrokersVM : ODObservableObject
    {
        private readonly IReadOnlyList<BrokerItemVM> all;
        private readonly Func<EngineeringViewSettings> settings;
        private readonly Func<BrokerItem, string> addToWishlist;

        private Position? position;
        private string? system;

        /// <param name="mark">Marks something as unlocked or not.</param>
        /// <param name="addToWishlist">Gives the name of the wishlist.</param>
        /// <param name="showSites">Opens the Guardian sites tab for an item.</param>
        public TechBrokersVM(Func<EngineeringViewSettings> settings, Action<BrokerItem, bool> mark, Func<BrokerItem, string> addToWishlist, Action<BrokerItem> showSites,
                             SpanshClient spansh, Action<string> copy)
        {
            this.settings = settings;
            this.addToWishlist = addToWishlist;

            all = [.. TechBrokers.All.Select(x => new BrokerItemVM(x, mark, Add, showSites, spansh, copy))];
            selected = all[0];
            Items = new ListCollectionView(all.ToList()) { Filter = x => IsShown((BrokerItemVM)x) };
            Items.GroupDescriptions.Add(new PropertyGroupDescription(nameof(BrokerItemVM.Section)));
            ClearSearchCommand = new ODRelayCommand(_ => SearchText = string.Empty);
        }

        public ICommand ClearSearchCommand { get; }
        public ListCollectionView Items { get; }
        public bool NothingFound => Items.IsEmpty;

        public IReadOnlyList<BrokerFilterVM> Filters { get; } =
        [
            new(BrokerFilter.Everything, Loc.Get("Everything")),
            new(BrokerFilter.Unlocks, Loc.Get("Unlocks")),
            new(BrokerFilter.Purchases, Loc.Get("Purchases"))
        ];

        public BrokerFilterVM SelectedFilter
        {
            get => Filters.FirstOrDefault(x => x.Filter == settings().BrokerFilter) ?? Filters[0];
            set
            {
                if (value == null || value.Filter == settings().BrokerFilter)
                    return;

                settings().BrokerFilter = value.Filter;
                OnPropertyChanged();
                UpdateItems();
            }
        }

        public bool HideUnlocked
        {
            get => settings().HideUnlockedBrokerItems;
            set
            {
                settings().HideUnlockedBrokerItems = value;
                OnPropertyChanged();
                UpdateItems();
            }
        }

        private string searchText = string.Empty;
        public string SearchText
        {
            get => searchText;
            set
            {
                if (!SetProperty(ref searchText, value ?? string.Empty))
                    return;

                found = string.IsNullOrWhiteSpace(searchText) ? null : [.. TechBrokers.Search(searchText)];
                OnPropertyChanged(nameof(IsSearching));
                UpdateItems();
            }
        }
        public bool IsSearching => SearchText.Length > 0;
        //Null for not searching
        private HashSet<BrokerItem>? found;

        private bool IsShown(BrokerItemVM item) =>
            (found == null || found.Contains(item.Item))
            && settings().BrokerFilter switch { BrokerFilter.Unlocks => item.IsUnlock, BrokerFilter.Purchases => item.IsPurchase, _ => true }
            && !(HideUnlocked && item.IsUnlocked);

        private void UpdateItems()
        {
            Items.Refresh();
            OnPropertyChanged(nameof(NothingFound));
            OnPropertyChanged(nameof(Selected));
        }

        private BrokerItemVM selected;
        /// <summary>Kept while a filter hides it.</summary>
        public BrokerItemVM? Selected
        {
            get => selected;
            set
            {
                //The list clears it when its items change
                if (value == null || value == selected)
                    return;

                selected = value;
                AddedTo = null;
                selected.UpdatePlaces(position, system);
                OnPropertyChanged();
                OnPropertyChanged(nameof(AddedTo));
            }
        }

        /// <summary>Opens an item, even if the list hides it.</summary>
        public void Select(BrokerItem item) => Selected = all.First(x => x.Item == item);

        /// <summary>Such as "Added to Wishlist 2". Null until something is added.</summary>
        public string? AddedTo { get; private set; }

        private void Add(BrokerItem item)
        {
            AddedTo = Loc.Format($"Added to {addToWishlist(item)}");
            OnPropertyChanged(nameof(AddedTo));
        }

        public string Summary { get; private set; } = string.Empty;

        public void Update(Func<BrokerItem, BrokerUnlock> getUnlock, Func<BrokerItem, IEnumerable<BrokerDeal>> getDeals, Func<string, int> material, Func<string, CommodityStock> commodity, Position? position, string? system)
        {
            var shown = all.Where(IsShown).ToList();

            foreach (var item in all)
                item.Update(getUnlock(item.Item), [.. getDeals(item.Item)], material, commodity);

            if (this.position?.Equals(position) != true || !selected.HasPlaces)
            {
                this.position = position;
                this.system = system;
                selected.UpdatePlaces(position, system);
            }

            var unlocks = all.Count(x => x.IsUnlock);
            Summary = Loc.Format($"{all.Count(x => x.IsUnlocked)} of {unlocks} unlocks recorded");
            OnPropertyChanged(nameof(Summary));

            //Not every time, as it scrolls the list
            if (!shown.SequenceEqual(all.Where(IsShown)))
                UpdateItems();
        }
    }
}

using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>A row in the search results for something from a technology broker.</summary>
    public sealed class BrokerResultVM(BrokerItem item, bool isUnlocked, Action<BrokerItem> add)
    {
        public BrokerItem Item => item;
        public string Name => item.Name;
        public string Kind => item.IsPurchase ? Loc.Get("(tech broker purchase)") : isUnlocked ? Loc.Get("(already unlocked)") : Loc.Get("(tech broker unlock)");
        public ICommand AddCommand { get; } = new ODRelayCommand(_ => add(item));
    }

    /// <summary>An unlock or purchase on the wishlist.</summary>
    public sealed class BrokerWishlistItemVM : ODObservableObject
    {
        private readonly Action changed;

        public BrokerWishlistItemVM(BrokerWishlistItem item, BrokerItem broker, Action changed, Action<BrokerWishlistItemVM> remove, Action<BrokerItem> show)
        {
            Item = item;
            Broker = broker;
            this.changed = changed;
            RemoveCommand = new ODRelayCommand(_ => remove(this));
            MoreCommand = new ODRelayCommand(_ => Count++);
            FewerCommand = new ODRelayCommand(_ => Count--, _ => Count > 1);
            ShowCommand = new ODRelayCommand(_ => show(broker));
        }

        public BrokerWishlistItem Item { get; }
        public BrokerItem Broker { get; }
        public string Name => Broker.Name;
        public bool IsPurchase => Broker.IsPurchase;
        public string Kind => IsPurchase ? Loc.Get("Tech broker purchase") : Loc.Get("Tech broker unlock");
        public string SoldAt => BrokerItemVM.GetSoldAt(Broker.SoldAt);

        public ICommand RemoveCommand { get; }
        public ICommand MoreCommand { get; }
        public ICommand FewerCommand { get; }
        /// <summary>Opens it on the tech brokers tab.</summary>
        public ICommand ShowCommand { get; }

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

        public bool IsDone { get; private set; }

        private bool isReady;
        /// <summary>Everything for this row alone is there.</summary>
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

        private string? note;
        /// <summary>How many of them have been bought. Null if there is nothing to say.</summary>
        public string? Note
        {
            get => note;
            private set => SetProperty(ref note, value);
        }

        private bool isShown = true;
        /// <summary>False while it is done and the list hides those.</summary>
        public bool IsShown
        {
            get => isShown;
            set => SetProperty(ref isShown, value);
        }

        /// <param name="left">How many are still to be paid for.</param>
        public void UpdateStatus(int left, Func<string, int> material, Func<string, CommodityStock> commodity)
        {
            IsDone = left == 0;
            Note = left > 0 && left < Count ? Loc.Format($"{Count - left} of {Count} bought") : null;

            var missing = Broker.Materials.Count(x => material(x.FDEVName) < x.Count * left) + Broker.Commodities.Count(x => commodity(x.FDEVName).Total < x.Count * left);
            IsReady = missing == 0;
            Status = IsDone ? IsPurchase ? Loc.Get("Bought") : Loc.Get("Unlocked")
                : missing == 0 ? Loc.Get("Have everything for it") : missing == 1 ? Loc.Get("Short of 1 material") : Loc.Format($"Short of {missing} materials");
        }
    }

    /// <summary>A commodity the wishlist needs. Made again whenever anything changes.</summary>
    public sealed class WishlistCommodityVM(WishlistCommodity commodity, string name, CommodityStock stock)
    {
        public string Name => name;
        public int Owned => stock.Total;
        public int Needed => commodity.Needed;
        public bool IsReady => Owned >= Needed;
        public string? Status => stock.Carrier > 0 ? stock.Text : null;
        //For the tooltip
        public string Storage => stock.Text;
        public IReadOnlyList<string> Uses => [.. commodity.Uses.Select(x => Loc.Format($"{x.Count} for {WishlistItemVM.GetDescription(x)}"))];
    }
}

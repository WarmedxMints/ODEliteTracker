using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Trade
{
    public sealed class CommodityTradeStackInfo : ODObservableObject
    {
        private readonly IEnumerable<TradeMissionVM> missions;
        //Held here so the boost settings only keep a weak reference to this view model
        private readonly EventHandler boostChanged;

        public CommodityTradeStackInfo(IEnumerable<TradeMissionVM> missions)
        {
            this.missions = missions;
            FdevCommodity = missions.First().FdevCommodity;
            Commodity = missions.First().Commodity_Localised;
            MissionCountInt = missions.Count();

            int commodityCount = 0;
            int deliveredCount = 0;

            foreach (var mission in missions)
            {
                commodityCount += mission.Count;
                deliveredCount += mission.ItemsDelivered;
            }

            CommodityCountInt = commodityCount;
            DeliveredCountInt = deliveredCount;
            RemainingCountInt = commodityCount - deliveredCount;

            UpdateValue();
            boostChanged = OnBoostChanged;
            missions.First().Boost.Subscribe(boostChanged);
        }

        private void OnBoostChanged(object? sender, System.EventArgs e)
        {
            UpdateValue();
        }

        private void UpdateValue()
        {
            int value = missions.Sum(x => x.DisplayReward);
            ValueInt = value;
            CreditPerTInt = CommodityCountInt == 0 ? 0 : value / CommodityCountInt;
            OnPropertyChanged(nameof(Value));
            OnPropertyChanged(nameof(CreditPerT));
        }
        public string FdevCommodity { get; }
        public string Commodity { get; }
        public string CommodityCount => $"{CommodityCountInt:N0}";
        public int CommodityCountInt { get; }
        public string MissionCount => $"{MissionCountInt:N0}";
        public int MissionCountInt { get; }
        public string DeliveredCount => $"{DeliveredCountInt:N0}";
        public int DeliveredCountInt { get; }
        public string RemainingCount => $"{CommodityCountInt - DeliveredCountInt:N0}";
        public int RemainingCountInt { get; }
        public string Value => $"{ValueInt:N0}";
        public int ValueInt { get; private set; }
        public string CreditPerT => $"{CreditPerTInt:N0} cr";
        public int CreditPerTInt { get; private set; }
        public string CarrierStock => CarrierStockInt == 0 ? string.Empty : $"{CarrierStockInt:N0}";

        private long carrierStockInt;
        public long CarrierStockInt
        {
            get => carrierStockInt;
            set
            {
                carrierStockInt = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CarrierStock));
            }
        }
        public string CarrierDiff => CarrierStockInt == 0 ? string.Empty : $"{CarrierDiffInt:N0}";

        private long carrierDiffInt;
        public long CarrierDiffInt
        {
            get => carrierDiffInt;
            set
            {
                carrierDiffInt = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CarrierDiff));
            }
        }
    }
}
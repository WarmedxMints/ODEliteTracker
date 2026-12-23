using ODEliteTracker.Models.FleetCarrier;
using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Stores
{
    public sealed partial class FleetCarrierDataStore
    {
        private async void JournalManager_CAPILive(object? sender, bool e) => await OnCAPILive(sender, e).ConfigureAwait(false);

#if DEBUG
#pragma warning disable CS1998 // Async method lacks 'await' operators and will run synchronously
#endif
        private async Task OnCAPILive(object? s, bool e)
        {
            if (e == false)
                return;

            await UpdatePersonalCarrierCargo();
            await UpdateSquadronCarrierCargo();
        }

        public async Task UpdatePersonalCarrierCargo()
        {
            if (journalManager == null)
            {
                return;
            }
            var capiCarrier = await journalManager.GetCAPICarrier();
            if (capiCarrier == null || personalCarrierData != null && personalCarrierData.CarrierID != capiCarrier.Market.Id)
            {
                return;
            }
            capiCarrier.Capacity.totalCapacity = 25000;
            UpdateCarrier(ref personalCarrierData, capiCarrier);

            if (personalCarrierData == null)
                return;
            FireCarrierStockUpdatedEventsIfLive(CarrierType.Personal);
        }

        public async Task UpdateSquadronCarrierCargo()
        {
            if (journalManager == null)
            {
                return;
            }
            var squadron = await journalManager.GetCAPISquadron();
            if (squadron == null || squadron.SquadronCarrier == null)
            {
                return;
            }
            squadron.SquadronCarrier.Capacity.totalCapacity = 60000;
            UpdateCarrier(ref squadCarrierData, squadron.SquadronCarrier);

            if (squadCarrierData == null)
                return;

            //Members can only take from the bank. The carrier's locker is what its market has
            squadCarrierData.FootItems = squadron.GetBankItems();

            FireCarrierStockUpdatedEventsIfLive(CarrierType.Squadron);
        }

        private static void UpdateCarrier(ref FleetCarrier? carrier, ODCapi.Models.CAPIFleetCarrier capiCarrier)
        {
            carrier ??= new(capiCarrier);

            carrier.FuelLevel = capiCarrier.Fuel;
            carrier.Balance = capiCarrier.Balance;
            carrier.StarSystem = capiCarrier.CurrentStarSystem;
            var cargo = new List<CarrierCommodity>();

            foreach (var item in capiCarrier.Cargo)
            {
                var value = EliteCommodityHelpers.GetCommodityFromPartial(item.Commodity, item.LocalName);

                var known = cargo.FirstOrDefault(x => x.commodity == value && item.Stolen == x.Stolen);

                if (known == null)
                {
                    known = new(value, item.Stolen, 0);
                    cargo.Add(known);
                }
                known.StockCount += item.Qty;
            }

            foreach (var item in capiCarrier.Orders.Commodities.Sales)
            {
                //We don't care about black market items
                if (item.BlackMarket)
                    continue;

                var value = EliteCommodityHelpers.GetCommodityFromPartial(item.Name, item.Name);

                var known = cargo.FirstOrDefault(x => x.commodity == value);

                if (known == null)
                {
                    known = new(value, false, item.Price);
                    cargo.Add(known);
                }

                known.BuyOrderCount += item.Outstanding;
            }

            foreach (var item in capiCarrier.Orders.Commodities.Purchases)
            {
                //We don't care about black market items
                if (item.BlackMarket)
                    continue;
                var value = EliteCommodityHelpers.GetCommodityFromPartial(item.Name, item.Name);

                var known = cargo.FirstOrDefault(x => x.commodity == value);

                if (known == null)
                {
                    known = new(value, false, 0);
                    cargo.Add(known);
                }

                known.BuyOrderCount += item.Outstanding;
            }

            carrier.Stock = cargo;
            carrier.FootItems = GetFootItems(capiCarrier.CarrierLocker);
        }

        private static Dictionary<string, int> GetFootItems(ODCapi.Models.CarrierLocker? locker)
        {
            var items = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var (type, list) in new[] { (FootMaterialType.Component, locker?.Assets), (FootMaterialType.Item, locker?.Goods), (FootMaterialType.Data, locker?.Data) })
            {
                //The same item can be listed more than once
                foreach (var item in list ?? [])
                {
                    if (string.IsNullOrEmpty(item.Name))
                        continue;

                    FootItems.Learn(item.Name, item.LocalName, type);
                    items[item.Name] = items.GetValueOrDefault(item.Name) + item.Quantity;
                }
            }

            return items;
        }
    }
}

using EliteJournalReader.Events;
using ODEliteTracker.Models.FleetCarrier;
using ODEliteTracker.Models.Market;
using ODMVVM.Helpers;

namespace ODEliteTracker.Stores
{
    public sealed partial class FleetCarrierDataStore
    {
        private bool ProcessCarrierTradeOrder(ref FleetCarrier? carrierData, CarrierTradeOrderEvent.CarrierTradeOrderEventArgs carrierTradeOrder, CarrierType carrierType)
        {
            if (carrierData == null)
                return false;

            var commodity = EliteCommodityHelpers.GetCommodityFromPartial(carrierTradeOrder.Commodity, string.IsNullOrEmpty(carrierTradeOrder.Commodity_Localised) ? carrierTradeOrder.Commodity : carrierTradeOrder.Commodity_Localised);

            if (commodity.Id == 0)
                return false;
            var known = carrierData.Stock.FirstOrDefault(x => x.commodity == commodity && x.Stolen == false);

            if (carrierTradeOrder.CancelTrade)
            {
                if (known != null)
                {
                    known.BuyOrderCount = 0;
                    known.SalePrice = 0;
                    if (known.StockCount <= 0)
                    {
                        carrierData.Stock.Remove(known);
                    }
                    FireCarrierStockUpdatedEventsIfLive(carrierType);
                }
                return false;
            }
            var salePrice = carrierTradeOrder.SaleOrder > 0 ? carrierTradeOrder.Price : 0;
            if (known == null)
            {
                known = new CarrierCommodity(commodity, false, salePrice);
                carrierData.Stock.Add(known);
            }
            known.SalePrice = salePrice;
            known.BuyOrderCount = carrierTradeOrder.PurchaseOrder;

            FireCarrierStockUpdatedEventsIfLive(carrierType);
            return true;
        }

        private void FireCarrierStockUpdatedEventsIfLive(CarrierType carrierType)
        {
            if (!IsLive || carrierType == CarrierType.Unkown)
                return;

            switch (carrierType)
            {
                case CarrierType.Personal:
                    if (personalCarrierData == null)
                        return;
                    PersonalCarrierUpdated?.Invoke(this, personalCarrierData);
                    PersonalCarrierStockUpdated?.Invoke(this, personalCarrierData);
                    if (carrierType == SwitchableCarrierType)
                        SwitchableCarrierStockUpdated?.Invoke(this, personalCarrierData);
                    break;
                case CarrierType.Squadron:
                    if (squadCarrierData == null)
                        return;
                    SquadCarrierUpdated?.Invoke(this, squadCarrierData);
                    SquadCarrierStockUpdated?.Invoke(this, squadCarrierData);
                    if (carrierType == SwitchableCarrierType)
                        SwitchableCarrierStockUpdated?.Invoke(this, squadCarrierData);
                    break;
            }
        }

        private static bool TransferCargo(ref FleetCarrier carrier, string type, string typeLocalised, int value, bool stolen)
        {
            if (carrier == null)
                return false;

            var commodity = EliteCommodityHelpers.GetCommodityFromPartial(type, typeLocalised);

            var known = carrier.Stock.FirstOrDefault(x => x.commodity == commodity && x.Stolen == stolen);

            if (known != null)
            {
                known.StockCount += value;
                //if (known.StockCount <= 0 && known.SalePrice <= 0)
                //    CarrierData?.Stock.Remove(known);
                return true;
            }

            if (known == null && value > 0)
            {
                carrier.Stock.Add(new CarrierCommodity(commodity, stolen, 0) { StockCount = value });
                return true;
            }
            //If we are still null then check for stolen shite on board as the transfere event doesn't tell us if it is
            known = carrier.Stock.FirstOrDefault(x => x.commodity == commodity && x.Stolen == true);
            if (known != null)
            {
                known.StockCount += value;
                if (known.StockCount <= 0)
                    carrier?.Stock.Remove(known);
                return true;
            }
            return false;
        }

        private void OnMarketEvent(object? sender, StationMarket? e)
        {
            if (e == null)
                return;
            if (!GetCarrier(e.MarketID, out var carrier, out var carrierType))
                return;

            var stockUpdated = false;

            foreach (var item in e.ItemsForSale)
            {
                var commodity = EliteCommodityHelpers.GetCommodityDetails(item.Name);

                var known = carrier.Stock.FirstOrDefault(x => x.commodity == commodity && x.Stolen == false);

                if (known == null)
                {
                    known = new CarrierCommodity(commodity, stolen: false, item.SellPrice);
                    carrier.Stock.Add(known);
                }

                known.StockCount = item.Stock;
                stockUpdated = true;

                //If the item is now out of stock
                //if (known.StockCount <= 0)
                //{
                //    carrierData.Stock.Remove(known);
                //}
            }

            //Make a copy of the current carrier items for purchase
            var carrierPurchases = carrier.Stock.Where(x => x.BuyOrderCount > 0).ToList();

            foreach (var item in e.ItemsForPurchase)
            {
                var commodity = EliteCommodityHelpers.GetCommodityDetails(item.Name);

                var inStock = carrier.Stock.FirstOrDefault(x => x.commodity == commodity && x.Stolen == false);
                //If we somehow missed the purchase order creation
                if (inStock == null)
                {
                    inStock = new CarrierCommodity(commodity, stolen: false, 0)
                    {
                        BuyOrderCount = item.Demand
                    };
                    carrier.Stock.Add(inStock);
                    stockUpdated = true;
                }

                //The amount the order was set for minus the amount in demand now
                var stockToAdd = inStock.BuyOrderCount - item.Demand;
                inStock.BuyOrderCount = item.Demand;

                //remove the item from our copied list
                carrierPurchases.Remove(inStock);
                //If nothing has been sold, carry on
                if (stockToAdd <= 0)
                {
                    continue;
                }
                inStock.StockCount += stockToAdd;
                stockUpdated = true;
            }

            //If we still have outstanding purchases that were not found in the market event
            //then another commander must have filled the order
            if (carrierPurchases.Count > 0)
            {
                foreach (var item in carrierPurchases)
                {
                    item.StockCount += item.BuyOrderCount;
                    item.BuyOrderCount = 0;
                }
                stockUpdated = true;
            }

            if (IsLive && stockUpdated)
            {
                switch (carrierType)
                {
                    case CarrierType.Unkown:
                        return;
                    case CarrierType.Personal:
                        PersonalCarrierStockUpdated?.Invoke(this, carrier);
                        break;
                    case CarrierType.Squadron:
                        SquadCarrierStockUpdated?.Invoke(this, carrier);
                        break;
                }

                //This could be the market of either carrier
                if (carrierType == SwitchableCarrierType)
                    SwitchableCarrierStockUpdated?.Invoke(this, carrier);
            }
        }
    }
}

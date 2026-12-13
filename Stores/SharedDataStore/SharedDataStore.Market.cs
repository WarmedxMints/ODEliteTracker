using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Database;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Managers;
using ODEliteTracker.Models;
using ODEliteTracker.Models.BGS;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.EventArgs;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Market;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Notifications;
using ODEliteTracker.Notifications.ScanNotification;
using ODEliteTracker.Services;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using ODMVVM.Helpers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using Station = ODEliteTracker.Models.Galaxy.Station;

namespace ODEliteTracker.Stores
{
    public sealed partial class SharedDataStore
    {
        private void UpdateMarkets(StationMarket? market)
        {
            if (market != null)
            {
                CurrentMarket = market.Clone();
                if (CurrentMarket != null)
                    CurrentMarket.StationName = CurrentBody_Station ?? market.StationName;
                MarketEvent?.Invoke(this, CurrentMarket);

                var watched = WatchedMarkets.FirstOrDefault(x => x.MarketID == market.MarketID);

                if (watched != null)
                {
                    watched.UpdatePurchaseOrders(market);
                    WatchedMarketUpdated?.Invoke(this, watched);
                }
            }
        }

        private string CheckForCarrierNames(string stationType, string stationName, ulong marketId)
        {
            if (stationType == "FleetCarrier" && carrierNames.TryGetValue(stationName, out var carrierName))
            {
                if (carrierNamesByMarketID.ContainsKey(marketId))
                {
                    carrierNamesByMarketID[marketId] = carrierName;
                    return carrierName;
                }

                carrierNamesByMarketID.TryAdd(marketId, stationName);
            }
            return stationName;
        }

        #region Watched Markets
        public void AddRemoveWatchedMarket(ulong marketId)
        {
            var known = WatchedMarkets.FirstOrDefault(x => x.MarketID == marketId);

            if (known != null)
            {
                databaseProvider.RemoveWatchedMarket(known, settings.SelectedCommanderID);
                WatchedMarkets.Remove(known);
                WatchedMarketsUpdated?.Invoke(this, new(MarketStatus.Removed, known));
                return;
            }

            if (CurrentMarket != null && marketId == CurrentMarket.MarketID)
            {
                known = new WatchedMarket(CurrentMarket);
                databaseProvider.AddWatchedMarket(known, settings.SelectedCommanderID);
                WatchedMarkets.Add(known);
                WatchedMarketsUpdated?.Invoke(this, new(MarketStatus.Added, known));
            }
        }
        #endregion

        public void IgnoreAllBounties()
        {
            foreach (var bounty in bountiesManager.GetBounties())
            {
                bountiesManager.AddIgnoredBounty(settings.SelectedCommanderID, bounty.FactionName);
            }
            FireBountiesChangedIfLive();
        }

        public void AddIgnoredBountyFaction(string factionName)
        {
            bountiesManager.AddIgnoredBounty(settings.SelectedCommanderID, factionName);
            FireBountiesChangedIfLive();
        }

        public void RemoveIgnoreBountyFaction(string factionName)
        {
            bountiesManager.RemovedIgnoreBounty(settings.SelectedCommanderID, factionName);
            FireBountiesChangedIfLive();
        }

        public List<BountyClaims> GetBounties()
        {
            return bountiesManager.GetBounties();
        }

        private void FireBountiesChangedIfLive()
        {
            if (IsLive)
            {
                BountiesUpdated?.Invoke(this, EventArgs.Empty);
            }
        }

        public Tuple<IEnumerable<MaterialTrader>, IEnumerable<MaterialTrader>, IEnumerable<MaterialTrader>> GetNearestTraders()
        {
            //This should never happen if we have any logs
            if (CurrentSystem == null)
                return Tuple.Create(Enumerable.Empty<MaterialTrader>(), Enumerable.Empty<MaterialTrader>(), Enumerable.Empty<MaterialTrader>());

            return materialTraderService.GetNearestTraders(CurrentSystem.Position);
        }

        public void UpdateColonisationWishListItem(ColonisationBuildWishListItem item)
        {
            if (colonisationWishList.ContainsKey(item.Build))
            {
                colonisationWishList[item.Build] = item.Count;

                if (item.Count <= 0)
                    colonisationWishList.Remove(item.Build);
                return;
            }

            colonisationWishList.TryAdd(item.Build, item.Count);
        }
    }
}

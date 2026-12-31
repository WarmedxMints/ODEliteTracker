using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Database;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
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
using ODExobiology;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using ODMVVM.Docking;
using ODMVVM.Helpers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using Station = ODEliteTracker.Models.Galaxy.Station;

namespace ODEliteTracker.Stores
{
    public sealed partial class SharedDataStore
    {
        #region Session and game state
        private void HandleFileheader(FileheaderEvent.FileheaderEventArgs fileheader)
        {
            odyssey = fileheader.Odyssey;
        }

        private void HandleLoadGame(LoadGameEvent.LoadGameEventArgs loadGame)
        {
            SetAssignedPad(null);
            CurrentBody = null;
            LastLoginTime = loadGame.Timestamp;
            if (IsLive)
                notificationService.ForgetShownShips();
            UpdateCurrentSystem(null);
            UpdateCurrentBody_Station(string.Empty);
            CurrentMarketID = 0;
        }

        private void HandleGameModeChange(GameModeChangeEvent.GameModeChangeEventArgs gameModeChangeEvent)
        {
            inMainGame = gameModeChangeEvent.GameMode == "MainGame";
        }

        private void HandleCommander(CommanderEvent.CommanderEventArgs commander)
        {
            LastLoginTime = commander.Timestamp;
        }

        private void HandlePowerplay(PowerplayEvent.PowerplayEventArgs powerPlay)
        {
            commanderPower = powerPlay.Power;
        }

        private void HandleDied(DiedEvent.DiedEventArgs died)
        {
            SetAssignedPad(null);
            if (!inMainGame)
                return;
            CurrentBioItem = null;
            bountiesManager.Reset();

            if (onFoot == false)
            {
                var unsold = systems.Where(x => x.Value.UnsoldCount > 0);

                foreach (var unsoldSystem in unsold)
                {
                    unsoldSystem.Value.MarkBodiesLost();
                }
            }

            var unSoldExo = systems.Values.Where(x => x.HasUnsoldExo(DateTime.MinValue));

            foreach (var unSold in unSoldExo)
            {
                unSold.MarkExoLost();
            }
        }
        #endregion

        #region Navigation and location
        private void HandleFSDJump(FSDJumpEvent.FSDJumpEventArgs fsdJump)
        {
            SetAssignedPad(null);
            if (fsdJump.SystemAddress != CurrentSystem?.Address)
                stationTypes.Clear();
            if (!fsdJump.Multicrew)
                RecordSystemVisit(fsdJump.SystemAddress, fsdJump.Timestamp);
            if (IsLive)
                notificationService.ForgetShownShips();
            onFoot = false;
            CurrentBioItem = null;
            ClearAllVehiclePins();
            if (CurrentShipInfo != null)
            {
                CurrentShipInfo.CurrentBoostValue = 1;
                if (IsLive)
                    ShipStatsUpdated?.Invoke(this, CurrentShipInfo);
            }
            CurrentBody = null;
            ClearVisitedBodies(fsdJump.SystemAddress);
            UpdateCurrentSystem(new(fsdJump));
            UpdateCurrentBody_Station(null);
            AddFactions(fsdJump.Factions);
            if (!IsLive)
                return;
            string systemVisits = CurrentSystem?.SystemVisits.ToString("N0") ?? "?";
            if (fsdJump.SystemFaction is null || fsdJump.Factions is null || fsdJump.Factions.Count == 0)
            {
                SystemNotification(fsdJump.StarSystem,
                [
                    Loc.Get("Unpopulated"),
                    fsdJump.SystemSecurity_Localised,
                    Loc.Format($"Visit # {systemVisits}")
                ]);
                return;
            }
            SystemNotification(fsdJump.StarSystem,
            [
                    fsdJump.SystemFaction.Name,
                    Loc.Format($"Population : {EliteHelpers.FormatNumber(fsdJump.Population)}"),
                    fsdJump.SystemAllegiance,
                    //fsdJump.SystemFaction.FactionState,
                    fsdJump.ControllingFactionState,
                    fsdJump.SystemSecurity_Localised,
                    EliteHelpers.FactionReputationToString(fsdJump.Factions.FirstOrDefault(x => string.Equals(x.Name, fsdJump.SystemFaction.Name))?.MyReputation),
                    Loc.Format($"Visit # {systemVisits}")
                ]);
        }

        private void HandleCarrierJump(CarrierJumpEvent.CarrierJumpEventArgs carrierJump)
        {
            if (carrierJump.SystemAddress != CurrentSystem?.Address)
                stationTypes.Clear();
            RecordSystemVisit(carrierJump.SystemAddress, carrierJump.Timestamp);
            carrierJump.StationName = CheckForCarrierNames(carrierJump.StationType, carrierJump.StationName, carrierJump.MarketID);
            UpdateCurrentSystem(new(carrierJump));
            string? bodyStn = null;
            if (string.IsNullOrEmpty(carrierJump.Body) == false)
            {
                bodyStn = carrierJump.Body;
            }
            if (string.IsNullOrEmpty(carrierJump.StationName) == false)
            {
                bodyStn = carrierJump.StationName;
            }
            UpdateCurrentBody_Station(bodyStn);
            AddFactions(carrierJump.Factions);

            if (!IsLive)
                return;

            if (carrierJump.Population == 0 || carrierJump.SystemFaction is null || carrierJump.Factions is null || carrierJump.Factions.Count == 0)
            {
                SystemNotification(carrierJump.StarSystem,
                [
                    Loc.Get("Unpopulated"),
                    carrierJump.SystemSecurity_Localised,
                ]);
                return;
            }

            SystemNotification(carrierJump.StarSystem,
                [
                    carrierJump.SystemFaction.Name,
                    Loc.Format($"Population : {EliteHelpers.FormatNumber(carrierJump.Population ?? 0)}"),
                    carrierJump.SystemAllegiance,
                    carrierJump.SystemFaction.FactionState,
                    carrierJump.SystemSecurity_Localised,
                    EliteHelpers.FactionReputationToString(carrierJump.Factions.FirstOrDefault(x => string.Equals(x.Name, carrierJump.SystemFaction.Name))?.MyReputation)
                ]);
        }

        private void HandleLocation(LocationEvent.LocationEventArgs location)
        {
            if (location.SystemAddress != CurrentSystem?.Address)
                stationTypes.Clear();
            RecordSystemVisit(location.SystemAddress, location.Timestamp);
            bool hasCoords = location.Latitude.HasValue && location.Longitude.HasValue
                && HasValidCoords(location.Latitude.Value, location.Longitude.Value);

            bool onSurface = hasCoords
                || (location.OnFoot && location.BodyType == BodyType.Planet);

            if (!onSurface)
            {
                ClearAllVehiclePins();
            }
            else if (hasCoords)
            {
                latitude = location.Latitude!.Value;
                longitude = location.Longitude!.Value;

                if (!location.InSRV && !location.OnFoot)
                {
                    // Relogged inside a landed ship on a planet surface
                    ParkedShipPin = new RadarVehiclePin(latitude, longitude, Loc.Get("SHIP"));
                }
                else if (location.InSRV)
                {
                    // Relogged inside the Nomad or an SRV; clear its parked pin since you're driving it now
                    if (_nomadId > 0)
                        ParkedNomadPin = null;
                    // This doesn't say which one
                    else if (_parkedSrvPins.Count > 0)
                        UnparkSrv(_parkedSrvPins.MinBy(x => Math.Pow(x.Value.Latitude - latitude, 2) + Math.Pow((x.Value.Longitude - longitude) * Math.Cos(double.DegreesToRadians(latitude)), 2)).Key);
                }
            }
            location.StationName = CheckForCarrierNames(location.StationType, location.StationName, location.MarketID);
            UpdateCurrentSystem(new(location));
            string? bodyStation = null;
            //Logging back in keeps where they had been
            if (location.SystemAddress != visitedSystem)
                ClearVisitedBodies(location.SystemAddress);
            if (location.BodyType == BodyType.Planet)
                AddVisitedBody(location.SystemAddress, location.BodyID);
            if (string.IsNullOrEmpty(location.Body) == false)
            {
                bodyStation = location.Body;
                CurrentBody = systems.TryGetValue(location.SystemAddress, out var locSystem)
                    ? locSystem.Bodies.FirstOrDefault(x => x.Key == location.BodyID).Value
                    : null;
            }
            if (string.IsNullOrEmpty(location.StationName) == false)
            {
                bodyStation = CheckForCarrierNames(location.StationType, location.StationName, location.MarketID);
            }
            UpdateCurrentBody_Station(bodyStation);
            AddFactions(location.Factions);

            if (location.BodyType == BodyType.Planet && CurrentSystem != null)
            {
                var body = new SystemBody(location, CurrentSystem);

                CurrentSystem.AddBody(body);
            }

            if (!IsLive)
                return;

            if (location.Docked)
            {
                Task.Run(async () =>
                {
                    var market = await marketController.GetMarket(location);

                    UpdateMarkets(market);
                });
            }

            if (location.SystemFaction is null || location.Factions is null || location.Factions.Count == 0)
            {
                SystemNotification(location.StarSystem,
                [
                    Loc.Get("Unpopulated"),
                    location.SystemSecurity_Localised,
                ]);
                return;
            }

            SystemNotification(location.StarSystem,
                [
                    location.SystemFaction.Name,
                    Loc.Format($"Population : {EliteHelpers.FormatNumber(location.Population ?? 0)}"),
                    location.SystemAllegiance,
                    location.ControllingFactionState,
                    location.SystemSecurity_Localised,
                    EliteHelpers.FactionReputationToString(location.Factions.FirstOrDefault(x => string.Equals(x.Name, location.SystemFaction.Name))?.MyReputation)
                ]);
        }

        private void HandleFSDTarget(FSDTargetEvent.FSDTargetEventArgs fsdTarget)
        {

            systems.TryGetValue(fsdTarget.SystemAddress, out var system);

            system ??= new StarSystem(fsdTarget);

            FSDTarget.Invoke(this, system);

            if (currentRoute.Contains(system))
            {
                //Nothing to do as the system is in route
                return;
            }
            systems.TryAdd(fsdTarget.SystemAddress, system);
            currentRoute = [system];

            if (IsLive)
                CurrentRouteChanged?.Invoke(this, currentRoute);
        }

        private void HandleNavRoute()
        {
            var route = journalManager.ReadNavRouteJson(currentCommanderId);

            if (route == null || route.Route.Any() == false)
            {
                SetNavRoute(null);
                return;
            }
            SetNavRoute(route);
        }

        private void HandleNavRouteClear()
        {
            SetNavRoute(null);
        }

        private void HandleSupercruiseEntry(SupercruiseEntryEvent.SupercruiseEntryEventArgs supercruiseEntry)
        {
            SetAssignedPad(null);
            if (IsLive)
                notificationService.ForgetShownShips();
            onFoot = false;
            ParkedShipPin = null;
            ClearAllVehiclePins();

            //Jumps aboard someone else's ship have no FSDJump event, this is the first to name the new system
            if (supercruiseEntry.SystemAddress == 0 || supercruiseEntry.SystemAddress == CurrentSystem?.Address)
                return;

            stationTypes.Clear();
            CurrentBioItem = null;
            CurrentBody = null;
            ClearVisitedBodies(supercruiseEntry.SystemAddress);
            //Keep what we have if it's a known system
            SetCurrentSystem(systems.GetOrAdd(supercruiseEntry.SystemAddress, _ => new StarSystem(supercruiseEntry)));
            UpdateCurrentBody_Station(null);
        }

        private void ClearVisitedBodies(ulong address)
        {
            visitedSystem = address;
            visitedBodies = [];
        }

        private void AddVisitedBody(ulong address, int bodyId)
        {
            if (address != visitedSystem)
                ClearVisitedBodies(address);
            //Replaced rather than added to, as the views read it on another thread
            if (visitedBodies.Count == 0 || visitedBodies[^1] != bodyId)
                visitedBodies = [.. visitedBodies, bodyId];
        }

        private void HandleApproachBody(ApproachBodyEvent.ApproachBodyEventArgs approachBody)
        {
            CurrentBody = CurrentSystem?.Bodies.FirstOrDefault(x => x.Key == approachBody.BodyID).Value;
            AddVisitedBody(approachBody.SystemAddress, (int)approachBody.BodyID);

            if (CurrentBody != null)
                CurrentBody.Landable = true;
            UpdateCurrentBody_Station(approachBody.Body);

            //Update exploration view target body
            if (IsLive)
                DestinationUpdated.Invoke(this, new SystemDestination(approachBody.StarSystem, approachBody.BodyID, approachBody.Body));
        }

        private void HandleLeaveBody(LeaveBodyEvent.LeaveBodyEventArgs leaveBody)
        {
            CurrentBody = null;
            CurrentBioItem = null;
            UpdateCurrentBody_Station(null);

            if (IsLive)
                BodyLeft.Invoke(this, leaveBody.BodyID);
        }
        #endregion

        #region Stations and markets
        private void HandleDocked(DockedEvent.DockedEventArgs docked)
        {
            SetAssignedPad(null);

            if (!docked.HasStationDetails())
                return;

            CurrentMarketID = docked.MarketID;
            var originalName = docked.StationName;
            var stationName = docked.StationName_Localised ?? docked.StationName;
            stationName = stationName.Replace("$EXT_PANEL_ColonisationShip;", "Colonisation Ship -");

            if (docked.StationType == "FleetCarrier" && carrierNames.TryGetValue(stationName, out var name))
            {
                stationName = name;
            }

            UpdateCurrentBody_Station(stationName);

            if (CurrentSystem != null)
            {
                currentStation = new(docked, new(CurrentSystem), CurrentSystem, stationName);
            }

            if (IsLive == false)
                return;

            Docked?.Invoke(this, currentStation);

            Task.Run(async () =>
            {
                var market = await marketController.GetMarket(docked);

                UpdateMarkets(market);
            });

            var stationFaction = docked.StationFaction?.Name ?? string.Empty;

            if (stationFaction.Equals("FleetCarrier", StringComparison.OrdinalIgnoreCase))
            {
                stationFaction = docked.StationServices?.Contains("squadronBank") == true ? Loc.Get("Squadron Carrier") : Loc.Get("Personal Carrier");
            }

            var stationType = EliteJournalReaderHelpers.StationTypeText(docked.StationType);

            if (string.Equals(docked.StationState, "Construction") && stationTypes.TryGetValue(originalName, out var type))
            {
#if DEBUG
                Trace.WriteLine($"Converted Station Type from {stationType} to {type}");
#endif
                stationType = type;
            }
            var args = new NotificationArgs(stationName,
                [
                    Loc.Get(stationType),
                    $"{stationFaction}",
                    $"{docked.StationGovernment_Localised ?? docked.StationGovernment}",
                    $"{docked.StationEconomy_Localised ?? docked.StationEconomy}",
                    $"{docked.LandingPads.LandPadText()}"
                ],
                NotificationOptions.Station, stationType);

            notificationService.ShowBasicNotification(args);
        }

        private void HandleDockingDenied(DockingDeniedEvent.DockingDeniedEventArgs dockingDenied)
        {
            if (!IsLive)
                return;

            SetAssignedPad(null);
            notificationService.ShowDockingNotification(Loc.Get("Docking Denied"), dockingDenied.Reason);
        }

        private void HandleDockingRequested(DockingRequestedEvent.DockingRequestedEventArgs dockingRequested)
        {
            lastDockingRequest = dockingRequested;
        }

        private void HandleDockingGranted(DockingGrantedEvent.DockingGrantedEventArgs dockingGranted)
        {
            if (!IsLive)
                return;

            //Only the request says how many pads there are
            PadCounts? counts = lastDockingRequest is { LandingPads: var pads } request && request.MarketID == dockingGranted.MarketID && pads.Small + pads.Medium + pads.Large > 0
                ? new(pads.Small, pads.Medium, pads.Large)
                : null;
            var layout = StationPads.GetLayout(dockingGranted.StationType, dockingGranted.StationName, counts, stationTypes.GetValueOrDefault(dockingGranted.StationName ?? string.Empty));

            var stationName = dockingGranted.StationName_Localised ?? dockingGranted.StationName ?? string.Empty;
            stationName = stationName.Replace("$EXT_PANEL_ColonisationShip;", "Colonisation Ship -");
            if (dockingGranted.StationType == "FleetCarrier" && carrierNames.TryGetValue(stationName, out var name))
                stationName = name;

            SetAssignedPad(new(stationName, dockingGranted.LandingPad, layout, StationPads.GetSize(layout, dockingGranted.LandingPad, counts)));
        }

        private void SetAssignedPad(AssignedPad? pad)
        {
            if (AssignedPad == pad)
                return;

            AssignedPad = pad;
            AssignedPadChanged?.Invoke(this, pad);
        }

        private void HandleUndocked()
        {
            CurrentMarketID = 0;
            currentStation = null;
            UpdateCurrentBody_Station(CurrentBody?.BodyName);
        }

        private void HandleMarket(MarketEvent.MarketEventArgs marketArgs)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    marketArgs.StationName = CheckForCarrierNames(marketArgs.StationType, marketArgs.StationName, marketArgs.MarketID);
                    var market = await marketController.GetMarket(marketArgs);
                    UpdateMarkets(market);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine($"Market update failed: {ex}");
                }
            });
        }

        private void HandleMarketBuy(MarketBuyEvent.MarketBuyEventArgs marketBuy)
        {
            if (currentStation == null
                || CurrentSystem == null)
            {
                return;
            }
            var commodity = EliteCommodityHelpers.GetCommodityFromPartial(marketBuy.Type, marketBuy.Type_Localised);

            var purcashedItem = marketController.GetMarketItemToBuy(commodity.FdevName, marketBuy.Type, commodity.Id);

            if (purcashedItem != null)
            {
                purcashedItem.Stock -= marketBuy.Count;

                if (purcashedItem.Stock < 0)
                    purcashedItem.Stock = 0;

                MarketEvent?.Invoke(this, CurrentMarket);
            }

            //We don't care about fleet carrier purchases for the history
            if (currentStation.StationType.Equals("FleetCarrier", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var purchase = new CommodityPurchase(commodity, currentStation, marketBuy.BuyPrice, marketBuy.Timestamp);

            //Without the older entry for this station
            marketPurchases[commodity] = marketPurchases.TryGetValue(commodity, out var list)
                ? [.. list.Where(x => x.Station.MarketID != currentStation.MarketID), purchase]
                : [purchase];

            if (IsLive)
                PurchasesUpdated?.Invoke(this, purchase);
        }

        private void HandleMarketSell(MarketSellEvent.MarketSellEventArgs sell)
        {
            if (IsLive == false)
                return;

            var commod = EliteCommodityHelpers.GetCommodityFromPartial(sell.Type, string.IsNullOrEmpty(sell.Type_Localised) ? sell.Type : sell.Type_Localised);

            var marketItem = marketController.GetMarketItemForSale(commod.FdevName, sell.Type, commod.Id);

            if (marketItem != null)
            {
                marketItem.Demand -= sell.Count;

                if (marketItem.Demand < 0)
                    marketItem.Demand = 0;

                MarketEvent?.Invoke(this, CurrentMarket);
            }

            var known = WatchedMarkets.FirstOrDefault(x => x.MarketID == sell.MarketID);

            if (known == null)
                return;

            var item = known.ItemsForPurchase.FirstOrDefault(x => string.Equals(x.Name, commod.FdevName));

            if (item == null)
            {
                return;
            }
            item.Stock += sell.Count;
            item.Demand -= sell.Count;

            if (item.Demand <= 0)
            {
                known.ItemsForPurchase.Remove(item);
            }

            if (IsLive)
            {
                WatchedMarketUpdated?.Invoke(this, known);
            }
        }
        #endregion

        #region On foot and vehicles
        private void HandleDisembark(DisembarkEvent.DisembarkEventArgs disembark)
        {
            if (!inMainGame)
                return;
            onFoot = disembark.OnPlanet;
            if (disembark.SRV)
            {
                if (HasValidCoords(latitude, longitude))
                {
                    if (IsNomadEvent(disembark.ID))
                        ParkedNomadPin = new RadarVehiclePin(latitude, longitude, Loc.Get("NOMAD"));
                    else
                        ParkSrv(disembark.ID);
                }
                return;
            }
            if (HasValidCoords(latitude, longitude))
                ParkedShipPin = new RadarVehiclePin(latitude, longitude, Loc.Get("SHIP"));
        }

        private void HandleEmbark(EmbarkEvent.EmbarkEventArgs embark)
        {
            if (!inMainGame)
                return;
            if (embark.SRV)
            {
                if (IsNomadEvent(embark.ID))
                    ParkedNomadPin = null;
                else
                    UnparkSrv(embark.ID);
            }
            else
            {
                ParkedShipPin = null;
            }
            if (embark.SRV || embark.Taxi || embark.Multicrew)
                return;
            onFoot = false;
        }

        private void HandleDockSRV(DockSRVEvent.DockSRVEventArgs dockSRV)
        {
            onFoot = false;
            bool isNomadDock = IsNomadEvent(dockSRV.ID)
                    || string.Equals(dockSRV.SRVType, "lander01", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(dockSRV.SRVType_Localised, "Nomad", StringComparison.OrdinalIgnoreCase);

            if (isNomadDock)
            {
                ParkedNomadPin = null;
                _nomadId = 0;
                return;
            }
            UnparkSrv(dockSRV.ID);
        }

        private void HandleSRVDestroyed(SRVDestroyedEvent.SRVDestroyedEventArgs destroyed)
        {
            if (IsNomadEvent(destroyed.ID))
            {
                ParkedNomadPin = null;
                _nomadId = 0;
                return;
            }
            UnparkSrv(destroyed.ID);
        }

        private void HandleLaunchSRV(LaunchSRVEvent.LaunchSRVEventArgs launchSrv)
        {
            // It was put away since, if it was parked before
            UnparkSrv(launchSrv.ID);
            srvTypes[launchSrv.ID] = launchSrv.SRVType ?? string.Empty;
            onFoot = true;
            if (ParkedShipPin == null && HasValidCoords(latitude, longitude))
            {
                ParkedShipPin = new RadarVehiclePin(latitude, longitude, Loc.Get("SHIP"));
            }
        }

        private void HandleLaunchVessel(LaunchVesselEvent.LaunchVesselEventArgs launchVessel)
        {
            onFoot = true;
            if (string.Equals(launchVessel.VesselType, "lander01", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(launchVessel.VesselType_Localised, "Nomad", StringComparison.OrdinalIgnoreCase))
            {
                _nomadId = launchVessel.ID;
            }
            // Mothership hovers/dismisses on vessel launch
            ParkedShipPin = null;
        }

        private void HandleLiftoff(LiftoffEvent.LiftoffEventArgs liftOff)
        {
            if (!liftOff.PlayerControlled)
                return;

            // If a Nomad is currently active, Liftoff corresponds to taking off in the Nomad
            if (_nomadId > 0)
            {
                ParkedNomadPin = null;
                return;
            }

            ParkedShipPin = null;
        }

        private void HandleTouchdown(TouchdownEvent.TouchdownEventArgs touchdownEventArgs)
        {
            if (touchdownEventArgs.OnPlanet && !touchdownEventArgs.Taxi)
            {
                if (HasValidCoords(touchdownEventArgs.Latitude, touchdownEventArgs.Longitude))
                {
                    latitude = touchdownEventArgs.Latitude;
                    longitude = touchdownEventArgs.Longitude;
                }

                if (HasValidCoords(latitude, longitude))
                {
                    // Touchdown while Nomad is deployed places/updates the Nomad pin instead of the Ship pin
                    if (_nomadId > 0)
                        ParkedNomadPin = new RadarVehiclePin(latitude, longitude, Loc.Get("NOMAD"));
                    else
                        ParkedShipPin = new RadarVehiclePin(latitude, longitude, Loc.Get("SHIP"));
                }
            }
        }
        #endregion

        #region Exploration and scanning
        private void HandleFSSAllBodiesFound(FSSAllBodiesFoundEvent.FSSAllBodiesFoundEventArgs fssAll)
        {
            if (systems.TryGetValue(fssAll.SystemAddress, out var fssAllSystem))
            {
                fssAllSystem.DiscoveredBodyCount = fssAll.Count;
                fssAllSystem.AllBodiesFound = true;
                if (!IsLive)
                    return;

                foreach (var body in fssAllSystem.Bodies.Values)
                {
                    if (body.RecheckExoPredictions(fssAll.Timestamp, codexStore))
                        FireBodyUpdated(JournalTypeEnum.FSSAllBodiesFound, body);
                }
                SystemUpdated?.Invoke(this, new(JournalTypeEnum.FSSAllBodiesFound, fssAllSystem));
            }
        }

        private void HandleFSSBodySignals(FSSBodySignalsEvent.FSSBodySignalsEventArgs fssBodySignals, JournalEntry evt)
        {
            if (systems.TryGetValue(fssBodySignals.SystemAddress, out var fssBodySignalsSystem))
            {
                var (body, added, updated, shouldNotify, shouldCheckPredictions) = fssBodySignalsSystem.AddBody(fssBodySignals);

                //Nothing to do as waiting for scan for details
                if (!IsLive || added)
                    return;

                if (shouldCheckPredictions)
                {
                    var (hasPredictions, newCodexEntries, newSpeciesEntries) = body.GetExoPredictions(fssBodySignals.Timestamp, codexStore);

                    if (!hasPredictions)
                        return;

                    notificationService.NewExoNotifications(body, newCodexEntries, newSpeciesEntries);
                }
                FireBodyUpdated(evt.EventType, body);
            }
        }

        private void HandleFSSDiscoveryScan(FSSDiscoveryScanEvent.FSSDiscoveryScanEventArgs fssScan)
        {
            if (systems.TryGetValue(fssScan.SystemAddress, out var fssScanSystem))
            {
                fssScanSystem.DiscoveredBodyCount = fssScan.BodyCount;
                fssScanSystem.AllBodiesFound = fssScan.Progress >= 1;
                if (IsLive)
                    SystemUpdated?.Invoke(this, new(JournalTypeEnum.FSSDiscoveryScan, fssScanSystem));
            }
        }

        private void HandleFSSSignalDiscovered(FSSSignalDiscoveredEvent.FSSSignalDiscoveredEventArgs fss)
        {
            ProcessFSSSignal(fss);
        }

        private void HandleFSSSignalsDiscovered(FSSSignalsDiscoveredEvent.FSSSignalsDiscoveredEventArgs fssSignals)
        {
            foreach (var signal in fssSignals.Signals)
            {
                ProcessFSSSignal(signal);
            }
        }

        private void HandleScan(ScanEvent.ScanEventArgs scan, JournalEntry evt)
        {
            if (systems.TryGetValue(scan.SystemAddress, out var scanSystem))
            {
                var (body, updated, added, notify) = scanSystem.AddBody(scan, odyssey);
                var codexGreen = ConsumeGreenGasGiantCodex(scan, body);
                if (IsLive)
                {
                    if (body.BioSignalCount > 0)
                    {

                        var (hasPredictions, newCodexEntries, newSpeciesEntries) = body.GetExoPredictions(scan.Timestamp, codexStore);

                        if (hasPredictions)
                            notificationService.NewExoNotifications(body, newCodexEntries, newSpeciesEntries);
                    }
                    if (added)
                        BodyAdded.Invoke(this, new(scanSystem, body));
                    if (updated)
                        BodyUpdated.Invoke(this, new(evt.EventType, body));

                    if (notify)
                    {
                        Application.Current.Dispatcher.InvokeAsync(() =>
                        {
                            notificationService.CheckForNotableNotifications(body, codexGreen);
                        });
                    }
                }
            }
        }

        private readonly Dictionary<ulong, DateTime> pendingGreenGasGiantCodex = [];

        private bool ConsumeGreenGasGiantCodex(ScanEvent.ScanEventArgs scan, SystemBody body)
        {
            if (!pendingGreenGasGiantCodex.TryGetValue(scan.SystemAddress, out var codexTime))
                return false;

            //Stale entry, the scan it belonged to has been and gone
            if (scan.Timestamp - codexTime > TimeSpan.FromSeconds(5))
            {
                pendingGreenGasGiantCodex.Remove(scan.SystemAddress);
                return false;
            }

            if (!GreenGasGiantHelper.IsGasGiant(body.PlanetClass))
                return false;

            pendingGreenGasGiantCodex.Remove(scan.SystemAddress);
            return true;
        }

        private void HandleScanBaryCentre(ScanBaryCentreEvent.ScanBaryCentreEventArgs baryCentre)
        {
            if (systems.TryGetValue(baryCentre.SystemAddress, out var baryCentreSystem))
            {
                (bool added, SystemBody body) = baryCentreSystem.AddBody(baryCentre);
                if (added && IsLive)
                {
                    BodyAdded?.Invoke(this, new(baryCentreSystem, body));
                }
            }
        }

        private void HandleSAAScanComplete(SAAScanCompleteEvent.SAAScanCompleteEventArgs saaScan, JournalEntry evt)
        {
            if (systems.TryGetValue(saaScan.SystemAddress, out var saaSystem))
            {
                var (body, updated, added) = saaSystem.AddBody(saaScan);
                //Gas giants have no approach event
                if (body.IsPlanet && saaSystem == CurrentSystem)
                    AddVisitedBody(saaScan.SystemAddress, body.BodyId);

                if (!IsLive)
                    return;

                if (updated)
                {
                    FireBodyUpdated(evt.EventType, body);
                }
            }
        }

        private void HandleSAASignalsFound(SAASignalsFoundEvent.SAASignalsFoundEventArgs saaSignals, JournalEntry evt)
        {
            //If it's a ring, we don't care
            if (!saaSignals.HasBodySignals())
                return;
            if (systems.TryGetValue(saaSignals.SystemAddress, out var signalsSystem))
            {
                var (body, updated, added, checkPredictions) = signalsSystem.AddBody(saaSignals);

                if (!IsLive)
                    return;

                if (checkPredictions)
                    body.GetExoPredictions(saaSignals.Timestamp, codexStore);
                body.UpdateBioMinMaxValue();
                if (updated)
                {
                    FireBodyUpdated(evt.EventType, body);
                }
            }
        }

        private void HandleCodexEntry(CodexEntryEvent.CodexEntryEventArgs codexEntry)
        {
            //The game logs a green gas giant codex entry just before the Scan event.
            //The codex BodyID is unreliable, so remember it and attach it to the next gas giant scan in the system
            if (codexEntry.Name.StartsWith("$Codex_Ent_Green_", StringComparison.OrdinalIgnoreCase))
            {
                pendingGreenGasGiantCodex[codexEntry.SystemAddress] = codexEntry.Timestamp;
                return;
            }

            if (string.Equals("$Codex_SubCategory_Organic_Structures;", codexEntry.SubCategory, StringComparison.OrdinalIgnoreCase) == false)
                return;

            if (!systems.TryGetValue(codexEntry.SystemAddress, out var codexSystem))
                return;
            if (!codexSystem.Bodies.TryGetValue(codexEntry.BodyID, out var codexBody))
                return;

            if (codexBody.OrganicScanItems is not null)
            {
                //The Horizons species don't start with the name of their genus, so go by the full names when they are known
                var names = ExoData.GetNames(codexEntry.Name);
                var genus = names?.GenusCodex ?? string.Join('_', codexEntry.Name.Split('_').Take(3));
                var knownBios = codexBody.OrganicScanItems.Where(x => x.GenusCodex.StartsWith(genus, StringComparison.InvariantCultureIgnoreCase)).ToList();

                if (knownBios.Count > 1)
                {
                    var species = names?.SpeciesCodex ?? string.Join('_', codexEntry.Name.Split('_').Take(4));
                    var found = false;
                    foreach (var bio in knownBios)
                    {
                        if (bio.SpeciesCodex.StartsWith(species, StringComparison.InvariantCultureIgnoreCase))
                        {
                            if (bio.UpdateFromCodex(codexEntry))
                                TriggerBioUpdatedIfLive(bio, true);
                            found = true;
                            continue;
                        }
                        bio.ScanStage = OrganicScanStage.Prediction;
                        OnBioDataUpdated?.Invoke(this, bio);
                    }
                    //Must be something not predicted
                    if (found == false)
                    {
                        var newBio = new OrganicScanItem(codexEntry, codexBody);
                        codexBody.OrganicScanItems.Add(newBio);
                        TriggerBioUpdatedIfLive(newBio, true);
                    }
                    codexBody.UpdateBioMinMaxValue();
                    return;
                }

                if (knownBios.Count == 1)
                {
                    if (knownBios[0].UpdateFromCodex(codexEntry))
                        TriggerBioUpdatedIfLive(knownBios[0], true);
                    return;
                }

                //Fall back when it wasn't predicted but was found by the DSS
                var knownBio = codexBody.OrganicScanItems.FirstOrDefault(x => !string.IsNullOrEmpty(x.GenusLocalised)
                                                                                    && codexEntry.Name_Localised?.StartsWith(x.GenusLocalised, StringComparison.InvariantCultureIgnoreCase) == true);

                if (knownBio is not null)
                {
                    if (knownBio.UpdateFromCodex(codexEntry))
                        TriggerBioUpdatedIfLive(knownBio, true);
                    return;
                }

                knownBio = codexBody.OrganicScanItems.FirstOrDefault(x => x.GenusLocalised == "Not Predicted");
                if (knownBio is not null)
                {
                    if (knownBio.UpdateFromCodex(codexEntry))
                        TriggerBioUpdatedIfLive(knownBio, true);
                    return;
                }

                knownBio = new(codexEntry, codexBody);
                codexBody.OrganicScanItems.Add(knownBio);
                TriggerBioUpdatedIfLive(knownBio, true);
                return;
            }

            var newCodexBio = new OrganicScanItem(codexEntry, codexBody);
            codexBody.OrganicScanItems = [newCodexBio];
            TriggerBioUpdatedIfLive(newCodexBio, true);
        }

        private void HandleScanOrganic(ScanOrganicEvent.ScanOrganicEventArgs scanOrganic)
        {
            if (!systems.TryGetValue(scanOrganic.SystemAddress, out var organicSystem))
                return;

            if (!organicSystem.Bodies.TryGetValue(scanOrganic.Body, out var organicBody))
                return;

            if (organicBody.OrganicScanItems != null)
            {
                IEnumerable<OrganicScanItem>? knownBio = null;

                if (scanOrganic.ScanType == OrganicScanStage.Log)
                {
                    knownBio = organicBody.OrganicScanItems.Where(x => string.Equals(x.GenusCodex, scanOrganic.Genus, StringComparison.OrdinalIgnoreCase));
                }
                if (knownBio is null || !knownBio.Any())
                {
                    knownBio = organicBody.OrganicScanItems.Where(x => x.Variants.Exists(v => string.Equals(v.VariantCodex, scanOrganic.Variant, StringComparison.OrdinalIgnoreCase)));
                }

                if (knownBio is not null && knownBio.Count() > 1)
                {
                    bool found = false;
                    foreach (var bio in knownBio)
                    {
                        if (string.Equals(bio.SpeciesCodex, scanOrganic.Species, StringComparison.OrdinalIgnoreCase))
                        {
                            if (bio.UpdateFromScan(scanOrganic, scanOrganic.Longitude, scanOrganic.Latitude))
                                TriggerBioUpdatedIfLive(bio);
                            found = true;
                            continue;
                        }
                        bio.ScanStage = OrganicScanStage.Prediction;
                        OnBioDataUpdated?.Invoke(this, bio);
                    }
                    //Must be something not predicted
                    if (found == false)
                    {
                        var newBody_Bio = new OrganicScanItem(scanOrganic, organicBody, scanOrganic.Longitude, scanOrganic.Latitude);
                        organicBody.OrganicScanItems.Add(newBody_Bio);
                        TriggerBioUpdatedIfLive(newBody_Bio);
                    }
                    return;

                }
                if (knownBio is not null && knownBio.Count() == 1)
                {
                    var bio = knownBio.First();
                    if (bio.UpdateFromScan(scanOrganic, scanOrganic.Longitude, scanOrganic.Latitude))
                        TriggerBioUpdatedIfLive(bio);
                    return;
                }
                var notPredicted = organicBody.OrganicScanItems.FirstOrDefault(x => x.GenusLocalised == "Not Predicted");
                if (notPredicted is not null)
                {
                    notPredicted.UpdateFromScan(scanOrganic, scanOrganic.Longitude, scanOrganic.Latitude);
                    TriggerBioUpdatedIfLive(notPredicted, true);
                    return;
                }
                var newBodyBio = new OrganicScanItem(scanOrganic, organicBody, scanOrganic.Longitude, scanOrganic.Latitude);
                organicBody.OrganicScanItems.Add(newBodyBio);
                TriggerBioUpdatedIfLive(newBodyBio);
                return;
            }
            var newBio = new OrganicScanItem(scanOrganic, organicBody, scanOrganic.Longitude, scanOrganic.Latitude);
            organicBody.OrganicScanItems = [newBio];
            TriggerBioUpdatedIfLive(newBio);
        }

        private void HandleSellExplorationData(SellExplorationDataEvent.SellExplorationDataEventArgs sellData)
        {
            foreach (string cartoSystem in sellData.Systems)
            {
                var knownCarto = systems.FirstOrDefault(x => x.Value.Name.Equals(cartoSystem, StringComparison.OrdinalIgnoreCase)).Value;

                if (knownCarto is null)
                {
                    //Ignore if we don't know about it, likely scanned before history age settings
                    continue;
                }

                knownCarto.MarkBodiesSold();
            }
            if (IsLive)
                CartoDataSold.Invoke(this, EventArgs.Empty);
        }

        private void HandleMultiSellExplorationData(MultiSellExplorationDataEvent.MultiSellExplorationDataEventArgs multiSell)
        {
            foreach (var cartoSystem in multiSell.Discovered)
            {
                var knownCarto = systems.FirstOrDefault(x => x.Value.Name.Equals(cartoSystem.SystemName, StringComparison.OrdinalIgnoreCase)).Value;

                if (knownCarto is null)
                {
                    //Ignore if we don't know about it, likely scanned before history age settings
                    continue;
                }

                knownCarto.MarkBodiesSold();
            }
            if (IsLive)
                CartoDataSold.Invoke(this, EventArgs.Empty);
        }

        private void HandleSellOrganicData(SellOrganicDataEvent.SellOrganicDataEventArgs sellOrganic)
        {
            var unsoldExo = systems.Values.Where(x => x.HasUnsoldExo(settings.ExoViewSettings.IgnoredExoDate))
                                          .SelectMany(x => x.Bodies.Values)
                                          .Where(x => x.HasUnsoldExo(settings.ExoViewSettings.IgnoredExoDate))
                                          .SelectMany(x => x.OrganicScanItems ?? [])
                                          .Where(x => x.DataState == DataState.Unsold)
                                          .ToList();

            foreach (var organic in sellOrganic.BioData)
            {
                var bio = unsoldExo.FirstOrDefault(x => x.Variants.Exists(v => string.Equals(v.VariantCodex, organic.Variant, StringComparison.InvariantCultureIgnoreCase))
                                && x.ScanStage == OrganicScanStage.Analyse);

                if (bio is not null)
                {
                    bio.DataState = DataState.SoldFSS;
                    unsoldExo.Remove(bio);
                    continue;
                }

                bio = unsoldExo.FirstOrDefault(x => string.Equals(x.SpeciesCodex, organic.Species, StringComparison.InvariantCultureIgnoreCase)
                                && x.ScanStage == OrganicScanStage.Analyse);

                if (bio is not null)
                {
                    bio.DataState = DataState.SoldFSS;
                    unsoldExo.Remove(bio);
                    continue;
                }
            }

            if (!IsLive)
                return;

            OnBioDataSold.Invoke(this, EventArgs.Empty);
        }
        #endregion

        #region Ship
        private void HandleLoadout(LoadoutEvent.LoadoutEventArgs loadout)
        {
            if (crew.AboardOtherShip)
                return;

            UpdateShips(loadout);
            if (IsLive)
                ShipChangedEvent?.Invoke(this, CurrentShipInfo);
        }

        private void HandleEngineerCraft(EngineerCraftEvent.EngineerCraftEventArgs craft)
        {
            //The event doesn't say which ship, but it can only be the one being flown
            if (CurrentShipInfo?.ApplyEngineering(craft) == true && IsLive)
                ShipChangedEvent?.Invoke(this, CurrentShipInfo);
        }

        private void UpdateShipModules(long shipId, Action<ShipInfo> update)
        {
            if (!commandersShips.TryGetValue((int)shipId, out var ship))
                return;

            update(ship);
            if (IsLive)
                ShipChangedEvent?.Invoke(this, CurrentShipInfo);
        }

        private void HandleJetConeBoost(JetConeBoostEvent.JetConeBoostEventArgs jetConeBoost)
        {
            if (crew.AboardOtherShip)
                return;

            CurrentShipInfo?.UpdateCurrentBoost(jetConeBoost);
            if (IsLive)
            {
                ShipStatsUpdated?.Invoke(this, CurrentShipInfo);
            }
        }

        private void HandleCargo()
        {
            GetShipCargo();
        }

        private void HandleSynthesis(SynthesisEvent.SynthesisEventArgs synthesisEventArgs)
        {
            if (CurrentShipInfo == null || crew.AboardOtherShip)
                return;
            if (CurrentShipInfo.ProcessSynth(synthesisEventArgs) && IsLive)
            {
                ShipStatsUpdated?.Invoke(this, CurrentShipInfo);
            }
        }

        private void HandleSellShipOnRebuy(SellShipOnRebuyEvent.SellShipOnRebuyEventArgs sellOnRebuy)
        {
            var soldrebuyShip = commandersShips.FirstOrDefault(x => x.Value.ShipId == sellOnRebuy.SellShipID);
            var removed = commandersShips.TryRemove(sellOnRebuy.SellShipID, out _);
            if (IsLive && removed)
            {
                ShipChangedEvent?.Invoke(this, soldrebuyShip.Value);
            }
        }

        private void HandleShipyardSell(ShipyardSellEvent.ShipyardSellEventArgs shipyardSell)
        {
            var soldShip = commandersShips.FirstOrDefault(x => x.Value.ShipId == shipyardSell.SellShipID);
            var shipRemoved = commandersShips.TryRemove(shipyardSell.SellShipID, out _);
            if (IsLive && shipRemoved)
            {
                ShipChangedEvent?.Invoke(this, soldShip.Value);
            }
        }
        #endregion

        #region Combat, bounties and crime
        private void HandleBounty(BountyEvent.BountyEventArgs bounty)
        {
            var pilotName = bounty.PilotName_Localised ?? bounty.PilotName;
            if (IsLive && string.IsNullOrEmpty(pilotName) == false)
                notificationService.ForgetShownShip(pilotName);

            if (bounty.Rewards is null || bounty.Rewards.Count == 0)
                return;

            foreach (var reward in bounty.Rewards)
            {
                bountiesManager.AddBounty(new VoucherClaim(VoucherType.Bounty, reward.Faction, reward.Reward, bounty.Timestamp));
            }

            FireBountiesChangedIfLive();
        }

        private void HandleCommitCrime(CommitCrimeEvent.CommitCrimeEventArgs commitCrimeEvent)
        {
            if (!IsLive)
                return;
            notificationService.ShowCrimeNotification(commitCrimeEvent);
        }

        private void HandleRedeemVoucher(RedeemVoucherEvent.RedeemVoucherEventArgs redeemVoucher)
        {

            if (!string.Equals(redeemVoucher.Type, "Bounty", StringComparison.OrdinalIgnoreCase))
                return;

            var bountiesRemoved = false;

            if (redeemVoucher.Factions == null || redeemVoucher.Factions.Count == 0)
            {
                if (string.IsNullOrEmpty(redeemVoucher.Faction))
                    return;


                bountiesRemoved = bountiesManager.FactionBountiesClaimed(redeemVoucher.Faction, redeemVoucher.Amount, redeemVoucher.BrokerPercentage);
                if (bountiesRemoved)
                    FireBountiesChangedIfLive();
                return;
            }

            foreach (var faction in redeemVoucher.Factions)
            {
                bountiesRemoved = bountiesManager.FactionBountiesClaimed(faction, redeemVoucher.BrokerPercentage) || bountiesRemoved;
            }

            if (bountiesRemoved)
                FireBountiesChangedIfLive();
        }

        private void HandleShipTargeted(ShipTargetedEvent.ShipTargetedEventArgs shipTargeted)
        {
            if (shipTargeted.ScanStage != 3)
                return;

            var pilotName = shipTargeted.PilotName_Localised ?? shipTargeted.PilotName;

            if (string.IsNullOrEmpty(pilotName))
            {
                return;
            }
            var bounty = shipTargeted.Bounty <= 0 ? shipTargeted.GlobalBounty : shipTargeted.Bounty;
            if (string.IsNullOrEmpty(shipTargeted.Power) && bounty <= 0)
            {
                return;
            }

            var targetType = TargetType.None;

            if (string.IsNullOrEmpty(shipTargeted.Power) == false && string.Equals(shipTargeted.Power, commanderPower) == false)
            {
                targetType |= TargetType.Enemy;
            }

            if (bounty > 0)
            {
                targetType |= TargetType.Wanted;
            }

            if (targetType == TargetType.None)
            {
                return;
            }

            if (IsLive)
                notificationService.ShowShipTargetedNotification(shipTargeted.Timestamp, pilotName, EliteHelpers.ConvertShipName(shipTargeted.Ship), targetType, bounty, shipTargeted.Faction, shipTargeted.Power);
        }
        #endregion
    }
}

using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models.FleetCarrier;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Stores
{
    public sealed partial class FleetCarrierDataStore
    {
        public override Dictionary<JournalTypeEnum, bool> EventsToParse
        {
            get => new()
            {
                { JournalTypeEnum.CarrierStats, true },
                { JournalTypeEnum.CarrierLocation, true },
                { JournalTypeEnum.CarrierJumpRequest, true },
                { JournalTypeEnum.CarrierJumpCancelled, true },
                { JournalTypeEnum.CarrierTradeOrder, true },
                { JournalTypeEnum.CarrierCrewServices, true },
                { JournalTypeEnum.CarrierBankTransfer, true },
                { JournalTypeEnum.CarrierDepositFuel, true },
                { JournalTypeEnum.Docked, true },
                { JournalTypeEnum.Undocked, true },
                { JournalTypeEnum.CargoTransfer, false },
            };
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (EventsToParse.ContainsKey(evt.EventType) == false)
                return;

            switch (evt.EventData)
            {
                case CarrierStatsEvent.CarrierStatsEventArgs carrierStats:
                    if (GetCarrier(carrierStats.CarrierID, out var stats, out var statsType, carrierStats.Callsign))
                    {
                        UpdateCarrierDataFromStatsEven(ref stats, carrierStats);

                        if (!IsLive)
                        {
                            break;
                        }

                        switch (statsType)
                        {
                            case CarrierType.Unkown:
                                break;
                            case CarrierType.Personal:
                                if (stats != null)
                                    PersonalCarrierUpdated?.Invoke(this, stats);
                                break;
                            case CarrierType.Squadron:
                                if (stats != null)
                                    SquadCarrierUpdated?.Invoke(this, stats);
                                break;
                        }
                    }
                    if (string.IsNullOrEmpty(carrierStats?.CarrierType))
                        return;
                    if (carrierStats.CarrierType.Equals("FleetCarrier"))
                    {
                        UpdateCarrierDataFromStatsEven(ref personalCarrierData, carrierStats);
                        break;
                    }
                    if (carrierStats.CarrierType.Equals("SquadronCarrier"))
                    {
                        UpdateCarrierDataFromStatsEven(ref squadCarrierData, carrierStats);
                        break;
                    }
                    break;
                case CarrierLocationEvent.CarrierLocationEventArgs cLocation:
                    if (!GetCarrier(cLocation.CarrierID, out var locationCar, out var locType))
                        return;

                    locationCar.StarSystem = cLocation.StarSystem;
                    locationCar.SystemAddress = cLocation.SystemAddress;
                    locationCar.BodyID = cLocation.BodyID;
                    locationCar.Destination.Reset();

                    if (!IsLive)
                    {
                        break;
                    }

                    switch (locType)
                    {
                        case CarrierType.Unkown:
                            break;
                        case CarrierType.Personal:
                            PersonalCarrierUpdated?.Invoke(this, locationCar);
                            break;
                        case CarrierType.Squadron:
                            SquadCarrierUpdated?.Invoke(this, locationCar);
                            //Carrier location event is fired when logging in so check that isn't the case
                            if (squadFleetCarrierTimer.TimerRunning || cLocation.Timestamp - sharedData.LastLoginTime < TimeSpan.FromSeconds(30))
                                break;

                            var notificationTime = (cLocation.Timestamp - DateTime.UtcNow) + TimeSpan.FromMinutes(5);

                            if (notificationTime <= TimeSpan.Zero)
                                break;

                            //Jump request only fires for the person who set the jump
                            //So if we get a new location for the 
                            squadFleetCarrierTimer.UpdateRuntime(notificationTime);
                            squadFleetCarrierTimer.Start();
                            break;
                    }
                    break;
                case CarrierJumpRequestEvent.CarrierJumpRequestEventArgs jumpRequest:
                    if (!GetCarrier(jumpRequest.CarrierID, out var jumpCar, out var jumpType))
                        break;
                    var timespan = (jumpRequest.DepartureTime - DateTime.UtcNow) + TimeSpan.FromMinutes(5);

                    if (timespan <= TimeSpan.Zero)
                        break;

                    jumpCar.Destination = new(jumpRequest.SystemName, jumpRequest.Body, jumpRequest.SystemAddress, jumpRequest.DepartureTime);

                    switch (jumpType)
                    {
                        case CarrierType.Unkown:
                            break;
                        case CarrierType.Personal:
                            if (timespan > TimeSpan.Zero)
                            {
                                fleetCarrierTimer.UpdateRuntime(timespan);
                                fleetCarrierTimer.Start();
                            }
                            PersonalCarrierDestinationUpdated?.Invoke(this, jumpCar);
                            break;
                        case CarrierType.Squadron:
                            if (timespan > TimeSpan.Zero)
                            {
                                squadFleetCarrierTimer.UpdateRuntime(timespan);
                                squadFleetCarrierTimer.Start();
                            }

                            SquadCarrierDestinationUpdated?.Invoke(this, jumpCar);
                            break;
                    }
                    break;
                case CarrierJumpCancelledEvent.CarrierJumpCancelledEventArgs jCancelled:
                    if (!GetCarrier(jCancelled.CarrierID, out var cancelledCar, out var canType))
                        break;

                    cancelledCar.Destination = new();

                    switch (canType)
                    {
                        case CarrierType.Unkown:
                            break;
                        case CarrierType.Personal:
                            fleetCarrierTimer.Stop();
                            if (IsLive)
                            {
                                PersonalCarrierDestinationUpdated?.Invoke(this, cancelledCar);
                            }
                            break;
                        case CarrierType.Squadron:
                            squadFleetCarrierTimer.Stop();
                            if (IsLive)
                            {
                                SquadCarrierDestinationUpdated?.Invoke(this, cancelledCar);
                            }
                            break;
                    }
                    break;
                case CarrierTradeOrderEvent.CarrierTradeOrderEventArgs carrierTradeOrder:
                    if (carrierTradeOrder.BlackMarket)
                        break;
                    if (!GetCarrier(carrierTradeOrder.CarrierID, out var trade, out var orderType))
                        break;
                    switch (orderType)
                    {
                        case CarrierType.Unkown:
                            break;
                        case CarrierType.Personal:
                            ProcessCarrierTradeOrder(ref trade, carrierTradeOrder, CarrierType.Personal);
                            break;
                        case CarrierType.Squadron:
                            ProcessCarrierTradeOrder(ref trade, carrierTradeOrder, CarrierType.Squadron);
                            break;
                    }
                    break;
                case CarrierCrewServicesEvent.CarrierCrewServicesEventArgs carrierCrewServicesEventArgs:
                    if (!GetCarrier(carrierCrewServicesEventArgs.CarrierID, out var crew, out var crewType))
                        break;
                    if (!crew.UpdateCrew(carrierCrewServicesEventArgs) && IsLive)
                        return;
                    switch (crewType)
                    {
                        case CarrierType.Unkown:
                            break;
                        case CarrierType.Personal:
                            PersonalCarrierUpdated?.Invoke(this, crew);
                            break;
                        case CarrierType.Squadron:
                            SquadCarrierUpdated?.Invoke(this, crew);
                            break;
                    }
                    break;
                case CarrierBankTransferEvent.CarrierBankTransferEventArgs bank:
                    if (!GetCarrier(bank.CarrierID, out var bankCarrier, out var bankType))
                        break;

                    bankCarrier.Balance = bank.CarrierBalance;

                    switch (bankType)
                    {
                        case CarrierType.Unkown:
                            break;
                        case CarrierType.Personal:
                            PersonalCarrierUpdated?.Invoke(this, bankCarrier);
                            break;
                        case CarrierType.Squadron:
                            SquadCarrierUpdated?.Invoke(this, bankCarrier);
                            break;
                    }
                    break;
                case CarrierDepositFuelEvent.CarrierDepositFuelEventArgs fuel:
                    if (!GetCarrier(fuel.CarrierID, out var refueled, out var fuelType))
                        break;
                    refueled.FuelLevel = fuel.Total;

                    if (!IsLive)
                        break;
                    switch (fuelType)
                    {
                        case CarrierType.Unkown:
                            break;
                        case CarrierType.Personal:
                            PersonalCarrierUpdated?.Invoke(this, refueled);
                            break;
                        case CarrierType.Squadron:
                            SquadCarrierUpdated?.Invoke(this, refueled);
                            break;
                    }
                    break;
                case DockedEvent.DockedEventArgs docked:
                    dockedMarketId = docked.MarketID;
                    break;
                case UndockedEvent.UndockedEventArgs:
                    dockedMarketId = 0;
                    break;
                case CargoTransferEvent.CargoTransferEventArgs cargoTransfer:
                    if (GetCarrier(dockedMarketId, out var carrier, out var transferType) == false || cargoTransfer.Transfers == null || cargoTransfer.Transfers.Count <= 0)
                        break;

                    var cargoMoved = false;

                    foreach (var transfer in cargoTransfer.Transfers)
                    {
                        var direction = 1;

                        switch (transfer.Direction)
                        {
                            case CargoTransferDirection.ToCarrier:
                                direction = 1;
                                break;
                            case CargoTransferDirection.ToShip:
                                direction = -1;
                                break;
                            default:
                                continue;
                        }

                        cargoMoved = TransferCargo(ref carrier, transfer.Type, transfer.Type, transfer.Count * direction, stolen: false) || cargoMoved;
                    }

                    if (cargoMoved)
                    {
                        FireCarrierStockUpdatedEventsIfLive(transferType);
                    }
                    break;
            }
        }
        private bool GetCarrier(ulong id, out FleetCarrier carrier, out CarrierType carrierType, string callsign = "")
        {
            if (personalCarrierData?.CarrierID == id)
            {
                carrier = personalCarrierData;
                carrierType = CarrierType.Personal;
                return true;
            }
            if (squadCarrierData?.CarrierID == id)
            {
                carrier = squadCarrierData;
                carrierType = CarrierType.Squadron;
                return true;
            }
            //If we've got this far, maybe we only have the squadron carrier from the CAPI which exludes to ID for some unknown reason
            if (squadCarrierData != null && string.Equals(squadCarrierData.Callsign, callsign))
            {
                carrier = squadCarrierData;
                carrierType = CarrierType.Squadron;
                return true;
            }
            //Maybe it's the personal carrier, though this should never happen
            if (personalCarrierData != null && string.Equals(personalCarrierData.Callsign, callsign))
            {
                carrier = personalCarrierData;
                carrierType = CarrierType.Personal;
                return true;
            }
            carrier = new();
            carrierType = CarrierType.Unkown;
            return false;
        }

        private static void UpdateCarrierDataFromStatsEven(ref FleetCarrier? carrier, CarrierStatsEvent.CarrierStatsEventArgs eventData)
        {
            carrier ??= new(eventData);
            carrier.FuelLevel = eventData.FuelLevel;
            carrier.Name = eventData.Name;
            carrier.DockingAccess = eventData.DockingAccess;
            carrier.AllowNotorious = eventData.AllowNotorious;
            carrier.FuelLevel = eventData.FuelLevel;
            carrier.Balance = eventData.Finance.CarrierBalance;
            carrier.CarrierID = eventData.CarrierID;
            carrier.Callsign = eventData.Callsign;
            carrier.AssignCrew(eventData.Crew);
            carrier.TotalCapacity = eventData.SpaceUsage.TotalCapacity;
            carrier.FreeSpace = eventData.SpaceUsage.FreeSpace;
        }
    }
}

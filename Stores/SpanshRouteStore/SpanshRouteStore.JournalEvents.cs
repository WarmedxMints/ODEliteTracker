using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Spansh;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Stores
{
    public sealed partial class SpanshRouteStore
    {
        public override Dictionary<JournalTypeEnum, bool> EventsToParse
        {
            get => new()
            {
                { JournalTypeEnum.Fileheader, true },
                { JournalTypeEnum.Location, true },
                { JournalTypeEnum.CarrierLocation, true },
                { JournalTypeEnum.FSDJump, true},
                { JournalTypeEnum.CarrierJump, true},
            };
        }

        public override DateTime GetJournalAge(DateTime defaultAge)
        {
            return DateTime.UtcNow;
        }

        public override Task ParseHistoryStream(JournalEntry entry)
        {
            ParseJournalEvent(entry);
            return Task.CompletedTask;
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (EventsToParse.ContainsKey(evt.EventType) == false)
                return;

            switch (evt.EventData)
            {
                case LocationEvent.LocationEventArgs location:
                    OnCurrentSystemChanged(location.StarSystem);
                    break;
                case CarrierLocationEvent.CarrierLocationEventArgs carrierLocation:
                    //Carrier location event is fired when logging in so check that isn't the case
                    if (carrierLocation.Timestamp - sharedData.LastLoginTime < TimeSpan.FromSeconds(10))
                        break;
                    OnCurrentSystemChanged(carrierLocation.StarSystem);
                    break;
                case FSDJumpEvent.FSDJumpEventArgs fsdJump:
                    OnCurrentSystemChanged(fsdJump.StarSystem);
                    break;
                case CarrierJumpEvent.CarrierJumpEventArgs carrierJump:
                    OnCurrentSystemChanged(carrierJump.StarSystem);
                    break;
            }
        }

        private void OnCurrentSystemChanged(string? system)
        {
            currentSystemName = system;
            if (parserStore.IsLive == false || string.IsNullOrEmpty(system) || CurrentContainer is null || CurrentContainer.Targets.Count < 1)
            {
                return;
            }

            if (NextTarget is not null && NextTarget.SystemName.Equals(system, StringComparison.OrdinalIgnoreCase))
            {
                int index = CurrentContainer.Targets.IndexOf(NextTarget);

                if (index > CurrentIndex)
                {
                    CurrentIndex = index;

                    if (CurrentContainer.RouteType == SpanshRouteType.GalaxyPlotter
                    && string.IsNullOrEmpty(CurrentTarget?.Property3) == false
                    && CurrentTarget.Property3.Contains("Yes", StringComparison.OrdinalIgnoreCase))
                    {
                        notificationService.ShowBasicNotification(new Notifications.NotificationArgs(NextTarget.SystemName, [Loc.Get("Refuel System")], Models.Settings.NotificationOptions.SpanshRefuel));
                    }
                }
            }

            autoCopy.OnArrived(system);
        }
    }
}

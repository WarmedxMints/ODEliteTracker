using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Notifications;

namespace ODEliteTracker.Stores
{
    public sealed partial class FleetCarrierDataStore
    {
        public event EventHandler<string>? OnPersonalCarrierTimeTick
        {
            add { fleetCarrierTimer.OnTick += value; }
            remove { fleetCarrierTimer.OnTick -= value; }
        }

        public event EventHandler<bool>? OnCarrierTimerRunning
        {
            add { fleetCarrierTimer.OnTimerRunning += value; }
            remove { fleetCarrierTimer.OnTimerRunning -= value; }
        }

        public event EventHandler? OnCarrierTimerFinished
        {
            add { fleetCarrierTimer.CountDownFinishedEvent += value; }
            remove { fleetCarrierTimer.CountDownFinishedEvent -= value; }
        }

        public event EventHandler<string>? OnSquadCarrierTimeTick
        {
            add { squadFleetCarrierTimer.OnTick += value; }
            remove { squadFleetCarrierTimer.OnTick -= value; }
        }

        public event EventHandler<bool>? OnSquadCarrierTimerRunning
        {
            add { squadFleetCarrierTimer.OnTimerRunning += value; }
            remove { squadFleetCarrierTimer.OnTimerRunning -= value; }
        }

        public event EventHandler? OnSquadCarrierTimerFinished
        {
            add { squadFleetCarrierTimer.CountDownFinishedEvent += value; }
            remove { squadFleetCarrierTimer.CountDownFinishedEvent -= value; }
        }

        private void FleetCarrierTimer_CountDownFinishedEvent(object? sender, EventArgs e)
        {
            var args = new NotificationArgs(Loc.Get("Fleet Carrier"), [Loc.Get("Carrier Cooldown Complete")], Models.Settings.NotificationOptions.FleetCarrierReady);

            notificationService.ShowBasicNotification(args);

            if (settings.FleetCarrierSettings.PlayOnPersonalCarrierCooldown)
            {
                _ = AudioPlayer.PlayFile(settings.FleetCarrierSettings.TimerAudioFile, settings.FleetCarrierSettings.Volume);
            }
        }

        private void SquadFleetCarrierTimer_CountDownFinishedEvent(object? sender, EventArgs e)
        {
            var args = new NotificationArgs(Loc.Get("Squadron Fleet Carrier"), [Loc.Get("Carrier Cooldown Complete")], Models.Settings.NotificationOptions.SqaudCarrierReady);

            notificationService.ShowBasicNotification(args);

            if (settings.FleetCarrierSettings.PlayOnSquadronCarrierCooldown)
            {
                _ = AudioPlayer.PlayFile(settings.FleetCarrierSettings.TimerAudioFile, settings.FleetCarrierSettings.Volume);
            }
        }
    }
}

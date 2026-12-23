using ODEliteTracker.Models.Ship;

namespace ODEliteTracker.Stores
{
    public sealed partial class MiningDataStore
    {
        private void TiggerProspectorUpdateEvent()
        {
            if (IsLive == false)
                return;

            LatestProspectorUpdated?.Invoke(this, EventArgs.Empty);
        }

        private void TriggerCurrentSessionEvent()
        {
            if (IsLive == false || currentSession == null)
            {
                return;
            }

            CurrentSessionUpdated?.Invoke(this, EventArgs.Empty);
        }

        private void CheckSession(DateTime time)
        {
            if (currentSession == null)
            {
                return;
            }

            if (currentSession.HasData == false)
            {
                currentSession = null;
                latestProspector = null;
                if (IsLive)
                {
                    LatestProspectorUpdated?.Invoke(this, EventArgs.Empty);
                    CurrentSessionUpdated?.Invoke(this, EventArgs.Empty);
                }
                return;
            }
            currentSession.TimeFinished = time;
            if (latestProspector != null)
            {
                currentSession.AddProspector(latestProspector);
            }
            var clone = currentSession.Clone();

            if (clone == null)
            {
                return;
            }

            sessions.Add(clone);
            currentSession = null;
            latestProspector = null;
            if (IsLive)
            {
                LatestProspectorUpdated?.Invoke(this, EventArgs.Empty);
                CurrentSessionUpdated?.Invoke(this, EventArgs.Empty);
                SessionsUpdated?.Invoke(this, EventArgs.Empty);
            }
        }

        private void OnShipCargoUpdated(object? sender, ShipInfo? e)
        {
            //throw new NotImplementedException();
        }
    }
}

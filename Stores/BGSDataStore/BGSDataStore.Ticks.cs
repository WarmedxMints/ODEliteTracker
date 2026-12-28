using ODEliteTracker.Database.DTOs;
using ODEliteTracker.Models.BGS;
using ODEliteTracker.Models.Missions;
using ODMVVM.Helpers;

namespace ODEliteTracker.Stores
{
    public sealed partial class BGSDataStore
    {
        private void UpdatePreviousThursday()
        {
            var previous = EliteHelpers.PreviousThursday();

            if (previous == lastThursday)
                return;

            lastThursday = previous;

            if (megaShipScans.RemoveAll(x => x.ScanDate < lastThursday) == 0)
                return;

            MegaShipScansUpdated?.Invoke(this, EventArgs.Empty);
        }

        private void OnNewTick(object? sender, EventArgs e)
        {
            tickContainer = new(tickDataStore.BGSTickData);

            //Still reading the history. Everything is worked out from the new list once that is done
            if (IsLive == false)
                return;

            CheckCurrentSystemVisited();
            OnNewTickDetected?.Invoke(this, EventArgs.Empty);
        }

        public Tuple<IEnumerable<BGSTickSystem>, IEnumerable<BGSMission>> GetTickInfo(string? id)
        {
            if (id == null)
                return Tuple.Create<IEnumerable<BGSTickSystem>, IEnumerable<BGSMission>>([], []);

            selectedTick = tickContainer.GetTickFromTo(id);

            var missions = this.missions.Where(x => selectedTick.TimeWithinTick(x.CompletionTime)
                                            && (x.CurrentState == MissionState.Completed || x.CurrentState == MissionState.Failed)).ToList();
            var systems = new List<BGSTickSystem>();

            foreach (var system in this.systems.Values)
            {
                var validSystem = system.GetBGSTickSystem(selectedTick);

                if (validSystem != null)
                {
                    systems.Add(validSystem);
                }
            }

            return Tuple.Create<IEnumerable<BGSTickSystem>, IEnumerable<BGSMission>>(systems, missions);
        }

        internal async Task<BGSTickData> AddTick(DateTime dateTime)
        {
            var tick = await tickDataStore.AddTick(dateTime);
            tickContainer.UpdateTickData(tickDataStore.BGSTickData);
            CheckCurrentSystemVisited();
            return tick;
        }

        internal async Task DeleteTick(string iD)
        {
            await tickDataStore.DeleteTick(iD);
            tickContainer.UpdateTickData(tickDataStore.BGSTickData);
        }

        public void CheckForNewTick()
        {
            if (IsLive == false)
            {
                return;
            }
            _ = Task.Factory.StartNew(() => tickDataStore.CheckForNewTick());
        }
    }
}

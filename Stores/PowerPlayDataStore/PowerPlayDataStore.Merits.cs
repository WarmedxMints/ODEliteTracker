using EliteJournalReader.Events;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.PowerPlay;

namespace ODEliteTracker.Stores
{
    public sealed partial class PowerPlayDataStore
    {
        private void UpdatePledgeData(PowerplayMeritsEvent.PowerplayMeritsEventArgs merits)
        {
            if (PledgeData != null)
            {
                PledgeData.Merits = merits.TotalMerits;

                if (merits.Timestamp >= currentCycle)
                    PledgeData.MeritsEarnedThisCycle += merits.MeritsGained;

                if (IsLive)
                    PledgeDataUpdated?.Invoke(this, PledgeData);
            }
        }

        private bool GetVisitedCycle(DateTime timeStamp, out DateTime cycle)
        {
            if (timeStamp > previousCycle && timeStamp < currentCycle)
            {
                cycle = previousCycle;
                return true;
            }
            if (timeStamp > currentCycle)
            {
                cycle = currentCycle;
                return true;
            }
            cycle = DateTime.MinValue;
            return false;
        }

        private void AddActivity(string activity, int count)
        {
            if (activities.TryGetValue(activity, out int value))
            {
                activities[activity] += count;
                return;
            }

            activities.Add(activity, count);
        }
        private void SetActivity(DateTime cycle, string activity, DateTime eventTime, int count = 1)
        {

            AddActivity(activity, count);
            lastActivity = eventTime;
            if (storedMerits == 0 || activities.Count == 0)
            {
                return;
            }

            if (systems.TryGetValue(currentSystemAddress, out var system))
            {
                if (system.CycleData.TryGetValue(cycle, out var ppData))
                {
                    var value = storedMerits;
                    storedMerits = 0;
                    AddMerits(ppData, value);
                    UpdateSystemIfLive(system);
                    return;
                }

                var data = new PowerplayCycleData();

                AddMerits(data, storedMerits);
                system.CycleData.Add(cycle, data);
                storedMerits = 0;
                UpdateSystemIfLive(system);
            }
        }

        private void ClearActivities(DateTime cycle)
        {
            inPowerplayCZ = false;
            if (storedMerits <= 0)
            {
                activities.Clear();
                return;
            }

            if (CurrentSystem != null && CurrentSystem.CycleData.TryGetValue(cycle, out var ppData))
            {
                var value = storedMerits;
                storedMerits = 0;
                AddMerits(ppData, value);
                if (storedMerits > 0)
                {
                    ppData.MeritList.Add(new(Loc.Later("Unknown"), storedMerits));
                    storedMerits = 0;
                }
                UpdateSystemIfLive(CurrentSystem);
                activities.Clear();
            }
        }
        private void AddMerits(PowerplayCycleData data, int value)
        {
            //FDEV being the pain that they are will sometime write the merits event before the activity
            //So we store the value and apply it next time the activity is set
            if (activities.Count == 0)
            {
                storedMerits += value;
                return;
            }

            if (value < 10 && activities.TryGetValue("Ship Scans", out var count))
            {
                data.MeritList.Add(new("Ship Scans", value));
                activities["Ship Scans"]--;
                if (activities["Ship Scans"] == 0)
                {
                    activities.Remove("Ship Scans");
                }
                if (IsLive)
                    MeritsEarned?.Invoke(this, value);

                return;
            }

            if (inPowerplayCZ)
            {
                data.MeritList.Add(new("Enemy CZ Kills", value + storedMerits));
                storedMerits = 0;
                if (IsLive)
                    MeritsEarned?.Invoke(this, value);
                return;
            }

            var other = activities.FirstOrDefault(x => x.Key != "Ship Scans" && x.Value > 0);

            if (other.Value == 0)
            {
                storedMerits += value;
                return;
            }

            data.MeritList.Add(new(other.Key, value + storedMerits));
            storedMerits = 0;
            activities[other.Key]--;
            if (activities[other.Key] == 0)
            {
                activities.Remove(other.Key);
            }
            if (IsLive)
                MeritsEarned?.Invoke(this, value);

        }
    }
}

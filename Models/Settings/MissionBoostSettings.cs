using ODMVVM.ViewModels;
using System;
using System.Collections.Generic;

namespace ODEliteTracker.Models.Settings
{
    /// <summary>
    /// Shows mission rewards with the squadron mission boost applied (currently 7.5%)
    /// </summary>
    public sealed class MissionBoostSettings : ODObservableObject
    {
        public const double Multiplier = 1.075;

        private bool enabled;
        private string squadronFaction = string.Empty;
        private bool squadronFactionOnly;

        /// <summary>
        /// Show the boosted values in the mission lists and stack totals
        /// </summary>
        public bool Enabled
        {
            get => enabled;
            set
            {
                if (enabled == value)
                    return;
                enabled = value;
                OnPropertyChanged(nameof(Enabled));
                OnSettingsChanged();
            }
        }

        /// <summary>
        /// Name of the faction the commander's squadron is aligned with
        /// </summary>
        public string SquadronFaction
        {
            get => squadronFaction;
            set
            {
                value ??= string.Empty;
                if (squadronFaction == value)
                    return;
                squadronFaction = value;
                OnPropertyChanged(nameof(SquadronFaction));
                OnSettingsChanged();
            }
        }

        /// <summary>
        /// False applies the boost to every mission (the primary perk).
        /// True applies it only to missions issued by <see cref="SquadronFaction"/> (the faction perk).
        /// </summary>
        public bool SquadronFactionOnly
        {
            get => squadronFactionOnly;
            set
            {
                if (squadronFactionOnly == value)
                    return;
                squadronFactionOnly = value;
                OnPropertyChanged(nameof(SquadronFactionOnly));
                OnSettingsChanged();
            }
        }

        private readonly List<WeakReference<EventHandler>> changedHandlers = [];

        /// <summary>
        /// Registers a handler to be told when any of the settings change.
        /// Only a weak reference is kept, so the settings never keep a view model alive.
        /// The subscriber must hold on to the handler for as long as it wants updates.
        /// </summary>
        public void Subscribe(EventHandler handler)
        {
            RemoveCollected();
            changedHandlers.Add(new WeakReference<EventHandler>(handler));
        }

        private void RemoveCollected()
        {
            changedHandlers.RemoveAll(x => x.TryGetTarget(out _) == false);
        }

        public static MissionBoostSettings GetDefault()
        {
            return new();
        }

        private void OnSettingsChanged()
        {
            RemoveCollected();

            //Copy the live handlers first so a handler can't change the list while it is being notified
            var handlers = new List<EventHandler>(changedHandlers.Count);
            foreach (var weak in changedHandlers)
            {
                if (weak.TryGetTarget(out var handler))
                    handlers.Add(handler);
            }

            foreach (var handler in handlers)
                handler(this, System.EventArgs.Empty);
        }

        /// <summary>
        /// Returns the reward to display for a mission
        /// </summary>
        public int Apply(int reward, string? issuingFaction)
        {
            if (Enabled == false)
                return reward;

            if (SquadronFactionOnly)
            {
                var faction = SquadronFaction.Trim();
                if (faction.Length == 0 || string.Equals(issuingFaction, faction, StringComparison.OrdinalIgnoreCase) == false)
                    return reward;
            }

            return (int)Math.Round(reward * Multiplier, MidpointRounding.AwayFromZero);
        }
    }
}

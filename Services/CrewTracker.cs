using EliteJournalReader;
using EliteJournalReader.Events;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Services
{
    /// <summary>
    /// Follows whether the commander is aboard someone else's ship, remotely or in person.
    /// The journal then has the captain's ship and cargo, and often an empty mission list while missions are still active.
    /// </summary>
    internal sealed class CrewTracker
    {
        /// <summary>A store using this needs these events, including from its history.</summary>
        public static readonly JournalTypeEnum[] EventsNeeded =
        [
            JournalTypeEnum.LoadGame,
            JournalTypeEnum.Location,
            JournalTypeEnum.Embark,
            JournalTypeEnum.Disembark,
            JournalTypeEnum.JoinACrew,
            JournalTypeEnum.QuitACrew
        ];

        private string? commanderName;

        public bool AboardOtherShip { get; private set; }

        public void Update(JournalEntry evt)
        {
            if (Array.IndexOf(EventsNeeded, evt.EventType) < 0)
                return;

            if (evt.EventData is LoadGameEvent.LoadGameEventArgs loadGame)
                commanderName = loadGame.Commander;

            if ((evt.OriginalEvent ?? evt.EventData.OriginalEvent) is { } raw)
                AboardOtherShip = JournalUploadRules.IsOnCrew(raw, AboardOtherShip, commanderName);
        }

        public void Reset()
        {
            AboardOtherShip = false;
            commanderName = null;
        }
    }
}

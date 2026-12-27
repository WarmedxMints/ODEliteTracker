using EliteJournalReader;
using ODEliteTracker.Models.History;

namespace ODEliteTracker.EventServer
{
    /// <summary>The events which can be sent to the user's own server.</summary>
    public static class EventServerEvents
    {
        /// <summary>Chat, and those about who the player is with. Other people haven't agreed to being sent anywhere.</summary>
        private static readonly HashSet<JournalTypeEnum> neverSent =
        [
            JournalTypeEnum.ReceiveText, JournalTypeEnum.SendText, JournalTypeEnum.Friends,
            JournalTypeEnum.WingAdd, JournalTypeEnum.WingInvite, JournalTypeEnum.WingJoin, JournalTypeEnum.WingLeave,
            JournalTypeEnum.JoinACrew, JournalTypeEnum.QuitACrew, JournalTypeEnum.CrewLaunchFighter, JournalTypeEnum.CrewMemberJoins,
            JournalTypeEnum.CrewMemberQuits, JournalTypeEnum.CrewMemberRoleChange, JournalTypeEnum.KickCrewMember
        ];

        public static IReadOnlyList<JournalTypeEnum> All { get; } = [.. HistoryEvents.All.Where(CanSend)];

        public static IReadOnlyList<HistoryEventGroup> Groups
            => [.. HistoryEvents.Groups.Select(x => x with { Types = [.. x.Types.Where(CanSend)] }).Where(x => x.Types.Count > 0)];

        public static bool CanSend(JournalTypeEnum type) => !neverSent.Contains(type);
    }
}

using EliteJournalReader;

namespace ODEliteTracker.Helpers
{
    public static class PowerplayHelpers
    {
        /// <summary>
        /// The game can't write a progress of less than 0, so it wraps round to a huge number such as 12271.365 instead.
        /// This takes the wrap off again. The amounts were measured from EDDN messages, except for strongholds, where none have been seen.
        /// </summary>
        public static double FixControlProgress(PowerplayState state, double progress)
        {
            if (progress < 1000)
                return progress;

            const double wrap = 4294967296; // 2^32

            return state switch
            {
                PowerplayState.Exploited => progress - (wrap / 349999),
                PowerplayState.Fortified => progress - (wrap / 650000),
                PowerplayState.Stronghold => progress - (wrap / 1000000),
                _ => progress
            };
        }

        public static string GetControlProgressText(PowerplayState state, double progress) => $"{FixControlProgress(state, progress) * 100:N2} %";
    }
}

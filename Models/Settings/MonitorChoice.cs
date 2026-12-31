using ODEliteTracker.Localisation;
using ODMVVM.Helpers;

namespace ODEliteTracker.Models.Settings
{
    /// <param name="Id">Empty for whichever monitor is the primary</param>
    /// <param name="Name">Kept with the settings, to say which one it was when it isn't connected</param>
    public sealed record MonitorChoice(string Id, string Name, bool IsConnected = true)
    {
        public override string ToString() => Id.Length == 0
            ? Loc.Get("Primary Monitor")
            : IsConnected ? Name : Loc.Format($"{Name} (not connected)");

        /// <summary>The primary, every connected monitor, and the chosen one even if it isn't connected.</summary>
        public static List<MonitorChoice> GetAll(string chosenId, string chosenName)
        {
            List<MonitorChoice> choices = [new(string.Empty, string.Empty)];
            choices.AddRange(ScreenHelper.GetScreens().Select(x => new MonitorChoice(x.Id,
                $"{x.Number}: {x.Name} ({x.Width} x {x.Height})".Replace(":  (", " ("))));

            if (!choices.Any(x => x.Id == chosenId))
                choices.Add(new(chosenId, chosenName, false));
            return choices;
        }
    }
}

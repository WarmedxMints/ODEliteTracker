#if DEBUG
using EliteJournalReader.Events;
using ODEliteTracker.Models.Settings;
using ODMVVM.Helpers.Mining;
using System.Globalization;
using System.IO;

namespace ODEliteTracker.Stores
{
    /// <summary>
    /// Writes where the handbrake was put on, to work out how close the game lets rigs be. Opening the role panel then means it was refused,
    /// and marking a rig means it wasn't.
    /// </summary>
    public sealed partial class RigStore
    {
        private static readonly string TriesFile = Path.Combine(AppContext.BaseDirectory, "rig-tries.txt");

        private bool wasBraked;
        private bool isRefused;

        partial void LogTries(StatusFileEvent e)
        {
            var isBraked = inRhino && e.Flags.HasFlag(StatusFlags.SrvHandbrake);
            if (isBraked && !wasBraked)
            {
                isRefused = false;
                var (latitude, longitude) = RigField.GetLanding(e.Latitude, e.Longitude, e.Heading, e.PlanetRadius);
                var landing = new Rig(0, latitude, longitude);
                WriteTry(FormattableString.Invariant($"handbrake at {e.Latitude:0.######} {e.Longitude:0.######} heading {e.Heading} on {e.BodyName} #{Location} radius {e.PlanetRadius}, next rig would be ")
                         + string.Join(", ", Rigs.Select(x => FormattableString.Invariant($"{RigField.Distance(landing, x, e.PlanetRadius):0.00} m from {x.Number}"))));
            }
            else if (isBraked && !isRefused && e.GuiFocus == StatusGuiFocus.RolePanel)
            {
                isRefused = true;
                WriteTry("REFUSED");
            }
            wasBraked = isBraked;
        }

        partial void LogFire(ControlInput? button, string what)
        {
            if (button != null && FireSlot.Input?.Main == button)
                WriteTry($"fire {what} at {DateTime.UtcNow:ss.fff}, automatic {AutoMark}, can fire {canFire}, group picked {FireGroup}");
        }

        partial void LogRigs(IReadOnlyList<Rig> before, IReadOnlyList<Rig> after)
        {
            foreach (var rig in after.Except(before))
                WriteTry(string.Create(CultureInfo.InvariantCulture, $"MARKED {rig.Number} at {rig.Latitude:0.########} {rig.Longitude:0.########}"));
            foreach (var rig in before.Except(after))
                WriteTry($"cleared {rig.Number}");
        }

        private static void WriteTry(string text)
        {
            try
            {
                File.AppendAllText(TriesFile, $"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
#endif

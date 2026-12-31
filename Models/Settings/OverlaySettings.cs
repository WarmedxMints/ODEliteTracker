using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Themes.Overlay;
using System.Windows.Input;

namespace ODEliteTracker.Models.Settings
{
    public sealed class OverlaySettings
    {
        public OverlayTheme CurrentTheme { get; set; }
        /// <summary>Held with the mouse over an overlay to turn it back on after Click Through.</summary>
        public Key ClickThroughKey { get; set; } = Key.LeftShift;
        /// <summary>For the Rhino's rigs by number, 0 for the next one that isn't out, and -1 for what fires one in the game.</summary>
        public Dictionary<int, ControlInput?> RigControls { get; set; } = [];
        /// <summary>Marks a rig when it looks like the game deployed one.</summary>
        public bool AutoMarkRigs { get; set; }
        public bool ClearRigsOnOre { get; set; }
        /// <summary>The fire group that rigs are deployed from, counting from 0.</summary>
        public int RigFireGroup { get; set; }

        internal string GetClickThroughText()
            => Loc.Format($"Click Through\nWhen activated, the window is made transparent to the mouse cursor.\nHold {KeyHelper.GetName(ClickThroughKey)} when the cursor is over the window to re-activate");
    }
}
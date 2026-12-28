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

        internal string GetClickThroughText()
            => Loc.Format($"Click Through\nWhen activated, the window is made transparent to the mouse cursor.\nHold {KeyHelper.GetName(ClickThroughKey)} when the cursor is over the window to re-activate");
    }
}
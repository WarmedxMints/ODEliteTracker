using ODEliteTracker.Models.Settings;

namespace ODEliteTracker.Notifications
{
    /// <param name="StationType">In English, as the icon comes from it.</param>
    public record NotificationArgs(string Header, string[] Text, NotificationOptions Type, string? StationType = null);
}
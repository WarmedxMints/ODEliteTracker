using System.Windows;
using System.Windows.Media.Animation;

namespace ODEliteTracker.Controls.Exploration.Boxel
{
    /// <summary>
    /// Caps WPF's composition tick (and therefore CompositionTarget.Rendering, WPF animations and the
    /// HelixToolkit D3DImage present) to a fixed rate so the map controls don't render at monitor refresh
    /// while a game is running. This is process-wide, and WPF only allows the metadata override once per type
    /// and only before Timeline properties are first used, so for the most reliable result call
    /// <c>MapFrameRateLimiter.Apply()</c> once from App.OnStartup, before any window is created.
    /// </summary>
    public static class MapFrameRateLimiter
    {
        /// <summary>Movement loops skip ticks closer together than this. 12 ms keeps every tick on a 60 Hz display,
        /// every 2nd tick on 144 Hz (72/s, evenly spaced) and every tick on 120 Hz; the previous 15 ms dropped
        /// 144 Hz to every 3rd tick (48/s).</summary>
        public static readonly TimeSpan MovementFrameInterval = TimeSpan.FromMilliseconds(12);

        private static bool _attempted;

        /// <summary>True once WPF's default timeline frame rate is confirmed to equal the requested cap.</summary>
        public static bool IsApplied { get; private set; }

        /// <summary>What WPF's default timeline frame rate is. NOTE: this governs WPF animations; it does not cap HelixToolkit's render loop.</summary>
        public static string Status { get; private set; } = "not applied";

        public static void Apply(int framesPerSecond = 60)
        {
            if (_attempted)
                return;
            _attempted = true;

            try
            {
                Timeline.DesiredFrameRateProperty.OverrideMetadata(
                    typeof(Timeline),
                    new FrameworkPropertyMetadata { DefaultValue = framesPerSecond });
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // Already overridden, or Timeline metadata was already in use. Fall through and check what is in effect.
                Status = ex.Message;
            }

            // Whatever happened above, report what WPF will actually use.
            int? effective = Timeline.DesiredFrameRateProperty.GetMetadata(typeof(Timeline)).DefaultValue as int?;
            IsApplied = effective == framesPerSecond;
            Status = IsApplied ? $"WPF timeline rate {framesPerSecond} (does not limit Helix renders)" : $"WPF timeline rate not set (default {effective?.ToString() ?? "monitor rate"}); call Apply() in App.OnStartup";
            System.Diagnostics.Debug.WriteLine($"[MapFrameRateLimiter] {Status}");
        }
    }
}
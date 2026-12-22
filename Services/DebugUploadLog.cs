using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace ODEliteTracker.Services
{
    /// <summary>Debug builds save what was uploaded, one JSON object per line. Only pass the events, never the API key.</summary>
    internal static class DebugUploadLog
    {
        private static readonly object fileLock = new();

        internal static string LogDirectory { get; set; } = @"C:\Temp";

        [Conditional("DEBUG")]
        internal static void Write(string service, JArray events, string result)
        {
            try
            {
                var now = DateTime.UtcNow;
                var line = new JObject
                {
                    ["loggedAt"] = now.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
                    ["result"] = result,
                    ["events"] = events
                };

                lock (fileLock)
                {
                    Directory.CreateDirectory(LogDirectory);
                    File.AppendAllText(Path.Combine(LogDirectory, $"{service}-{now:yyyy-MM-dd}.jsonl"), line.ToString(Formatting.None) + Environment.NewLine);
                }
            }
            catch (Exception ex)
            {
                // Never let debug logging affect uploads
                Debug.WriteLine($"[{service} UPLOAD LOG] {ex.Message}");
            }
        }
    }
}

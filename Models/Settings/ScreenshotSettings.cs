using System.IO;

namespace ODEliteTracker.Models.Settings
{
    public enum ScreenshotOutputFormat
    {
        Png = 0,
        Jpg = 1
    }

    public sealed class ScreenshotSettings
    {
        public bool Enabled { get; set; } = false;

        public string SourceFolder { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            "Frontier Developments",
            "Elite Dangerous");

        public string OutputFolder { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            "Frontier Developments",
            "Elite Dangerous");
        /// <summary>
        /// Optional relative subfolder template (e.g. "{Commander}\{System}\{Date}" or "{Date}\{System}").
        /// Leave blank to save directly in OutputFolder.
        /// </summary>
        public string SubfolderTemplate { get; set; } = string.Empty;
        public ScreenshotOutputFormat Format { get; set; } = ScreenshotOutputFormat.Png;
        public int JpegQuality { get; set; } = 90;

        /// <summary>
        /// Supported tokens: {Date}, {Time}, {System}, {SpanshApiBody}, {Original}
        /// </summary>
        public string FilenameTemplate { get; set; } = "{Date}_{Time}_{System}_{Body}";

        public bool DeleteOriginalBmp { get; set; } = false;
        public bool DeleteOriginalBmpOnBatch { get; set; } = false;
        public bool CopyToClipboard { get; set; } = false;
        public bool MarkHighRes { get; set; } = false;
    }
}
using Microsoft.VisualBasic.FileIO;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using ODJournalDatabase.JournalManagement;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ODEliteTracker.Services
{
    public sealed class ScreenshotConverterService
    {
        private const string LogCategory = "Screenshots";
        private readonly AppLogService _appLog;
        private readonly IManageJournalEvents journalManager;
        private readonly NotificationService notificationService;
        private readonly string _manifestPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ODEliteTracker",
            "converted_screenshots.txt");

        public ScreenshotConverterService(AppLogService appLog, IManageJournalEvents journalManager, NotificationService notificationService)
        {
            _appLog = appLog;
            this.journalManager = journalManager;
            this.notificationService = notificationService;
        }

        public async Task ConvertScreenshotAsync(ScreenshotSettings settings, string journalFilename, DateTime timestampUtc, string? starSystem, string? body)
        {
            if (!settings.Enabled || journalManager.SelectedCommander == null || string.IsNullOrWhiteSpace(journalFilename))
                return;

            // Elite Dangerous writes "\ED_Pictures\Screenshot_0001.bmp" in the journal event
            string rawFileName = Path.GetFileName(journalFilename.Replace('\\', Path.DirectorySeparatorChar));
            if (string.IsNullOrEmpty(rawFileName))
                return;

            string sourcePath = Path.Combine(settings.SourceFolder, rawFileName);

            // Brief retry loop in case disk flush takes a few milliseconds after journal write
            if (!await WaitForFileReadyAsync(sourcePath, TimeSpan.FromSeconds(5)))
            {
                _appLog.Warn(LogCategory, $"Source screenshot not found or locked: {sourcePath}");
                return;
            }

            var sourceInfo = new FileInfo(sourcePath);
            bool ok = await ConvertFileCoreAsync(
                sourcePath,
                timestampUtc,
                journalManager.SelectedCommander.Name,
                starSystem,
                body,
                settings,
                allowClipboard: true,
                CancellationToken.None);

            if (ok && File.Exists(sourcePath))
            {
                RecordConvertedFingerprint(sourceInfo);
                if (settings.DeleteOriginalBmp)
                {
                    await MoveToRecycleBinAsync(sourcePath);
                }
            }
        }

        private async Task<bool> ConvertFileCoreAsync(string sourcePath,
                                                      DateTime timestampUtc,
                                                      string? commanderName,
                                                      string? starSystem,
                                                      string? body,
                                                      ScreenshotSettings settings,
                                                      bool allowClipboard,
                                                      CancellationToken ct)
        {
            if (!File.Exists(sourcePath))
                return false;

            string rawFileName = Path.GetFileName(sourcePath);
            bool appendHighRes = rawFileName.Contains("HighRes", StringComparison.InvariantCultureIgnoreCase)
                && settings.MarkHighRes
                && !settings.FilenameTemplate.Contains("{Original}", StringComparison.OrdinalIgnoreCase);

            try
            {
                DateTime localTime = timestampUtc.ToLocalTime();
                string targetFolder = ResolveTargetFolder(
                    settings.OutputFolder,
                    settings.SubfolderTemplate,
                    localTime,
                    commanderName,
                    starSystem,
                    body);

                Directory.CreateDirectory(targetFolder);

                string ext = settings.Format == ScreenshotOutputFormat.Jpg ? ".jpg" : ".png";
                string baseName = FormatFileName(
                    settings.FilenameTemplate,
                    Path.GetFileNameWithoutExtension(rawFileName),
                    localTime,
                    starSystem,
                    body,
                    appendHighRes);

                string outputPath = GetUniqueFilePath(targetFolder, baseName, ext);

                BitmapSource? clipboardBitmap = await Task.Run(() =>
                {
                    ct.ThrowIfCancellationRequested();

                    using var inputStream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    var decoder = BitmapDecoder.Create(
                        inputStream,
                        BitmapCreateOptions.PreservePixelFormat,
                        BitmapCacheOption.OnLoad);

                    BitmapFrame frame = decoder.Frames[0];
                    if (frame.CanFreeze)
                        frame.Freeze();

                    BitmapEncoder encoder = settings.Format == ScreenshotOutputFormat.Jpg
                        ? new JpegBitmapEncoder { QualityLevel = Math.Clamp(settings.JpegQuality, 10, 100) }
                        : new PngBitmapEncoder();

                    encoder.Frames.Add(frame);

                    using var outputStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
                    encoder.Save(outputStream);

                    return allowClipboard && settings.CopyToClipboard ? frame : null;
                }, ct);

                if (allowClipboard)
                {
                    _appLog.Activity(LogCategory, $"Converted {rawFileName} -> {Path.GetFileName(outputPath)}");
                }

                if (clipboardBitmap is not null && Application.Current?.Dispatcher is { } dispatcher)
                {
                    await dispatcher.InvokeAsync(() =>
                    {
                        Clipboard.SetImage(clipboardBitmap);
                        notificationService.ShowBasicNotification(
                            new Notifications.NotificationArgs(Loc.Get("Clipboard"), [baseName, Loc.Get("Copied To Clipboard")], NotificationOptions.CopyToClipboard));
                    });
                }

                return File.Exists(outputPath) && new FileInfo(outputPath).Length > 0;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _appLog.Error(LogCategory, $"Failed to convert {rawFileName}: {ex.Message}", ex);
                return false;
            }
        }

        private static string ResolveTargetFolder(string rootOutputFolder, string? subfolderTemplate, DateTime localTime, string? commander, string? system, string? body)
        {
            if (string.IsNullOrWhiteSpace(subfolderTemplate))
                return rootOutputFolder;

            string localDate = string.Join("-", localTime
                .ToString("d")
                .Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));

            // Split on directory separators first so each folder level is sanitized safely
            var rawSegments = subfolderTemplate.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
            var safeSegments = new List<string>(rawSegments.Length);

            foreach (var seg in rawSegments)
            {
                string expanded = seg
                    .Replace("{Commander}", SanitizePathSegment(commander), StringComparison.OrdinalIgnoreCase)
                    .Replace("{System}", SanitizePathSegment(system), StringComparison.OrdinalIgnoreCase)
                    .Replace("{Body}", SanitizePathSegment(body), StringComparison.OrdinalIgnoreCase)
                    .Replace("{Date}", localDate, StringComparison.OrdinalIgnoreCase)
                    .Replace("{Time}", localTime.ToString("HH-mm-ss"), StringComparison.OrdinalIgnoreCase)
                    .Trim('_', '-', ' ', '.');

                if (!string.IsNullOrEmpty(expanded))
                    safeSegments.Add(expanded);
            }

            return safeSegments.Count > 0
                ? Path.Combine([rootOutputFolder, .. safeSegments])
                : rootOutputFolder;
        }

        private static async Task<bool> WaitForFileReadyAsync(string path, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                if (File.Exists(path))
                {
                    try
                    {
                        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                        if (stream.Length > 0)
                            return true;
                    }
                    catch (IOException)
                    {
                        // File still being finalized by Elite Dangerous
                    }
                }
                await Task.Delay(250);
            }
            return false;
        }

        private static string FormatFileName(string template, string originalName, DateTime localTime, string? system, string? body, bool markHiRes)
        {
            string safeTemplate = string.IsNullOrWhiteSpace(template) ? "{Original}" : template;
            string cleanSystem = SanitizePathSegment(system);
            string cleanBody = SanitizePathSegment(body);

            // Strip duplicate system prefix from body name (e.g. "Sol A 1" -> "A 1")
            if (!string.IsNullOrEmpty(cleanSystem) && cleanBody.StartsWith(cleanSystem, StringComparison.OrdinalIgnoreCase))
            {
                cleanBody = cleanBody[cleanSystem.Length..].TrimStart(' ', '-', '_');
            }

            string result = safeTemplate
                .Replace("{Date}", string.Join("-", localTime.ToLocalTime()
                    .ToString("d")
                    .Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)), StringComparison.OrdinalIgnoreCase)
                .Replace("{Time}", localTime.ToString("HH-mm-ss"), StringComparison.OrdinalIgnoreCase)
                .Replace("{System}", string.IsNullOrEmpty(cleanSystem) ? "UnknownSystem" : cleanSystem, StringComparison.OrdinalIgnoreCase)
                .Replace("{Body}", cleanBody, StringComparison.OrdinalIgnoreCase)
                .Replace("{Original}", originalName, StringComparison.OrdinalIgnoreCase);

            // Collapse trailing/double underscores when {SpanshApiBody} is empty (e.g. in supercruise)
            while (result.Contains("__", StringComparison.Ordinal))
                result = result.Replace("__", "_", StringComparison.Ordinal);

            var ret = result.Trim('_', '-', ' ');
            return markHiRes ? $"{ret} (HighRes)" : ret;
        }

        private static string SanitizePathSegment(string? input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;

            char[] invalid = Path.GetInvalidFileNameChars();
            return new string(input.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        }

        private static string GetUniqueFilePath(string folder, string baseName, string extension)
        {
            string candidate = Path.Combine(folder, baseName + extension);
            int counter = 1;
            while (File.Exists(candidate))
            {
                candidate = Path.Combine(folder, $"{baseName}_{counter}{extension}");
                counter++;
            }
            return candidate;
        }

        #region Batch Convert
        private HashSet<string> LoadConvertedManifest()
        {
            if (!File.Exists(_manifestPath))
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            return new HashSet<string>(
                File.ReadAllLines(_manifestPath).Where(line => !string.IsNullOrWhiteSpace(line)),
                StringComparer.OrdinalIgnoreCase);
        }

        private void RecordConvertedFingerprint(FileInfo file, HashSet<string>? manifest = null)
        {
            string fp = GetFileFingerprint(file);
            manifest?.Add(fp);

            Directory.CreateDirectory(Path.GetDirectoryName(_manifestPath)!);
            File.AppendAllLines(_manifestPath, [fp]);
        }

        private static string GetFileFingerprint(FileInfo file)
            => $"{file.Name}|{file.LastWriteTimeUtc.Ticks}|{file.Length}";

        public List<FileInfo> GetUnconvertedBmps(ScreenshotSettings settings)
        {
            if (string.IsNullOrWhiteSpace(settings.SourceFolder) || !Directory.Exists(settings.SourceFolder))
                return [];

            var manifest = LoadConvertedManifest();

            return new DirectoryInfo(settings.SourceFolder)
                .EnumerateFiles("*.bmp", System.IO.SearchOption.TopDirectoryOnly)
                .Where(f => !manifest.Contains(GetFileFingerprint(f)))
                .OrderBy(f => f.LastWriteTimeUtc)
                .ToList();
        }

        public async Task<(int Converted, int Failed)> BatchConvertExistingAsync(
            ScreenshotSettings settings,
            IProgress<(int Current, int Total, string FileName)>? progress = null,
            CancellationToken ct = default)
        {
            var pendingFiles = GetUnconvertedBmps(settings);
            if (pendingFiles.Count == 0)
                return (0, 0);

            var manifest = LoadConvertedManifest();
            int converted = 0;
            int failed = 0;

            for (int i = 0; i < pendingFiles.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var file = pendingFiles[i];
                progress?.Report((i + 1, pendingFiles.Count, file.Name));

                try
                {
                    bool ok = await ConvertFileCoreAsync(
                        file.FullName,
                        file.LastWriteTimeUtc,
                        commanderName: null,
                        starSystem: null,
                        body: null,
                        settings,
                        allowClipboard: false,
                        ct);

                    if (ok)
                    {
                        RecordConvertedFingerprint(file, manifest);
                        if (settings.DeleteOriginalBmpOnBatch && file.Exists)
                        {
                            await MoveToRecycleBinAsync(file.FullName);
                            file.Refresh();
                        }
                        converted++;
                        _appLog.Activity(LogCategory, $"Converted {file.Name}");
                    }
                    else
                    {
                        failed++;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failed++;
                    _appLog.Error(LogCategory, $"Batch convert failed for {file.Name}: {ex.Message}", ex);
                }
            }
            var shots = converted == 1 ? "screenhot" : "screenshots";
            _appLog.Activity(LogCategory, $"Batch converted {converted} {shots}" + (failed > 0 ? $" ({failed} failed)" : ""));
            return (converted, failed);
        }
        #endregion

        public static Task MoveToRecycleBinAsync(string filePath)
        {
            var tcs = new TaskCompletionSource();

            var thread = new Thread(() =>
            {
                try
                {
                    FileSystem.DeleteFile(
                        filePath,
                        UIOption.OnlyErrorDialogs, // Suppresses progress UI, safe for background
                        RecycleOption.SendToRecycleBin
                    );
                    tcs.SetResult();
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            })
            {
                IsBackground = true // Won't prevent app shutdown
            };
            thread.SetApartmentState(ApartmentState.STA); // Required for Windows Shell COM
            thread.Start();

            return tcs.Task;
        }
    }
}


//using Newtonsoft.Json.Linq;
//using ODEliteTracker.Models.Settings;
//using ODJournalDatabase.JournalManagement;
//using System.IO;
//using System.Windows;
//using System.Windows.Media.Imaging;

//namespace ODEliteTracker.Services
//{
//    public sealed class ScreenshotConverterService
//    {
//        private const string LogCategory = "Screenshots";
//        private readonly AppLogService _appLog;
//        private readonly IManageJournalEvents journalManager;
//        private readonly NotificationService notificationService;
//        private readonly string _manifestPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
//                                                             "ODEliteTracker",
//                                                             "converted_screenshots.txt");
//        public ScreenshotConverterService(AppLogService appLog, IManageJournalEvents journalManager, NotificationService notificationService)
//        {
//            _appLog = appLog;
//            this.journalManager = journalManager;
//            this.notificationService = notificationService;
//        }

//        public async Task ConvertScreenshotAsync(ScreenshotSettings settings, string journalFilename, DateTime timestampUtc, string? starSystem, string? body)
//        {
//            if (!settings.Enabled || journalManager.SelectedCommander == null || string.IsNullOrWhiteSpace(journalFilename))
//                return;

//            // Elite Dangerous writes "\ED_Pictures\Screenshot_0001.bmp" in the journal event
//            string rawFileName = Path.GetFileName(journalFilename.Replace('\\', Path.DirectorySeparatorChar));
//            if (string.IsNullOrEmpty(rawFileName))
//                return;

//            var appendHighes = rawFileName.Contains("HighRes", StringComparison.InvariantCultureIgnoreCase)
//                && settings.MarkHighRes
//                && !settings.FilenameTemplate.Contains("{Original}", StringComparison.OrdinalIgnoreCase);
//            string sourcePath = Path.Combine(settings.SourceFolder, rawFileName);

//            // Brief retry loop in case disk flush takes a few milliseconds after journal write
//            if (!await WaitForFileReadyAsync(sourcePath, TimeSpan.FromSeconds(5)))
//            {
//                _appLog.Warn(LogCategory, $"Source screenshot not found or locked: {sourcePath}");
//                return;
//            }

//            try
//            {
//                string targetFolder = ResolveTargetFolder(settings.OutputFolder,
//                                          settings.SubfolderTemplate,
//                                          timestampUtc.ToLocalTime(),
//                                          journalManager.SelectedCommander.Name,
//                                          starSystem,
//                                          body);

//                Directory.CreateDirectory(settings.OutputFolder);

//                string ext = settings.Format == ScreenshotOutputFormat.Jpg ? ".jpg" : ".png";
//                string baseName = FormatFileName(
//                    settings.FilenameTemplate,
//                    Path.GetFileNameWithoutExtension(rawFileName),
//                    timestampUtc.ToLocalTime(),
//                    starSystem,
//                    body,
//                    appendHighes);

//                string outputPath = GetUniqueFilePath(targetFolder, baseName, ext);

//                BitmapSource? clipboardBitmap = await Task.Run(() =>
//                {
//                    using var inputStream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
//                    var decoder = BitmapDecoder.Create(
//                        inputStream,
//                        BitmapCreateOptions.PreservePixelFormat,
//                        BitmapCacheOption.OnLoad);

//                    BitmapFrame frame = decoder.Frames[0];
//                    if (frame.CanFreeze)
//                        frame.Freeze();

//                    BitmapEncoder encoder = settings.Format == ScreenshotOutputFormat.Jpg
//                        ? new JpegBitmapEncoder { QualityLevel = Math.Clamp(settings.JpegQuality, 10, 100) }
//                        : new PngBitmapEncoder();

//                    encoder.Frames.Add(frame);

//                    using var outputStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
//                    encoder.Save(outputStream);

//                    return settings.CopyToClipboard ? frame : null;
//                });

//                _appLog.Activity(LogCategory, $"Converted {rawFileName} -> {Path.GetFileName(outputPath)}");

//                if (clipboardBitmap is not null && Application.Current?.Dispatcher is { } dispatcher)
//                {
//                    await dispatcher.InvokeAsync(() =>
//                    {
//                        Clipboard.SetImage(clipboardBitmap);
//                        notificationService.ShowBasicNotification(new Notifications.NotificationArgs("Clipboard", [baseName, "Copied To Clipboard"], NotificationOptions.CopyToClipboard));
//                    });
//                }

//                if (settings.DeleteOriginalBmp && File.Exists(outputPath) && new FileInfo(outputPath).Length > 0)
//                {
//                    File.Delete(sourcePath);
//                }
//            }
//            catch (Exception ex)
//            {
//                _appLog.Error(LogCategory, $"Failed to convert {rawFileName}: {ex.Message}", ex);
//            }
//        }

//        private static string ResolveTargetFolder(string rootOutputFolder, string? subfolderTemplate, DateTime localTime, string? commander, string? system, string? body)
//        {
//            if (string.IsNullOrWhiteSpace(subfolderTemplate))
//                return rootOutputFolder;

//            string localDate = string.Join("-", localTime
//                .ToString("d")
//                .Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));

//            // Split on directory separators first so each folder level is sanitized safely
//            var rawSegments = subfolderTemplate.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
//            var safeSegments = new List<string>(rawSegments.Length);

//            foreach (var seg in rawSegments)
//            {
//                string expanded = seg
//                    .Replace("{Commander}", SanitizePathSegment(commander), StringComparison.OrdinalIgnoreCase)
//                    .Replace("{System}", SanitizePathSegment(system), StringComparison.OrdinalIgnoreCase)
//                    .Replace("{SpanshApiBody}", SanitizePathSegment(body), StringComparison.OrdinalIgnoreCase)
//                    .Replace("{Date}", localDate, StringComparison.OrdinalIgnoreCase)
//                    .Replace("{Time}", localTime.ToString("HH-mm-ss"), StringComparison.OrdinalIgnoreCase)
//                    .Trim('_', '-', ' ', '.');

//                if (!string.IsNullOrEmpty(expanded))
//                    safeSegments.Add(expanded);
//            }

//            return safeSegments.Count > 0
//                ? Path.Combine([rootOutputFolder, .. safeSegments])
//                : rootOutputFolder;
//        }

//        private static async Task<bool> WaitForFileReadyAsync(string path, TimeSpan timeout)
//        {
//            var deadline = DateTime.UtcNow + timeout;
//            while (DateTime.UtcNow < deadline)
//            {
//                if (File.Exists(path))
//                {
//                    try
//                    {
//                        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
//                        if (stream.Length > 0)
//                            return true;
//                    }
//                    catch (IOException)
//                    {
//                        // File still being finalized by Elite Dangerous
//                    }
//                }
//                await Task.Delay(250);
//            }
//            return false;
//        }

//        private static string FormatFileName(string template, string originalName, DateTime localTime, string? system, string? body, bool markHiRes)
//        {
//            string safeTemplate = string.IsNullOrWhiteSpace(template) ? "{Original}" : template;
//            string cleanSystem = SanitizePathSegment(system);
//            string cleanBody = SanitizePathSegment(body);

//            // Strip duplicate system prefix from body name (e.g. "Sol A 1" -> "A 1")
//            if (!string.IsNullOrEmpty(cleanSystem) && cleanBody.StartsWith(cleanSystem, StringComparison.OrdinalIgnoreCase))
//            {
//                cleanBody = cleanBody[cleanSystem.Length..].TrimStart(' ', '-', '_');
//            }

//            string result = safeTemplate
//                .Replace("{Date}", string.Join("-", localTime.ToLocalTime()
//                    .ToString("d")
//                    .Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)), StringComparison.OrdinalIgnoreCase)
//                .Replace("{Time}", localTime.ToString("HH-mm-ss"), StringComparison.OrdinalIgnoreCase)
//                .Replace("{System}", string.IsNullOrEmpty(cleanSystem) ? "UnknownSystem" : cleanSystem, StringComparison.OrdinalIgnoreCase)
//                .Replace("{SpanshApiBody}", cleanBody, StringComparison.OrdinalIgnoreCase)
//                .Replace("{Original}", originalName, StringComparison.OrdinalIgnoreCase);

//            // Collapse trailing/double underscores when {SpanshApiBody} is empty (e.g. in supercruise)
//            while (result.Contains("__", StringComparison.Ordinal))
//                result = result.Replace("__", "_", StringComparison.Ordinal);
//            var ret = result.Trim('_', '-', ' ');
//            return markHiRes ? $"{ret} (HighRes)" : ret;
//        }

//        private static string SanitizePathSegment(string? input)
//        {
//            if (string.IsNullOrWhiteSpace(input))
//                return string.Empty;

//            char[] invalid = Path.GetInvalidFileNameChars();
//            return new string(input.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
//        }

//        private static string GetUniqueFilePath(string folder, string baseName, string extension)
//        {
//            string candidate = Path.Combine(folder, baseName + extension);
//            int counter = 1;
//            while (File.Exists(candidate))
//            {
//                candidate = Path.Combine(folder, $"{baseName}_{counter}{extension}");
//                counter++;
//            }
//            return candidate;
//        }

//        #region Batch Convert
//        private HashSet<string> LoadConvertedManifest()
//        {
//            if (!File.Exists(_manifestPath))
//                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

//            return new HashSet<string>(
//                File.ReadAllLines(_manifestPath).Where(line => !string.IsNullOrWhiteSpace(line)),
//                StringComparer.OrdinalIgnoreCase);
//        }

//        private void RecordConvertedFingerprint(FileInfo file, HashSet<string>? manifest = null)
//        {
//            string fp = GetFileFingerprint(file);
//            manifest?.Add(fp);

//            Directory.CreateDirectory(Path.GetDirectoryName(_manifestPath)!);
//            File.AppendAllLines(_manifestPath, [fp]);
//        }

//        private static string GetFileFingerprint(FileInfo file)
//            => $"{file.Name}|{file.LastWriteTimeUtc.Ticks}|{file.Length}";

//        public List<FileInfo> GetUnconvertedBmps(ScreenshotSettings settings)
//        {
//            if (string.IsNullOrWhiteSpace(settings.SourceFolder) || !Directory.Exists(settings.SourceFolder))
//                return [];

//            var manifest = LoadConvertedManifest();

//            return new DirectoryInfo(settings.SourceFolder)
//                .EnumerateFiles("*.bmp", SearchOption.TopDirectoryOnly)
//                .Where(f => !manifest.Contains(GetFileFingerprint(f)))
//                .OrderBy(f => f.LastWriteTimeUtc)
//                .ToList();
//        }

//        public async Task<(int Converted, int Failed)> BatchConvertExistingAsync(
//            ScreenshotSettings settings,
//            IProgress<(int Current, int Total, string FileName)>? progress = null,
//            CancellationToken ct = default)
//        {
//            var pendingFiles = GetUnconvertedBmps(settings);
//            if (pendingFiles.Count == 0)
//                return (0, 0);

//            var manifest = LoadConvertedManifest();
//            int converted = 0;
//            int failed = 0;

//            for (int i = 0; i < pendingFiles.Count; i++)
//            {
//                ct.ThrowIfCancellationRequested();
//                var file = pendingFiles[i];
//                progress?.Report((i + 1, pendingFiles.Count, file.Name));

//                try
//                {
//                    // Uses file's capture timestamp; commander/system/body are null for historical files
//                    bool ok = await ConvertFileCoreAsync(
//                        file.FullName,
//                        file.LastWriteTimeUtc,
//                        commanderName: null,
//                        starSystem: null,
//                        body: null,
//                        settings,
//                        allowClipboard: false,
//                        ct);

//                    if (ok)
//                    {
//                        RecordConvertedFingerprint(file, manifest);
//                        converted++;
//                    }
//                    else
//                    {
//                        failed++;
//                    }
//                }
//                catch (OperationCanceledException)
//                {
//                    throw;
//                }
//                catch (Exception ex)
//                {
//                    failed++;
//                    _appLog.Error("Screenshots", $"Batch convert failed for {file.Name}: {ex.Message}", ex);
//                }
//            }

//            _appLog.Activity("Screenshots", $"Batch converted {converted} screenshot(s)" + (failed > 0 ? $" ({failed} failed)" : ""));
//            return (converted, failed);
//        }
//        #endregion
//    }
//}
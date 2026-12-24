using ODEliteTracker.Localisation;
using System.IO;
using System.Xml.Linq;

namespace ODEliteTracker.Services
{
    public sealed record BindingsBackupInfo(string FolderName, DateTime CreatedLocal, int FileCount, string FullPath)
    {
        public string Name => Loc.Count(FileCount, $"{FolderName} ({FileCount} file)", $"{FolderName} ({FileCount} files)");
    }

    public sealed class BindingsManagerService
    {
        private const string LogCategory = "Bindings";
        private readonly AppLogService _appLog;

        public string EliteBindingsFolder { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Frontier Developments",
            "Elite Dangerous",
            "Options",
            "Bindings");

        public string BackupsRootFolder { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ODEliteTracker",
            "BindingsBackups");

        public BindingsManagerService(AppLogService appLog)
        {
            _appLog = appLog;
        }

        public FileInfo? GetLatestCustomBindsFile()
        {
            if (!Directory.Exists(EliteBindingsFolder))
                return null;

            return new DirectoryInfo(EliteBindingsFolder)
                .GetFiles("Custom.*.binds")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
        }

        /// <summary>
        /// Clones the latest Custom.*.binds file into a named in-game preset (e.g. MyHOTAS.4.1.binds)
        /// and updates Root PresetName so Elite Dangerous displays it in the Controls dropdown.
        /// </summary>
        public (bool Success, string Message) CreateNamedPreset(string presetName, bool overwriteExisting = false)
        {
            string safeName = SanitizePresetName(presetName);
            if (string.IsNullOrWhiteSpace(safeName))
                return (false, Loc.Get("Enter a valid preset name."));

            if (string.Equals(safeName, "Custom", StringComparison.OrdinalIgnoreCase))
                return (false, Loc.Get("Preset name cannot be 'Custom'."));

            var sourceFile = GetLatestCustomBindsFile();
            if (sourceFile is null || !sourceFile.Exists)
                return (false, Loc.Get("No Custom.*.binds file found in Elite Dangerous Options\\Bindings."));

            try
            {
                // Preserve version suffix (e.g. ".4.2.binds" from "Custom.4.2.binds")
                string suffix = sourceFile.Name["Custom".Length..];
                string targetPath = Path.Combine(EliteBindingsFolder, $"{safeName}{suffix}");

                if (File.Exists(targetPath) && !overwriteExisting)
                    return (false, Loc.Format($"Preset '{safeName}{suffix}' already exists."));

                var doc = XDocument.Load(sourceFile.FullName);
                if (doc.Root is null)
                    return (false, Loc.Get("Invalid .binds XML structure."));

                doc.Root.SetAttributeValue("PresetName", safeName);
                doc.Save(targetPath);

                _appLog.Activity(LogCategory, $"Created named binds preset '{safeName}' ({Path.GetFileName(targetPath)})");
                return (true, Loc.Format($"Created '{safeName}' — Load/Restart ED and select it in Options > Controls."));
            }
            catch (Exception ex)
            {
                _appLog.Error(LogCategory, $"Failed to create preset '{safeName}': {ex.Message}", ex);
                return (false, Loc.Format($"Error: {ex.Message}"));
            }
        }

        /// <summary>
        /// Backs up all .binds and .start files into a timestamped folder under LocalAppData\ODEliteTracker\BindingsBackups.
        /// </summary>
        public (bool Success, string Message) BackupAllBindings()
        {
            if (!Directory.Exists(EliteBindingsFolder))
                return (false, Loc.Get("Elite Dangerous Bindings folder not found."));

            var files = Directory.GetFiles(EliteBindingsFolder, "*.binds")
                .Concat(Directory.GetFiles(EliteBindingsFolder, "*.start"))
                .ToList();

            if (files.Count == 0)
                return (false, Loc.Get("No .binds files found to back up."));

            try
            {
                string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
                string destFolder = Path.Combine(BackupsRootFolder, stamp);
                Directory.CreateDirectory(destFolder);

                foreach (var file in files)
                {
                    File.Copy(file, Path.Combine(destFolder, Path.GetFileName(file)), overwrite: true);
                }

                _appLog.Activity(LogCategory, $"Backed up {files.Count} binding file(s) to {stamp}");
                return (true, Loc.Count(files.Count, $"Backed up {files.Count} file ({stamp}).", $"Backed up {files.Count} files ({stamp})."));
            }
            catch (Exception ex)
            {
                _appLog.Error(LogCategory, $"Bindings backup failed: {ex.Message}", ex);
                return (false, Loc.Format($"Backup failed: {ex.Message}"));
            }
        }

        public List<BindingsBackupInfo> GetAvailableBackups()
        {
            if (!Directory.Exists(BackupsRootFolder))
                return [];

            return [.. new DirectoryInfo(BackupsRootFolder)
                .GetDirectories()
                .Select(d => new BindingsBackupInfo(
                    d.Name,
                    d.CreationTime,
                    d.GetFiles("*.binds").Length,
                    d.FullName))
                .Where(b => b.FileCount > 0)
                .OrderByDescending(b => b.CreatedLocal)];
        }

        public (bool Success, string Message) RestoreBackup(BindingsBackupInfo backup)
        {
            if (!Directory.Exists(backup.FullPath))
                return (false, Loc.Get("Selected backup folder no longer exists."));

            try
            {
                Directory.CreateDirectory(EliteBindingsFolder);
                var files = Directory.GetFiles(backup.FullPath);
                foreach (var file in files)
                {
                    File.Copy(file, Path.Combine(EliteBindingsFolder, Path.GetFileName(file)), overwrite: true);
                }

                _appLog.Activity(LogCategory, $"Restored {files.Length} binding file(s) from {backup.FolderName}");
                return (true, Loc.Count(files.Length, $"Restored {files.Length} file from {backup.FolderName}.", $"Restored {files.Length} files from {backup.FolderName}."));
            }
            catch (Exception ex)
            {
                _appLog.Error(LogCategory, $"Restore failed: {ex.Message}", ex);
                return (false, Loc.Format($"Restore failed: {ex.Message}"));
            }
        }

        private static string SanitizePresetName(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;

            // Keep letters, numbers, underscores, and hyphens so Elite's preset loader parses it cleanly
            var chars = input.Trim().Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_').ToArray();
            return new string(chars).Trim('_');
        }
    }
}
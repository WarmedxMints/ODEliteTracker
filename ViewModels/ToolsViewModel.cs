using Microsoft.Win32;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Commands;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    public sealed class ToolsViewModel : ODViewModel, IDisposable
    {
        private readonly InstanceLease<AppLogContainer> _containerLease;
        private readonly SettingsStore settingsStore;
        private readonly IManageJournalEvents journalManager;
        private readonly BindingsManagerService bindingsManager;
        private readonly ScreenshotConverterService screenshotConverter;

        public ToolsViewModel(ISharedInstancePool sharedInstancePool,
                              SettingsStore settingsStore,
                              IManageJournalEvents journalManager,
                              BindingsManagerService bindingsManager,
                              ScreenshotConverterService screenshotConverter)
        {
            _containerLease = sharedInstancePool.Acquire<AppLogContainer>();
            this.settingsStore = settingsStore;
            this.journalManager = journalManager;
            this.bindingsManager = bindingsManager;
            this.screenshotConverter = screenshotConverter;
            BrowseSourceFolderCommand = new ODRelayCommand(_ => BrowseFolder(true));
            BrowseOutputFolderCommand = new ODRelayCommand(_ => BrowseFolder(false));

            CreateNamedPresetCommand = new ODRelayCommand(_ => CreateNamedPreset());
            BackupBindingsCommand = new ODRelayCommand(_ => BackupBindings());
            RestoreBackupCommand = new ODRelayCommand(_ => RestoreSelectedBackup(), _ => SelectedBackup is not null);
            OpenBindingsFolderCommand = new ODRelayCommand(_ => OpenFolder(this.bindingsManager.EliteBindingsFolder));
            RefreshBindingsState();

            OpenJournalFolderCommand = new ODRelayCommand(_ => OpenFolder(GetJournalFolder()));
            OpenScreenshotsFolderCommand = new ODRelayCommand(_ => OpenFolder(
                Directory.Exists(OutputFolder) ? OutputFolder : SourceFolder));
            OpenGraphicsOptionsFolderCommand = new ODRelayCommand(_ => OpenFolder(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Frontier Developments",
                "Elite Dangerous",
                "Options",
                "Graphics")));
            OpenAppDataFolderCommand = new ODRelayCommand(_ => OpenFolder(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ODEliteTracker")));

            ScanUnconvertedCommand = new ODRelayCommand(_ => RefreshUnconvertedCount());
            BatchConvertCommand = new ODRelayCommand(async _ => await RunBatchConvertAsync(), _ => !IsBatchConverting);
            CancelBatchConvertCommand = new ODRelayCommand(_ => _batchCts?.Cancel(), _ => IsBatchConverting);
            RefreshUnconvertedCount();
        }

        public override bool IsLive => true;
        public GridSize GridSize => settingsStore.ToolsViewSettings.GridSize;

        #region Screenshots conversion properties
        public Array AvailableFormats { get; } = Enum.GetValues<ScreenshotOutputFormat>();
        public AppLogContainer Container => _containerLease.Instance;
        public ICommand BrowseSourceFolderCommand { get; }
        public ICommand BrowseOutputFolderCommand { get; }
        public bool ScreenshotEnabled
        {
            get => settingsStore.ScreenshotSettings.Enabled;
            set { settingsStore.ScreenshotSettings.Enabled = value; OnPropertyChanged(nameof(ScreenshotEnabled)); }
        }

        public string SourceFolder
        {
            get => settingsStore.ScreenshotSettings.SourceFolder;
            set { settingsStore.ScreenshotSettings.SourceFolder = value; OnPropertyChanged(nameof(SourceFolder)); }
        }

        public string OutputFolder
        {
            get => settingsStore.ScreenshotSettings.OutputFolder;
            set { settingsStore.ScreenshotSettings.OutputFolder = value; OnPropertyChanged(nameof(OutputFolder)); }
        }

        public string FilenameTemplate
        {
            get => settingsStore.ScreenshotSettings.FilenameTemplate;
            set
            {
                settingsStore.ScreenshotSettings.FilenameTemplate = value;
                OnPropertyChanged(nameof(FilenameTemplate));
                OnPropertyChanged(nameof(FilenamePreview));
            }
        }

        public ScreenshotOutputFormat SelectedFormat
        {
            get => settingsStore.ScreenshotSettings.Format;
            set
            {
                settingsStore.ScreenshotSettings.Format = value;
                OnPropertyChanged(nameof(SelectedFormat));
                OnPropertyChanged(nameof(IsJpgSelected));
                OnPropertyChanged(nameof(FilenamePreview));
            }
        }
        public IReadOnlyList<string> SubfolderPresets { get; } =
        [
            string.Empty,
            "{Commander}",
            "{System}",
            "{Date}",
            "{Commander}\\{System}",
            "{Commander}\\{Date}",
            "{Date}\\{System}",
            "{Commander}\\{System}\\{Date}"
        ];

        public string SubfolderTemplate
        {
            get => settingsStore.ScreenshotSettings.SubfolderTemplate;
            set
            {
                if (settingsStore.ScreenshotSettings.SubfolderTemplate == value)
                    return;
                settingsStore.ScreenshotSettings.SubfolderTemplate = value;
                OnPropertyChanged(nameof(SubfolderTemplate));
                OnPropertyChanged(nameof(FilenamePreview));
            }
        }

        public string FilenamePreview
        {
            get
            {
                var sampleTime = new DateTime(2026, 12, 6, 12, 30, 0);
                string localDate = string.Join("-", sampleTime
                    .ToString("d")
                    .Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));

                string ext = SelectedFormat == ScreenshotOutputFormat.Jpg ? ".jpg" : ".png";
                string fileTemplate = string.IsNullOrWhiteSpace(FilenameTemplate) ? "{Original}" : FilenameTemplate;

                string fileName = ApplySampleTokens(fileTemplate, localDate, sampleTime, true).Trim('_', '-', ' ') + ext;

                if (string.IsNullOrWhiteSpace(SubfolderTemplate))
                    return fileName;

                var folderSegments = SubfolderTemplate
                    .Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
                    .Select(seg => ApplySampleTokens(seg, localDate, sampleTime).Trim('_', '-', ' ', '.'))
                    .Where(seg => !string.IsNullOrEmpty(seg))
                    .ToArray();

                return folderSegments.Length > 0
                            ? $"{string.Join("\\", folderSegments)}\\{fileName}"
                            : fileName;
            }
        }
        public bool IsJpgSelected => SelectedFormat == ScreenshotOutputFormat.Jpg;

        public int JpegQuality
        {
            get => settingsStore.ScreenshotSettings.JpegQuality;
            set { settingsStore.ScreenshotSettings.JpegQuality = value; OnPropertyChanged(nameof(JpegQuality)); }
        }

        public bool MarkHighRes
        {
            get => settingsStore.ScreenshotSettings.MarkHighRes;
            set
            {
                settingsStore.ScreenshotSettings.MarkHighRes = value;
                OnPropertyChanged(nameof(MarkHighRes));
                OnPropertyChanged(nameof(SubfolderTemplate));
                OnPropertyChanged(nameof(FilenamePreview));
            }
        }
        public bool DeleteOriginalBmp
        {
            get => settingsStore.ScreenshotSettings.DeleteOriginalBmp;
            set { settingsStore.ScreenshotSettings.DeleteOriginalBmp = value; OnPropertyChanged(nameof(DeleteOriginalBmp)); }
        }

        public bool CopyToClipboard
        {
            get => settingsStore.ScreenshotSettings.CopyToClipboard;
            set { settingsStore.ScreenshotSettings.CopyToClipboard = value; OnPropertyChanged(nameof(CopyToClipboard)); }
        }
        #endregion

        #region Bindings Properties
        public ObservableCollection<BindingsBackupInfo> AvailableBackups { get; } = [];

        private string _newPresetName = string.Empty;
        public string NewPresetName
        {
            get => _newPresetName;
            set { _newPresetName = value; OnPropertyChanged(nameof(NewPresetName)); }
        }

        private bool _overwritePreset;
        public bool OverwritePreset
        {
            get => _overwritePreset;
            set { _overwritePreset = value; OnPropertyChanged(nameof(OverwritePreset)); }
        }

        private string _activeCustomBindsInfo = string.Empty;
        public string ActiveCustomBindsInfo
        {
            get => _activeCustomBindsInfo;
            set { _activeCustomBindsInfo = value; OnPropertyChanged(nameof(ActiveCustomBindsInfo)); }
        }

        private string _bindingsStatusMessage = string.Empty;
        public string BindingsStatusMessage
        {
            get => _bindingsStatusMessage;
            set { _bindingsStatusMessage = value; OnPropertyChanged(nameof(BindingsStatusMessage)); }
        }

        private BindingsBackupInfo? _selectedBackup;
        public BindingsBackupInfo? SelectedBackup
        {
            get => _selectedBackup;
            set { _selectedBackup = value; OnPropertyChanged(nameof(SelectedBackup)); }
        }

        public ICommand CreateNamedPresetCommand { get; }
        public ICommand BackupBindingsCommand { get; }
        public ICommand RestoreBackupCommand { get; }
        public ICommand OpenBindingsFolderCommand { get; }
        #endregion

        #region Folder Properties
        public ICommand OpenJournalFolderCommand { get; }
        public ICommand OpenScreenshotsFolderCommand { get; }
        public ICommand OpenGraphicsOptionsFolderCommand { get; }
        public ICommand OpenAppDataFolderCommand { get; }
        #endregion

        #region Batch Convert Properties
        private CancellationTokenSource? _batchCts;

        private bool _isBatchConverting;
        public bool IsBatchConverting
        {
            get => _isBatchConverting;
            set { _isBatchConverting = value; OnPropertyChanged(nameof(IsBatchConverting)); }
        }

        public bool DeleteOnBatchConvert
        {
            get => settingsStore.ScreenshotSettings.DeleteOriginalBmpOnBatch;
            set { settingsStore.ScreenshotSettings.DeleteOriginalBmpOnBatch = value; OnPropertyChanged(nameof(IsBatchConverting)); }
        }

        private string _batchStatusText = Loc.Get("Ready to scan");
        public string BatchStatusText
        {
            get => _batchStatusText;
            set { _batchStatusText = value; OnPropertyChanged(nameof(BatchStatusText)); }
        }

        public ICommand ScanUnconvertedCommand { get; }
        public ICommand BatchConvertCommand { get; }
        public ICommand CancelBatchConvertCommand { get; }
        #endregion

        #region Screenshot Methods
        private string ApplySampleTokens(string template, string localDate, DateTime sampleTime, bool isFilename = false)
        {
            string result = template
                .Replace("{Commander}", journalManager.SelectedCommander?.Name ?? "WarmedxMints", StringComparison.OrdinalIgnoreCase)
                .Replace("{Date}", localDate, StringComparison.OrdinalIgnoreCase)
                .Replace("{Time}", sampleTime.ToString("HH-mm-ss"), StringComparison.OrdinalIgnoreCase)
                .Replace("{System}", "Sol", StringComparison.OrdinalIgnoreCase)
                .Replace("{Body}", "Earth", StringComparison.OrdinalIgnoreCase)
                .Replace("{Original}", "Screenshot_0001", StringComparison.OrdinalIgnoreCase);

            while (result.Contains("__", StringComparison.Ordinal))
                result = result.Replace("__", "_", StringComparison.Ordinal);
            if (!isFilename)
                return result;
            return MarkHighRes ? $"{result} (HighRes)" : result;
        }

        private void BrowseFolder(bool isSource)
        {
            string currentPath = isSource ? SourceFolder : OutputFolder;
            var dialog = new OpenFolderDialog
            {
                Title = isSource ? Loc.Get("Select Elite Dangerous Screenshot Folder") : Loc.Get("Select Converted Output Folder"),
                InitialDirectory = Directory.Exists(currentPath)
                    ? currentPath
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
            };

            if (dialog.ShowDialog() == true)
            {
                if (isSource)
                {
                    SourceFolder = dialog.FolderName;
                    if (string.IsNullOrWhiteSpace(OutputFolder))
                        OutputFolder = dialog.FolderName;
                }
                else
                {
                    OutputFolder = dialog.FolderName;
                }
            }
        }
        #endregion

        #region Bindings Methods
        private void RefreshBindingsState()
        {
            var latestCustom = bindingsManager.GetLatestCustomBindsFile();
            ActiveCustomBindsInfo = latestCustom is not null
                ? Loc.Format($"Active custom file: {latestCustom.Name} (updated {latestCustom.LastWriteTime:g})")
                : Loc.Get("No Custom.*.binds file found");

            AvailableBackups.Clear();
            foreach (var backup in bindingsManager.GetAvailableBackups())
            {
                AvailableBackups.Add(backup);
            }
            SelectedBackup = AvailableBackups.FirstOrDefault();
        }

        private void CreateNamedPreset()
        {
            var (_, message) = bindingsManager.CreateNamedPreset(NewPresetName, OverwritePreset);
            BindingsStatusMessage = message;
            RefreshBindingsState();
        }

        private void BackupBindings()
        {
            var (_, message) = bindingsManager.BackupAllBindings();
            BindingsStatusMessage = message;
            RefreshBindingsState();
        }

        private void RestoreSelectedBackup()
        {
            if (SelectedBackup is null)
                return;

            var (_, message) = bindingsManager.RestoreBackup(SelectedBackup);
            BindingsStatusMessage = message;
            RefreshBindingsState();
        }

        private static void OpenFolder(string path)
        {
            if (Directory.Exists(path))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true
                });
            }
        }
        #endregion

        #region Batch Convert Methods
        private void RefreshUnconvertedCount()
        {
            int count = screenshotConverter.GetUnconvertedBmps(settingsStore.ScreenshotSettings).Count;
            BatchStatusText = count == 0
                ? Loc.Get("No unconverted .bmp files found")
                : Loc.Count(count, $"Found {count} unconverted .bmp file", $"Found {count} unconverted .bmp files");
        }

        private async Task RunBatchConvertAsync()
        {
            if (IsBatchConverting)
                return;

            var settings = settingsStore.ScreenshotSettings;
            IsBatchConverting = true;
            _batchCts = new CancellationTokenSource();

            var progress = new Progress<(int Current, int Total, string FileName)>(p =>
            {
                BatchStatusText = Loc.Format($"Converting {p.Current} / {p.Total}: {p.FileName}");
            });

            try
            {
                var (converted, failed) = await Task.Run(
                    () => screenshotConverter.BatchConvertExistingAsync(settings, progress, _batchCts.Token));

                BatchStatusText = failed > 0
                    ? Loc.Format($"Done: {converted} converted, {failed} failed")
                    : Loc.Count(converted, $"Done: {converted} screenshot converted", $"Done: {converted} screenshots converted");
            }
            catch (OperationCanceledException)
            {
                BatchStatusText = Loc.Get("Batch conversion cancelled");
            }
            finally
            {
                _batchCts?.Dispose();
                _batchCts = null;
                IsBatchConverting = false;
            }
        }
        #endregion
        private string GetJournalFolder()
        {
            if (!string.IsNullOrEmpty(journalManager.SelectedCommander?.JournalPath)
                    && Directory.Exists(journalManager.SelectedCommander.JournalPath))
            {
                return journalManager.SelectedCommander.JournalPath;
            }

            // Windows Saved Games folder (with fallback to UserProfile\Saved Games)
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(userProfile, "Saved Games", "Frontier Developments", "Elite Dangerous");
        }

        public override void Dispose()
        {
            _containerLease.Dispose();
        }

        public override string ToString()
        {
            return Loc.Get("Tools View");
        }
    }
}
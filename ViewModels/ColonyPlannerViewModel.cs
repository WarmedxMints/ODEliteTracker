using NLog;
using ODEliteTracker.Database;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Colonisation.Builds;
using ODEliteTracker.Models.Colonisation.Planner;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.SystemMap;
using ODEliteTracker.Views.Dialogs;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Colonisation;
using ODMVVM.Commands;
using ODMVVM.Helpers;
using ODMVVM.Services;
using ODMVVM.Services.MessageBox;
using ODMVVM.SystemMap;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    public sealed record ColonyKindChoice(ColonyAssetKind Kind, string Name);

    public sealed record ColonyMaterial(string Name, int Amount);

    /// <summary>Plans what to build in a system, and in what order.</summary>
    public sealed class ColonyPlannerViewModel : SystemViewModelBase
    {
        private const int SystemTab = 0;
        private const int BodyTab = 1;
        private const int BuildTab = 2;
        /// <summary>For Discord without paying.</summary>
        private const int MaxMessage = 2000;
        /// <summary>Windows opens nothing over 2,083 characters.</summary>
        private const int MaxOpenLink = 2000;

        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        internal static IReadOnlyList<ColonyKindChoice> Kinds =>
        [
            new(ColonyAssetKind.Outpost, Loc.Get("Outpost")),
            new(ColonyAssetKind.Starport, Loc.Get("Starport")),
            new(ColonyAssetKind.Installation, Loc.Get("Installation")),
            new(ColonyAssetKind.SurfacePort, Loc.Get("Surface port")),
            new(ColonyAssetKind.Settlement, Loc.Get("Settlement")),
            new(ColonyAssetKind.Hub, Loc.Get("Hub")),
        ];

        private readonly SettingsStore settingsStore;
        private readonly ColonisationStore colonisationStore;
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        private readonly BuildStatsHelper buildStats;
        private readonly ShortLinkService shortLinks;
        private readonly DispatcherTimer saveTimer;

        private ColonyPlan plan = new();
        /// <summary>Whose plan it is, as another can be picked before it is saved.</summary>
        private int planCommander;
        private ColonySystem system = new([]);

        public ColonyPlannerViewModel(SharedDataStore sharedData,
                                      SettingsStore settingsStore,
                                      SpanshClient spanshClient,
                                      EdsmSystemSearch edsm,
                                      NotificationService notificationService,
                                      ColonisationStore colonisationStore,
                                      IODDatabaseProvider databaseProvider,
                                      BuildStatsHelper buildStats,
                                      ShortLinkService shortLinks)
            : base(sharedData, spanshClient, edsm, notificationService, databaseProvider)
        {
            this.settingsStore = settingsStore;
            this.colonisationStore = colonisationStore;
            this.databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;
            this.buildStats = buildStats;
            this.shortLinks = shortLinks;

            // Typing a name changes the plan with every key
            saveTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };
            saveTimer.Tick += (_, _) => Save();

            AddCommand = new ODRelayCommand(_ => AddBuild(), _ => AddAsset is not null && SystemKey != 0 && !IsClosed);
            RemoveCommand = new ODRelayCommand(_ => RemoveBuild(), _ => SelectedBuild is not null);
            MoveUpCommand = new ODRelayCommand(_ => MoveBuild(-1), _ => CanMove(-1));
            MoveDownCommand = new ODRelayCommand(_ => MoveBuild(1), _ => CanMove(1));
            FixOrderCommand = new ODRelayCommand(_ => FixOrder(), _ => HasProblems);
            ImportCommand = new ODRelayCommand(_ => _ = ImportAsync(), _ => !IsImporting && MapBodies.Count > 0 && !IsClosed);
            CopyCodeCommand = new ODRelayCommand(_ => CopyCode(), _ => CanShare);
            CopyLinkCommand = new ODRelayCommand(_ => CopyLink(), _ => CanShare);
            CopyLongLinkCommand = new ODRelayCommand(_ => CopyLongLink(), _ => CanShare);
            OpenLinkCommand = new ODRelayCommand(_ => OpenLink(), _ => CanShare);
            ExportCommand = new ODRelayCommand(_ => Export(), _ => CanShare);
            ImportPlanCommand = new ODRelayCommand(_ => ImportPlan(null), _ => IsLive && !IsImporting);
            ClearCommand = new ODRelayCommand(_ => Clear(), _ => Builds.Count > 0);
            ConfirmTypeCommand = new ODRelayCommand(_ => SelectedBuild?.ConfirmType(), _ => SelectedBuild?.IsGuess == true);
            MoreOrbitalCommand = new ODRelayCommand(_ => ChangeSlots(false, 1), _ => SelectedBodyId is not null && !IsClosed);
            LessOrbitalCommand = new ODRelayCommand(_ => ChangeSlots(false, -1), _ => FindBody(SelectedBodyId)?.OrbitalSlots is not null);
            MoreSurfaceCommand = new ODRelayCommand(_ => ChangeSlots(true, 1), _ => SelectedBodyId is not null && !IsClosed);
            LessSurfaceCommand = new ODRelayCommand(_ => ChangeSlots(true, -1), _ => FindBody(SelectedBodyId)?.SurfaceSlots > 0);

            colonisationStore.StoreLive += OnColonisationLive;
            colonisationStore.NewCommanderSystem += OnColoniesChanged;
            colonisationStore.ReleaseCommanderSystem += OnColoniesChanged;
            colonisationStore.DepotUpdated += OnDepotUpdated;

            Colonies = new(settingsStore.ColonisationSettings, x => ShowColony(x.Address, x.Name), settingsStore.SaveSettings);
            Colonies.Opened += OnColoniesOpened;
            Bookmarks = new(settingsStore.ColonisationSettings, x => ShowColony(x.Address, x.Name), settingsStore.SaveSettings);
            Bookmarks.Opened += OnBookmarksOpened;
            Bookmarks.Changed += (_, _) => OnPropertyChanged(nameof(IsBookmarked));
            UpdateColonies();
            Start();
        }

        #region Properties
        public ICommand AddCommand { get; }
        public ICommand RemoveCommand { get; }
        public ICommand MoveUpCommand { get; }
        public ICommand MoveDownCommand { get; }
        public ICommand FixOrderCommand { get; }
        public ICommand ImportCommand { get; }
        public ICommand CopyCodeCommand { get; }
        public ICommand CopyLinkCommand { get; }
        public ICommand CopyLongLinkCommand { get; }
        public ICommand OpenLinkCommand { get; }
        public ICommand ExportCommand { get; }
        public ICommand ImportPlanCommand { get; }
        public ICommand ClearCommand { get; }
        public ICommand ConfirmTypeCommand { get; }
        public ICommand MoreOrbitalCommand { get; }
        public ICommand LessOrbitalCommand { get; }
        public ICommand MoreSurfaceCommand { get; }
        public ICommand LessSurfaceCommand { get; }

        /// <summary>The game doesn't allow building there.</summary>
        public bool IsClosed => ClosedSystems.Contains(SystemKey);
        public string ClosedNote => ClosedSystems.GetDescription(SystemKey);

        public GridSize GridSize => settingsStore.SystemMapSettings.PlannerGridSize;

        /// <summary>In the order they are to be built.</summary>
        public ObservableCollection<ColonyBuildVM> Builds { get; } = [];

        private ColonyBuildVM? selectedBuild;
        public ColonyBuildVM? SelectedBuild
        {
            get => selectedBuild;
            set
            {
                if (!SetProperty(ref selectedBuild, value))
                    return;

                OnPropertyChanged(nameof(SelectedPort));
                if (value is null)
                    return;

                if (value.Build.BodyId is { } body && body != SelectedBodyId)
                {
                    selectedBodyId = body;
                    OnPropertyChanged(nameof(SelectedBodyId));
                    UpdateBody();
                }
                SelectedTab = BuildTab;
            }
        }

        private int? selectedBodyId;
        public int? SelectedBodyId
        {
            get => selectedBodyId;
            set
            {
                if (!SetProperty(ref selectedBodyId, value))
                    return;

                UpdateBody();
                if (value is not null)
                    SelectedTab = BodyTab;
            }
        }

        public void ShowBody() => SelectedTab = BodyTab;

        private int selectedTab = SystemTab;
        public int SelectedTab { get => selectedTab; set => SetProperty(ref selectedTab, value); }

        private ColonyBodyVM? body;
        public ColonyBodyVM? Body { get => body; private set => SetProperty(ref body, value); }

        private IReadOnlyList<ColonyPortVM> ports = [];
        public IReadOnlyList<ColonyPortVM> Ports { get => ports; private set => SetProperty(ref ports, value); }
        /// <summary>Null when the selected build isn't a port.</summary>
        public ColonyPortVM? SelectedPort => Ports.FirstOrDefault(x => x.Id == SelectedBuild?.Build.Id);

        private IReadOnlyList<MapDetailGroup> totals = [];
        public IReadOnlyList<MapDetailGroup> Totals { get => totals; private set => SetProperty(ref totals, value); }

        private IReadOnlyList<ColonyMaterial> materials = [];
        /// <summary>For everything not finished yet.</summary>
        public IReadOnlyList<ColonyMaterial> Materials { get => materials; private set => SetProperty(ref materials, value); }

        private string materialsTotal = string.Empty;
        public string MaterialsTotal { get => materialsTotal; private set => SetProperty(ref materialsTotal, value); }

        private string orderStatus = string.Empty;
        public string OrderStatus { get => orderStatus; private set => SetProperty(ref orderStatus, value); }

        private bool hasProblems;
        public bool HasProblems { get => hasProblems; private set => SetProperty(ref hasProblems, value); }

        private string importStatus = string.Empty;
        public string ImportStatus { get => importStatus; private set => SetProperty(ref importStatus, value); }

        private bool isImporting;
        public bool IsImporting
        {
            get => isImporting;
            private set
            {
                if (SetProperty(ref isImporting, value))
                    CommandManager.InvalidateRequerySuggested();
            }
        }

        /// <summary>The systems the commander has claimed or has a plan for.</summary>
        public ColonyListVM Colonies { get; }

        /// <summary>Any other systems the user wants to find again.</summary>
        public PlannerBookmarksVM Bookmarks { get; }

        /// <summary>The system on the map.</summary>
        public bool IsBookmarked
        {
            get => Bookmarks.Contains(SystemKey);
            set
            {
                if (SystemKey != 0)
                    Bookmarks.Set(SystemKey, SystemName, value);
                OnPropertyChanged(nameof(IsBookmarked));
            }
        }
        public bool CanBookmark => SystemKey != 0;
        #endregion

        #region Adding
        private IReadOnlyList<ColonyKindChoice> addKinds = Kinds;
        /// <summary>Only what can be built at the selected body.</summary>
        public IReadOnlyList<ColonyKindChoice> AddKinds { get => addKinds; private set => SetProperty(ref addKinds, value); }

        private ColonyKindChoice addKind = Kinds[0];
        public ColonyKindChoice AddKind
        {
            get => addKind;
            set
            {
                // Null while the list is being replaced
                if (value is null || !SetProperty(ref addKind, value))
                    return;
                OnPropertyChanged(nameof(AddAssets));
                AddAsset = AddAssets[0];
            }
        }

        public IReadOnlyList<ColonyAssetInfo> AddAssets => [.. ColonyAssetCatalogue.All.Where(x => x.Asset.Kind == AddKind.Kind)];

        private ColonyAssetInfo? addAsset = ColonyAssetCatalogue.All.First(x => x.Asset.Kind == ColonyAssetKind.Outpost);
        public ColonyAssetInfo? AddAsset
        {
            get => addAsset;
            set
            {
                if (value is null || !SetProperty(ref addAsset, value))
                    return;
                UpdateAddInfo();
            }
        }

        private IReadOnlyList<MapDetail> addDetails = [];
        public IReadOnlyList<MapDetail> AddDetails { get => addDetails; private set => SetProperty(ref addDetails, value); }

        private string addIssues = string.Empty;
        /// <summary>Why it can't be built yet.</summary>
        public string AddIssues { get => addIssues; private set => SetProperty(ref addIssues, value); }

        private void UpdateAddInfo()
        {
            if (AddAsset is not { } info)
                return;

            var builds = GetBuilds();
            builds.Add(new(Guid.NewGuid(), info.Asset, SelectedBodyId, ColonyBuildStatus.Planned, string.Empty));
            var step = ColonyPlanner.Evaluate(system, builds).Steps[^1];

            var details = new List<MapDetail>
            {
                new(Loc.Get("Layouts"), string.Join(", ", info.Stats.SubTypes.Select(x => x.Name))),
                GetPoints(Loc.Get("Cost"), step.Cost, info.Asset.CostType),
                GetPoints(Loc.Get("Gives"), info.Asset.Gain, info.Asset.GainType),
                new(Loc.Get("Economy"), info.Asset.UsesBodyEconomies ? Loc.Get("From its body") : info.Asset.Economy is { } economy ? ColonyEconomyVM.GetName(economy) : Loc.Get("None")),
            };
            if (info.Asset.Requires is { } required)
                details.Add(new(Loc.Get("Needs"), required));
            details.AddRange(GetStats(info.Asset.Stats).Where(x => x.Value != "0"));
            if (buildStats.TryGetBuild(info.GetMaterialsBuild(step.IsPrimary), out var materials))
                details.Add(new(Loc.Get("Materials"), $"{materials.Stats.Values.Sum():N0} t"));

            AddDetails = details;
            AddIssues = string.Join("\n", step.Issues.Select(x => x.Text));
        }

        private static MapDetail GetPoints(string label, int points, ColonyPointType type)
        {
            return points == 0 ? new(label, Loc.Get("Nothing")) : new(label, $"{points}x", type);
        }

        private static List<MapDetail> GetStats(ColonyStats stats)
        {
            return
            [
                Create(Loc.Get("Security"), stats.Security),
                Create(Loc.Get("Wealth"), stats.Wealth),
                Create(Loc.Get("Technology"), stats.TechLevel),
                Create(Loc.Get("Standard of living"), stats.StandardOfLiving),
                Create(Loc.Get("Development"), stats.Development),
                Create(Loc.Get("Score"), stats.Score),
            ];

            static MapDetail Create(string label, int value) => new(label, value.ToString("+0;-0;0"), Change: value == 0 ? null : value);
        }

        private void AddBuild()
        {
            if (AddAsset is not { } info)
                return;

            plan.Builds.Add(new() { Build = info.Build, Type = info.Name, BodyId = SelectedBodyId });
            OnPlanChanged();
        }
        #endregion

        #region From the map
        public static string GetKindName(ColonyAssetKind kind) => Kinds.First(x => x.Kind == kind).Name;

        /// <summary>What there is room for in that kind of slot, whether or not it could be built yet.</summary>
        public IReadOnlyList<ColonyAssetInfo> GetAssets(MapBody mapBody, MapSlotType slot)
        {
            var surface = mapBody.Landable || mapBody.SurfaceSlots > 0;
            return [.. ColonyAssetCatalogue.All.Where(x => (x.Asset.IsSurface ? surface && slot != MapSlotType.Orbital : slot != MapSlotType.Surface)
                                                           && (!x.Asset.NeedsRings || system.HasRings(mapBody)))];
        }

        public ColonyBuildVM? FindBuild(Guid id) => Builds.FirstOrDefault(x => x.Build.Id == id);

        public void AddBuild(ColonyAssetInfo info, int bodyId)
        {
            var build = new ColonyPlanBuild { Build = info.Build, Type = info.Name, BodyId = bodyId };
            plan.Builds.Add(build);
            OnPlanChanged();
            // To see what it does, or give it a name
            SelectedBuild = FindBuild(build.Id);
        }

        public void ChangeType(ColonyBuildVM build, ColonyAssetInfo info)
        {
            SelectedBuild = build;
            build.Asset = info;
        }

        public void Remove(ColonyBuildVM build)
        {
            SelectedBuild = build;
            RemoveBuild();
        }

        /// <param name="number">Null for not known, or for the estimate.</param>
        public void SetSlots(int bodyId, bool surface, int? number)
        {
            if (FindBody(bodyId) is not { } mapBody)
                return;

            var slots = plan.GetSlots(surface);
            if (number is not { } known || surface && known == ConstructionSlots.GetSurfaceSlots(mapBody))
                slots.Remove(bodyId);
            else
                slots[bodyId] = known;
            OnPlanChanged();
        }
        #endregion

        #region Changing the plan
        private void RemoveBuild()
        {
            if (SelectedBuild is not { } selected)
                return;

            var index = Builds.IndexOf(selected);
            plan.Builds.Remove(selected.Build);
            OnPlanChanged();
            // So several can be removed one after another
            SelectedBuild = Builds.Count == 0 ? null : Builds[Math.Min(index, Builds.Count - 1)];
        }

        /// <summary>What has been started stays ahead of what hasn't.</summary>
        private bool CanMove(int by)
        {
            if (SelectedBuild is not { } selected)
                return false;

            var target = Builds.IndexOf(selected) + by;
            return target >= 0 && target < Builds.Count && Builds[target].IsPlanned == selected.IsPlanned;
        }

        private void MoveBuild(int by)
        {
            if (!CanMove(by))
                return;

            var index = Builds.IndexOf(SelectedBuild!);
            (plan.Builds[index], plan.Builds[index + by]) = (plan.Builds[index + by], plan.Builds[index]);
            OnPlanChanged();
        }

        private void FixOrder()
        {
            var order = ColonyPlanner.SuggestOrder(GetBuilds()).Select((x, i) => (x.Id, i)).ToDictionary(x => x.Id, x => x.i);
            plan.Builds = [.. plan.Builds.OrderBy(x => order[x.Id])];
            OnPlanChanged();
        }

        private void Clear()
        {
            var result = ODDialogService.ShowWithOwner(null, Loc.Get("Clear Plan"), Loc.Format($"Remove all {Builds.Count} builds from the plan for {SystemName}? The numbers of slots are kept."), MessageBoxButton.YesNo);
            if (result != MessageBoxResult.Yes)
                return;

            plan.Builds.Clear();
            OnPlanChanged();
        }

        private void ChangeSlots(bool surface, int by)
        {
            if (SelectedBodyId is not { } id || FindBody(id) is not { } mapBody)
                return;

            if (surface)
                SetSlots(id, true, Math.Max(mapBody.SurfaceSlots + by, 0));
            else if (mapBody.OrbitalSlots is not { } known)
                // The first press goes to what is there already
                SetSlots(id, false, Math.Max(mapBody.OrbitalBuilds.Count, 1));
            else
                SetSlots(id, false, known + by < 0 ? null : known + by);
        }

        /// <summary>The map goes along when the build is moved to another body.</summary>
        private void OnBuildChanged()
        {
            if (SelectedBuild?.Build.BodyId is { } id && id != SelectedBodyId)
            {
                selectedBodyId = id;
                OnPropertyChanged(nameof(SelectedBodyId));
            }
            OnPlanChanged();
        }

        private void OnPlanChanged()
        {
            // Jumping shouldn't take away what the user is working on
            StopFollowing();
            plan.SystemName = SystemName;
            plan.SortByStarted();
            saveTimer.Stop();
            saveTimer.Start();
            RefreshBodies();
            CommandManager.InvalidateRequerySuggested();
        }

        private async Task ImportAsync()
        {
            var target = plan;
            var bodies = MapBodies;
            IsImporting = true;
            ImportStatus = Loc.Get("Reading your journals");
            try
            {
                var (found, leftOut, notListed) = await Task.Run(async () =>
                {
                    var events = await databaseProvider.GetColonyEvents(target.SystemAddress);
                    var import = new ColonyImport(buildStats);
                    return (Builds: import.Create(target.SystemAddress, events, bodies), import.LeftOut, import.NotListed);
                });

                if (IsDisposed || target != plan)
                    return;

                if (found.Count == 0 && leftOut.Count == 0)
                {
                    ImportStatus = Loc.Get("Your journals have nothing built here");
                    return;
                }

                var (added, updated) = plan.Merge(found);
                OnPlanChanged();
                var guesses = plan.Builds.Count(x => x.IsGuess);
                var unknown = leftOut.Where(x => !plan.Builds.Any(y => string.Equals(x, y.Name, StringComparison.OrdinalIgnoreCase))).ToList();
                var unplaced = plan.Builds.Count(x => x.BodyId is null);
                ImportStatus = Loc.Format($"{added} added, {updated} updated")
                               + (guesses == 0 ? string.Empty : Loc.Count(guesses, $". {guesses} type is a guess, marked with a ?", $". {guesses} types are guesses, marked with a ?"))
                               + (unplaced == 0 ? string.Empty : Loc.Count(unplaced, $". {unplaced} has an unknown location, select it to place it", $". {unplaced} have an unknown location, select each one to place it"))
                               + (notListed.Count == 0 ? string.Empty : Loc.Format($". No longer among the signals, so may have been renamed or demolished: {string.Join(", ", notListed)}"))
                               + (unknown.Count == 0 ? "." : Loc.Format($". Left out, as the journals don't say what they are: {string.Join(", ", unknown)}."));
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Failed to read a colony from the journals");
                if (!IsDisposed && target == plan)
                    ImportStatus = Loc.Get("Your journals could not be read");
            }
            finally
            {
                IsImporting = false;
            }
        }
        #endregion

        #region Sharing
        /// <summary>Slots someone has counted are worth sharing without any builds.</summary>
        public bool CanShare => SystemKey != 0 && !plan.IsEmpty;

        private void CopyCode()
        {
            var code = ColonyShare.GetCode(plan, MapBodies, GetReserves());
            Copy(code, Loc.Get("Share code"), code.Length > MaxMessage ? Loc.Get(". It is long, so some chats will turn it into a file") : string.Empty);
        }

        private bool isMakingLink;

        /// <summary>The short link, which has room for everything. Null if the server can't be reached.</summary>
        private async Task<string?> GetShortLink()
        {
            isMakingLink = true;
            ImportStatus = Loc.Get("Making the link…");

            try
            {
                return await shortLinks.CreateAsync(ShareLinkKind.Plan, ColonyShare.GetData(plan, MapBodies, GetReserves()));
            }
            finally
            {
                isMakingLink = false;
            }
        }

        private async void CopyLink()
        {
            if (isMakingLink)
                return;

            // First, as another system could be chosen while the server is asked
            var longLink = ColonyShare.GetLink(plan, MapBodies, GetReserves(), out var hasBodies);

            if (await GetShortLink() is { } link)
                Copy(link, Loc.Get("Link"), string.Empty);
            else
                CopyLongLink(longLink, hasBodies, Loc.Get(". It is a long one, as the server for short links can't be reached"));
        }

        private void CopyLongLink() => CopyLongLink(ColonyShare.GetLink(plan, MapBodies, GetReserves(), out var hasBodies), hasBodies, string.Empty);

        private void CopyLongLink(string link, bool hasBodies, string note)
        {
            Copy(link, Loc.Get("Link"), hasBodies ? note : note + Loc.Get(". The system's bodies didn't fit, so use a share code or file if nobody has sent them to Spansh or EDSM"));
        }

        /// <summary>Shows the plan's web page, as others will see it.</summary>
        private async void OpenLink()
        {
            if (isMakingLink)
                return;

            var longLink = ColonyShare.GetLink(plan, MapBodies, GetReserves(), out _);
            var link = await GetShortLink() ?? longLink;
            if (link.Length > MaxOpenLink)
            {
                ImportStatus = Loc.Get("The link is too long for Windows to open. Use Copy Link, then paste it in your browser.");
                return;
            }

            try
            {
                ODMVVM.Helpers.OperatingSystem.OpenUrl(link);
                ImportStatus = Loc.Get("Link opened in your browser");
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "Failed to open a colony plan link");
                ImportStatus = Loc.Get("The link could not be opened. Use Copy Link, then paste it in your browser.");
            }
        }

        private void Copy(string text, string what, string note)
        {
            // Not with the notification service, as it would show all of it
            ImportStatus = ODMVVM.Helpers.OperatingSystem.SetStringToClipboard(text)
                ? Loc.Format($"{what} copied, ready to paste in a message{note}")
                : Loc.Get("Another program is using the clipboard. Please try again.");
        }

        private void Export()
        {
            var name = string.Concat(SystemName.Select(x => Path.GetInvalidFileNameChars().Contains(x) ? '_' : x));
            if (ODDialogService.SaveFileDialog(Loc.Get("Export Colony Plan"), $"{Loc.Get("JSON files")}|*.json", $"{name} plan.json") is not { Length: > 0 } filename)
                return;

            try
            {
                File.WriteAllText(filename, ColonyShare.GetJson(plan, MapBodies, GetReserves()));
                ImportStatus = Loc.Format($"Saved to {Path.GetFileName(filename)}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.Warn(ex, "Failed to export a colony plan");
                ImportStatus = Loc.Get("The file could not be saved");
            }
        }

        /// <param name="link">What the app was opened with, or null to ask for a code or file.</param>
        /// <returns>False if it was cancelled.</returns>
        internal bool ImportPlan(string? link)
        {
            Save();
            var commander = settingsStore.SelectedCommanderID;
            var dialog = new ColonyPlanImportDialog(link,
                                                    shortLinks.ExpandAsync,
                                                    x => databaseProvider.GetColonyPlan(commander, x)?.Builds.Count ?? 0,
                                                    settingsStore.EngineeringViewSettings.OpenBuildLinks == true,
                                                    SetOpensLinks) { Owner = Application.Current.MainWindow };
            dialog.ShowDialog();

            if (dialog.Result is not { } shared || IsDisposed || commander != settingsStore.SelectedCommanderID)
                return false;

            UseShared(shared, dialog.IsReplacing);
            return true;
        }

        private bool SetOpensLinks(bool open)
        {
            if (!LinkRegistration.Set(settingsStore, open))
                ODDialogService.ShowWithOwner(Application.Current.MainWindow, Loc.Get("Links"), Loc.Get("Windows didn't allow that, so nothing has changed."));

            return settingsStore.EngineeringViewSettings.OpenBuildLinks == true;
        }

        /// <summary>Saves a plan from someone else, then goes to its system.</summary>
        internal void UseShared(ColonyPlan shared, bool replace)
        {
            Save();
            var commander = settingsStore.SelectedCommanderID;
            var updated = databaseProvider.GetColonyPlan(commander, shared.SystemAddress) ?? new() { SystemAddress = shared.SystemAddress, SystemName = shared.SystemName };

            // Slots the user has counted are kept either way
            if (replace)
                updated.Builds.Clear();
            var added = updated.AddShared(shared);
            if (replace)
            {
                foreach (var (id, slots) in shared.OrbitalSlots)
                    updated.OrbitalSlots[id] = slots;
                foreach (var (id, slots) in shared.SurfaceSlots)
                    updated.SurfaceSlots[id] = slots;
            }

            try
            {
                databaseProvider.SaveColonyPlan(commander, updated);
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Failed to save a shared colony plan");
                ImportStatus = Loc.Get("The plan could not be saved");
                return;
            }

            SelectedBuild = null;
            // So that it is read again, and the system is known to have a plan
            plan = new();
            UpdateColonies();
            ShowSearchedSystem(new(shared.SystemAddress, shared.SystemName));
            StopFollowing();
            var same = shared.Builds.Count - added;
            ImportStatus = Loc.Count(added, $"{added} build imported", $"{added} builds imported")
                         + (same == 0 ? string.Empty : Loc.Count(same, $", {same} was here already", $", {same} were here already"));
        }

        /// <summary>Nobody may have sent Spansh the system yet.</summary>
        protected override StarSystem? CreateUnknownSystem(ulong address, string name)
        {
            return Colonies.All.Any(x => x.Address == address) || Bookmarks.Contains(address) ? new(address, name) : null;
        }
        #endregion

        #region Loading and saving
        private void LoadPlan()
        {
            Save();
            planCommander = settingsStore.SelectedCommanderID;
            plan = SystemKey == 0 ? new() : databaseProvider.GetColonyPlan(planCommander, SystemKey) ?? new() { SystemAddress = SystemKey };
            Builds.Clear();
            ImportStatus = string.Empty;
        }

        private void Save()
        {
            if (!saveTimer.IsEnabled)
                return;

            saveTimer.Stop();
            try
            {
                databaseProvider.SaveColonyPlan(planCommander, plan);
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Failed to save a colony plan");
                ImportStatus = Loc.Get("The plan could not be saved");
            }

            if (!IsDisposed && plan.IsEmpty == Colonies.All.Any(x => x.Address == plan.SystemAddress))
                UpdateColonies();
        }

        private void UpdateColonies()
        {
            var systems = databaseProvider.GetColonyPlanSystems(settingsStore.SelectedCommanderID);
            foreach (var colony in colonisationStore.CommanderSystems)
                systems[colony.SystemAddress] = colony.SystemName;

            Colonies.SetSystems(systems);
        }

        private void ShowColony(ulong address, string name)
        {
            if (address != SystemKey)
                ShowSearchedSystem(new(address, name));
        }

        private async void OnColoniesOpened(object? sender, EventArgs e)
        {
            Bookmarks.IsOpen = false;
            if (Colonies.IsReading)
                return;

            Colonies.IsReading = true;
            if (await GetCountsAsync([.. Colonies.All.Select(x => x.Address)]) is { } counts)
                Colonies.SetCounts(counts);
            Colonies.IsReading = false;
        }

        private async void OnBookmarksOpened(object? sender, EventArgs e)
        {
            Colonies.IsOpen = false;
            if (Bookmarks.IsReading || Bookmarks.Addresses.Count == 0)
                return;

            Bookmarks.IsReading = true;
            // Nothing is known about those the user hasn't been to, which isn't the same as having no builds
            if (await GetCountsAsync(Bookmarks.Addresses) is { } counts)
                Bookmarks.SetCounts(counts.Where(x => x.Value != new ColonyBuildCount(0, 0, 0)).ToDictionary());
            Bookmarks.IsReading = false;
        }

        /// <returns>Null if it failed, or the view was closed.</returns>
        private async Task<Dictionary<ulong, ColonyBuildCount>?> GetCountsAsync(IReadOnlyList<ulong> systems)
        {
            try
            {
                // It could have the latest changes
                Save();
                var commander = settingsStore.SelectedCommanderID;
                var counts = await Task.Run(() => CountBuilds(commander, systems));
                return IsDisposed ? null : counts;
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Failed to count the builds in the colonies");
                return null;
            }
        }

        private async Task<Dictionary<ulong, ColonyBuildCount>> CountBuilds(int commander, IReadOnlyList<ulong> systems)
        {
            var events = await databaseProvider.GetColonyEvents(systems);
            var ret = systems.ToDictionary(x => x, x => ColonyImport.Count(x, events.GetValueOrDefault(x) ?? []));
            foreach (var item in databaseProvider.GetColonyPlans(commander))
            {
                if (!ret.TryGetValue(item.SystemAddress, out var found))
                    continue;

                // The user can know of some that aren't in the journals
                var builds = item.Builds.Select(ColonyImport.ToBuild).ToList();
                var built = builds.Where(x => x.Status == ColonyBuildStatus.Built).ToList();
                ret[item.SystemAddress] = new(Math.Max(found.Orbital, built.Count(x => !x.Asset.IsSurface)),
                                              Math.Max(found.Surface, built.Count(x => x.Asset.IsSurface)),
                                              Math.Max(found.Building, builds.Count(x => x.Status == ColonyBuildStatus.Building)));
            }
            return ret;
        }

        private void OnColonisationLive(object? sender, bool live)
        {
            if (live)
                OnColoniesChanged(sender, null);
        }

        private void OnColoniesChanged(object? sender, CommanderSystem? e)
        {
            OnUi(() =>
            {
                if (!IsDisposed)
                    UpdateColonies();
            });
        }

        private void OnDepotUpdated(object? sender, ConstructionDepot depot)
        {
            OnUi(() =>
            {
                if (!IsDisposed && depot.SystemAddress == SystemKey)
                    UpdateMaterials();
            });
        }
        #endregion

        #region Working it out
        protected override void OnSystemChanged()
        {
            SelectedBuild = null;
            SelectedBodyId = null;
            SelectedTab = SystemTab;
            Colonies.SetCurrent(SystemKey);
            Bookmarks.SetCurrent(SystemKey);
            OnPropertyChanged(nameof(IsBookmarked));
            OnPropertyChanged(nameof(CanBookmark));
            OnPropertyChanged(nameof(IsClosed));
            OnPropertyChanged(nameof(ClosedNote));
        }

        protected override List<MapBody> CreateMapBodies(IReadOnlyList<SystemBody> bodies, SpanshSystem? spansh)
        {
            // Here as the commander can change without the system doing so
            if (plan.SystemAddress != SystemKey || planCommander != settingsStore.SelectedCommanderID)
                LoadPlan();

            return SharedBody.AddTo(SystemMapHelper.ToMapBodies(bodies, spansh, plan), plan);
        }

        private ColonyReserves? GetReserves() => SystemMapHelper.GetReserves(Bodies) ?? plan.Reserves;

        protected override void OnBodiesChanged()
        {
            var reserves = GetReserves();
            system = new(MapBodies, reserves ?? ColonyReserves.High);
            var report = ColonyPlanner.Evaluate(system, GetBuilds());

            var bodies = GetBodyChoices();
            UpdateBuilds(report, bodies);
            Ports = [.. report.Ports.Select(x => new ColonyPortVM(x, Builds.FirstOrDefault(y => y.Build.Id == x.Build.Id)?.BodyName ?? ColonyBuildVM.UnknownLocation))];
            OnPropertyChanged(nameof(SelectedPort));
            Totals = CreateTotals(report, reserves);
            UpdateMaterials();
            UpdateBody(report);

            OnPropertyChanged(nameof(CanShare));
            HasProblems = report.ProblemCount > 0;
            OrderStatus = !Builds.Any(x => x.IsPlanned) && !HasProblems ? string.Empty
                : report.ProblemCount == 0 ? Loc.Get("The order works")
                : Loc.Count(report.ProblemCount, $"{report.ProblemCount} build has a problem", $"{report.ProblemCount} builds have problems");
        }

        private List<ColonyBuild> GetBuilds() => [.. plan.Builds.Select(ColonyImport.ToBuild)];

        /// <summary>For those only known from a shared plan, so "GasGiantClass1" is "Gas giant class 1".</summary>
        private static string GetTypeName(MapBody mapBody)
        {
            if (mapBody.Type == MapBodyType.Belt)
                return Loc.Get("Asteroid belt");

            var name = string.Concat(mapBody.Type.ToString().Select((x, i) => i > 0 && (char.IsUpper(x) || char.IsDigit(x)) ? $" {char.ToLowerInvariant(x)}" : $"{x}"));
            return mapBody.Type == MapBodyType.Star ? $"{name}, {mapBody.StarClass}" : name;
        }

        private MapBody? FindBody(int? id) => id is null ? null : MapBodies.FirstOrDefault(x => x.Id == id);

        private List<MapBodyChoice> GetBodyChoices()
        {
            return [new(null, ColonyBuildVM.UnknownLocation), .. MapBodies.Where(x => x.Type != MapBodyType.Barycentre)
                                                         .Select(x => new MapBodyChoice(x.Id, x.Name.Length > 0 ? x.Name : Loc.Get("Star")))];
        }

        /// <summary>Keeps the rows there are, so the selected one stays selected.</summary>
        private void UpdateBuilds(ColonyReport report, List<MapBodyChoice> bodies)
        {
            for (var i = 0; i < plan.Builds.Count; i++)
            {
                var build = plan.Builds[i];
                var row = Builds.FirstOrDefault(x => x.Build == build);
                if (row is null)
                    Builds.Insert(i, row = new(build, OnBuildChanged));
                else if (Builds.IndexOf(row) is var index && index != i)
                    Builds.Move(index, i);

                row.Update(i + 1, report.Steps[i], bodies);
            }

            while (Builds.Count > plan.Builds.Count)
                Builds.RemoveAt(Builds.Count - 1);
        }

        private List<MapDetailGroup> CreateTotals(ColonyReport report, ColonyReserves? reserves)
        {
            if (Builds.Count == 0)
                return [];

            var surface = MapBodies.Sum(x => x.SurfaceSlots);
            var orbital = MapBodies.Sum(x => x.OrbitalSlots ?? 0);
            var usedOrbital = report.SlotUse.Values.Sum(x => x.Orbital);
            var usedSurface = report.SlotUse.Values.Sum(x => x.Surface);
            var details = new List<MapDetail>
            {
                new(Loc.Get("Builds"), Loc.Format($"{Builds.Count}, {plan.Builds.Count(x => x.Status == ColonyBuildStatus.Built)} built")),
                new(Loc.Get("Orbital slots"), orbital == 0 ? Loc.Format($"{usedOrbital} used")
                    : MapBodies.Any(x => x.OrbitalSlots is null && x.OrbitalBuilds.Count > 0) ? Loc.Format($"{usedOrbital} of {orbital} or more used")
                    : Loc.Format($"{usedOrbital} of {orbital} used")),
                new(Loc.Get("Surface slots"), MapBodies.Count == 0 || IsClosed ? Loc.Format($"{usedSurface} used") : Loc.Format($"{usedSurface} of {surface} used")),
            };
            details.Add(new(Loc.Get("Reserves"), reserves switch
            {
                ColonyReserves.High => Loc.Get("Pristine or major"),
                ColonyReserves.Common => Loc.Get("Common"),
                ColonyReserves.Low => Loc.Get("Low or depleted"),
                _ => Loc.Get("Not known, taken as pristine"),
            }));

            var groups = new List<MapDetailGroup> { new(Loc.Get("System"), details) };
            if (report.Population > 0)
            {
                // 14 days at a steady rate to a fifth of the total, then 1.6 to 2.3% a day, slowing as it gets nearer.
                // That takes as long whatever the total is
                groups.Add(new(Loc.Get("Estimated population"),
                [
                    new(Loc.Get("Final"), Loc.Format($"About {report.Population / 1e9:0.#} billion")),
                    new(Loc.Get("Half of it"), Loc.Get("About 3 months")),
                    new(Loc.Get("95% of it"), Loc.Get("7 to 9 months")),
                ],
                Loc.Get("Counted from when the last of the stations at its Earth-likes and water worlds opens. Lots of other builds can add up to a billion or so more.")));
            }

            return
            [
                .. groups,
                new(Loc.Get("Construction points"),
                [
                    new(Loc.Get("Tier 2 now"), $"{report.Tier2Now}", ColonyPointType.Tier2),
                    new(Loc.Get("Tier 3 now"), $"{report.Tier3Now}", ColonyPointType.Tier3),
                    new(Loc.Get("Tier 2 at the end"), $"{report.Tier2}", ColonyPointType.Tier2),
                    new(Loc.Get("Tier 3 at the end"), $"{report.Tier3}", ColonyPointType.Tier3),
                ]),
                new(Loc.Get("Stats at the end"), GetStats(report.Stats)),
            ];
        }

        private void UpdateMaterials()
        {
            var amounts = new Dictionary<string, int>();
            for (var i = 0; i < plan.Builds.Count; i++)
            {
                var build = plan.Builds[i];
                if (build.Status == ColonyBuildStatus.Built)
                    continue;

                // What is left to deliver, if the user has docked there
                var depot = build.Status == ColonyBuildStatus.Planned || build.Name.Length == 0
                    ? null
                    : colonisationStore.Depots.FirstOrDefault(x => x.SystemAddress == SystemKey && string.Equals(x.StationNameSplit, build.Name, StringComparison.OrdinalIgnoreCase));
                if (depot is not null)
                {
                    foreach (var resource in depot.Resources)
                        Add(resource.FDEVName, resource.RequiredAmount - resource.ProvidedAmount);
                }
                else if (buildStats.TryGetBuild(ColonyAssetCatalogue.Find(build.Build, build.Type)!.GetMaterialsBuild(i == 0), out var stats))
                {
                    foreach (var (name, amount) in stats.Stats)
                        Add(name, amount);
                }
            }

            Materials = [.. amounts.Where(x => x.Value > 0).Select(x => new ColonyMaterial(EliteCommodityHelpers.GetCommodityDetails(x.Key).EnglishName, x.Value)).OrderBy(x => x.Name)];
            MaterialsTotal = Materials.Count == 0 ? Loc.Get("Nothing left to deliver") : Loc.Format($"{Materials.Sum(x => x.Amount):N0} t for everything not finished");

            void Add(string name, int amount) => amounts[name] = amounts.GetValueOrDefault(name) + amount;
        }

        private void UpdateBody() => UpdateBody(ColonyPlanner.Evaluate(system, GetBuilds()));

        private void UpdateBody(ColonyReport report)
        {
            var mapBody = FindBody(SelectedBodyId);
            Body = mapBody is null ? null : new(mapBody,
                                                mapBody.Name.Length > 0 ? mapBody.Name : SystemName,
                                                Bodies.FirstOrDefault(x => x.BodyId == mapBody.Id) is { } known ? new MapBodyDetailsVM(known, mapBody, settingsStore.ExplorationViewSettings).Type : GetTypeName(mapBody),
                                                system,
                                                report.SlotUse.GetValueOrDefault(mapBody.Id),
                                                IsClosed);

            var surface = Body?.CanBuildOnSurface != false;
            AddKinds = surface ? Kinds : [.. Kinds.Where(x => x.Kind < ColonyAssetKind.SurfacePort)];
            if (!AddKinds.Contains(AddKind))
                AddKind = AddKinds[0];
            OnPropertyChanged(nameof(AddKind));
            UpdateAddInfo();
        }
        #endregion

        public override void Dispose()
        {
            Save();
            base.Dispose();
            saveTimer.Stop();
            colonisationStore.StoreLive -= OnColonisationLive;
            colonisationStore.NewCommanderSystem -= OnColoniesChanged;
            colonisationStore.ReleaseCommanderSystem -= OnColoniesChanged;
            colonisationStore.DepotUpdated -= OnDepotUpdated;
        }

        public override string ToString() => "Colony Planner";
    }
}

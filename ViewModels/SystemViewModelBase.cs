using NLog;
using ODEliteTracker.Database;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.EventArgs;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Commands;
using ODMVVM.SystemMap;
using ODMVVM.ViewModels;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    public sealed record SystemMapSearchResult(ulong Address, string Name);

    /// <summary>
    /// For views of a whole system: where the user is, or any system they search for.
    /// Uses their own scans, with whatever is missing from Spansh, then EDSM.
    /// </summary>
    public abstract class SystemViewModelBase : ODViewModel
    {
        private const int MinSearchLength = 3;
        private const int MaxResults = 12;

        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        private readonly SharedDataStore sharedData;
        private readonly SpanshClient spanshClient;
        private readonly EdsmSystemSearch edsm;
        private readonly ODEliteTrackerDatabaseProvider savedScans;
        private readonly DispatcherTimer searchTimer;
        private readonly DispatcherTimer updateTimer;
        /// <summary>So scans coming in don't ask for the same system again. Has what EDSM knows too.</summary>
        private readonly Dictionary<ulong, SpanshSystem?> spanshSystems = [];
        /// <summary>Older than Log Age, or from other commanders. Only for looking at here, so they never go in the shared data.</summary>
        private readonly Dictionary<ulong, List<SavedScan>> savedSystems = [];
        /// <summary>Those Spansh couldn't be reached for, so going back to one tries again.</summary>
        private readonly HashSet<ulong> failedSystems = [];
        /// <summary>Only what EDSM has, for when the user would rather see that.</summary>
        private readonly Dictionary<ulong, SpanshSystem> edsmSystems = [];

        private StarSystem? system;
        private List<SystemBody> bodies = [];
        private int loadId;
        private int searchId;
        private bool spanshFailed;
        /// <summary>Why EDSM isn't being shown after it was asked for.</summary>
        private string edsmNote = string.Empty;

        protected SystemViewModelBase(SharedDataStore sharedData, SpanshClient spanshClient, EdsmSystemSearch edsm, NotificationService notificationService, IODDatabaseProvider databaseProvider)
        {
            this.sharedData = sharedData;
            this.spanshClient = spanshClient;
            this.edsm = edsm;
            savedScans = (ODEliteTrackerDatabaseProvider)databaseProvider;

            searchTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
            searchTimer.Tick += OnSearchTimer;
            // A scan of a whole system logs many bodies at once
            updateTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
            updateTimer.Tick += OnUpdateTimer;

            SearchCommand = new ODRelayCommand(_ => _ = SearchAsync(true), _ => SearchText.Trim().Length > 0);
            CurrentSystemCommand = new ODRelayCommand(_ => ShowCurrentSystem(), _ => !IsFollowing && this.sharedData.CurrentSystem is not null);
            CopyNameCommand = new ODRelayCommand(_ => notificationService.SetClipboard(SystemName), _ => system is not null);
        }

        /// <summary>For the end of the constructor, as it uses what the view model has set up by then.</summary>
        protected void Start()
        {
            sharedData.StoreLive += OnStoreLive;
            sharedData.CurrentSystemChanged += OnCurrentSystemChanged;
            sharedData.BodyAdded += OnBodyAdded;
            sharedData.BodyUpdated += OnBodyUpdated;
            sharedData.SystemBodiesUpdated += OnSystemBodiesUpdated;
            sharedData.SystemUpdated += OnSystemUpdated;
            spanshClient.OnError += OnSpanshError;

            if (sharedData.IsLive)
                ShowCurrentSystem();
        }

        public override bool IsLive => sharedData.IsLive;
        protected bool IsDisposed { get; private set; }
        /// <summary>Null when nothing is known about it at all.</summary>
        protected StarSystem? CurrentSystem => system;
        protected IReadOnlyList<SystemBody> Bodies => bodies;

        #region Properties
        public ICommand SearchCommand { get; }
        public ICommand CurrentSystemCommand { get; }
        public ICommand CopyNameCommand { get; }

        public string SystemName => system?.Name ?? string.Empty;
        public string Region => system?.Region?.Name ?? string.Empty;
        public ulong SystemKey => system?.Address ?? 0;

        private IReadOnlyList<MapBody> mapBodies = [];
        public IReadOnlyList<MapBody> MapBodies { get => mapBodies; private set => SetProperty(ref mapBodies, value); }

        private string status = string.Empty;
        public string Status { get => status; protected set => SetProperty(ref status, value); }

        private string message = string.Empty;
        /// <summary>Shown in the middle of the map when there is nothing on it.</summary>
        public string Message { get => message; private set => SetProperty(ref message, value); }

        private bool isFollowing = true;
        /// <summary>False when looking at a system the user searched for.</summary>
        public bool IsFollowing
        {
            get => isFollowing;
            private set
            {
                // This can change without the mouse or keyboard, which is all the buttons look out for
                if (SetProperty(ref isFollowing, value))
                    CommandManager.InvalidateRequerySuggested();
            }
        }

        private bool useEdsm;
        /// <summary>
        /// Show EDSM's bodies in place of Spansh's, for when those look wrong. The user's own scans still come first.
        /// Only for the system being looked at.
        /// </summary>
        public bool UseEdsm
        {
            get => useEdsm;
            set
            {
                if (useEdsm == value || system is not { } current)
                    return;

                useEdsm = value;
                edsmNote = string.Empty;
                OnPropertyChanged();
                _ = LoadAsync(current.Address, current.Name);
            }
        }

        /// <summary>False when all of it is from the user's own scans, as the websites make no difference then.</summary>
        public bool CanUseEdsm => UseEdsm || bodies.Exists(x => x.ScanState == ScanState.SpanshDumpApi && !x.IsSavedScan);

        private string searchText = string.Empty;
        public string SearchText
        {
            get => searchText;
            set
            {
                if (!SetProperty(ref searchText, value))
                    return;

                searchTimer.Stop();
                if (value.Trim().Length >= MinSearchLength)
                    searchTimer.Start();
                else
                    CloseResults();
            }
        }

        private IReadOnlyList<SystemMapSearchResult> results = [];
        public IReadOnlyList<SystemMapSearchResult> Results { get => results; private set => SetProperty(ref results, value); }

        private bool showResults;
        public bool ShowResults { get => showResults; set => SetProperty(ref showResults, value); }

        /// <summary>Picking a result goes to it, so nothing stays selected.</summary>
        public SystemMapSearchResult? SelectedResult
        {
            get => null;
            set
            {
                if (value is not null)
                    ShowSearchedSystem(value);
            }
        }
        #endregion

        #region For the views
        /// <summary>The system has changed, and its bodies are about to.</summary>
        protected virtual void OnSystemChanged() { }

        protected virtual List<MapBody> CreateMapBodies(IReadOnlyList<SystemBody> bodies, SpanshSystem? spansh)
        {
            return SystemMapHelper.ToMapBodies(bodies, spansh);
        }

        protected virtual void OnBodiesChanged() { }

        /// <summary>For when there is something to show in a system without any bodies known.</summary>
        protected virtual StarSystem? CreateUnknownSystem(ulong address, string name) => null;

        protected void StopFollowing() => IsFollowing = false;

        /// <summary>Makes the bodies again, for when something other than a scan has changed them.</summary>
        protected void RefreshBodies()
        {
            MapBodies = CreateMapBodies(bodies, spanshSystems.GetValueOrDefault(SystemKey));
            OnBodiesChanged();
        }
        #endregion

        #region Search
        private void OnSearchTimer(object? sender, EventArgs e)
        {
            searchTimer.Stop();
            _ = SearchAsync(false);
        }

        private void CloseResults()
        {
            searchId++;
            searchTimer.Stop();
            ShowResults = false;
        }

        /// <param name="open">Go straight to a system with exactly this name.</param>
        private async Task SearchAsync(bool open)
        {
            searchTimer.Stop();
            var id = ++searchId;
            var text = SearchText.Trim();

            if (text.Length == 0)
                return;

            var known = sharedData.Systems.Values.Where(x => x.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
                                                 .OrderBy(x => x.Name)
                                                 .Select(x => new SystemMapSearchResult(x.Address, x.Name))
                                                 .Take(MaxResults)
                                                 .ToList();

            if (open && known.Find(x => string.Equals(x.Name, text, StringComparison.OrdinalIgnoreCase)) is { } match)
            {
                ShowSearchedSystem(match);
                return;
            }

            List<SystemMapSearchResult> found = [];
            try
            {
                var response = await spanshClient.GetSystemNames(text);
                found = [.. response?.Results.Select(x => new SystemMapSearchResult(x.Id64, x.Name)) ?? []];
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "System search failed");
            }

            // Spansh can take a while to hear about a system, or never does
            if (open && found.Count == 0 && !IsDisposed && id == searchId)
            {
                try
                {
                    if (await edsm.GetSystemAsync(text) is { } system)
                        found.Add(new(system.Id64, system.Name));
                }
                catch (Exception ex)
                {
                    logger.Warn(ex, "System search failed on EDSM");
                }
            }

            if (IsDisposed || id != searchId)
                return;

            Results = [.. known.Concat(found).DistinctBy(x => x.Address).Take(MaxResults)];

            if (open && Results.FirstOrDefault(x => string.Equals(x.Name, text, StringComparison.OrdinalIgnoreCase)) is { } exact)
            {
                ShowSearchedSystem(exact);
                return;
            }

            ShowResults = Results.Count > 0;
            if (open && Results.Count == 0)
                Status = Loc.Format($"No system found for \"{text}\"");
        }

        protected void ShowSearchedSystem(SystemMapSearchResult result)
        {
            searchText = string.Empty;
            OnPropertyChanged(nameof(SearchText));
            CloseResults();
            IsFollowing = result.Address == sharedData.CurrentSystem?.Address;
            _ = LoadAsync(result.Address, result.Name);
        }
        #endregion

        #region Loading
        private void ShowCurrentSystem()
        {
            IsFollowing = true;

            if (sharedData.CurrentSystem is { } current)
            {
                _ = LoadAsync(current.Address, current.Name);
                return;
            }

            loadId++;
            ResetEdsm();
            SetSystem(null, null);
            Status = string.Empty;
            Message = Loc.Get("Your current system is not known yet");
        }

        private async Task LoadAsync(ulong address, string name)
        {
            var id = ++loadId;
            if (address != SystemKey)
                ResetEdsm();
            var known = sharedData.Systems.GetValueOrDefault(address);
            var spansh = spanshSystems.GetValueOrDefault(address);

            // Show what there is now, as Spansh can take a moment
            SetSystem(known ?? CreateSystem(address, name, spansh), spansh);

            if (!savedSystems.ContainsKey(address) && !HasAllData())
            {
                savedSystems[address] = await GetSavedScansAsync(address);

                if (IsDisposed || id != loadId)
                    return;

                known = sharedData.Systems.GetValueOrDefault(address);
                SetSystem(known ?? CreateSystem(address, name, spansh), spansh);
            }

            if ((spansh is null || failedSystems.Contains(address)) && !HasAllData())
            {
                Status = Loc.Format($"Getting {name} from Spansh");
                Message = MapBodies.Count == 0 ? Status : string.Empty;

                spansh = await GetFromWebsitesAsync(address, known);

                if (IsDisposed || id != loadId)
                    return;

                // Scans can have come in while waiting
                known = sharedData.Systems.GetValueOrDefault(address);
                SetSystem(known ?? CreateSystem(address, name, spansh), spansh);
            }

            if (UseEdsm && !edsmSystems.ContainsKey(address))
            {
                Status = Loc.Format($"Getting {name} from EDSM");
                var note = await GetFromEdsmAsync(address);

                if (IsDisposed || id != loadId)
                    return;

                if (note.Length > 0)
                {
                    useEdsm = false;
                    edsmNote = note;
                    OnPropertyChanged(nameof(UseEdsm));
                }
                known = sharedData.Systems.GetValueOrDefault(address);
                SetSystem(known ?? CreateSystem(address, name, spansh), spansh);
            }

            UpdateStatus(name);
        }

        private async Task<List<SavedScan>> GetSavedScansAsync(ulong address)
        {
            try
            {
                return await savedScans.GetSystemScansAsync(address);
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "Failed to get the saved scans of a system");
                return [];
            }
        }

        private void ResetEdsm()
        {
            edsmNote = string.Empty;
            if (!useEdsm)
                return;

            useEdsm = false;
            OnPropertyChanged(nameof(UseEdsm));
        }

        /// <returns>What to tell the user if there is nothing to show from it, or empty.</returns>
        private async Task<string> GetFromEdsmAsync(ulong address)
        {
            try
            {
                if (await edsm.GetBodiesAsync(address) is not { } found)
                    return Loc.Get("EDSM has no bodies here");

                edsmSystems[address] = found;
                return string.Empty;
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "Failed to get a system from EDSM");
                return Loc.Get("EDSM could not be reached");
            }
        }

        /// <summary>
        /// What fills in for the user's own scans. EDSM doesn't have barycentres, so any Spansh knows are kept,
        /// or pairs would have nothing to say how far out they are.
        /// </summary>
        private SpanshSystem? GetShownSystem(ulong address, SpanshSystem? spansh)
        {
            if (!UseEdsm || !edsmSystems.TryGetValue(address, out var found))
                return spansh;

            var known = found.Bodies.Select(x => x.BodyId).ToHashSet();
            return new()
            {
                Id64 = found.Id64,
                Name = found.Name,
                BodyCount = found.BodyCount,
                HasPosition = false,
                Bodies = [.. found.Bodies, .. spansh?.Bodies.Where(x => x.Type == "Barycentre" && !known.Contains(x.BodyId)) ?? []],
            };
        }

        private StarSystem? CreateSystem(ulong address, string name, SpanshSystem? spansh)
        {
            if (spansh is null && SystemMapHelper.CreateSavedSystem(address, name, savedSystems.GetValueOrDefault(address)) is { } saved)
                return saved;
            return spansh is null ? CreateUnknownSystem(address, name) : spansh.HasPosition ? new(spansh) : new(address, name);
        }

        /// <summary>From Spansh, with anything it doesn't have from EDSM.</summary>
        private async Task<SpanshSystem?> GetFromWebsitesAsync(ulong address, StarSystem? known)
        {
            var ret = await GetFromSpanshAsync(address);
            var failed = spanshFailed;

            if (!IsDisposed && !IsComplete(address, known, ret))
            {
                try
                {
                    if (await edsm.GetBodiesAsync(address) is { } extra)
                        ret = Combine(ret, extra);
                }
                catch (Exception ex)
                {
                    logger.Warn(ex, "Failed to get a system from EDSM");
                }
            }

            spanshSystems[address] = ret;
            if (failed)
                failedSystems.Add(address);
            else
                failedSystems.Remove(address);
            return ret;
        }

        /// <summary>Whether every body in the system is known. It can't be told if nobody has sent the discovery scan.</summary>
        private bool IsComplete(ulong address, StarSystem? known, SpanshSystem? spansh)
        {
            var total = GetBodyCount(address, known, spansh);
            return total > 0 && SystemMapHelper.MergeBodies(known ?? new(address, string.Empty), spansh, savedSystems.GetValueOrDefault(address)).Count(x => x.IsStar || x.IsPlanet) >= total;
        }

        private static SpanshSystem Combine(SpanshSystem? spansh, SpanshSystem extra)
        {
            if (spansh is null)
                return extra;

            var known = spansh.Bodies.Select(x => x.BodyId).ToHashSet();
            spansh.Bodies = [.. spansh.Bodies, .. extra.Bodies.Where(x => !known.Contains(x.BodyId))];
            spansh.BodyCount = Math.Max(spansh.BodyCount, extra.BodyCount);
            return spansh;
        }

        private async Task<SpanshSystem?> GetFromSpanshAsync(ulong address)
        {
            spanshFailed = false;
            try
            {
                var dump = await spanshClient.GetSystemDump(address);
                return dump?.System;
            }
            catch (Exception ex)
            {
                spanshFailed = true;
                logger.Warn(ex, "Failed to get a system from Spansh");
                return null;
            }
        }

        private void OnSpanshError(object? sender, HttpErrorRespone e) => spanshFailed = true;

        private void SetSystem(StarSystem? newSystem, SpanshSystem? spansh)
        {
            var changed = newSystem?.Address != system?.Address;
            system = newSystem;
            bodies = newSystem is null ? [] : SystemMapHelper.MergeBodies(newSystem, GetShownSystem(newSystem.Address, spansh), savedSystems.GetValueOrDefault(newSystem.Address));

            if (changed)
            {
                OnPropertyChanged(nameof(SystemName));
                OnPropertyChanged(nameof(Region));
                OnPropertyChanged(nameof(SystemKey));
                OnSystemChanged();
            }

            MapBodies = CreateMapBodies(bodies, spansh);
            OnPropertyChanged(nameof(CanUseEdsm));
            OnBodiesChanged();
        }

        /// <summary>Whether there is nothing the websites could add.</summary>
        private bool HasAllData() => HasAllBodies() && SystemMapHelper.HasAllOrbits(bodies) && bodies.TrueForAll(x => x.AreSignalsKnown);

        /// <summary>The honk gives the number of bodies, leaving out belts and barycentres.</summary>
        private bool HasAllBodies()
        {
            var total = GetBodyCount(SystemKey, system, null);
            return total > 0 && bodies.Count(x => x.IsStar || x.IsPlanet) >= total;
        }

        /// <summary>Zero if nobody has said.</summary>
        private int GetBodyCount(ulong address, StarSystem? known, SpanshSystem? spansh)
        {
            return Math.Max(Math.Max(known?.DiscoveredBodyCount ?? 0, spansh?.BodyCount ?? 0), SystemMapHelper.GetSavedBodyCount(savedSystems.GetValueOrDefault(address)));
        }

        private void UpdateStatus(string name)
        {
            var shown = bodies.Where(x => x.IsStar || x.IsPlanet).ToList();
            var shared = MapBodies.Count(x => x.IsStar || x.IsPlanet) - shown.Count;
            var count = shown.Count + shared;
            (int Count, string Name)[] sources =
            [
                .. shown.Where(x => x.IsSavedScan)
                        .GroupBy(x => x.SavedBy)
                        .OrderByDescending(x => x.Count())
                        .Select(x => (x.Count(), string.IsNullOrEmpty(x.Key) ? Loc.Get("your saved scans") : Loc.Format($"{x.Key}'s saved scans"))),
                (shown.Count(x => x.ScanState == ScanState.SpanshDumpApi && !x.IsFromEdsm && !x.IsSavedScan), Loc.Get("Spansh")),
                (shown.Count(x => x.ScanState == ScanState.SpanshDumpApi && x.IsFromEdsm), Loc.Get("EDSM")),
                (shared, Loc.Get("the shared plan")),
            ];
            var parts = new List<string>();

            if (count > 0)
            {
                var total = GetBodyCount(SystemKey, system, spanshSystems.GetValueOrDefault(SystemKey));
                parts.Add(total > count ? Loc.Format($"{count} of {total} bodies") : Loc.Count(count, $"{count} body", $"{count} bodies"));
                parts.AddRange(sources.Where(x => x.Count > 0).Select(x => x.Count == count ? Loc.Format($"all from {x.Name}") : Loc.Format($"{x.Count} from {x.Name}")));
            }
            var missingSpansh = failedSystems.Contains(SystemKey);
            if (missingSpansh && !HasAllBodies())
                parts.Add(Loc.Get("Spansh could not be reached"));
            if (edsmNote.Length > 0)
                parts.Add(edsmNote);

            Status = string.Join(", ", parts);
            Message = count > 0
                ? string.Empty
                : missingSpansh ? Loc.Format($"Spansh could not be reached for {name}") : Loc.Format($"No bodies are known for {name}");
        }
        #endregion

        #region Journal
        // These can come from the thread reading the journal
        protected static void OnUi(Action action) => Application.Current?.Dispatcher.BeginInvoke(action);

        private void OnStoreLive(object? sender, bool live)
        {
            OnUi(() =>
            {
                if (IsDisposed)
                    return;

                // Another commander or Log Age could be in use now
                savedSystems.Clear();
                if (live)
                    ShowCurrentSystem();
                OnModelLive(live);
            });
        }

        private void OnCurrentSystemChanged(object? sender, StarSystem? e)
        {
            OnUi(() =>
            {
                if (!IsDisposed && IsFollowing && e?.Address != system?.Address)
                    ShowCurrentSystem();
            });
        }

        private void OnBodyAdded(object? sender, BodyAddedEventArgs e) => QueueUpdate();
        private void OnBodyUpdated(object? sender, BodyUpdatedEventArgs e) => QueueUpdate();
        private void OnSystemBodiesUpdated(object? sender, StarSystem e) => QueueUpdate();
        /// <summary>The discovery scan, which gives the number of bodies.</summary>
        private void OnSystemUpdated(object? sender, SystemUpdatedEventArgs e) => QueueUpdate();

        private void QueueUpdate()
        {
            OnUi(() =>
            {
                if (IsDisposed)
                    return;

                updateTimer.Stop();
                updateTimer.Start();
            });
        }

        private void OnUpdateTimer(object? sender, EventArgs e)
        {
            updateTimer.Stop();

            // A system only known from Spansh starts using the user's scans once there are some
            if (IsDisposed || SystemKey == 0 || sharedData.Systems.GetValueOrDefault(SystemKey) is not { } known)
                return;

            SetSystem(known, spanshSystems.GetValueOrDefault(SystemKey));
            UpdateStatus(known.Name);
        }
        #endregion

        public override void Dispose()
        {
            IsDisposed = true;
            searchTimer.Stop();
            updateTimer.Stop();
            sharedData.StoreLive -= OnStoreLive;
            sharedData.CurrentSystemChanged -= OnCurrentSystemChanged;
            sharedData.BodyAdded -= OnBodyAdded;
            sharedData.BodyUpdated -= OnBodyUpdated;
            sharedData.SystemBodiesUpdated -= OnSystemBodiesUpdated;
            sharedData.SystemUpdated -= OnSystemUpdated;
            spanshClient.OnError -= OnSpanshError;
        }
    }
}

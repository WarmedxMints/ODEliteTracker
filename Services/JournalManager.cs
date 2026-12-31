using EliteJournalReader.Events;
using NLog;
using ODCapi.Models;
using ODCapi.Services;
using ODEliteTracker.Localisation;
using ODEliteTracker.Stores;
using ODEliteTracker.Views.Dialogs;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using System.Windows;

namespace ODEliteTracker.Services
{
    public sealed class JournalManager : IManageJournalEvents
    {
        #region ctor
        public JournalManager(JournalEventParser eventParser,
                              SettingsStore settingsStore,
                              IODDatabaseProvider oDDatabase,
                              CAPIService cAPIService,
                              AppLogService appLog)
        {
            //Event parser
            this.eventParser = eventParser;
            this.settingsStore = settingsStore;
            this.oDDatabase = oDDatabase;
            this.capiService = cAPIService;
            this.appLog = appLog;
            this.eventParser.OnJournalEventReceived += EventParser_OnJournalEventReceived;
            this.eventParser.LiveStatusChange += async (sender, e) => await (historyLoad = EventParser_LiveStatusChange(sender, e));
            this.eventParser.StatusUpdated += EventParser_StatusUpdated;
            this.eventParser.OnInfo += (_, msg) => appLog.Activity(appLogName, msg);
            this.capiService.ErrorException += OnCAPIErrorException;
            this.capiService.CAPILive += OnCAPILive;
            this.capiService.ErrorString += OnCAPIErrorString;
        }
        #endregion

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private readonly JournalEventParser eventParser;
        private readonly SettingsStore settingsStore;
        private readonly IODDatabaseProvider oDDatabase;
        private readonly CAPIService capiService;
        private readonly AppLogService appLog;
        private readonly List<IProcessJournalLogs> journalLogParserList = [];
        private DateTime lastCAPICall = DateTime.MinValue;
        private readonly List<IWatchStatus> statusWatchers = [];
        private bool managerLive { get; set; }
        private bool Processing { get; set; }
        //The parser doesn't wait for this when it goes live
        private Task historyLoad = Task.CompletedTask;
        public bool IsResettingDatabase { get; private set; }
        public bool CanCallCAPI
        {
            get
            {
#if DEBUG
                return true;
#else
                return capiService.CurrentState == ODCapi.Services.State.Authorised && DateTime.UtcNow - lastCAPICall > TimeSpan.FromMinutes(10);
#endif
            }
        }

        public List<JournalCommander> Commanders { get; private set; } = [];

        private JournalCommander? selectedCommander;
        public JournalCommander? SelectedCommander
        {
            get => selectedCommander;
            private set
            {
                selectedCommander = value;
                if (selectedCommander != null)
                    OnCommanderChanged?.Invoke(this, selectedCommander);
            }
        }

        public bool UseEddn
        {
            get
            {
                if (selectedCommander == null)
                    return false;
                return selectedCommander.CanUseEddn;
            }
        }
        public ODEventHandler<string> CAPIErrorMessage = new();

        public ODEventHandler<JournalCommander> OnCommanderChanged { get; set; } = new();

        public bool CAPIIsLive => capiService.IsLive;

        public ODEventHandler CommandersUpdated = new();

        public ODEventHandler<StatusFileEvent> OnStatusFileUpdate = new();
        /// <summary>For what is opened later, as the next may not be until the commander moves.</summary>
        public StatusFileEvent? LastStatus { get; private set; }

        public ODEventHandler<bool> CAPILive = new();

        public event EventHandler<bool>? ManagerLive;
        private readonly HashSet<Tuple<string, long>> prossedEntries = [];
        private const string appLogName = "Journal Parser";
        public bool IsLive
        {
            get => managerLive;
            set
            {
                if (managerLive == value)
                    return;

                managerLive = value;
                ManagerLive?.Invoke(this, value);
            }
        }

        #region Event Parser Methods
        private void EventParser_OnJournalEventReceived(object? sender, JournalEntry e)
        {
            if (e.CommanderID != settingsStore.SelectedCommanderID)
            {
                return;
            }

            lock (_liveDispatchLock)
            {
                var entryTuple = Tuple.Create(e.Filename, e.Offset);

                if (prossedEntries.Contains(entryTuple))
                {
                    return;
                }

                prossedEntries.Add(entryTuple);

                foreach (var parser in journalLogParserList)
                {
                    // A store being registered already read the flushed events from the database (see RegisterLogProcessor).
                    if (ReferenceEquals(parser, registeringParser) && registeringFlushed!.Contains((e.Filename, e.Offset)))
                        continue;

                    try
                    {
                        parser.ParseJournalEvent(e);
                    }
                    catch (Exception ex)
                    {
                        HandleParsingError(parser, e, ex);
                    }
                }
            }
        }

        private void HandleParsingError(IProcessJournalLogs parser, JournalEntry? e, Exception ex)
        {
            if (e != null)
            {
                appLog.Error(appLogName,
                    $"{ex.GetType().Name} parsing {e.EventType} in {parser.StoreName} ({e.Filename} @ offset {e.Offset})", ex);
                return;
            }

            appLog.Error(appLogName,
                   $"{ex.GetType().Name} in {parser.StoreName}", ex);
        }

        private void EventParser_StatusUpdated(object? sender, StatusFileEvent e)
        {
            LastStatus = e;
            OnStatusFileUpdate.Invoke(this, e);
        }

        private async Task EventParser_LiveStatusChange(object? sender, bool e)
        {
            if (!e)
                return;

            Processing = true;
            try
            {
                if (settingsStore.SelectedCommanderID <= 0)
                {
                    Commanders = await Task.Run(() => oDDatabase.GetAllJournalCommanders());
                    CommandersUpdated?.Invoke(this, EventArgs.Empty);
                    SelectedCommander = Commanders.FirstOrDefault(x => x.Id == eventParser.JournalCMDR?.Id) ?? Commanders.FirstOrDefault();
                    if (SelectedCommander == null)
                        return;

                    settingsStore.SelectedCommanderID = SelectedCommander.Id;
                }

                // Make a copy as when switching views during load it will add to this list
                var currentParsers = journalLogParserList.ToArray();

                foreach (var parser in currentParsers)
                {
                    parser.ClearData();
                    parser.RunBeforeParsingHistory(settingsStore.SelectedCommanderID);
                }

                var history = journalLogParserList.Where(x => x.EventsToParse.Count != 0).ToList();

                if (SelectedCommander?.UseCAPI == true && !string.IsNullOrEmpty(SelectedCommander.Name))
                    _ = Task.Run(() => capiService.Login(SelectedCommander.Name, SelectedCommander.IsLegacy));

                // Yield briefly so WPF paints Processing = true before heavy background work starts
                await Task.Yield();

                // Run SQLite history streaming & JSON parsing on a background thread
                int commanderId = settingsStore.SelectedCommanderID;
                var journalAge = settingsStore.JournalAgeDateTime;

                await Task.Run(() => eventParser.StreamJournalHistoryOfTypeAsync(commanderId, history, journalAge, HandleParsingError));

                IsLive = true;

                foreach (var parser in currentParsers)
                {
                    try
                    {
                        parser.SetStoreLiveStatus(true);
                    }
                    catch (Exception ex)
                    {
                        // The views are told here, and one failing shouldn't leave the other stores loading forever
                        appLog.Error(appLogName, $"Failed to set {parser.StoreName} live", ex);
                    }
                }

                // The watcher's first one came before the stores were live, so they ignored it
                _ = Task.Run(() =>
                {
                    try
                    {
                        eventParser.SendCurrentStatus();
                    }
                    catch (Exception ex)
                    {
                        appLog.Error(appLogName, "Failed to send the current status", ex);
                    }
                });
            }
            finally
            {
                Processing = false;
            }
        }
        #endregion

        #region IManageJournalEvents Implementation    
        private readonly Lock _liveDispatchLock = new();
        // Set only while a newly registered store receives the events queued during its history load.
        private IProcessJournalLogs? registeringParser;
        private HashSet<(string Filename, long Offset)>? registeringFlushed;

        public async Task RegisterLogProcessor(IProcessJournalLogs logProcesser)
        {
            while (Processing)
            {
                await Task.Delay(100);
            }

            if (IsLive)
            {
                // Hold an outer pause so events stay queued until registration is 100% done
                eventParser.Pause();
                HashSet<(string Filename, long Offset)> flushed = [];
                try
                {
                    Processing = true;
                    logProcesser.ClearData();
                    logProcesser.RunBeforeParsingHistory(settingsStore.SelectedCommanderID);

                    await Task.Run(async () =>
                    {
                        // Live events since the app went live are only in memory until the next journal file starts.
                        // Save them first, or this store's history (read from the database) would be missing them.
                        try
                        {
                            flushed = eventParser.FlushPendingToDatabase();
                        }
                        catch (Exception ex)
                        {
                            appLog.Error(appLogName, $"Failed to save pending live events before loading {logProcesser.StoreName}", ex);
                        }

                        await eventParser.StreamJournalHistoryOfTypeAsync(
                        settingsStore.SelectedCommanderID,
                        [logProcesser],
                        settingsStore.JournalAgeDateTime, HandleParsingError);
                    }).ConfigureAwait(true);

                    logProcesser.SetStoreLiveStatus(true);
                }
                catch (Exception ex)
                {
                    appLog.Error(appLogName, $"RegisterLogProcessor failed for {logProcesser.StoreName}", ex);
                    if (!logProcesser.IsLive)   // if the interface lacks IsLive, just call it
                        logProcesser.SetStoreLiveStatus(true);   // don't leave the view stuck on the loading screen
                }
                finally
                {
                    // Events queued while paused arrived during this store's history load, so the new store
                    // needs them too: add it before Resume() drains the queue. It skips only the events the flush
                    // above saved, which it has already read from the database. The lock stops a new
                    // thread-pool event slipping in while registeringParser is set.
                    lock (_liveDispatchLock)
                    {
                        journalLogParserList.Add(logProcesser);
                        registeringParser = logProcesser;
                        registeringFlushed = flushed;
                        try
                        {
                            eventParser.Resume();
                        }
                        finally
                        {
                            registeringParser = null;
                            registeringFlushed = null;
                            Processing = false;
                        }
                    }
                }
            }
            else
            {
                lock (_liveDispatchLock)
                {
                    journalLogParserList.Add(logProcesser);
                }
            }
        }


        public void UnregisterLogProcessor(IProcessJournalLogs logProcesser)
        {
            journalLogParserList.Remove(logProcesser);
        }

        public async Task<bool> Initialise()
        {
            IsLive = false;
            Commanders = await oDDatabase.GetAllJournalCommanders();
            return await ReadSelectedCommander();
        }

        public async Task ChangeCommander()
        {
            IsLive = false;

            IProcessJournalLogs[] parsers;
            lock (_liveDispatchLock)
            {
                prossedEntries.Clear();
                parsers = [.. journalLogParserList];
            }

            foreach (var parser in parsers)
            {
                parser.SetStoreLiveStatus(false);
                parser.SaveData();
                parser.ClearData();
            }

            lastCAPICall = DateTime.MinValue;
            await ReadSelectedCommander();
        }

        /// <summary>Saves the journals in a folder, then loads the selected commander again. Finishes once that is live.</summary>
        public async Task ReadNewDirectory(string path)
        {
            IsLive = false;
            var commander = new JournalCommander(-1, "Reading History", path, "", false, false, -1, -1);

            await eventParser.StartWatchingAsync(commander, false, false).ConfigureAwait(true);
            await UpdateCommanders();
            //The parser was left watching the new folder, which may not be where the selected commander's journals are
            await ChangeCommander();
            await historyLoad;
        }

        /// <summary>Runs something that changes the database while nothing is being read, then loads the selected commander again.</summary>
        public async Task RunWhileStopped(Func<Task> work)
        {
            IsLive = false;
            await Task.Run(eventParser.StopWatcher);
            await work();
            await UpdateCommanders();
            await ChangeCommander();
            await historyLoad;
        }

        public NavigationRoute? ReadNavRouteJson(int commanderId)
        {
            if (managerLive == false)
                return null;

            return eventParser.ReadNavRouteJson(commanderId);
        }

        public MarketInfo? GetMarketInfo()
        {
            if (managerLive == false)
                return null;

            return eventParser.GetMarketInfo(settingsStore.SelectedCommanderID);
        }
        public async Task<CapiMarket?> GetCapiMarketInfo()
        {
            if (selectedCommander == null || string.IsNullOrEmpty(selectedCommander.Name))
                return null;

            var ret = await capiService.GetMarketAsync(selectedCommander.Name);
            return ret;
        }
        public CargoEvent.CargoEventArgs? GetCargo()
        {
            if (managerLive == false)
                return null;

            return eventParser.GetCargo(settingsStore.SelectedCommanderID);
        }

        public async Task UpdateCommanders()
        {
            var currentlySelected = selectedCommander;

            var commanders = await oDDatabase.GetAllJournalCommanders().ConfigureAwait(true);
            Commanders.Clear();
            Commanders.AddRange(commanders);

            // If we haven't found any commanders yet, set the first one
            if (settingsStore.SelectedCommanderID <= 0 && Commanders.Count != 0)
            {
                var ret = Commanders.FirstOrDefault();
                settingsStore.SelectedCommanderID = ret?.Id ?? 0;
            }

            var settingsSelected = Commanders.FirstOrDefault(x => x.Id == settingsStore.SelectedCommanderID);

            if (settingsSelected == null)
            {
                CommandersUpdated?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (currentlySelected != null && currentlySelected.Id == settingsSelected.Id)
            {
                if (currentlySelected.UseCAPI && !settingsSelected.UseCAPI)
                {
                    capiService.LogOut(false);
                }
                else if (!currentlySelected.UseCAPI && settingsSelected.UseCAPI)
                {
                    await capiService.Login(currentlySelected.Name, currentlySelected.IsLegacy);
                }
            }

            selectedCommander = settingsSelected;
            CommandersUpdated?.Invoke(this, EventArgs.Empty);
        }

        public async Task ResetDatabase()
        {
            IsResettingDatabase = true;
            try
            {
                IsLive = false;
                IProcessJournalLogs[] parsers;
                lock (_liveDispatchLock)
                {
                    prossedEntries.Clear();
                    parsers = [.. journalLogParserList];
                }

                foreach (var parser in parsers)
                {
                    parser.SetStoreLiveStatus(false);
                    parser.ClearData();
                }

                eventParser.StopWatcher();
                Commanders.Clear();
                CommandersUpdated?.Invoke(this, EventArgs.Empty);

                await Task.Run(() => oDDatabase.ResetDatabaseAsync());
            }
            finally
            {
                IsResettingDatabase = false;
            }

            // Runs the exact same single-pass startup discovery & SQLite history stream as a fresh launch!
            await Initialise();
        }




        public bool StartStatusWatcher(IWatchStatus watcher)
        {
            if (selectedCommander == null)
                return false;

            if (statusWatchers.Contains(watcher) == false)
                statusWatchers.Add(watcher);
            return eventParser.StartStatusWatcher();
        }

        public void StopStatusWatcher(IWatchStatus watcher)
        {
            statusWatchers.Remove(watcher);
            if (statusWatchers.Count == 0)
                eventParser.StopStatusWatcher();
        }

        public void Shutdown()
        {
            foreach (var parser in journalLogParserList)
            {
                parser.SaveData();
            }
            eventParser.StopWatcher();
        }
        #endregion

        public async Task<bool> ReadSelectedCommander()
        {
            capiService.LogOut(false);
            SelectedCommander = Commanders.FirstOrDefault(cmdr => cmdr.Id == settingsStore.SelectedCommanderID)
                ?? new(-1, string.Empty, string.Empty, string.Empty, false, false, -1, 0);


            if (selectedCommander is { NeedsEddnPrompt: true })
            {
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    var dialog = new EDDNMessagebox(selectedCommander.Name)
                    {
                        Owner = Application.Current.MainWindow
                    };
                    bool enabled = dialog.ShowDialog() == true;
                    int newSetting = enabled ? 1 : 0;
                    selectedCommander.UseEddn = newSetting;
                    oDDatabase.AddCommander(selectedCommander, false, false, true);
                });
            }
            return await eventParser.StartWatchingAsync(SelectedCommander, false).ConfigureAwait(false);
        }

        internal async Task<CAPIFleetCarrier?> GetCAPICarrier()
        {
            if (selectedCommander == null
                || selectedCommander.UseCAPI == false
                || string.IsNullOrEmpty(selectedCommander.Name)
                || CanCallCAPI == false)
            {
                return null;
            }

            var ret = await capiService.GetCarrier(selectedCommander.Name);

            if (ret != null)
            {
                lastCAPICall = DateTime.UtcNow;
            }

            return ret;
        }

        internal async Task<CAPISquadron?> GetCAPISquadron()
        {
            if (selectedCommander == null
                || selectedCommander.UseCAPI == false
                || string.IsNullOrEmpty(selectedCommander.Name))
            {
                return null;
            }

            var ret = await capiService.GetSquadron(selectedCommander.Name);

            return ret;
        }

        private void OnCAPILive(object? sender, bool e)
        {
            CAPILive.Invoke(this, e);
        }

        private void OnCAPIErrorException(object? sender, Exception e)
        {
            Logger.Error(e);
        }
        private void OnCAPIErrorString(object? sender, string e)
        {
            CAPIErrorMessage.Invoke(this, Loc.Get(e));
        }
    }
}
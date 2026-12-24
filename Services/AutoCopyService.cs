using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Database;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Stores;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Helpers;
using System.Windows;
using System.Windows.Threading;

namespace ODEliteTracker.Services
{
    /// <summary>
    /// Copies the next system for whichever feature has one, so that they don't all copy at once.
    /// Features say what they would copy and this decides which of them does, and when.
    /// </summary>
    public sealed class AutoCopyService : IWatchStatus
    {
        /// <param name="Mode">When it copies.</param>
        /// <param name="NextSystem">The system it would copy, or null if it has nothing for the current system.</param>
        /// <param name="IsReady">False while it's still working out what to copy.</param>
        private sealed record Registration(AutoCopySource Source, Func<AutoCopyMode> Mode, Func<StarSystem?, string?> NextSystem, Func<StarSystem?, bool>? IsReady);

        private sealed class Unregister(Action action) : IDisposable
        {
            public void Dispose() => action();
        }

        //The stores hear about a jump one after another, so they are given a moment to catch up
        private static readonly TimeSpan settleTime = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan longestWait = TimeSpan.FromSeconds(2);

        private readonly SettingsStore settings;
        private readonly SharedDataStore sharedData;
        private readonly Func<string, string, bool> copyToClipboard;
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        private readonly List<Registration> registrations = [];
        private readonly HashSet<AutoCopyMode> waiting = [];
        private readonly DispatcherTimer timer;
        private DateTime waitUntil;
        private string? system;
        private string? lastCopied;
        private bool userCopied;
        private bool isCopying;
        private bool galaxyMapOpen;

        public AutoCopyService(SettingsStore settings,
                               SharedDataStore sharedData,
                               NotificationService notificationService,
                               IODDatabaseProvider databaseProvider,
                               IManageJournalEvents journalManager)
        {
            this.settings = settings;
            this.sharedData = sharedData;
            copyToClipboard = notificationService.SetClipboard;
            this.databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;

            timer = new(DispatcherPriority.Normal, Application.Current.Dispatcher) { Interval = settleTime };
            timer.Tick += (_, _) => OnTimer();

            sharedData.CurrentSystemChanged.Subscribe((_, e) => OnArrived(e?.Name));
            ((JournalManager)journalManager).OnStatusFileUpdate.Subscribe(JournalManager_OnStatusFileUpdate);
            journalManager.StartStatusWatcher(this);
            ODMVVM.Helpers.OperatingSystem.TextCopied += OnTextCopied;

            //The planner registers its own while it's open, as that may have changes that aren't saved
            Register(AutoCopySource.Colonisation,
                     () => settings.ColonisationSettings.RouteAutoCopyMode,
                     GetNextOnSavedRoute);
        }

        /// <summary>
        /// If a source is registered more than once then the latest is used. Dispose the result to remove it.
        /// </summary>
        public IDisposable Register(AutoCopySource source, Func<AutoCopyMode> mode, Func<StarSystem?, string?> nextSystem, Func<StarSystem?, bool>? isReady = null)
        {
            var registration = new Registration(source, mode, nextSystem, isReady);
            registrations.Add(registration);
            return new Unregister(() => registrations.Remove(registration));
        }

        /// <summary>
        /// For when a source has something new to copy without a jump, such as a route being loaded
        /// </summary>
        public void Refresh(AutoCopySource source)
        {
            OnUIThread(() =>
            {
                //It will be looked at once the wait is over
                if (!waiting.Contains(AutoCopyMode.Arrive))
                    TryCopy(AutoCopyMode.Arrive, source, false);
            });
        }

        /// <param name="systemName">Where the commander is, or their carrier if that is what moved.</param>
        public void OnArrived(string? systemName)
        {
            OnUIThread(() =>
            {
                if (string.IsNullOrEmpty(systemName))
                {
                    system = null;
                    return;
                }

                //This is also raised without going anywhere, such as when entering supercruise
                if (!string.Equals(system, systemName, StringComparison.OrdinalIgnoreCase))
                {
                    system = systemName;
                    lastCopied = null;
                    userCopied = false;
                }
                Wait(AutoCopyMode.Arrive);
            });
        }

        public void JournalManager_OnStatusFileUpdate(object? sender, StatusFileEvent? e)
        {
            if (e is null)
                return;

            var isOpen = e.GuiFocus == StatusGuiFocus.GalaxyMap;
            var opened = isOpen && !galaxyMapOpen;
            galaxyMapOpen = isOpen;

            if (!opened)
                return;

            //Straight away if possible, as the name is about to be pasted
            if (waiting.Count > 0 || !TryCopy(AutoCopyMode.GalaxyMap, null, true))
                Wait(AutoCopyMode.GalaxyMap);
        }

        private void OnTextCopied(string text)
        {
            if (isCopying)
                return;

            OnUIThread(() =>
            {
                userCopied = true;
                lastCopied = text;
            });
        }

        private void Wait(AutoCopyMode trigger)
        {
            waiting.Add(trigger);
            waitUntil = DateTime.UtcNow + longestWait;
            timer.Stop();
            timer.Start();
        }

        private void OnTimer()
        {
            var canWait = DateTime.UtcNow < waitUntil;
            waiting.RemoveWhere(x => TryCopy(x, null, canWait));

            if (waiting.Count == 0)
                timer.Stop();
        }

        /// <param name="only">Copies nothing unless this is the source that gets chosen.</param>
        /// <returns>False if it needs to wait for a source to be ready</returns>
        private bool TryCopy(AutoCopyMode trigger, AutoCopySource? only, bool canWait)
        {
            //Something the user copied is left alone until they move on
            if (userCopied || !sharedData.IsLive)
                return true;

            var current = sharedData.CurrentSystem;

            foreach (var source in settings.AutoCopySettings.GetOrder())
            {
                if (registrations.LastOrDefault(x => x.Source == source) is not { } registration)
                    continue;

                var mode = registration.Mode();
                if (mode == AutoCopyMode.None)
                    continue;

                if (registration.IsReady?.Invoke(current) == false)
                {
                    if (canWait)
                        return false;
                    continue;
                }

                var name = registration.NextSystem(current);
                if (string.IsNullOrEmpty(name))
                    continue;

                //This one is chosen even if now isn't when it copies, or another would copy first and then be replaced
                if (mode == trigger && (only is null || only == source))
                    Copy(name, source);
                return true;
            }
            return true;
        }

        private void Copy(string name, AutoCopySource source)
        {
            if (string.Equals(lastCopied, name, StringComparison.OrdinalIgnoreCase))
                return;

            isCopying = true;
            try
            {
                //Tried again next time if another program had the clipboard open
                if (copyToClipboard(name, Loc.Format($"Copied From {source.GetText()}")))
                    lastCopied = name;
            }
            finally
            {
                isCopying = false;
            }
        }

        private string? GetNextOnSavedRoute(StarSystem? current)
        {
            if (current is null)
                return null;

            var route = databaseProvider.GetColonisationRoute(settings.SelectedCommanderID)
                                        .Where(x => x.HopNumber >= 0)
                                        .OrderBy(x => x.HopNumber)
                                        .Select(x => (x.SystemAddress, x.SystemName, x.Built))
                                        .ToList();

            return GetNextOnRoute(route, current.Address, settings.ColonisationSettings.RouteClipboardBehavior);
        }

        internal static string? GetNextOnRoute(List<(ulong Address, string Name, bool Built)> route, ulong current, ColonisationRouteClipboardBehavior behaviour)
        {
            var index = route.FindIndex(x => x.Address == current);
            if (index < 0)
                return null;

            return behaviour switch
            {
                ColonisationRouteClipboardBehavior.CopyIfNotBuilt when index < route.Count - 1 && !route[index + 1].Built => route[index + 1].Name,
                ColonisationRouteClipboardBehavior.CopyNext when index < route.Count - 1 => route[index + 1].Name,
                ColonisationRouteClipboardBehavior.CopyPrevious when index > 0 => route[index - 1].Name,
                _ => null
            };
        }

        private static void OnUIThread(Action action)
        {
            var dispatcher = Application.Current.Dispatcher;
            if (dispatcher.CheckAccess())
                action();
            else
                dispatcher.InvokeAsync(action);
        }
    }
}

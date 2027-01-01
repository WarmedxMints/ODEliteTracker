using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Controls.Buttons;
using ODEliteTracker.Controls.Exploration;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Notifications;
using ODEliteTracker.Services;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Commands;
using ODMVVM.Helpers.Mining;
using ODMVVM.ViewModels;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.Stores
{
    /// <summary>A Rhino that is out. The name is empty if it is the only one, and being driven.</summary>
    public sealed record RhinoSuppliesVM(string Name, string Cargo, SupplyLevel CargoLevel, string Fuel, SupplyLevel FuelLevel, bool IsDriven)
    {
        public bool HasName => Name.Length > 0;
    }

    /// <summary>One of the six rigs of the Rhino being driven, and the key or button for it.</summary>
    public sealed class RigSlot(int number, SettingsStore settings) : ODObservableObject
    {
        /// <summary>For whichever is next.</summary>
        public const int Next = 0;
        /// <summary>For what fires one in the game.</summary>
        public const int Fire = -1;
        /// <summary>For putting back what was last removed.</summary>
        public const int Undo = -2;

        public int Number => number;

        private int rigNumber = number;
        /// <summary>As the game counts them, from 7 for a second Rhino.</summary>
        public int RigNumber
        {
            get => rigNumber;
            set
            {
                if (rigNumber == value)
                    return;
                rigNumber = value;
                OnPropertyChanged(nameof(RigNumber));
            }
        }

        private bool isOut;
        public bool IsOut
        {
            get => isOut;
            set
            {
                if (isOut == value)
                    return;
                isOut = value;
                OnPropertyChanged(nameof(IsOut));
            }
        }

        public ControlInput? Input
        {
            get => settings.OverlaySettings.RigControls.GetValueOrDefault(number);
            set
            {
                if (Input == value)
                    return;
                settings.OverlaySettings.RigControls[number] = value;
                OnPropertyChanged(nameof(Input));
                InputChanged?.Invoke(this);
            }
        }

        internal Action<RigSlot>? InputChanged { get; set; }
    }

    /// <summary>Where the Rhino and its rigs are, for the Rhino radar.</summary>
    public sealed partial class RigStore : LogProcessorBase, INotifyPropertyChanged
    {
        private const string Rhino = "mev_rhino";
        /// <summary>Firing charges first, and letting go before that deploys nothing. It took 2.5 seconds in a video, and this is a little less so letting go right away still counts.</summary>
        private static readonly TimeSpan ChargeTime = TimeSpan.FromSeconds(2.4);
        /// <summary>Rigs from before the app was closed are likely gone after this long.</summary>
        private static readonly TimeSpan LongestLeftOut = TimeSpan.FromHours(12);
        private static readonly TimeSpan LongestPast = TimeSpan.FromDays(3);
        /// <summary>What happened to the SRVs on this body before the app was started.</summary>
        private readonly List<JournalEventArgs> past = [];
        private const string MiningLocation = "$PlanetaryMiningLocation_Name";

        private readonly IManageJournalEvents journalManager;
        private readonly SharedDataStore sharedData;
        private readonly SettingsStore settings;
        private readonly NotificationService notifications;
        private readonly RigField field = new();
        private readonly Lock fieldLock = new();
        private readonly DispatcherTimer keyTimer;
        private readonly DispatcherTimer chargeTimer;
        private readonly DispatcherTimer dropTimer;
        private readonly ControlMatcher<RigSlot> matcher;
        private HashSet<ControlInput> keysHeld = [];

        private string? vehicle;
        /// <summary>What each SRV is, as getting in one only gives its ID.</summary>
        private readonly Dictionary<long, string> vehicles = [];
        private StatusFileEvent? lastStatus;
        /// <summary>Where each Rhino is and what it was mining, as they can be at different mining locations.</summary>
        private readonly Dictionary<long, (int Location, string Ore)> sites = [];
        /// <summary>The mining location each rig is at, by its number. A Rhino can be driven from one to another, which the game doesn't say.</summary>
        private readonly Dictionary<int, int> rigLocations = [];
        /// <summary>The same for each rig there has been here, even if removed.</summary>
        private readonly Dictionary<Rig, int> placed = [];
        /// <summary>In metres. Six rigs fit well inside of this, and no two mining locations have been seen this close.</summary>
        private const double SameLocation = 1000;
        private string? body;
        private bool inRhino;
        private bool canFire;

        public RigStore(IManageJournalEvents journalManager, SharedDataStore sharedData, SettingsStore settings, NotificationService notifications)
        {
            this.journalManager = journalManager;
            this.sharedData = sharedData;
            this.settings = settings;
            this.notifications = notifications;

            Slots = [.. Enumerable.Range(1, RigField.MostRigs).Select(x => new RigSlot(x, settings))];
            NextSlot = new(RigSlot.Next, settings);
            FireSlot = new(RigSlot.Fire, settings);
            UndoSlot = new(RigSlot.Undo, settings);
            allSlots = [.. Slots, NextSlot, FireSlot, UndoSlot];
            foreach (var slot in allSlots)
                slot.InputChanged = OnInputChanged;
            matcher = new(() => allSlots.Where(x => x != FireSlot && IsUsed(x)).Select(x => (x, x.Input!)));
            ToggleRig = new ODRelayCommand<RigSlot>(x => Press(x));
            ClearRigs = new ODRelayCommand(_ => Change(x => x.Clear()));
            UndoRigs = new ODRelayCommand(_ => Press(UndoSlot));

            keyTimer = new(DispatcherPriority.Input, Application.Current.Dispatcher) { Interval = TimeSpan.FromMilliseconds(25) };
            keyTimer.Tick += OnKeyTimer;
            chargeTimer = new(DispatcherPriority.Input, Application.Current.Dispatcher) { Interval = ChargeTime };
            chargeTimer.Tick += OnCharged;
            dropTimer = new(DispatcherPriority.Background, Application.Current.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
            dropTimer.Tick += OnDropTimer;

            ControllerReader.Shared.Changed += OnControllerChanged;
            sharedData.SurfaceStatusUpdated.Subscribe(OnStatus);
            sharedData.RadarVehiclePinUpdated.Subscribe(OnVehicles);
            ListenToSettings();
            journalManager.RegisterLogProcessor(this);
        }

        private ExplorationViewSettings? heardSettings;

        /// <summary>Loading the settings replaces them, and that is after this is made.</summary>
        private void ListenToSettings()
        {
            if (heardSettings == settings.ExplorationViewSettings)
                return;
            StopListeningToSettings();
            heardSettings = settings.ExplorationViewSettings;
            heardSettings.DistanceUnitChanged.Subscribe(OnDistanceUnitChanged);
            heardSettings.RadarDegreesChanged.Subscribe(OnDegreesChanged);
            Notify(nameof(UseImperialUnits));
            Notify(nameof(ShowDegrees));
        }

        private void StopListeningToSettings()
        {
            heardSettings?.DistanceUnitChanged.Unsubscribe(OnDistanceUnitChanged);
            heardSettings?.RadarDegreesChanged.Unsubscribe(OnDegreesChanged);
            heardSettings = null;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public IReadOnlyList<RigSlot> Slots { get; }
        public RigSlot NextSlot { get; }
        public RigSlot FireSlot { get; }
        public RigSlot UndoSlot { get; }
        private readonly RigSlot[] allSlots;

        /// <summary>As the game names them.</summary>
        public IReadOnlyList<string> FireGroups { get; } = ["A", "B", "C", "D", "E", "F", "G", "H"];

        public int FireGroup
        {
            get => settings.OverlaySettings.RigFireGroup;
            set
            {
                settings.OverlaySettings.RigFireGroup = value;
                Notify(nameof(FireGroup));
            }
        }

        public bool AutoMark
        {
            get => settings.OverlaySettings.AutoMarkRigs;
            set
            {
                settings.OverlaySettings.AutoMarkRigs = value;
                Notify(nameof(AutoMark));
                UpdateListening();
            }
        }

        /// <summary>Off, as a rig can be emptied and left to carry on, and the game doesn't say which it was.</summary>
        public bool ClearOnOre
        {
            get => settings.OverlaySettings.ClearRigsOnOre;
            set
            {
                settings.OverlaySettings.ClearRigsOnOre = value;
                Notify(nameof(ClearOnOre));
            }
        }

        public ICommand ToggleRig { get; }
        public ICommand ClearRigs { get; }
        public ICommand UndoRigs { get; }

        public IReadOnlyList<Rig> Rigs { get; private set; } = [];
        public bool HasRigs => Rigs.Count > 0;
        /// <summary>Whether one was removed that can be put back.</summary>
        public bool CanUndo { get; private set; }
        /// <summary>The number of the first rig of the Rhino being driven. It can't mine those of others.</summary>
        public int FirstRig { get; private set; } = 1;

        /// <summary>The body in the status file.</summary>
        public string? Body => body;
        /// <summary>The number of the mining location last targeted or landed at on this body, or 0.</summary>
        public int Location { get; private set; }
        /// <summary>What was last mined here, as the game names it.</summary>
        public string Ore { get; private set; } = string.Empty;

        private RigMap? shownMap;
        /// <summary>A saved map to show where to put rigs.</summary>
        public RigMap? ShownMap
        {
            get => shownMap;
            set
            {
                shownMap = value;
                Notify(nameof(ShownMap));
                Notify(nameof(Notice));
                Notify(nameof(Spots));
                Notify(nameof(Vehicles));
            }
        }

        /// <summary>Those of the shown map, if this is where it is for.</summary>
        public IReadOnlyList<Rig> Spots => MapHere?.Rigs ?? [];
        private RigMap? MapHere => shownMap != null && string.Equals(shownMap.BodyName, body, StringComparison.OrdinalIgnoreCase) ? shownMap : null;

        /// <summary>The other Rhinos and SRVs, and the Nomad, where they were left, and the landing site. The one being driven isn't in it.</summary>
        public IReadOnlyList<RadarVehiclePin> Vehicles
        {
            get
            {
                var pins = new List<RadarVehiclePin>(sharedData.ParkedSrvPins);
                if (sharedData.ParkedNomadPin is { } nomad)
                    pins.Add(nomad);
                // That of the map is the one to go to
                if ((MapHere?.Landing ?? Landing) is { } landing)
                    pins.Add(new(landing.Latitude, landing.Longitude, Loc.Get("Landing site"), true));
                return pins;
            }
        }

        /// <summary>Where the Rhino was last dropped on this body, unless it was set by hand. The number is 0.</summary>
        public Rig? Landing => settings.MiningViewSettings.Landing is { } kept && kept.Body == body && kept.Commander == settings.SelectedCommanderID && DateTime.UtcNow - kept.Time < LongestLeftOut
            ? new(0, kept.Latitude, kept.Longitude) : null;

        /// <summary>In metres. Further than a Rhino can be from its rigs, so it is for somewhere else.</summary>
        private const double FurthestLanding = 5000;

        /// <summary>The landing site, if it is near these rigs.</summary>
        public Rig? GetLandingFor(IReadOnlyList<Rig> near)
            => Landing is { } landing && near.Any(x => RigField.Distance(x, landing, PlanetRadius) < FurthestLanding) ? landing : null;

        /// <summary>Puts it where we are now.</summary>
        public void SetLandingHere()
        {
            if (IsShown)
                SetLanding(Latitude, Longitude, true);
        }

        public void ClearLanding()
        {
            settings.MiningViewSettings.Landing = null;
            NotifyLanding();
        }

        private void SetLanding(double latitude, double longitude, bool isByHand)
        {
            if (body == null)
                return;
            settings.MiningViewSettings.Landing = new(body, latitude, longitude, isByHand, DateTime.UtcNow, settings.SelectedCommanderID);
            NotifyLanding();
        }

        /// <summary>The Rhino is dropped from just above the ground, right below where the ship is.</summary>
        private void OnDropped()
        {
            if (lastStatus is not { } at || !at.Flags.HasFlag(StatusFlags.HasLatLong) || at.BodyName != body)
                return;
            if (settings.MiningViewSettings.Landing is { IsByHand: true } && Landing is { } set && RigField.Distance(set, new(0, at.Latitude, at.Longitude), at.PlanetRadius) < FurthestLanding)
                return;
            SetLanding(at.Latitude, at.Longitude, false);
        }

        /// <summary>Where the Rhino was dropped is of no use after leaving the planet. One set by hand is kept, to come back to.</summary>
        /// <param name="left">One from after this is from a later visit.</param>
        private void LeaveLanding(DateTime left)
        {
            if (settings.MiningViewSettings.Landing is { IsByHand: false } dropped && dropped.Commander == settings.SelectedCommanderID && dropped.Time < left)
                ClearLanding();
        }

        private void NotifyLanding()
        {
            Notify(nameof(Landing));
            Notify(nameof(Vehicles));
        }
        /// <summary>Whenever there is a position, as a Rhino can be left behind and found from the ship or on foot, even with no rigs.</summary>
        public bool IsShown { get; private set; }
        public bool IsInRhino => inRhino;
        public double Latitude { get; private set; }
        public double Longitude { get; private set; }
        public double Heading { get; private set; }
        public double PlanetRadius { get; private set; }
        /// <summary>For every radar.</summary>
        public bool ShowDegrees
        {
            get => settings.ExplorationViewSettings.RadarDegrees;
            set => settings.ExplorationViewSettings.RadarDegrees = value;
        }
        public bool UseImperialUnits => settings.ExplorationViewSettings.DistanceUnit == Distance.Miles;

        /// <summary>For when the Rhino is so far from one of its rigs that it could be lost. Empty if not.</summary>
        public string Warning { get; private set; } = string.Empty;

        /// <summary>What the radar warns of: that, or a map that is for another planet, as none of it shows here.</summary>
        public string Notice => Warning.Length > 0 ? Warning
            : GetDriven() is { FuelPercent: <= RhinoSupplies.VeryLowFuel } low ? Loc.Format($"Rhino fuel is down to {low.FuelPercent}%")
            : shownMap != null && MapHere == null && !string.IsNullOrEmpty(body) ? Loc.Format($"Wrong planet. The map is for {shownMap.BodyName}") : string.Empty;

        /// <summary>How high the ship is, for dropping the Rhino. Empty if not in it and low down.</summary>
        public string DropHeight { get; private set; } = string.Empty;
        public bool CanDrop { get; private set; }

        /// <summary>In metres. Any higher and there is a way to go yet.</summary>
        private const double ShowDropBelow = 500;

        /// <summary>The game can take many seconds to write a small change, such as going slowly down, so it can be old. It does write at once when a panel is opened or closed.</summary>
        private static readonly TimeSpan OldHeight = TimeSpan.FromSeconds(3);
        // When the last status came, by the clock of this computer
        private long statusTime;

        private void OnDropTimer(object? sender, EventArgs e)
        {
            UpdateDrop();
            if (DropHeight.Length == 0)
                dropTimer.Stop();
        }

        private void UpdateDrop()
        {
            var text = string.Empty;
            var isGood = false;
            // Higher up it is from the average radius of the planet, and not from the ground
            if (lastStatus is { } at && at.Altitude < ShowDropBelow && at.Flags.HasFlag(StatusFlags.HasLatLong) && at.Flags.HasFlag(StatusFlags.InMainShip)
                && !at.Flags.HasFlag(StatusFlags.Landed) && !at.Flags.HasFlag(StatusFlags.Docked) && !at.Flags.HasFlag(StatusFlags.AltitudeFromAverageRadius))
            {
                isGood = at.Altitude is >= RigField.LowestDrop and <= RigField.HighestDrop;
                var distance = ODBioRadar.FormatDistance(at.Altitude, UseImperialUnits);
                var age = TimeSpan.FromMilliseconds(Environment.TickCount64 - statusTime);
                var isOld = age > OldHeight;
                var altitude = isOld ? Loc.Format($"{distance}, {age.TotalSeconds:N0}s ago") : Loc.Format($"Altitude {distance}");
                // It could be there by now
                var advice = isOld && !isGood ? Loc.Get("Open or close a panel") : isGood ? Loc.Get("Ready to drop") : at.Altitude > RigField.HighestDrop ? Loc.Get("Go lower") : Loc.Get("Go higher");
                text = $"{altitude}\n{advice}";
            }
            if (text == DropHeight && isGood == CanDrop)
                return;
            (DropHeight, CanDrop) = (text, isGood);
            Notify(nameof(CanDrop));
            Notify(nameof(DropHeight));
            if (text.Length > 0)
                dropTimer.Dispatcher.BeginInvoke(dropTimer.Start);
        }

        // Guarded by fieldLock, by the game's ID for each Rhino. The game only gives those of the one being driven, but a parked one uses no fuel: it had the same after five and a half minutes, when it would have used 0.02 with someone in it
        private readonly Dictionary<long, RhinoSupplies> supplies = [];
        /// <summary>The fuel each last warned at, in percent.</summary>
        private readonly Dictionary<long, int> fuelWarnedAt = [];
        /// <summary>What the one last driven had before getting in, as it can be another that was got into, which the journal can say after the status does.</summary>
        private (long Id, RhinoSupplies? Had)? gotInto;
        /// <summary>For the one being driven.</summary>
        private (long Id, FuelMeter Meter)? fuelMeter;

        /// <summary>One for each Rhino that is out, in the order they came out.</summary>
        public IReadOnlyList<RhinoSuppliesVM> Supplies { get; private set; } = [];

        private RhinoSupplies? GetDriven()
        {
            lock (fieldLock)
                return inRhino && field.CurrentRhino is { } id && supplies.TryGetValue(id, out var has) ? has : null;
        }

        private void UpdateSupplies(StatusFileEvent e)
        {
            if (!inRhino)
            {
                gotInto = null;
                fuelMeter = null;
            }
            else if (e.Fuel != null)
            {
                lock (fieldLock)
                {
                    if (field.CurrentRhino is not { } id)
                        return;
                    gotInto ??= (id, supplies.TryGetValue(id, out var had) ? had : null);
                    var fuel = e.Fuel.FuelReservoir;
                    if (fuelMeter is not { } known || known.Id != id)
                        fuelMeter = known = (id, new(supplies.TryGetValue(id, out var left) && fuel <= left.Fuel ? left.FuelUse : null));
                    known.Meter.Add(e.Timestamp, fuel);
                    supplies[id] = new(e.Cargo, fuel, known.Meter.Use);
                }
            }
            ShowSupplies();
        }

        /// <summary>For when the one being driven turns out to be another, so what was put down for the last one wasn't its own.</summary>
        private void PutBackSupplies()
        {
            lock (fieldLock)
            {
                if (gotInto is not { } last || field.CurrentRhino == last.Id)
                    return;
                gotInto = null;
                if (last.Had is { } had)
                    supplies[last.Id] = had;
                else
                    supplies.Remove(last.Id);
            }
        }

        private static string GetFuel(RhinoSupplies has)
        {
            var fuel = Loc.Format($"Fuel {has.FuelPercent}%");
            if (has.TimeLeft is not { } left)
                return fuel;
            var hours = (int)left.TotalHours;
            return $"{fuel} ({(hours > 0 ? Loc.Format($"{hours} h {left.Minutes} min") : Loc.Format($"{left.Minutes} min"))})";
        }

        private void ShowSupplies()
        {
            var rows = new List<RhinoSuppliesVM>();
            string? alert = null;
            lock (fieldLock)
            {
                foreach (var gone in supplies.Keys.Where(x => !field.Rhinos.Contains(x)).ToList())
                {
                    supplies.Remove(gone);
                    fuelWarnedAt.Remove(gone);
                }
                for (var i = 0; i < field.Rhinos.Count; i++)
                {
                    if (field.Rhinos[i] is not { } id || !supplies.TryGetValue(id, out var has))
                        continue;
                    var isDriven = inRhino && field.CurrentRhino == id;
                    // Just the one being driven needs no name
                    var name = isDriven && supplies.Count == 1 ? string.Empty : Loc.Format($"Rhino {i + 1}");
                    rows.Add(new(name, Loc.Format($"Cargo {has.Cargo} / {RhinoSupplies.Hold}"), has.CargoLevel, GetFuel(has), has.FuelLevel, isDriven));
                    if (isDriven && IsFuelAlertDue(id, has.FuelPercent))
                        alert = Loc.Format($"Rhino fuel is down to {has.FuelPercent}%");
                }
            }
            if (alert != null)
                Alert(alert, Loc.Get("If it runs out, you lose the Rhino, its rigs and its cargo"));
            if (rows.SequenceEqual(Supplies))
                return;
            Supplies = rows;
            Notify(nameof(Supplies));
            Notify(nameof(Notice));
        }

        /// <summary>Once at each limit. Only within the lock.</summary>
        private bool IsFuelAlertDue(long id, int percent)
        {
            if (percent > RhinoSupplies.Refuelled)
                fuelWarnedAt.Remove(id);
            var limit = percent <= RhinoSupplies.VeryLowFuel ? RhinoSupplies.VeryLowFuel : RhinoSupplies.LowFuel;
            if (percent > limit || (fuelWarnedAt.TryGetValue(id, out var before) && before <= limit))
                return false;
            fuelWarnedAt[id] = limit;
            return true;
        }

        private bool isWarned;

        private void UpdateWarning()
        {
            (Rig Rig, double Distance)? far = null;
            var isBack = false;
            if (inRhino)
            {
                lock (fieldLock)
                {
                    far = field.GetFarRig();
                    isBack = field.GetFarRig(RigField.WarnAgainWithin) == null;
                }
            }

            var limit = UseImperialUnits ? "3.1mi" : "5km";
            var distance = far is { } rig ? Loc.Format($"Rig {rig.Rig.Number} is {ODBioRadar.FormatDistance(rig.Distance, UseImperialUnits)} away") : string.Empty;
            var risk = Loc.Format($"Rigs can be lost at {limit}");
            var warning = far != null ? $"{distance}. {risk}" : string.Empty;
            if (isBack)
                isWarned = false;
            if (warning == Warning)
                return;
            Warning = warning;
            Notify(nameof(Warning));
            Notify(nameof(Notice));

            // Just once each time, as the radar keeps showing it
            if (far != null && !isWarned)
            {
                isWarned = true;
                Alert(distance, risk);
            }
        }

        private void Alert(string distance, string risk)
        {
            notifications.ShowBasicNotification(new(distance, [risk], NotificationOptions.FarRig));
            var mining = settings.MiningViewSettings;
            if (mining.PlayFarRigSound)
                _ = AudioPlayer.PlayFile(mining.FarRigSound, mining.FarRigVolume);
        }

        #region Journal
        public override string StoreName => "Rhino Rigs";

        public override Dictionary<JournalTypeEnum, bool> EventsToParse { get; } = new()
        {
            { JournalTypeEnum.LaunchSRV, true },
            { JournalTypeEnum.Touchdown, false },
            { JournalTypeEnum.DockSRV, true },
            { JournalTypeEnum.SRVDestroyed, true },
            { JournalTypeEnum.Embark, true },
            { JournalTypeEnum.Disembark, true },
            { JournalTypeEnum.MiningRefined, false },
            { JournalTypeEnum.Died, true },
            { JournalTypeEnum.LeaveBody, true },
        };

        // Just enough to know which Rhinos are out, and which of them we are in
        public override DateTime GetJournalAge(DateTime defaultAge) => DateTime.UtcNow - LongestPast;

        public override Task ParseHistoryStream(JournalEntry entry)
        {
            switch (entry.EventData)
            {
                case DiedEvent.DiedEventArgs:
                case LeaveBodyEvent.LeaveBodyEventArgs:
                    past.Clear();
                    vehicle = null;
                    // Left while the app was closed
                    LeaveLanding(entry.EventData.Timestamp);
                    break;
                case LaunchSRVEvent.LaunchSRVEventArgs { PlayerControlled: true } launched:
                    vehicles[launched.ID] = vehicle = launched.SRVType;
                    past.Add(launched);
                    break;
                case EmbarkEvent.EmbarkEventArgs { SRV: true } embarked:
                    vehicle = vehicles.GetValueOrDefault(embarked.ID);
                    past.Add(embarked);
                    break;
                case DisembarkEvent.DisembarkEventArgs { SRV: true } left:
                    past.Add(left);
                    break;
                case DockSRVEvent.DockSRVEventArgs docked:
                    vehicle = null;
                    past.Add(docked);
                    break;
                case SRVDestroyedEvent.SRVDestroyedEventArgs destroyed:
                    past.Add(destroyed);
                    break;
            }
            return Task.CompletedTask;
        }

        /// <summary>Does what it did to the Rhinos. Those of anything not known to be one are left out.</summary>
        private bool Follow(RigField rhinos, JournalEventArgs e)
        {
            bool IsKnown(long id) => string.Equals(vehicles.GetValueOrDefault(id), Rhino, StringComparison.OrdinalIgnoreCase) || rhinos.Rhinos.Contains(id);

            return e switch
            {
                LaunchSRVEvent.LaunchSRVEventArgs x when IsKnown(x.ID) => rhinos.Launch(x.ID),
                EmbarkEvent.EmbarkEventArgs x when IsKnown(x.ID) => rhinos.Drive(x.ID),
                DisembarkEvent.DisembarkEventArgs x when IsKnown(x.ID) => rhinos.Drive(x.ID),
                DockSRVEvent.DockSRVEventArgs x when rhinos.Rhinos.Contains(x.ID) => rhinos.Remove(x.ID),
                SRVDestroyedEvent.SRVDestroyedEventArgs x when rhinos.Rhinos.Contains(x.ID) => rhinos.Remove(x.ID),
                _ => false,
            };
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (!IsLive)
                return;

            switch (evt.EventData)
            {
                // Crew can take one out too
                case LaunchSRVEvent.LaunchSRVEventArgs { PlayerControlled: true } launched:
                    vehicles[launched.ID] = vehicle = launched.SRVType;
                    if (IsRhino(vehicle))
                    {
                        // Another can be here already
                        lock (fieldLock)
                            sites[launched.ID] = (Location, sites.Values.FirstOrDefault(x => x.Location == Location).Ore ?? string.Empty);
                        ChangeRhino(x => x.Launch(launched.ID));
                        OnDropped();
                    }
                    break;
                case EmbarkEvent.EmbarkEventArgs { SRV: true } embarked:
                    vehicle = vehicles.GetValueOrDefault(embarked.ID);
                    if (IsRhino(vehicle))
                        ChangeRhino(x => x.Drive(embarked.ID));
                    break;
                // This says which it was, if the app was started while in it
                case DisembarkEvent.DisembarkEventArgs { SRV: true } left when IsRhino(vehicles.GetValueOrDefault(left.ID)):
                    ChangeRhino(x => x.Drive(left.ID));
                    break;
                case DockSRVEvent.DockSRVEventArgs docked:
                    vehicle = null;
                    if (IsRhino(docked.SRVType))
                        Remove(docked.ID);
                    break;
                case SRVDestroyedEvent.SRVDestroyedEventArgs destroyed:
                    if (IsRhino(destroyed.SRVType))
                        Remove(destroyed.ID);
                    break;
                case TouchdownEvent.TouchdownEventArgs landed when body == null || landed.Body == body:
                    SetLocation(landed.NearestDestination, landed.Body);
                    break;
                case MiningRefinedEvent.MiningRefinedEventArgs refined when inRhino:
                    Ore = refined.Type_Localised ?? string.Empty;
                    KeepSite();
                    Notify(nameof(Ore));
                    if (ClearOnOre)
                        Change(x => x.OrePickedUp());
                    break;
                case DiedEvent.DiedEventArgs:
                case LeaveBodyEvent.LeaveBodyEventArgs:
                    Reset();
                    LeaveLanding(DateTime.MaxValue);
                    break;
            }
        }

        public override void ClearData()
        {
            ListenToSettings();
            // This is also done on starting and closing, when those that are out have to stay saved
            var leftOut = settings.MiningViewSettings.RigsOut;
            vehicle = null;
            vehicles.Clear();
            past.Clear();
            lock (fieldLock)
                sites.Clear();
            Change(x => x.Forget());
            Reset();
            // So the next status puts them back
            body = null;
            settings.MiningViewSettings.RigsOut = leftOut;
        }

        public override void SaveData() { }

        public override void Dispose()
        {
            keyTimer.Stop();
            chargeTimer.Stop();
            dropTimer.Stop();
            ControllerReader.Shared.Changed -= OnControllerChanged;
            ControllerReader.Shared.Stop(this);
            sharedData.SurfaceStatusUpdated.Unsubscribe(OnStatus);
            sharedData.RadarVehiclePinUpdated.Unsubscribe(OnVehicles);
            StopListeningToSettings();
            journalManager.UnregisterLogProcessor(this);
        }
        #endregion

        // Not known if the app was started after it was launched
        private static bool IsRhino(string? type) => type == null || string.Equals(type, Rhino, StringComparison.OrdinalIgnoreCase);

        private void OnStatus(object? sender, StatusFileEvent e)
        {
            var hasPosition = e.Flags.HasFlag(StatusFlags.HasLatLong) && e.PlanetRadius > 0;
            var wasInRhino = inRhino;
            if (lastStatus?.Timestamp != e.Timestamp || lastStatus.Altitude != e.Altitude)
                statusTime = Environment.TickCount64;
            lastStatus = e;
            inRhino = hasPosition && e.Flags.HasFlag(StatusFlags.InSRV) && IsRhino(vehicle);

            if (!string.IsNullOrEmpty(e.BodyName) && e.BodyName != body)
            {
                var isFirst = body == null;
                body = e.BodyName;
                if (!isFirst || !RestoreRigs())
                    Reset();
                if (Location == 0 && settings.MiningViewSettings.LastLocation is { } seen && seen.Body == body && DateTime.UtcNow - seen.Time < LongestLeftOut)
                {
                    Location = seen.Number;
                    Notify(nameof(Location));
                }
                Notify(nameof(Body));
                Notify(nameof(Notice));
                Notify(nameof(Spots));
                NotifyLanding();
            }

            if (hasPosition)
                SetLocation(e.Destination.Name, e.BodyName);

            if (inRhino)
            {
                PutRhino(e);
                FindLocation(e);
            }

            LogTries(e);

            // Not with a panel open, where the same button does something else
            canFire = inRhino && e.Flags.HasFlag(StatusFlags.SrvHandbrake) && e.GuiFocus == 0 && e.FireGroup == FireGroup;

            if (hasPosition)
            {
                (Latitude, Longitude, Heading, PlanetRadius) = (e.Latitude, e.Longitude, e.Heading, e.PlanetRadius);
                Notify(nameof(PlanetRadius));
                Notify(nameof(Heading));
                Notify(nameof(Latitude));
                Notify(nameof(Longitude));
            }
            UpdateWarning();
            UpdateDrop();
            UpdateSupplies(e);

            if (hasPosition != IsShown)
            {
                IsShown = hasPosition;
                Notify(nameof(IsShown));
            }

            if (inRhino != wasInRhino)
            {
                Notify(nameof(IsInRhino));
                keyTimer.Dispatcher.BeginInvoke(UpdateListening);
            }
        }

        /// <summary>A key or button only does one thing, so it is taken from whatever had it.</summary>
        private void OnInputChanged(RigSlot slot)
        {
            if (slot.Input != null)
            {
                foreach (var other in allSlots.Where(x => x != slot && x.Input == slot.Input))
                    other.Input = null;
            }
            UpdateListening();
        }

        private bool IsUsed(RigSlot slot) => slot.Input != null && (slot != FireSlot || AutoMark);

        private void UpdateListening()
        {
            keyTimer.IsEnabled = inRhino;
            if (!inRhino)
            {
                keysHeld = [];
                matcher.Clear();
                chargeTimer.Stop();
            }

            if (inRhino && allSlots.Any(x => IsUsed(x) && x.Input!.GetDevices().Any()))
                ControllerReader.Shared.Start(this);
            else
                ControllerReader.Shared.Stop(this);
        }

        // Only looks at them, so the game still gets them
        private void OnKeyTimer(object? sender, EventArgs e)
        {
            // They could be typing, or picking one
            var isOurs = Application.Current.Windows.OfType<Window>().Any(x => x.IsActive);
            var inputs = allSlots.Where(IsUsed).Select(x => x.Input!).ToList();

            // Those that are held with others first, as both can go down between two looks
            var now = new HashSet<ControlInput>();
            foreach (var key in inputs.Select(x => x.Modifier).OfType<ControlInput>().Concat(inputs.Select(x => x.Main)).Distinct())
            {
                if (key.Controller != null || !key.IsHeld())
                    continue;

                now.Add(key);
                if (!keysHeld.Contains(key) && !isOurs)
                    OnPressed(key);
            }

            foreach (var key in keysHeld.Except(now))
                OnLetGo(key);
            keysHeld = now;
        }

        private void OnControllerChanged(ControllerButton button, bool isPressed) => keyTimer.Dispatcher.BeginInvoke(() =>
        {
            if (!inRhino || ControlInputButton.IsAnyListening)
                return;

            var input = new ControlInput { Controller = button };
            if (isPressed)
                OnPressed(input);
            else
                OnLetGo(input);
        });

        private void OnPressed(ControlInput button)
        {
            LogFire(button, "pressed");
            // Whatever else it is for, the game fires with it. The handbrake can take a second to show, so that is checked once it has charged
            if (IsUsed(FireSlot) && FireSlot.Input!.Main == button && FireSlot.Input.Modifier?.IsHeld() != false)
            {
                chargeTimer.Stop();
                chargeTimer.Start();
            }
            Do(matcher.Press(button, x => x.IsHeld()));
        }

        private void OnLetGo(ControlInput button)
        {
            LogFire(button, "let go");
            if (FireSlot.Input?.Main == button)
                chargeTimer.Stop();
            Do(matcher.Release(button));
        }

        private void OnCharged(object? sender, EventArgs e)
        {
            chargeTimer.Stop();
            LogFire(FireSlot.Input, "charged");
            if (canFire && AutoMark)
                Change(x => x.DeployIfPossible());
        }

        private void Do(RigSlot? slot)
        {
            if (slot != null)
                Press(slot);
        }

        private void Press(RigSlot slot)
        {
            switch (slot.Number)
            {
                case RigSlot.Next:
                    Change(x => x.DeployNext());
                    break;
                case RigSlot.Undo:
                    Change(x => x.Undo());
                    break;
                case > 0:
                    Change(x => x.Toggle(slot.Number));
                    break;
            }
        }

        private void Reset()
        {
            Change(x => x.Reset());
            lock (fieldLock)
            {
                sites.Clear();
                placed.Clear();
            }
            if (Location != 0 || Ore.Length > 0)
            {
                Location = 0;
                Ore = string.Empty;
                Notify(nameof(Location));
                Notify(nameof(Ore));
            }
        }

        /// <summary>Such as "$SAA_Unknown_Signal:#type=$PlanetaryMiningLocation_Name;:#index=25;". Anything else changes nothing.</summary>
        private void SetLocation(string? destination, string? on)
        {
            const string index = "#index=";
            if (destination?.Contains(MiningLocation, StringComparison.Ordinal) != true || destination.LastIndexOf(index, StringComparison.Ordinal) is not (>= 0 and var at))
                return;

            var digits = string.Concat(destination.Skip(at + index.Length).TakeWhile(char.IsAsciiDigit));
            if (!int.TryParse(digits, out var number) || string.IsNullOrEmpty(on))
                return;

            settings.MiningViewSettings.LastLocation = new(on, number, DateTime.UtcNow);
            if (number == Location)
                return;

            Location = number;
            KeepSite();
            Notify(nameof(Location));
        }

        private void PutRhino(StatusFileEvent e)
        {
            lock (fieldLock)
                field.RhinoAt(new(e.Latitude, e.Longitude, e.Heading, e.PlanetRadius, e.Flags.HasFlag(StatusFlags.SrvHandbrake)));
        }

        /// <summary>That of the nearest rig, if it is close.</summary>
        private void FindLocation(StatusFileEvent e)
        {
            var at = new Rig(0, e.Latitude, e.Longitude);
            int found;
            lock (fieldLock)
            {
                if (field.Rigs.MinBy(x => RigField.Distance(at, x, e.PlanetRadius)) is not { } nearest || RigField.Distance(at, nearest, e.PlanetRadius) > SameLocation
                    || !rigLocations.TryGetValue(nearest.Number, out found) || found == 0 || found == Location)
                    return;
            }

            Location = found;
            // What was mined at the other one
            Ore = string.Empty;
            KeepSite();
            Notify(nameof(Location));
            Notify(nameof(Ore));
        }

        private void ChangeRhino(Func<RigField, bool> change)
        {
            Change(change);
            PutBackSupplies();
            ShowSupplies();

            bool isKnown;
            (int, string) site = default;
            lock (fieldLock)
                isKnown = field.CurrentRhino is { } id && sites.TryGetValue(id, out site);
            if (isKnown)
            {
                (Location, Ore) = site;
                Notify(nameof(Location));
                Notify(nameof(Ore));
            }
            // The status can come first, and there may not be another until the Rhino moves
            if (inRhino && lastStatus is { } status)
            {
                PutRhino(status);
                UpdateWarning();
                UpdateSupplies(status);
            }
        }

        /// <summary>For when it changes while in the Rhino. Out of it, the location can be of somewhere the ship is.</summary>
        private void KeepSite()
        {
            lock (fieldLock)
            {
                if (inRhino && field.CurrentRhino is { } id)
                    sites[id] = (Location, Ore);
            }
        }

        /// <summary>Those at the same mining location as the nearest one, whichever Rhino they are from. Numbered from 1 if they are all from the second.</summary>
        public IReadOnlyList<Rig> GetRigsHere()
        {
            lock (fieldLock)
            {
                var at = new Rig(0, Latitude, Longitude);
                if (field.Rigs.MinBy(x => RigField.Distance(at, x, PlanetRadius)) is not { } nearest)
                    return [];

                var here = field.Rigs.Where(x => RigField.Distance(nearest, x, PlanetRadius) < SameLocation).ToList();
                // It can be just those of the second Rhino
                var before = (here[0].Number - 1) / RigField.MostRigs * RigField.MostRigs;
                return [.. here.Select(x => x with { Number = x.Number - before })];
            }
        }

        private void Remove(long rhino)
        {
            lock (fieldLock)
                sites.Remove(rhino);
            Change(x => x.Remove(rhino));
            // With none left out, whatever is next is a new start
            bool isAny;
            lock (fieldLock)
                isAny = field.Rhinos.Count > 0;
            if (!isAny)
                Reset();
        }

        private bool RestoreRigs()
        {
            // The rigs are only kept by us, but the journal has the Rhinos, even with no rigs out
            var known = new RigField();
            foreach (var e in past)
                Follow(known, e);

            if (settings.MiningViewSettings.RigsOut is not { } before || before.Body != body || (before.Commander is { } whose && whose != settings.SelectedCommanderID) || DateTime.UtcNow - before.Time > LongestLeftOut)
            {
                if (known.Rhinos.Count == 0)
                    return false;
                Change(x => x.Restore([], known.Rhinos, known.CurrentRhino));
                return true;
            }

            // The other is where the ship had last targeted, if the Rhino was only just got back in
            Location = before.Driven is { } driven && before.Locations?.TryGetValue(driven, out var where) == true ? where : before.Location;
            Notify(nameof(Location));
            lock (fieldLock)
            {
                foreach (var (id, at) in before.Locations ?? [])
                    sites.TryAdd(id, (at, string.Empty));
                foreach (var (number, at) in before.RigLocations ?? [])
                    rigLocations.TryAdd(number, at);
            }
            // They were saved without knowing which Rhinos they were
            var isUnsure = before.Rhinos == null || before.Rhinos.Contains(RigField.Unknown);
            Change(x =>
            {
                if (isUnsure && known.Rhinos.Count > 0)
                    return x.Restore(before.Rigs, known.Rhinos, known.CurrentRhino);

                x.Restore(before.Rigs, before.Rhinos, before.Driven);
                // Those got in, launched or put away while the app was closed
                foreach (var e in past.Where(e => e.Timestamp.ToUniversalTime() > before.Time.ToUniversalTime()))
                    Follow(x, e);
                return true;
            });
            return true;
        }

        // The game's files are read on another thread
        private void Change(Func<RigField, bool> change)
        {
            lock (fieldLock)
            {
                if (!change(field))
                    return;
                LogRigs(Rigs, field.Rigs);
                Rigs = field.Rigs;
                foreach (var gone in rigLocations.Keys.Where(x => !Rigs.Any(y => y.Number == x)).ToList())
                    rigLocations.Remove(gone);
                foreach (var rig in Rigs)
                {
                    // One put back is where it was, which may not be where we are now
                    rigLocations.TryAdd(rig.Number, placed.GetValueOrDefault(rig, Location));
                    placed[rig] = rigLocations[rig.Number];
                }
                FirstRig = field.FirstNumber;
                CanUndo = field.CanUndo;
                settings.MiningViewSettings.RigsOut = HasRigs && body != null ? new(body, Location, DateTime.UtcNow, [.. Rigs], [.. field.Rhinos], field.CurrentRhino, sites.ToDictionary(x => x.Key, x => x.Value.Location), new(rigLocations), settings.SelectedCommanderID) : null;
            }

            foreach (var slot in Slots)
            {
                slot.RigNumber = FirstRig + slot.Number - 1;
                slot.IsOut = Rigs.Any(x => x.Number == slot.RigNumber);
            }
            Notify(nameof(FirstRig));
            Notify(nameof(Rigs));
            Notify(nameof(HasRigs));
            Notify(nameof(CanUndo));
            // It can be parked, with no status until it moves
            UpdateWarning();
            ShowSupplies();
        }

        private void OnVehicles(object? sender, RadarVehiclePin? e) => Notify(nameof(Vehicles));

        private void OnDistanceUnitChanged(object? sender, Distance e)
        {
            Notify(nameof(UseImperialUnits));
            UpdateDrop();
        }

        private void OnDegreesChanged(object? sender, bool e) => Notify(nameof(ShowDegrees));

        private void Notify(string name) => PropertyChanged?.Invoke(this, new(name));

        // Only in debug builds
        partial void LogTries(StatusFileEvent e);
        partial void LogFire(ControlInput? button, string what);
        partial void LogRigs(IReadOnlyList<Rig> before, IReadOnlyList<Rig> after);
    }
}

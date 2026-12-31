using ODEliteTracker.Database;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODMVVM.Commands;
using ODMVVM.Helpers.Mining;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Mining
{
    public sealed class RigMapVM(int id, RigMap map, bool useImperialUnits) : ODObservableObject
    {
        public int Id => id;
        public RigMap Map => map;
        public string Title => GetTitle(map);
        public string Name => map.Name;
        public string Details => GetDetails(map, useImperialUnits);

        private bool isShown;
        public bool IsShown
        {
            get => isShown;
            set
            {
                isShown = value;
                OnPropertyChanged(nameof(IsShown));
            }
        }

        public static string GetTitle(RigMap map) => map.Location > 0 ? $"{map.BodyName} #{map.Location}" : map.BodyName;

        public static string GetDetails(RigMap map, bool useImperialUnits)
        {
            var parts = new List<string> { Loc.Count(map.Rigs.Count, $"{map.Rigs.Count} rig", $"{map.Rigs.Count} rigs") };
            if (map.Ore.Length > 0)
                parts.Add(map.Ore);
            if (map.GetClosest() is { } closest)
            {
                var distance = useImperialUnits ? $"{closest * 3.28084:N0}ft" : $"{closest:N1}m";
                parts.Add(Loc.Format($"closest {distance} apart"));
            }
            return string.Join(", ", parts);
        }
    }

    /// <summary>Saves where the rigs are, to put them there again or share it.</summary>
    public sealed class RigMapsVM : ODObservableObject, IDisposable
    {
        private readonly ODEliteTrackerDatabaseProvider database;
        private readonly RigStore rigs;
        private readonly SharedDataStore sharedData;
        private readonly NotificationService notifications;
        private readonly MiningViewSettings settings;
        private RigMap? import;

        public RigMapsVM(ODEliteTrackerDatabaseProvider database, RigStore rigs, SharedDataStore sharedData, NotificationService notifications, MiningViewSettings settings, Action<RigMap> openInCompass)
        {
            this.database = database;
            this.rigs = rigs;
            this.sharedData = sharedData;
            this.notifications = notifications;
            this.settings = settings;

            SaveCommand = new ODRelayCommand(_ => Save(), _ => rigs.HasRigs);
            ImportCommand = new ODRelayCommand(_ => Import(), _ => import != null);
            ShowCommand = new ODRelayCommand<RigMapVM>(x => Show(x.IsShown ? null : x));
            CopyCommand = new ODRelayCommand<RigMapVM>(x => notifications.SetClipboard(x.Map.ToCode()));
            CopySystemCommand = new ODRelayCommand<RigMapVM>(x => notifications.SetClipboard(x.Map.SystemName));
            DeleteCommand = new ODRelayCommand<RigMapVM>(Delete);
            CompassCommand = new ODRelayCommand<RigMapVM>(x => openInCompass(x.Map));
            SetLandingCommand = new ODRelayCommand(_ => rigs.SetLandingHere(), _ => rigs.IsShown);
            ClearLandingCommand = new ODRelayCommand(_ => rigs.ClearLanding(), _ => rigs.Landing != null);

            foreach (var saved in database.GetRigMaps())
            {
                if (RigMap.FromText(saved.Text) is { } map)
                    all.Add(new(saved.Id, map, rigs.UseImperialUnits) { IsShown = rigs.ShownMap?.IsSame(map) == true });
            }
            FillIn();
            Sort();
            rigs.PropertyChanged += OnRigsChanged;
        }

        private readonly List<RigMapVM> all = [];
        /// <summary>Those on this body first, then the newest.</summary>
        public ObservableCollection<RigMapVM> Maps { get; } = [];
        public bool HasMaps => all.Count > 0;

        public bool ShowHelp
        {
            get => !settings.HideRigHelp;
            set
            {
                settings.HideRigHelp = !value;
                OnPropertyChanged(nameof(ShowHelp));
            }
        }

        private string location = string.Empty;
        public string Location { get => location; set => SetProperty(ref location, value); }

        private string ore = string.Empty;
        public string Ore { get => ore; set => SetProperty(ref ore, value); }

        private string name = string.Empty;
        public string Name { get => name; set => SetProperty(ref name, value); }

        private string code = string.Empty;
        public string Code
        {
            get => code;
            set
            {
                if (!SetProperty(ref code, value))
                    return;

                import = RigMap.FromCode(value, out var isNewer);
                Message = import != null
                    ? $"{RigMapVM.GetTitle(import)}: {RigMapVM.GetDetails(import, rigs.UseImperialUnits)}"
                    : string.IsNullOrWhiteSpace(value) ? string.Empty
                    : isNewer ? Loc.Get("That code is from a newer version of Elite Tracker. Update it, then try again.")
                    : Loc.Get("That is not a whole rig map code. Copy all of it, from ODETRIGS to the semicolon.");
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private string message = string.Empty;
        public string Message { get => message; private set => SetProperty(ref message, value); }

        public ICommand SaveCommand { get; }
        public ICommand ImportCommand { get; }
        public ICommand ShowCommand { get; }
        public ICommand CopyCommand { get; }
        public ICommand CopySystemCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand CompassCommand { get; }
        public ICommand SetLandingCommand { get; }
        public ICommand ClearLandingCommand { get; }

        public string Landing => rigs.Landing is { } landing ? FormattableString.Invariant($"{landing.Latitude:0.0000}, {landing.Longitude:0.0000}") : Loc.Get("Not set");

        public void Dispose() => rigs.PropertyChanged -= OnRigsChanged;

        // The store hears from the game's files on another thread
        private void OnRigsChanged(object? sender, PropertyChangedEventArgs e) => Application.Current.Dispatcher.BeginInvoke(() =>
        {
            switch (e.PropertyName)
            {
                case nameof(RigStore.Location):
                case nameof(RigStore.Ore):
                    FillIn();
                    break;
                case nameof(RigStore.Body):
                    Sort();
                    break;
                case nameof(RigStore.Landing):
                    OnPropertyChanged(nameof(Landing));
                    CommandManager.InvalidateRequerySuggested();
                    break;
                case nameof(RigStore.IsShown):
                case nameof(RigStore.HasRigs):
                    CommandManager.InvalidateRequerySuggested();
                    break;
            }
        });

        private void FillIn()
        {
            Location = rigs.Location > 0 ? rigs.Location.ToString() : string.Empty;
            Ore = rigs.Ore;
        }

        private void Save()
        {
            if (rigs.Body is not { Length: > 0 } body || rigs.PlanetRadius <= 0 || sharedData.CurrentSystem is not { } system)
            {
                Message = Loc.Get("It is not known which system you are in yet");
                return;
            }

            var number = int.TryParse(Location, out var typed) && typed > 0 ? typed : 0;
            var here = rigs.GetRigsHere();
            Add(new(system.Name, system.Address, body, number, rigs.PlanetRadius, Ore.Trim(), Name.Trim(), here, rigs.GetLandingFor(here)));
        }

        private void Import()
        {
            if (import is not { } map)
                return;

            Code = string.Empty;
            Add(map);
        }

        private void Add(RigMap map)
        {
            // As it will be when it is read again, so that the same one is known to be
            if (RigMap.FromText(map.ToText()) is not { } saved)
                return;

            var known = all.FirstOrDefault(x => x.Map.IsSame(saved));
            if (known != null && (saved.Landing == null || saved.Landing == known.Map.Landing))
            {
                Message = Loc.Get("You already have that map");
                return;
            }

            var added = new RigMapVM(database.AddRigMap(saved.ToText()), saved, rigs.UseImperialUnits);
            all.Add(added);
            // The same rigs with another landing site, so it takes the place of the old one
            if (known != null)
            {
                if (known.IsShown)
                    Show(added);
                database.DeleteRigMap(known.Id);
                all.Remove(known);
            }
            Name = string.Empty;
            Message = Loc.Format($"Saved {RigMapVM.GetTitle(saved)}");
            Sort();
        }

        private void Show(RigMapVM? map)
        {
            foreach (var other in all)
                other.IsShown = other == map;
            rigs.ShownMap = map?.Map;
        }

        private void Delete(RigMapVM map)
        {
            if (ODDialogService.ShowWithOwner(null, Loc.Get("Delete?"), Loc.Format($"Delete the rig map for {map.Title}?"), MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                Remove(map);
        }

        internal void Remove(RigMapVM map)
        {
            if (map.IsShown)
                Show(null);
            database.DeleteRigMap(map.Id);
            all.Remove(map);
            Sort();
        }

        private void Sort()
        {
            Maps.Clear();
            foreach (var map in all.OrderByDescending(x => string.Equals(x.Map.BodyName, rigs.Body, StringComparison.OrdinalIgnoreCase)).ThenByDescending(x => x.Id))
                Maps.Add(map);
            OnPropertyChanged(nameof(HasMaps));
        }
    }
}

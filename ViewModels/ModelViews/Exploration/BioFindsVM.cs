using ODMVVM.Services.GalaxyApi;
using ODEliteTracker.Controls.Exploration;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODExobiology;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;
using System.Windows.Media;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public sealed record NearestBioFindVM(string System, string Bodies, string Variants, string Distance);

    /// <summary>Where other players have found the species shown in the codex. Nothing is asked for until the codex is on screen</summary>
    public sealed class BioFindsVM : ODObservableObject, IDisposable
    {
        private const int SystemsToShow = 10;
        /// <summary>Some have dozens</summary>
        private const int BodiesToShow = 4;
        private const string LogCategory = "Codex";

        /// <summary>For going through the list with the arrow keys</summary>
        private static readonly TimeSpan pause = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan retryAfter = TimeSpan.FromMinutes(1);

        private readonly GalaxyApiClient service;
        private readonly SharedDataStore sharedData;
        private readonly AppLogService appLog;
        private CancellationTokenSource? nearestToken;
        private CancellationTokenSource? mapToken;
        private SpeciesBase? species;
        private bool isShown;
        private bool hasLoggedProblem;

        public BioFindsVM(GalaxyApiClient service, SharedDataStore sharedData, NotificationService notifications, AppLogService appLog)
        {
            this.service = service;
            this.sharedData = sharedData;
            this.appLog = appLog;
            CopySystemCommand = new ODRelayCommand<string>(x => notifications.SetClipboard(x));
            ChoosePlaceCommand = new ODRelayCommand<Position>(x => SetPlace(x));
            ClearPlaceCommand = new ODRelayCommand(_ => SetPlace(null));
            sharedData.CurrentSystemChanged.Subscribe(OnCurrentSystemChanged);
        }

        public void Dispose()
        {
            sharedData.CurrentSystemChanged.Unsubscribe(OnCurrentSystemChanged);
            isShown = false;
            Stop(ref nearestToken);
            Stop(ref mapToken);
        }

        public ICommand CopySystemCommand { get; }
        public ICommand ChoosePlaceCommand { get; }
        public ICommand ClearPlaceCommand { get; }

        private Position? place;
        /// <summary>The finds are the nearest to a place chosen on the map, instead of to the commander</summary>
        public bool HasPlace => place is not null;
        public IReadOnlyList<RegionMapMarker> Markers { get; private set; } = [];
        private IReadOnlyList<BioFindSystem> found = [];

        public IReadOnlyList<NearestBioFindVM> Nearest { get; private set; } = [];
        public bool HasNearest => Nearest.Count > 0;
        /// <summary>Why there are none, or how many there are altogether</summary>
        public string Message { get; private set; } = string.Empty;
        /// <summary>White where it has been found</summary>
        public ImageSource? Map { get; private set; }
        public bool HasMap => Map is not null;
        /// <summary>Stays on while the next one loads, so the regions don't flash</summary>
        public bool IsMapWanted { get; private set; } = true;

        internal void SetShown(bool value)
        {
            if (isShown == value)
                return;
            isShown = value;

            if (isShown)
            {
                LoadNearest();
                if (Map is null)
                    LoadMap();
                return;
            }
            Stop(ref nearestToken);
            Stop(ref mapToken);
        }

        internal void SetSpecies(SpeciesBase value)
        {
            if (species == value)
                return;
            species = value;
            SetNearest([], string.Empty);
            SetMap(null, true);
            LoadNearest();
            LoadMap();
        }

        private void OnCurrentSystemChanged(object? sender, StarSystem? e) => LoadNearest();

        private void SetPlace(Position? value)
        {
            if (place is null && value is null)
                return;
            place = value;
            OnPropertyChanged(nameof(HasPlace));
            UpdateMarkers();
            LoadNearest();
        }

        private void UpdateMarkers()
        {
            // The nearest on top
            var markers = found.Reverse().Select(x => new RegionMapMarker(x.X, x.Z, RegionMapMarkerKind.Dot, GetDistance(x) is { Length: > 0 } distance ? $"{x.System}\n{distance}" : x.System, x.System)).ToList();

            if (place is not null)
                markers.Add(new(place.X, place.Z, RegionMapMarkerKind.Cross, Loc.Get("The place you chose")));
            if (sharedData.CurrentSystem is { Position: { } position } current)
                markers.Add(new(position.X, position.Z, RegionMapMarkerKind.Ring, Loc.Format($"You are in {current.Name}")));

            Markers = markers;
            OnPropertyChanged(nameof(Markers));
        }

        /// <summary>Always from the commander, as that is how far there is to go</summary>
        private string GetDistance(BioFindSystem system)
        {
            if (sharedData.CurrentSystem is not { Position: { } from })
                return string.Empty;
            return $"{Math.Sqrt(Math.Pow(system.X - from.X, 2) + Math.Pow(system.Y - from.Y, 2) + Math.Pow(system.Z - from.Z, 2)):N2} ly";
        }

        private void LoadNearest()
        {
            Stop(ref nearestToken);
            if (isShown && species is not null)
                _ = LoadNearestAsync(species, (nearestToken = new()).Token);
        }

        private void LoadMap()
        {
            Stop(ref mapToken);
            if (isShown && species is not null)
                _ = LoadMapAsync(species, (mapToken = new()).Token);
        }

        private async Task LoadNearestAsync(SpeciesBase wanted, CancellationToken token)
        {
            UpdateMarkers();

            if ((place ?? sharedData.CurrentSystem?.Position) is not { } from)
            {
                SetNearest([], Loc.Get("Your location isn't known yet"));
                return;
            }

            await LoadAsync(async () =>
            {
                if (Nearest.Count == 0)
                    SetNearest([], Loc.Get("Loading"));

                var reply = await service.GetNearestFindsAsync(wanted.SpeciesCodex, from.X, from.Y, from.Z, SystemsToShow, token);

                if (token.IsCancellationRequested)
                    return;
                if (reply is null || reply.Nearest.Count == 0)
                    SetNearest([], Loc.Get("Nobody has reported it yet"));
                else
                    SetNearest(reply.Nearest, Loc.Format($"Finds: {reply.Finds:N0}, Systems: {reply.Systems:N0}"));
            },
            () => SetNearest([], Loc.Get("The server with the finds can't be reached")), token);
        }

        private Task LoadMapAsync(SpeciesBase wanted, CancellationToken token) => LoadAsync(async () =>
        {
            var image = await Task.Run(async () => await service.GetFindsMapAsync(wanted.SpeciesCodex, token) is { Squares.Count: > 0 } map ? BioFindsImage.Create(map) : null, token);

            if (token.IsCancellationRequested == false)
                SetMap(image, image is not null);
        },
        () => SetMap(null, false), token);

        /// <summary>Goes on trying until it works or something else is wanted</summary>
        private async Task LoadAsync(Func<Task> load, Action failed, CancellationToken token)
        {
            try
            {
                await Task.Delay(pause, token);

                while (true)
                {
                    try
                    {
                        await load();
                        return;
                    }
                    // It throws the same for taking too long as for being cancelled
                    catch (Exception ex) when (token.IsCancellationRequested == false)
                    {
                        if (hasLoggedProblem == false)
                            appLog.Warn(LogCategory, $"The finds could not be loaded: {ex.Message}");
                        hasLoggedProblem = true;
                        failed();
                    }
                    await Task.Delay(retryAfter, token);
                }
            }
            catch (OperationCanceledException) { }
        }

        private NearestBioFindVM GetRow(SpeciesBase species, BioFindSystem system)
        {
            // Spaces that don't break, so a line never ends in the middle of a name
            var bodies = system.Finds.Select(x => x.Body?.Replace(' ', '\u00A0')).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToList();
            var colours = system.Finds.Select(x => x.Colour).OfType<string>().Distinct()
                                      .Select(x => species.Variants.FirstOrDefault(v => GalaxyApiClient.GetColour(species.SpeciesCodex, v.Codex) == x))
                                      .OfType<Variant>()
                                      .Where(x => x.Colour != VariantColours.Unknown)
                                      .Select(x => x.Colour.ToString())
                                      .Distinct()
                                      .Order();

            return new(system.System,
                       string.Join(", ", bodies.Take(BodiesToShow)) + (bodies.Count > BodiesToShow ? $" +{bodies.Count - BodiesToShow}" : string.Empty),
                       string.Join(", ", colours),
                       GetDistance(system));
        }

        private void SetNearest(IReadOnlyList<BioFindSystem> systems, string message)
        {
            found = systems;
            Nearest = species is null ? [] : [.. systems.Select(x => GetRow(species, x))];
            Message = message;
            OnPropertyChanged(nameof(Nearest));
            OnPropertyChanged(nameof(HasNearest));
            OnPropertyChanged(nameof(Message));
            UpdateMarkers();
        }

        private void SetMap(ImageSource? map, bool isWanted)
        {
            Map = map;
            IsMapWanted = isWanted;
            OnPropertyChanged(nameof(Map));
            OnPropertyChanged(nameof(HasMap));
            OnPropertyChanged(nameof(IsMapWanted));
        }

        private static void Stop(ref CancellationTokenSource? source)
        {
            source?.Cancel();
            source?.Dispose();
            source = null;
        }
    }
}

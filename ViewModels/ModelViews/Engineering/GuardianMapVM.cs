using ODEliteTracker.Localisation;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Media;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <param name="IsNeeded">It has something the commander is after.</param>
    public sealed record GuardianMarkerVM(GuardianMarker Marker, string Name, double X, double Y, bool IsNeeded);

    /// <summary>The key to a kind of marker, which also shows or hides them.</summary>
    public sealed class GuardianMarkerKeyVM(GuardianMarker marker, HashSet<GuardianMarker> hidden, Action changed) : ODObservableObject
    {
        public GuardianMarker Marker => marker;
        public string Name => GuardianMapVM.GetName(marker);

        public bool IsShown
        {
            get => !hidden.Contains(marker);
            set
            {
                if (value ? hidden.Remove(marker) : hidden.Add(marker))
                {
                    OnPropertyChanged();
                    changed();
                }
            }
        }
    }

    /// <summary>A plan of a Guardian structure.</summary>
    public sealed class GuardianMapVM : ODObservableObject
    {
        private readonly GuardianMap map;
        private readonly HashSet<GuardianMarker> hidden;
        private readonly HashSet<GuardianMarker> needed;

        /// <param name="hidden">Changed by the key.</param>
        /// <param name="isSameSite">Whether the map was made at this site, and not at another with the same layout.</param>
        public GuardianMapVM(GuardianMap map, HashSet<GuardianMarker> hidden, HashSet<GuardianMarker> needed, bool isSameSite)
        {
            this.map = map;
            this.hidden = hidden;
            this.needed = needed;
            Buildings = Create(map.Buildings);
            Outlines = Create(map.Outlines);
            Note = isSameSite ? Loc.Get("The buildings are only drawn roughly, to find your way by.")
                : Loc.Format($"This was made at another {map.Layout} site. The layout is the same, but some of what is marked may be missing here.");
            Keys = [.. Enum.GetValues<GuardianMarker>().Select(x => new GuardianMarkerKeyVM(x, hidden, () => OnPropertyChanged(nameof(Markers))))];
        }

        public static double Width => GuardianMaps.Width;
        public static double Height => GuardianMaps.Height;

        public Geometry Buildings { get; }
        public Geometry Outlines { get; }
        public double PodiumX => map.Podium.X;
        public double PodiumY => map.Podium.Y;
        public string Note { get; }
        public IReadOnlyList<GuardianMarkerKeyVM> Keys { get; }
        public IReadOnlyList<GuardianMarkerVM> Markers =>
            [.. map.Places.Where(x => !hidden.Contains(x.Marker)).Select(x => new GuardianMarkerVM(x.Marker, GetName(x.Marker), x.X, x.Y, needed.Contains(x.Marker)))];

        public static string GetName(GuardianMarker marker) => marker switch
        {
            GuardianMarker.Pylon => Loc.Get("Pylon"),
            GuardianMarker.Relic => Loc.Get("Ancient relic"),
            GuardianMarker.Obelisk => Loc.Get("Obelisk with data"),
            GuardianMarker.PowerCell => Loc.Get("Power cell"),
            GuardianMarker.PowerConduit => Loc.Get("Power conduit"),
            _ => Loc.Get("Technology component")
        };

        private static Geometry Create(string path)
        {
            var geometry = path.Length == 0 ? Geometry.Empty : Geometry.Parse(path);

            if (geometry.CanFreeze)
                geometry.Freeze();

            return geometry;
        }
    }
}

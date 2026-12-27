using ODEliteTracker.Localisation;
using ODMVVM.SystemMap;
using System.Windows.Media.Media3D;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    /// <summary>A quick order to visit the bodies worth going to, from where the user is.</summary>
    /// <param name="Bodies">In that order, with any that can't be placed at the end.</param>
    /// <param name="Stops">For the orrery: where it starts, then each body.</param>
    /// <param name="Total">The distance and time of it all.</param>
    public sealed record MapRoute(IReadOnlyList<MapWorthwhileBody> Bodies, IReadOnlyList<int> Stops, string Total)
    {
        /// <param name="start">Null for the main star.</param>
        public static MapRoute Create(IReadOnlyList<MapWorthwhileBody> bodies, SystemOrbits orbits, int? start, string systemName, DateTime time)
        {
            var places = bodies.Where(x => orbits.Find(x.Id) is not null).ToList();
            var unknown = bodies.Where(x => orbits.Find(x.Id) is null).Select(x => x with { From = Loc.Get("Not in the route, as its orbit is not fully known") }).ToList();
            var from = (start is { } id ? orbits.Find(id) : null) ?? orbits.FindMainStar();

            if (from is null || places.Count == 0)
                return new([.. places, .. unknown], [], string.Empty);

            var positions = places.ConvertAll(x => orbits.Find(x.Id)!.GetPosition(time));
            var origin = from.GetPosition(time);
            var order = RoutePlanner.GetOrder(places.Count, (a, b) => GetSeconds(GetPosition(a), positions[b], a >= 0 || !from.Body.IsStar));

            var ret = new List<MapWorthwhileBody>();
            var previous = -1;
            var previousName = from.Body.Name.Length > 0 ? from.Body.Name : systemName;
            double totalLs = 0, totalSeconds = 0;

            foreach (var index in order)
            {
                var place = places[index];
                if (place.Id == from.Body.Id)
                {
                    ret.Add(place with { Stop = $"{ret.Count + 1}.", From = Loc.Get("Your last known position") });
                }
                else
                {
                    var ls = GetLs(GetPosition(previous), positions[index]);
                    var seconds = GetSeconds(GetPosition(previous), positions[index], previous >= 0 || !from.Body.IsStar);
                    totalLs += ls;
                    totalSeconds += seconds;
                    ret.Add(place with { Stop = $"{ret.Count + 1}.", From = Loc.Format($"From {previousName}"), Leg = Describe(ls, seconds) });
                }
                previous = index;
                previousName = place.Name;
            }

            var stops = ret.Select(x => x.Id).ToList();
            if (stops[0] != from.Body.Id)
                stops.Insert(0, from.Body.Id);
            return new([.. ret, .. unknown], stops, totalLs > 0 ? Loc.Format($"Total: {Describe(totalLs, totalSeconds)}") : string.Empty);

            Vector3D GetPosition(int place) => place < 0 ? origin : positions[place];
        }

        private static string Describe(double ls, double seconds) => $"{SupercruiseTime.FormatDistance(ls)}, {SupercruiseTime.Format(seconds)}";

        private static double GetLs(Vector3D from, Vector3D to) => (to - from).Length / SupercruiseTime.MetresPerLs;

        private static double GetSeconds(Vector3D from, Vector3D to, bool fromPlanet) => from == to ? 0 : SupercruiseTime.GetSeconds(GetLs(from, to), fromPlanet);
    }
}

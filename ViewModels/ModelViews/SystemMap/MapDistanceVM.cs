using ODEliteTracker.Localisation;
using ODMVVM.SystemMap;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    /// <summary>A body to measure to. The first in the list has no id, for not measuring.</summary>
    public sealed record MapBodyChoice(int? Id, string Name);

    /// <summary>How far apart two bodies are, now and at their closest and furthest.</summary>
    public sealed class MapDistanceVM(BodyOrbit first, BodyOrbit second) : ODObservableObject
    {
        private const double MetresPerLs = 299_792_458;

        private BodyDistance? distance;
        private DateTime calculatedFor;
        private MapDetail? nextClosest;
        private MapDetail? nextFurthest;

        public BodyOrbit First { get; } = first;
        public BodyOrbit Second { get; } = second;

        private IReadOnlyList<MapDetail> details = [];
        public IReadOnlyList<MapDetail> Details { get => details; private set => SetProperty(ref details, value); }

        /// <summary>False once the next pass has gone by, or the time has been put back.</summary>
        public bool IsCurrent(DateTime time)
        {
            return distance is not null && time >= calculatedFor && time <= (distance.NextClosest?.Time ?? time) && time <= (distance.NextFurthest?.Time ?? time);
        }

        /// <summary>Can take a tenth of a second, so keep it off the UI thread.</summary>
        public BodyDistance Calculate(DateTime time) => BodyDistance.Calculate(First, Second, time);

        public void SetDistance(BodyDistance value, DateTime time)
        {
            distance = value;
            calculatedFor = time;
            Update(time);
        }

        public void Update(DateTime time)
        {
            var now = BodyDistance.GetDistance(First, Second, time);
            var ret = new List<MapDetail> { new(Loc.Get("Now"), Format(now)) };

            if (distance is not null)
            {
                ret.Add(new(Loc.Get("Closest possible"), Format(distance.Closest)));
                ret.Add(new(Loc.Get("Furthest possible"), Format(distance.Furthest)));
                nextClosest = GetNext(Loc.Get("Next closest"), distance.NextClosest, nextClosest);
                nextFurthest = GetNext(Loc.Get("Next furthest"), distance.NextFurthest, nextFurthest);
                if (nextClosest is not null)
                    ret.Add(nextClosest);
                if (nextFurthest is not null)
                    ret.Add(nextFurthest);
            }

            ret.Add(new(Loc.Format($"{GetName(Second)} from {GetName(First)}"), FormatSize(Second, now)));
            ret.Add(new(Loc.Format($"{GetName(First)} from {GetName(Second)}"), FormatSize(First, now)));
            Details = ret;

            // One that has gone by stays as it was until the next is worked out, or everything below would jump up and back down
            MapDetail? GetNext(string label, DistanceAtTime? next, MapDetail? shown)
            {
                if (next is not { } known)
                    return null;
                if (known.Time < time && shown is not null)
                    return shown;

                var wait = known.Time > time ? known.Time - time : TimeSpan.Zero;
                return new(label, Format(known.Metres)) { Note = $"{OrreryTimeVM.FormatDate(known.Time)} ({FormatWait(wait)})" };
            }
        }

        private static string GetName(BodyOrbit orbit) => orbit.Body.Name.Length > 0 ? orbit.Body.Name : Loc.Get("Star");

        private static string Format(double metres)
        {
            var ls = metres / MetresPerLs;
            return ls switch
            {
                >= 1000 => $"{ls:N0} ls",
                >= 0.1 => $"{ls:N2} ls",
                _ => $"{metres / 1000:N0} km",
            };
        }

        private static string FormatWait(TimeSpan wait)
        {
            return wait.TotalDays switch
            {
                >= 730 => Loc.Format($"in {wait.TotalDays / 365.25:N0} years"),
                >= 2 => Loc.Format($"in {wait.TotalDays:N0} days"),
                _ => wait.TotalHours >= 2 ? Loc.Format($"in {wait.TotalHours:N0} hours") : Loc.Format($"in {wait.TotalMinutes:N0} minutes"),
            };
        }

        /// <summary>How big one looks in the sky of the other. The Moon from Earth is half a degree.</summary>
        private static string FormatSize(BodyOrbit orbit, double metres)
        {
            var radius = orbit.Body.RadiusKm * 1000;
            var size = metres <= radius ? 180 : 2 * Math.Asin(radius / metres) * 180 / Math.PI;
            return size >= 0.01 ? Loc.Format($"{size:N2}° wide") : Loc.Get("A point of light");
        }
    }
}

using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;

namespace ODEliteTracker.ViewModels.ModelViews.Shared
{
    public sealed class SystemInRouteVM(StarSystem routeSystem, SystemInRouteVM? previous)
    {
        private readonly StarSystem routeSystem = routeSystem;
        private readonly SystemInRouteVM? previous = previous;

        public ulong Address = routeSystem.Address;

        public string StarClass => routeSystem.StarType.ToString();
        public string Name => routeSystem.Name;
        internal SystemPositionVM StarPos { get; } = new(routeSystem.Position);
        public string Distance => previous == null ? string.Empty : $"{previous.StarPos.DistanceFrom(StarPos):N2} ly";

    }
}

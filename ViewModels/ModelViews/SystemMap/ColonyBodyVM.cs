using ODEliteTracker.Localisation;
using ODMVVM.Colonisation;
using ODMVVM.SystemMap;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    /// <summary>The selected body, as somewhere to build.</summary>
    public sealed class ColonyBodyVM
    {
        public ColonyBodyVM(MapBody body, string name, string type, ColonySystem system, ColonySlotUse used, bool isClosed)
        {
            Name = name;
            Type = type;
            CanBuildOnSurface = body.Landable || body.SurfaceSlots > 0;
            Orbital = body.OrbitalSlots is { } slots ? Loc.Format($"{used.Orbital} of {slots} used") : Loc.Format($"{used.Orbital} used");
            OrbitalNote = body.OrbitalSlots is null ? Loc.Get("How many there are can't be worked out. Count the circles in the game's colonisation map.") : string.Empty;
            Surface = Loc.Format($"{used.Surface} of {body.SurfaceSlots} used");
            SurfaceNote = body.KnownSurfaceSlots is null ? Loc.Get("Estimated") : Loc.Format($"Set by you, estimated {ConstructionSlots.GetSurfaceSlots(body)}");
            if (isClosed)
                (Orbital, OrbitalNote, Surface, SurfaceNote) = (Loc.Get("None"), string.Empty, Loc.Get("None"), string.Empty);
            Economies = [.. system.GetBodyEconomies(body.Id).Select(x =>
            {
                var modifiers = system.GetModifiers(body.Id, x);
                return new MapDetail(ColonyEconomyVM.GetName(x), modifiers.Count == 0 ? Loc.Get("No change") : string.Join("\n", modifiers.Select(y => $"{y.Value * 100:+0;-0}% {y.Reason}")));
            })];
        }

        public string Name { get; }
        public string Type { get; }
        public bool CanBuildOnSurface { get; }
        public string Orbital { get; }
        public string OrbitalNote { get; }
        public string Surface { get; }
        public string SurfaceNote { get; }
        /// <summary>What a colony port takes from it, and what the body does to each.</summary>
        public IReadOnlyList<MapDetail> Economies { get; }
    }
}

using ODEliteTracker.ViewModels.ModelViews.Galaxy;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    /// <summary>
    /// A row in the route list, for either a system or one of its valuable bodies
    /// </summary>
    public sealed class RouteRowVM(StarSystemVM owner, SystemBodyVM? body)
    {
        /// <summary>The system this row belongs to, for the menu.</summary>
        public StarSystemVM Owner { get; } = owner;
        /// <summary>Null on a body's row.</summary>
        public StarSystemVM? System => Body is null ? Owner : null;
        /// <summary>Null on a system's row.</summary>
        public SystemBodyVM? Body { get; } = body;
        public bool IsBody => Body is not null;
    }
}

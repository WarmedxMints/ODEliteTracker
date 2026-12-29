using ODEliteTracker.Localisation;
using ODMVVM.SystemMap;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    /// <summary>A time when two bodies pass through each other, and how long until then.</summary>
    public sealed class MapCollisionVM : ODObservableObject
    {
        public MapCollisionVM(BodyCollision collision, string systemName, bool canShow, DateTime now)
        {
            CanShow = canShow;
            Collision = collision;
            Bodies = Loc.Format($"{GetName(collision.First, systemName)} and {GetName(collision.Second, systemName)}");

            var start = collision.Start.ToLocalTime();
            When = collision.End?.ToLocalTime() is { } end
                ? Loc.Format($"{FormatTime(start)} to {(end.Date == start.Date ? $"{end:HH:mm}" : FormatTime(end))}, your time")
                : Loc.Format($"From {FormatTime(start)}, your time");
            Closest = Loc.Format($"Closest at {FormatTime(collision.Closest.ToLocalTime())}, with their centres {collision.DistanceKm:N0} km apart");
            GameTime = Loc.Format($"Game time: {collision.Closest:HH:mm}, {OrreryTimeVM.FormatDate(collision.Closest)}");
            Update(now);
        }

        public BodyCollision Collision { get; }
        /// <summary>False if the orrery can't place them, as the orbit of something they go round isn't known.</summary>
        public bool CanShow { get; }
        /// <summary>Such as "1 a and 1 d".</summary>
        public string Bodies { get; }
        /// <summary>On the user's own clock, as they have to be there for it.</summary>
        public string When { get; }
        public string Closest { get; }
        public string GameTime { get; }

        private string wait = string.Empty;
        /// <summary>Such as "in 1 d 4 h".</summary>
        public string Wait { get => wait; private set => SetProperty(ref wait, value); }

        private bool isNow;
        public bool IsNow { get => isNow; private set => SetProperty(ref isNow, value); }

        public bool IsOver(DateTime now) => Collision.End <= now;

        public void Update(DateTime now)
        {
            IsNow = Collision.IsAt(now);
            Wait = !IsNow ? Loc.Format($"in {FormatWait(Collision.Start - now)}")
                : Collision.End is { } end ? Loc.Format($"Now, for another {FormatWait(end - now)}")
                : Loc.Get("Now");
        }

        /// <summary>Whether another is for the same time. Looking for them again can be a second or two out.</summary>
        public bool IsSame(BodyCollision other) => Collision.First.Id == other.First.Id && Collision.Second.Id == other.Second.Id
            && (Collision.Start - other.Start).Duration() < TimeSpan.FromMinutes(1);

        private static string GetName(MapBody body, string systemName) => body.Name.Length > 0 ? body.Name : systemName;

        private static string FormatTime(DateTime time) => $"{time:ddd d MMM yyyy HH:mm}";

        private static string FormatWait(TimeSpan wait) => wait.TotalMinutes switch
        {
            >= 1440 => Loc.Format($"{wait.Days} d {wait.Hours} h"),
            >= 60 => Loc.Format($"{wait.Hours} h {wait.Minutes} min"),
            _ => Loc.Format($"{Math.Max((int)Math.Ceiling(wait.TotalMinutes), 1)} min"),
        };
    }
}

using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>An engineer or shop to visit, and what to get done there.</summary>
    public sealed class WishlistStopVM
    {
        private WishlistStopVM(int number, string name, string place, IReadOnlyList<string> work)
        {
            Number = number;
            Name = name;
            Place = place;
            Work = work;
        }

        /// <param name="isFirst">Whether this is where the journey starts.</param>
        /// <param name="showJumps">False if the ship's jump range isn't known.</param>
        public static WishlistStopVM Create<T>(int number, bool isFirst, EngineerStop<T> stop, IReadOnlyList<string> work, bool showJumps, Action<string> copy)
        {
            var isHere = isFirst && stop.Distance < 0.01;

            return new(number, stop.Engineer.Name, $"{stop.Engineer.System.Name} / {stop.Engineer.Base}", work)
            {
                IsHere = isHere,
                Travel = isHere ? Loc.Get("You are here") : GetTravel(stop.Distance, showJumps ? stop.Jumps : null),
                CopyCommand = new ODRelayCommand(_ => copy(stop.Engineer.System.Name))
            };
        }

        /// <summary>For upgrades, which most large stations can do.</summary>
        public static WishlistStopVM CreateShop(int number, IReadOnlyList<string> work) => new(number, Loc.Get("Pioneer Supplies"), Loc.Get("at a station on the way"), work);

        public int Number { get; }
        public string Name { get; }
        public string Place { get; }
        public string Travel { get; private init; } = string.Empty;
        /// <summary>The commander is in this engineer's system.</summary>
        public bool IsHere { get; private init; }
        public IReadOnlyList<string> Work { get; }
        /// <summary>Null if there is no set system.</summary>
        public ICommand? CopyCommand { get; private init; }

        /// <param name="jumps">Null if not known.</param>
        public static string GetTravel(double distance, int? jumps) =>
            jumps == null ? $"{distance:N1} ly" : $"{distance:N1} ly, {Loc.Count(jumps.Value, $"{jumps} jump", $"{jumps} jumps")}";
    }
}

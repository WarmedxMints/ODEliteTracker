using ODEliteTracker.Models.Engineering;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>An engineer to visit, and what to get done there.</summary>
    public sealed class WishlistStopVM
    {
        /// <param name="showJumps">False if the ship's jump range isn't known.</param>
        public WishlistStopVM(int number, EngineerStop<WishlistWork> stop, bool showJumps, Action<string> copy)
        {
            Number = number;
            Name = stop.Engineer.Name;
            Place = $"{stop.Engineer.System.Name} / {stop.Engineer.Base}";
            IsHere = number == 1 && stop.Distance < 0.01;
            Travel = IsHere ? "You are here" : GetTravel(stop.Distance, showJumps ? stop.Jumps : null);
            Work = [.. stop.Items.Select(WishlistItemVM.GetDescription)];
            CopyCommand = new ODRelayCommand(_ => copy(stop.Engineer.System.Name));
        }

        public int Number { get; }
        public string Name { get; }
        public string Place { get; }
        public string Travel { get; }
        /// <summary>The commander is in this engineer's system.</summary>
        public bool IsHere { get; }
        public IReadOnlyList<string> Work { get; }
        public ICommand CopyCommand { get; }

        /// <param name="jumps">Null if not known.</param>
        public static string GetTravel(double distance, int? jumps) =>
            jumps == null ? $"{distance:N1} ly" : $"{distance:N1} ly, {jumps} {(jumps == 1 ? "jump" : "jumps")}";
    }
}

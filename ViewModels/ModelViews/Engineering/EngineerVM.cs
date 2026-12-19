using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Models.Galaxy;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>A kind of module that an engineer works on, up to a grade.</summary>
    public sealed record EngineerModuleVM(int Grade, string Name);

    public sealed record EngineerSectionVM(string Name, IReadOnlyList<EngineerModuleVM> Modules);

    /// <summary>A ship engineer, what they do and how far the commander has got with them.</summary>
    public sealed class EngineerVM : ODObservableObject
    {
        private readonly Engineer engineer;

        public EngineerVM(Engineer engineer, Action<string> copy)
        {
            this.engineer = engineer;
            Sections = [.. engineer.Offers.SelectMany(x => x.Modules, (offer, module) => (Module: module, Grade: offer.MaxGrade))
                                          .GroupBy(x => EngineeringModuleHelper.GetCategory(x.Module))
                                          .OrderBy(x => x.Key)
                                          .Select(x => new EngineerSectionVM(GetSectionName(x.Key),
                                              [.. x.Select(y => new EngineerModuleVM(y.Grade, EngineeringModuleHelper.GetName(y.Module)))
                                                   .OrderByDescending(y => y.Grade)
                                                   .ThenBy(y => y.Name, StringComparer.CurrentCulture)]))];
            CopyCommand = new ODRelayCommand(_ => copy(engineer.System.Name));
        }

        public string Name => engineer.Name;
        public string Place => $"{engineer.System.Name} / {engineer.Base}";
        public IReadOnlyList<EngineerSectionVM> Sections { get; }
        public ICommand CopyCommand { get; }

        private bool isUnlocked;
        public bool IsUnlocked
        {
            get => isUnlocked;
            private set => SetProperty(ref isUnlocked, value);
        }

        private string status = string.Empty;
        public string Status
        {
            get => status;
            private set => SetProperty(ref status, value);
        }

        private double progress;
        /// <summary>The rank, with any progress towards the next as a fraction.</summary>
        public double Progress
        {
            get => progress;
            private set => SetProperty(ref progress, value);
        }

        private string distance = string.Empty;
        /// <summary>Empty if the commander's system isn't known.</summary>
        public string Distance
        {
            get => distance;
            private set => SetProperty(ref distance, value);
        }

        private bool isHere;
        /// <summary>The commander is in this engineer's system.</summary>
        public bool IsHere
        {
            get => isHere;
            private set => SetProperty(ref isHere, value);
        }

        /// <param name="standing">Null if the game hasn't listed them.</param>
        /// <param name="position">Null if not known.</param>
        public void Update(EngineerStanding? standing, Position? position)
        {
            IsUnlocked = standing?.IsUnlocked == true;

            var towardsNext = IsUnlocked && standing!.Rank < EngineeringRecipes.MaxEngineerRank ? Math.Clamp(standing.RankProgress, 0, 100) : 0;
            Progress = IsUnlocked ? standing!.Rank + towardsNext / 100d : 0;

            Status = standing switch
            {
                null or { Progress: EngineerProgress.Unknown } => "Not found yet",
                { IsUnlocked: true } when towardsNext > 0 => $"Rank {standing.Rank}, {towardsNext}%",
                { IsUnlocked: true } => $"Rank {standing.Rank}",
                _ => standing.Progress.ToString()
            };

            var away = position == null ? (double?)null : engineer.System.DistanceFrom(position.X, position.Y, position.Z);
            IsHere = away < 0.01;
            Distance = IsHere ? "You are here" : away == null ? string.Empty : $"{away:N1} ly";
        }

        private static string GetSectionName(EngineeringCategory category) => category switch
        {
            EngineeringCategory.UtilityMounts => "Utility Mounts",
            EngineeringCategory.CoreInternals => "Core Internals",
            EngineeringCategory.OptionalInternals => "Optional Internals",
            _ => category.ToString()
        };
    }
}

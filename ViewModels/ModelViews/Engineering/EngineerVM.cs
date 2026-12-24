using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Models.Galaxy;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>A kind of module that an engineer works on, up to a grade. On foot engineers don't have grades.</summary>
    public sealed record EngineerModuleVM(int? Grade, string Name);

    public sealed record EngineerSectionVM(string Name, IReadOnlyList<EngineerModuleVM> Modules);

    /// <summary>An engineer, what they do and how far the commander has got with them.</summary>
    public sealed class EngineerVM : ODObservableObject
    {
        private readonly Engineer engineer;
        private readonly FootEngineer? footEngineer;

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

        public EngineerVM(FootEngineer footEngineer, Action<string> copy)
        {
            this.footEngineer = footEngineer;
            engineer = footEngineer.Engineer;
            //Some are a different recipe for each kind of weapon, but an engineer who does one does them all
            Sections = [.. FootEngineering.Modifications.Where(x => footEngineer.Modifications.Contains(x.FDEVName))
                                          .GroupBy(x => x.Type)
                                          .OrderBy(x => x.Key)
                                          .Select(x => new EngineerSectionVM(x.Key == FootGearType.Suit ? Loc.Get("Suits") : Loc.Get("Weapons"),
                                              [.. x.Select(y => y.Name).Distinct().Order(StringComparer.CurrentCulture).Select(y => new EngineerModuleVM(null, y))]))];
            CopyCommand = new ODRelayCommand(_ => copy(engineer.System.Name));
        }

        public string Name => engineer.Name;
        /// <summary>On foot engineers are only locked or unlocked.</summary>
        public bool HasRanks => footEngineer == null;
        public string Place => $"{engineer.System.Name} / {engineer.Base}";
        public IReadOnlyList<EngineerSectionVM> Sections { get; }
        public ICommand CopyCommand { get; }

        private bool isUnlocked;
        public bool IsUnlocked
        {
            get => isUnlocked;
            private set => SetProperty(ref isUnlocked, value);
        }

        private IReadOnlyList<string> steps = [];
        /// <summary>What is left to do to unlock an on foot engineer.</summary>
        public IReadOnlyList<string> Steps
        {
            get => steps;
            private set
            {
                if (steps.SequenceEqual(value))
                    return;

                steps = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSteps));
            }
        }
        public bool HasSteps => Steps.Count > 0;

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
                null or { Progress: EngineerProgress.Unknown } => Loc.Get("Not found yet"),
                { IsUnlocked: true } when towardsNext > 0 => Loc.Format($"Rank {standing.Rank}, {towardsNext}%"),
                { IsUnlocked: true } => HasRanks ? Loc.Format($"Rank {standing.Rank}") : Loc.Get("Unlocked"),
                _ => standing.Progress.ToString()
            };

            if (footEngineer != null)
                Steps = GetSteps(footEngineer, standing?.Progress ?? EngineerProgress.Unknown);

            var away = position == null ? (double?)null : engineer.System.DistanceFrom(position.X, position.Y, position.Z);
            IsHere = away < 0.01;
            Distance = IsHere ? Loc.Get("You are here") : away == null ? string.Empty : $"{away:N1} ly";
        }

        private static List<string> GetSteps(FootEngineer engineer, EngineerProgress progress)
        {
            if (progress == EngineerProgress.Unlocked)
                return [];

            var steps = new List<string>();

            if (progress == EngineerProgress.Unknown && engineer.Learn != null)
                steps.Add(Loc.Get(engineer.Learn));

            if (progress is EngineerProgress.Unknown or EngineerProgress.Known or EngineerProgress.Barred)
                steps.Add(Loc.Get(engineer.Invitation));

            steps.Add(Loc.Get(engineer.Unlock ?? "Visit them"));
            return steps;
        }

        private static string GetSectionName(EngineeringCategory category) => category switch
        {
            EngineeringCategory.UtilityMounts => Loc.Get("Utility Mounts"),
            EngineeringCategory.CoreInternals => Loc.Get("Core Internals"),
            EngineeringCategory.OptionalInternals => Loc.Get("Optional Internals"),
            _ => category.ToString()
        };
    }
}

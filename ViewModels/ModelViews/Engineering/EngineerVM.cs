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

    /// <summary>Something to do to get to know an engineer.</summary>
    public sealed record EngineerStepVM(string Text, bool IsDone);

    /// <summary>An engineer, what they do and how far the commander has got with them.</summary>
    public sealed class EngineerVM : ODObservableObject
    {
        private readonly Engineer engineer;
        private readonly FootEngineer? footEngineer;
        private readonly EngineerSteps? shipSteps;

        public EngineerVM(Engineer engineer, Action<string> copy)
        {
            this.engineer = engineer;
            shipSteps = EngineeringRecipes.GetSteps(engineer.Name);
            var best = engineer.Offers.Max(x => x.MaxGrade);
            Specialities = string.Join(", ", engineer.Offers.Where(x => x.MaxGrade == best).SelectMany(x => x.Modules).Select(EngineeringModuleHelper.GetName).Order(StringComparer.CurrentCulture));
            MercModifications = [.. EngineeringSearch.Options.Where(x => x.Blueprint?.Grades.Any(y => y.MercCoins > 0 && y.Grade <= engineer.MaxGradeFor(x.Module)) == true)
                                                             .Select(x => $"{x.ModuleName}: {x.Blueprint!.Name}")
                                                             .Distinct()
                                                             .Order(StringComparer.CurrentCulture)];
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
            Specialities = string.Join(", ", Sections.SelectMany(x => x.Modules).Select(x => x.Name));
            MercModifications = [];
            CopyCommand = new ODRelayCommand(_ => copy(engineer.System.Name));
        }

        public string Name => engineer.Name;
        /// <summary>On foot engineers are only locked or unlocked.</summary>
        public bool HasRanks => footEngineer == null;
        /// <summary>The modules they do the highest grade for, or everything an on foot engineer does.</summary>
        public string Specialities { get; }
        /// <summary>Those which cost merc coins.</summary>
        public IReadOnlyList<string> MercModifications { get; }
        public bool HasMercModifications => MercModifications.Count > 0;
        public Engineer Engineer => engineer;
        public SystemPermit Permit => shipSteps?.Permit ?? SystemPermit.None;
        public string Place => $"{engineer.System.Name} / {engineer.Base}";
        public IReadOnlyList<EngineerSectionVM> Sections { get; }
        public ICommand CopyCommand { get; }

        private bool isUnlocked;
        public bool IsUnlocked
        {
            get => isUnlocked;
            private set => SetProperty(ref isUnlocked, value);
        }

        private IReadOnlyList<EngineerStepVM> steps = [];
        /// <summary>Everything it takes to unlock them, done or not.</summary>
        public IReadOnlyList<EngineerStepVM> Steps
        {
            get => steps;
            private set
            {
                if (steps.SequenceEqual(value))
                    return;

                steps = value;
                OnPropertyChanged();
            }
        }

        private string? raiseRank;
        /// <summary>Null unless they are unlocked and have a higher rank to get.</summary>
        public string? RaiseRank
        {
            get => raiseRank;
            private set => SetProperty(ref raiseRank, value);
        }

        /// <summary>In light years. Null if the commander's system isn't known.</summary>
        public double? Away { get; private set; }

        /// <summary>For sorting. The rank goes first, then how far a locked one has got.</summary>
        public double Standing { get; private set; }

        public bool Matches(string search) =>
            Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || Place.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || Sections.Any(x => x.Modules.Any(y => y.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)));

        private string? permitNote;
        /// <summary>Null if the system doesn't need a permit, or the commander has it.</summary>
        public string? PermitNote
        {
            get => permitNote;
            private set => SetProperty(ref permitNote, value);
        }

        private bool isPermitMissing;
        /// <summary>The commander is sure not to have the permit, rather than it not being known.</summary>
        public bool IsPermitMissing
        {
            get => isPermitMissing;
            private set => SetProperty(ref isPermitMissing, value);
        }

        private string status = string.Empty;
        public string Status
        {
            get => status;
            private set => SetProperty(ref status, value);
        }

        private int? rank;
        /// <summary>Null if they are locked, or don't have ranks.</summary>
        public int? Rank
        {
            get => rank;
            private set => SetProperty(ref rank, value);
        }

        private string towardsNextRank = string.Empty;
        /// <summary>Such as "65%". Empty if there isn't any.</summary>
        public string TowardsNextRank
        {
            get => towardsNextRank;
            private set => SetProperty(ref towardsNextRank, value);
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
        /// <param name="hasPermit">Null if not known.</param>
        public void Update(EngineerStanding? standing, Position? position, bool? hasPermit)
        {
            IsUnlocked = standing?.IsUnlocked == true;
            IsPermitMissing = Permit != SystemPermit.None && !IsUnlocked && hasPermit == false;
            PermitNote = IsUnlocked || hasPermit == true ? null : Permit switch
            {
                SystemPermit.None => null,
                SystemPermit.Elite => Loc.Get("Permit needed: Elite in any rank"),
                SystemPermit.PettyOfficer => Loc.Get("Permit needed: Federation rank Petty Officer"),
                SystemPermit.Squire => Loc.Get("Permit needed: Empire rank Squire"),
                _ => Loc.Get("Permit needed")
            };

            var towardsNext = IsUnlocked && standing!.Rank < EngineeringRecipes.MaxEngineerRank ? Math.Clamp(standing.RankProgress, 0, 100) : 0;
            Progress = IsUnlocked ? standing!.Rank + towardsNext / 100d : 0;

            Rank = IsUnlocked && HasRanks ? standing!.Rank : null;
            TowardsNextRank = Rank != null && towardsNext > 0 ? $"{towardsNext}%" : string.Empty;

            Status = standing switch
            {
                null or { Progress: EngineerProgress.Unknown } => Loc.Get("Not found yet"),
                { IsUnlocked: true } when towardsNext > 0 => Loc.Format($"Rank {standing.Rank}, {towardsNext}%"),
                { IsUnlocked: true } => HasRanks ? Loc.Format($"Rank {standing.Rank}") : Loc.Get("Unlocked"),
                _ => standing.Progress.ToString()
            };

            var reached = standing?.Progress ?? EngineerProgress.Unknown;
            Steps = GetSteps(reached);
            RaiseRank = Rank < EngineeringRecipes.MaxEngineerRank ? shipSteps?.RaiseRank : null;
            Standing = IsUnlocked ? 10 + Progress : (int)reached;

            var away = position == null ? (double?)null : engineer.System.DistanceFrom(position.X, position.Y, position.Z);
            Away = away;
            IsHere = away < 0.01;
            Distance = IsHere ? Loc.Get("You are here") : away == null ? string.Empty : $"{away:N1} ly";
        }

        private List<EngineerStepVM> GetSteps(EngineerProgress reached)
        {
            var learn = shipSteps?.Learn ?? (footEngineer?.Learn is { } footLearn ? Loc.Get(footLearn) : null);
            var invitation = shipSteps?.Invitation ?? (footEngineer == null ? null : Loc.Get(footEngineer.Invitation));
            var unlock = shipSteps?.Unlock ?? Loc.Get(footEngineer?.Unlock ?? "Visit them");

            return
            [
                learn == null ? new(Loc.Get("Known to everyone"), true) : new(learn, reached >= EngineerProgress.Barred),
                .. invitation == null ? [] : new[] { new EngineerStepVM(invitation, reached >= EngineerProgress.Invited) },
                new(unlock, reached == EngineerProgress.Unlocked)
            ];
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

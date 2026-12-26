using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation.Planner;
using ODMVVM.Colonisation;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    public sealed record ColonyStatusChoice(ColonyBuildStatus Status, string Name);

    /// <summary>One row of the build order, which can be changed.</summary>
    /// <param name="changed">Called after the user changes something, as that can affect the whole plan.</param>
    public sealed class ColonyBuildVM(ColonyPlanBuild build, Action changed) : ODObservableObject
    {
        public static IReadOnlyList<ColonyStatusChoice> StatusChoices =>
        [
            new(ColonyBuildStatus.Planned, Loc.Get("Planned")),
            new(ColonyBuildStatus.Building, Loc.Get("Being built")),
            new(ColonyBuildStatus.Built, Loc.Get("Built")),
        ];

        public ColonyPlanBuild Build { get; } = build;

        #region Shown
        public int Number { get; private set; }
        public bool IsPrimary { get; private set; }
        public string TypeName => Asset.Name;
        public string Description => Name.Length > 0 ? $"{Name}, {TypeName}" : TypeName;
        public string BodyName { get; private set; } = string.Empty;
        public string StatusName => Status.Name;
        public string Cost { get; private set; } = string.Empty;
        public string Gain { get; private set; } = string.Empty;
        public ColonyPointType CostType { get; private set; }
        public ColonyPointType GainType { get; private set; }
        /// <summary>Points left once it is built.</summary>
        public int Tier2Left { get; private set; }
        public int Tier3Left { get; private set; }
        public string Issues { get; private set; } = string.Empty;
        public bool HasIssues => Issues.Length > 0;
        public bool HasProblem { get; private set; }
        public bool IsPlanned => Build.Status == ColonyBuildStatus.Planned;
        public bool IsGuess => Build.IsGuess;
        #endregion

        public static string UnknownLocation => Loc.Get("Unknown location");

        #region Changed by the user
        public string Name
        {
            get => Build.Name;
            set
            {
                if (Build.Name == value)
                    return;
                Build.Name = value;
                changed();
            }
        }

        public ColonyAssetInfo Asset
        {
            get => ColonyAssetCatalogue.Find(Build.Build, Build.Type)!;
            set
            {
                // Null while the list is being filled
                if (value is null || value == Asset)
                    return;
                Build.Build = value.Build;
                Build.Type = value.Name;
                Build.IsGuess = false;
                changed();
            }
        }

        public static IReadOnlyList<ColonyKindChoice> KindChoices => ColonyPlannerViewModel.Kinds;

        /// <summary>The journals can be wrong about any of it, so it can be changed to anything.</summary>
        public ColonyKindChoice Kind
        {
            get => ColonyPlannerViewModel.Kinds.First(x => x.Kind == Asset.Asset.Kind);
            set
            {
                if (value is null || value.Kind == Asset.Asset.Kind)
                    return;
                Asset = ColonyAssetCatalogue.All.First(x => x.Asset.Kind == value.Kind);
            }
        }

        public IReadOnlyList<ColonyAssetInfo> AssetChoices => [.. ColonyAssetCatalogue.All.Where(x => x.Asset.Kind == Asset.Asset.Kind)];

        public ColonyStatusChoice Status
        {
            get => StatusChoices.First(x => x.Status == Build.Status);
            set
            {
                if (value is null || value.Status == Build.Status)
                    return;
                Build.Status = value.Status;
                changed();
            }
        }

        public IReadOnlyList<MapBodyChoice> BodyChoices { get; private set; } = [];

        public MapBodyChoice? Body
        {
            get => BodyChoices.FirstOrDefault(x => x.Id == Build.BodyId) ?? BodyChoices.FirstOrDefault();
            set
            {
                if (value is null || value.Id == Build.BodyId)
                    return;
                Build.BodyId = value.Id;
                changed();
            }
        }
        #endregion

        public void ConfirmType()
        {
            Build.IsGuess = false;
            changed();
        }

        public void Update(int number, ColonyStep step, IReadOnlyList<MapBodyChoice> bodies)
        {
            Number = number;
            IsPrimary = step.IsPrimary;
            // One that hasn't been scanned still has to be there, or it would look like it has no body
            BodyChoices = Build.BodyId is { } id && !bodies.Any(x => x.Id == id) ? [.. bodies, new(id, Build.BodyName ?? Loc.Format($"Body {id}"))] : bodies;
            BodyName = (Build.BodyId is null ? null : Body?.Name) ?? UnknownLocation;
            var asset = step.Build.Asset;
            Cost = step.Cost == 0 ? string.Empty : $"{step.Cost}x";
            CostType = step.Cost == 0 ? ColonyPointType.None : asset.CostType;
            Gain = asset.Gain == 0 ? string.Empty : $"{asset.Gain}x";
            GainType = asset.Gain == 0 ? ColonyPointType.None : asset.GainType;
            Tier2Left = step.Tier2;
            Tier3Left = step.Tier3;
            Issues = string.Join("\n", step.Issues.Select(x => x.Text));
            HasProblem = step.HasProblem;
            // Everything, as one change can affect any of it
            OnPropertyChanged(string.Empty);
        }
    }
}

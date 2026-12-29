using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    public sealed record GuardianFilterVM(GuardianSiteFilter Filter, string Name)
    {
        public override string ToString() => Name;
    }

    /// <summary>A site in the list. Made again whenever the list is.</summary>
    /// <param name="distance">Null if it isn't known where the commander is.</param>
    public sealed class GuardianSiteVM(GuardianSite site, double? distance, string? recommended, Action<string> copy)
    {
        public GuardianSite Site => site;
        public double? Away => distance;
        public string Name => $"{site.System} {site.Body}";
        public string Distance => distance is { } away ? $"{away:N1} ly" : string.Empty;
        /// <summary>Why to go to this one. Null for the others.</summary>
        public string? Recommended => recommended;
        public bool IsRecommended => recommended != null;

        public string Layout
        {
            get
            {
                var layout = site.Kind switch
                {
                    GuardianSiteKind.Beacon => Loc.Get("Guardian beacon"),
                    GuardianSiteKind.Ruins => Loc.Format($"Ruins, {site.Layout} layout"),
                    _ => Loc.Format($"Structure, {site.Layout} layout")
                };

                return site.Count > 1 ? $"{layout}, {Loc.Format($"{site.Count} on this body")}" : layout;
            }
        }

        public ICommand CopyCommand { get; } = new ODRelayCommand(_ => copy(site.System));
    }

    public sealed record GuardianStepVM(int Number, string Text);

    /// <summary>Where to get the parts for Guardian technology, and what to do there.</summary>
    public sealed class GuardianSitesVM : ODObservableObject
    {
        //Nobody goes further down the list than this, and it is made again on every jump
        private const int maxSites = 60;
        private const string guideLink = "https://wiki.antixenoinitiative.com/en/guardianunlocks";

        private static readonly Dictionary<GuardianMarker, string> markerMaterials = new()
        {
            { GuardianMarker.PowerCell, "guardian_powercell" },
            { GuardianMarker.PowerConduit, "guardian_powerconduit" },
            { GuardianMarker.TechComponent, "guardian_techcomponent" }
        };

        private readonly Func<EngineeringViewSettings> settings;
        private readonly Action<string> copy;
        private Position? position;
        private IReadOnlyDictionary<string, int> needed = new Dictionary<string, int>();
        private Func<string, int> owned = _ => 0;

        public GuardianSitesVM(Func<EngineeringViewSettings> settings, Action<string> copy)
        {
            this.settings = settings;
            this.copy = copy;
            GuideCommand = new ODRelayCommand(_ => ODMVVM.Helpers.OperatingSystem.OpenUrl(guideLink));
        }

        public ICommand GuideCommand { get; }

        public IReadOnlyList<GuardianFilterVM> Filters { get; } =
        [
            new(GuardianSiteFilter.ModuleBlueprints, Loc.Get("Module blueprints")),
            new(GuardianSiteFilter.WeaponBlueprints, Loc.Get("Weapon blueprints")),
            new(GuardianSiteFilter.VesselBlueprints, Loc.Get("Vessel blueprints, for fighters")),
            new(GuardianSiteFilter.AncientKeys, Loc.Get("Ancient keys")),
            new(GuardianSiteFilter.Parts, Loc.Get("Power cells, conduits and components")),
            new(GuardianSiteFilter.PatternData, Loc.Get("Obelisk data"))
        ];

        private GuardianSiteFilter Filter => settings().GuardianSiteFilter;

        public GuardianFilterVM SelectedFilter
        {
            get => Filters.FirstOrDefault(x => x.Filter == Filter) ?? Filters[0];
            set
            {
                if (value != null && value.Filter != Filter)
                    Show(value.Filter);
            }
        }

        public void Show(GuardianSiteFilter filter)
        {
            settings().GuardianSiteFilter = filter;
            selected = null;
            OnPropertyChanged(nameof(SelectedFilter));
            UpdateItems();
        }

        /// <summary>What to look for to get something.</summary>
        public static GuardianSiteFilter GetFilter(BrokerItem item)
        {
            var parts = item.Materials.Select(x => x.FDEVName).ToHashSet();
            return parts.Contains("guardian_moduleblueprint") ? GuardianSiteFilter.ModuleBlueprints
                : parts.Contains("guardian_vesselblueprint") ? GuardianSiteFilter.VesselBlueprints
                : GuardianSiteFilter.WeaponBlueprints;
        }

        /// <summary>The recommended one, then the rest with the nearest first.</summary>
        public IReadOnlyList<GuardianSiteVM> Items { get; private set; } = [];

        private GuardianSiteVM? selected;
        public GuardianSiteVM? Selected
        {
            get => selected;
            set
            {
                //The list clears it when its items change
                if (value == null || value == selected)
                    return;

                selected = value;
                OnPropertyChanged();
                UpdateDetails();
            }
        }

        public IReadOnlyList<GuardianStepVM> Steps { get; private set; } = [];
        /// <summary>Null if there isn't one for this layout.</summary>
        public GuardianMapVM? Map { get; private set; }
        /// <summary>The nearest place for the ancient key that the selected site needs. Null if it doesn't.</summary>
        public GuardianSiteVM? Beacon { get; private set; }
        /// <summary>The Guardian parts that the wishlists still need.</summary>
        public IReadOnlyList<BrokerCostVM> Needs { get; private set; } = [];
        public bool HasNeeds => Needs.Count > 0;

        /// <param name="needed">For all of the wishlists, by journal name.</param>
        public void Update(IReadOnlyDictionary<string, int> needed, Func<string, int> owned, Position? position)
        {
            var needs = needed.Where(x => x.Value > 0 && IsGuardian(x.Key)).Select(x => BrokerCostVM.Create(new MaterialCost(x.Key, x.Value), owned)).OrderBy(x => x.IsReady).ThenBy(x => x.Name, StringComparer.CurrentCulture).ToList();
            var isMoved = position == null || this.position == null || position.DistanceFrom(this.position) > 0;
            var isChanged = needs.Count != Needs.Count || needs.Zip(Needs).Any(x => (x.First.Name, x.First.Owned, x.First.Needed) != (x.Second.Name, x.Second.Owned, x.Second.Needed));

            this.needed = needed;
            this.owned = owned;
            this.position = position;

            if (isChanged)
            {
                Needs = needs;
                OnPropertyChanged(nameof(Needs));
                OnPropertyChanged(nameof(HasNeeds));
            }

            if (isMoved || Items.Count == 0)
                UpdateItems();
            else if (isChanged)
                UpdateDetails();
        }

        private static bool IsGuardian(string name) => name.StartsWith("guardian", StringComparison.OrdinalIgnoreCase) || name.StartsWith("ancient", StringComparison.OrdinalIgnoreCase);

        private void UpdateItems()
        {
            var recommended = GetRecommended();
            var found = GuardianSites.All.Where(x => x != recommended?.Site && IsWanted(x)).Select(x => Create(x)).OrderBy(x => x.Away ?? 0).Take(maxSites);
            Items = [.. recommended is { } best ? [Create(best.Site, best.Reason)] : Array.Empty<GuardianSiteVM>(), .. found];

            //The one that is open stays open
            selected = Items.FirstOrDefault(x => x.Site == selected?.Site) ?? Items.FirstOrDefault();
            OnPropertyChanged(nameof(Items));
            OnPropertyChanged(nameof(Selected));
            UpdateDetails();
        }

        private GuardianSiteVM Create(GuardianSite site, string? recommended = null) =>
            new(site, position == null ? null : site.DistanceFrom(position.X, position.Y, position.Z), recommended, copy);

        private bool IsWanted(GuardianSite site) => Filter switch
        {
            GuardianSiteFilter.ModuleBlueprints => site.Blueprint == GuardianBlueprint.Module,
            GuardianSiteFilter.WeaponBlueprints => site.Blueprint == GuardianBlueprint.Weapon,
            GuardianSiteFilter.VesselBlueprints => site.Blueprint == GuardianBlueprint.Vessel,
            GuardianSiteFilter.AncientKeys => site.Kind == GuardianSiteKind.Beacon,
            GuardianSiteFilter.Parts => site.Kind == GuardianSiteKind.Structure,
            _ => site.Kind == GuardianSiteKind.Ruins
        };

        private (GuardianSite Site, string Reason)? GetRecommended() => Filter switch
        {
            GuardianSiteFilter.ModuleBlueprints when GuardianSites.ForModuleBlueprints is { } site => (site, Loc.Get("Recommended")),
            GuardianSiteFilter.WeaponBlueprints when GuardianSites.ForWeaponBlueprints is { } site => (site, Loc.Get("Recommended")),
            GuardianSiteFilter.Parts when GuardianSites.ForTechComponents is { } site => (site, Loc.Get("Recommended, has 8 places for technology components")),
            GuardianSiteFilter.PatternData when GuardianSites.ForPatternData is { } site => (site, Loc.Get("Recommended, has 4 active obelisks together")),
            _ => null
        };

        private void UpdateDetails()
        {
            Steps = [.. GetSteps().Select((x, i) => new GuardianStepVM(i + 1, x))];
            Beacon = selected?.Site.NeedsKey == true && position != null && GuardianSites.GetNearest(x => x.Kind == GuardianSiteKind.Beacon, position.X, position.Y, position.Z) is { } beacon ? Create(beacon) : null;
            Map = selected != null && GuardianMaps.Find(selected.Site.Layout) is { } map
                ? new(map, settings().HiddenGuardianMarkers, GetNeededMarkers(), selected.Site == GuardianSites.GetRecommended(selected.Site.Blueprint)) : null;

            OnPropertyChanged(nameof(Steps));
            OnPropertyChanged(nameof(Beacon));
            OnPropertyChanged(nameof(Map));
        }

        private bool IsShort(string material) => needed.GetValueOrDefault(material) > owned(material);

        private HashSet<GuardianMarker> GetNeededMarkers()
        {
            var markers = markerMaterials.Where(x => IsShort(x.Value)).Select(x => x.Key).ToHashSet();

            if (Filter is GuardianSiteFilter.ModuleBlueprints or GuardianSiteFilter.WeaponBlueprints)
                markers.UnionWith([GuardianMarker.Pylon, GuardianMarker.Relic]);

            if (needed.Keys.Any(x => x.StartsWith("ancient", StringComparison.OrdinalIgnoreCase) && IsShort(x)))
                markers.Add(GuardianMarker.Obelisk);

            return markers;
        }

        private IEnumerable<string> GetSteps()
        {
            var restart = Loc.Get("For more, drive away from the site, log out to the main menu and back in, and start again.");

            switch (Filter)
            {
                case GuardianSiteFilter.AncientKeys:
                    yield return Loc.Get("Fly to the beacon. It is in space, close to the planet.");
                    yield return Loc.Get("Shoot the energy pylons on it, and collect the ancient key that it lets go. It takes up cargo space.");
                    if (selected?.Site.LeadsTo is { Length: > 0 } structure)
                        yield return Loc.Format($"This beacon also points to the structure on {structure}.");
                    break;
                case GuardianSiteFilter.Parts:
                    yield return Loc.Get("Drive in with an SRV. Point defence on your ship shoots down the missiles that Sentinels fire.");
                    yield return Loc.Get("Shoot the panels for power cells, power conduits and technology components, and scoop up what they drop.");
                    yield return Loc.Get("Destroy the Sentinels for weapon parts and wreckage components.");
                    yield return restart;
                    break;
                case GuardianSiteFilter.PatternData:
                    yield return Loc.Get("Drive in with an SRV, and scan the active obelisks with its data link scanner. Those are the ones that glow.");
                    yield return Loc.Get("Which data you get is random, so it can take a few goes to get the one you need. Structures have some active obelisks as well.");
                    yield return restart;
                    break;
                default:
                    var isVessel = Filter == GuardianSiteFilter.VesselBlueprints;
                    if (isVessel)
                        yield return Loc.Get("Get an ancient key from a Guardian beacon first, and take it with you in your SRV.");
                    yield return Loc.Get("Drive in with an SRV. Point defence on your ship shoots down the missiles that Sentinels fire.");
                    yield return Loc.Get("Go to the podium to start, then shoot the orb on every pylon before the time runs out.");
                    yield return isVessel ? Loc.Get("Drop the ancient key on the podium. These sites don't take a relic.") : Loc.Get("Pick up an ancient relic from the site, and drop it on the podium.");
                    yield return Loc.Get("Scan the large orb that appears with the data link scanner, which gives you one blueprint.");
                    yield return restart;
                    break;
            }
        }
    }
}

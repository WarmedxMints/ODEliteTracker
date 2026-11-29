using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Extensions;
using ODEliteTracker.Models;
using ODEliteTracker.Models.CustomClasses;
using ODEliteTracker.Models.EventArgs;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Stores;
using ODMVVM.Extensions;
using ODMVVM.Helpers;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Galaxy
{
    public sealed class StarSystemVM : ODObservableObject
    {
        private readonly SettingsStore settings;
        //The compass bookmarks use this
        private readonly bool justPlanets;
        internal StarSystem StarSystem { get; private set; }

        public StarSystemVM(StarSystem system, SettingsStore settings, bool justPlanets = true)
        {
            this.StarSystem = system;
            this.settings = settings;
            this.justPlanets = justPlanets;
            var bodies = this.justPlanets ?
                system.Bodies.Where(body => body.Value is not null && body.Value.IsPlanet).OrderBy(x => x.Value.BodyNameLocal).Select(x => new SystemBodyVM(x.Value, this, settings)) :
                system.Bodies.Where(body => body.Value is not null).Select(x => new SystemBodyVM(x.Value, this, settings, true));

            Bodies = [.. bodies];

            if (justPlanets)
                return;

            BuildTreeView();
        }

        public StarType StarType => StarSystem.StarType;
        public string StarClass => StarType == StarType.Unknown ? "?" : StarType.ToString();
        public string Name => StarSystem.Name;
        public ulong Address => StarSystem.Address;
        public SystemPositionVM Position => new(StarSystem.Position);
        public string Region => StarSystem.Region.Name;
        public string? ControllingPower => StarSystem.ControllingPower;
        public string PowerState => StarSystem.PowerState.GetEnumDescription();
        public string? ControllingFaction => StarSystem.ControllingPower;
        public string? SystemAllegiance => StarSystem.SystemAllegiance;
        public string? Security => StarSystem.Security;
        public int ScannedExoCount => Bodies.Sum(x => x.ScannedExoCount);
        public ODObservableCollection<SystemBodyVM> Bodies { get; }
        public ODObservableCollection<TreeViewBodyVM> TreeViewBodies { get; } = [];

        private void BuildTreeView()
        {
            var ret = new List<TreeViewBodyVM>();

            var bodies = Bodies.Where(x => !x.IsNonBody).OrderBy(x => x.BodyID).ToList();

            foreach (var body in bodies)
            {
                var newTvBody = new TreeViewBodyVM(body);
                if (body.Parents is null || !body.Parents.Any(x => x.Type != ParentType.Null))
                {
                    ret.Add(newTvBody);
                    continue;
                }

                var parentfound = false;
                foreach (var tvBody in ret)
                {
                    var found = tvBody.FindParent(newTvBody);

                    if (found != null)
                    {
                        newTvBody.Parent = found;
                        found.Children.AddItem(newTvBody);
                        parentfound = true;
                        break;
                    }
                }
                if (!parentfound)
                    ret.Add(newTvBody);
            }

            TreeViewBodies.AddRange(ret);

            foreach (var body in TreeViewBodies)
            {
                CheckForOrphans();
            }
        }

        private void AddToTreeView(SystemBodyVM body)
        {
            if (body.IsNonBody)
                return;

            TreeViewBodyVM newTvBody = new(body);

            if (body.Parents is null || !body.Parents.Any(x => x.Type != ParentType.Null))
            {
                TreeViewBodies.AddItem(newTvBody);
                return;
            }

            foreach (var tvBody in TreeViewBodies)
            {
                var found = tvBody.FindParent(newTvBody);

                if (found != null)
                {
                    newTvBody.Parent = found;
                    found.Children.AddItem(newTvBody);
                    CheckForOrphans();
                    return;
                }
            }

            TreeViewBodies.AddItem(newTvBody);
            CheckForOrphans();
        }

        internal void CheckForOrphans()
        {
            var orphans = TreeViewBodies.Where(x => x.HasNonNullParents()).ToList();
            var notorphans = TreeViewBodies.Where(x => !orphans.Contains(x)).ToList();
            if (orphans.Count == 0)
                return;

            foreach (var tvBody in orphans)
            {
                foreach(var body in notorphans)
                {
                    var found = body.FindParent(tvBody);
                    if (found != null)
                    {
                        found.Children.AddItem(tvBody);
                        TreeViewBodies.Remove(tvBody);
                    }
                }
            }
        }
        public bool HasValuableBodies => Bodies.Any(x => x.Valuable);
        public string? EdsmUrl { get; internal set; }
        public int DiscoveredBodiesCount => StarSystem.DiscoveredBodyCount;
        public int KnownBodiesCount => StarSystem.KnownBodyCount;
        public bool VisitedByCommander => StarSystem.SystemVisits > 0;
        public bool KnownToApi => StarSystem.KnownToApi;
        public int PercentageScanned
        {
            get
            {
                if (DiscoveredBodiesCount == 0)
                    return 0;
                if (StarSystem.AllBodiesFound)
                {
                    return 100;
                }

                int scannedCount = Bodies.Count(x => x.IsNonBody == false && x.ScanState >= ScanState.Fss);

                if (scannedCount <= 0)
                {
                    return 0;
                }

                int percent = (int)Math.Round((double)(100 * scannedCount) / DiscoveredBodiesCount);

                return percent < 0 ? 0 : percent;
            }
        }
        public string ApiPercentageKnown
        {
            get
            {
                if (KnownBodiesCount == 0 || StarSystem.ApiBodyCount == 0)
                    return string.Empty;


                var percent = Math.Round((double)(100 * KnownBodiesCount) / StarSystem.ApiBodyCount);

                return $"{Math.Max(0, percent):N0}%";
            }
        }
        public ulong EstimatedValue => Bodies.Sum(x => x.Value);
        public string EsimatedValueString
        {
            get
            {
                if (EstimatedValue > 0)
                    return $"{EstimatedValue:N0}";
                return "?";
            }
        }
        private double jumpDistanceRemaining;
        public double JumpDistanceRemaining
        {
            get => jumpDistanceRemaining;
            set
            {
                jumpDistanceRemaining = value;
                OnPropertyChanged(nameof(JumpDistanceRemaining));
                OnPropertyChanged(nameof(JumpDistanceRemainingString));
            }
        }
        public string JumpDistanceRemainingString => $"{jumpDistanceRemaining:N0} ly";
        private double jumpDistanceToSystem;
        public double JumpDistanceToSystem
        {
            get => jumpDistanceToSystem;
            set
            {
                jumpDistanceToSystem = value;
                OnPropertyChanged(nameof(JumpDistanceToSystem));
                OnPropertyChanged(nameof(JumpDistanceToSystemString));
            }
        }
        public string JumpDistanceToSystemString => $"{jumpDistanceToSystem:N2} ly";

        public int UnsoldBodyCount =>  Bodies.Count(x => !x.IsNonBody && x.CommanderValue > 0);
        public int SoldBodyCount =>  Bodies.Count(x => !x.IsNonBody && x.DataState >= DataState.SoldFSS);
        public int LostBodyCount =>  Bodies.Count(x => !x.IsNonBody && x.DataState == DataState.Lost);

        internal void UpdateSystem(SystemUpdatedEventArgs e)
        {
            switch (e.EventType)
            {
                //ApiUpdate
                case JournalTypeEnum.Unknown:
                case JournalTypeEnum.FSSDiscoveryScan:
                case JournalTypeEnum.FSSAllBodiesFound:
                    OnPropertyChanged(nameof(KnownBodiesCount));
                    OnPropertyChanged(nameof(DiscoveredBodiesCount));
                    OnPropertyChanged(nameof(KnownToApi));
                    OnPropertyChanged(nameof(PercentageScanned));
                    OnPropertyChanged(nameof(ApiPercentageKnown));
                    break;
            }

        }

        internal SystemBodyVM? UpdateBodies()
        {
            SystemBodyVM? ret = null;
            var bodies = justPlanets ?
                StarSystem.Bodies.Where(body => body.Value.IsPlanet) :
                StarSystem.Bodies;

            var bodiesUpdated = true;
            lock (bodies)
            {
                foreach (var body in bodies)
                {
                    var known = AddBody(body.Value);

                    if (known.bodiesUpdated)
                        bodiesUpdated = true;
                }
            }
            if (bodiesUpdated)
            {
                OnPropertyChanged(nameof(EsimatedValueString));
                OnPropertyChanged(nameof(GreenSystem));
                OnPropertyChanged(nameof(HasValuableBodies));
                OnPropertyChanged(nameof(PercentageScanned));
                OnPropertyChanged(nameof(ApiPercentageKnown));
                OnPropertyChanged(nameof(TreeViewBodies));
                OnPropertyChanged(nameof(StarClass));
                OnPropertyChanged(nameof(StarType));
                OnPropertyChanged(nameof(ScannedExoCount));
                Bodies.RaiseCollectionChanged();
                TreeViewBodies.RaiseCollectionChanged();
                CheckForOrphans();
            }
            return ret;
        }

        internal (bool changeBody, SystemBodyVM? body) UpdateBody(BodyUpdatedEventArgs e)
        {
            var body = Bodies.FirstOrDefault(x => x.BodyID == e.Body.BodyId);

            if (body == null)
            {
                var ret = AddBody(e.Body);
                return (ret.bodyAdded, ret.body);
            }

            body.Update(e);
            if (body.IsStar)
                TreeViewBodies.RaiseCollectionChanged();
            if (e.EventType == JournalTypeEnum.Scan)
                CheckForOrphans();

            OnPropertyChanged(nameof(PercentageScanned));
            OnPropertyChanged(nameof(ScannedExoCount));
            OnPropertyChanged(nameof(EsimatedValueString));
            return (true, body);
        }

        internal (bool bodiesUpdated, bool bodyAdded, SystemBodyVM body) AddBody(SystemBody body)
        {
            var known = Bodies.FirstOrDefault(x => x.BodyID == body.BodyId);

            if (known != null)
            {
                known.UpdateStatus();
                if (known.IsStar)
                {
                    //Raise a collection changed so the icon updates
                    TreeViewBodies.RaiseCollectionChanged();
                }
                if (!justPlanets)
                    CheckForOrphans();
                OnPropertyChanged(nameof(PercentageScanned));
                OnPropertyChanged(nameof(EsimatedValueString));
                return (true, false, known);
            }
            var ret = new SystemBodyVM(body, this, settings, true);
            Bodies.AddItem(ret);
            if (!justPlanets)
                AddToTreeView(ret);
            OnPropertyChanged(nameof(PercentageScanned));
            OnPropertyChanged(nameof(EsimatedValueString));
            return (false, true, ret);
        }
        #region Jumponium 
        public Jumponium GreenSystem => CheckSystemMaterials();
        public string JumponiumToolTip
        {
            get
            {
                return GreenSystem switch
                {
                    Jumponium.Basic => "Jumponium - This system contains the materials required for a basic synth",
                    Jumponium.Standard => "Jumponium - This system contains the materials required for a standard synth",
                    Jumponium.Premium => "Jumponium - This system contains the materials required for a premium synth",
                    _ => "Jumponium - This system does not contain the materials required for a synth"
                };
            }
        }

        public bool UpdatedFromAPI { get; internal set; }
        public ulong CommanderCartoValue => StarSystem.GetCommanderCartoValue(settings.ExplorationViewSettings.IgnoredCartoDate);
        public long UnsoldExoValue => StarSystem.GetCommanderExoValue(settings.ExoViewSettings.IgnoredExoDate);

        public bool HasUnsoldExo => StarSystem.HasUnsoldExo(settings.ExoViewSettings.IgnoredExoDate);

        private static readonly PlanetMaterial BasicJumponium = PlanetMaterial.carbon | PlanetMaterial.vanadium | PlanetMaterial.germanium;
        private static readonly PlanetMaterial StandardJumponium = BasicJumponium | PlanetMaterial.cadmium | PlanetMaterial.niobium;
        private static readonly PlanetMaterial PremiumJumponium = StandardJumponium | PlanetMaterial.yttrium | PlanetMaterial.polonium;

        private Jumponium CheckSystemMaterials()
        {
            PlanetMaterial mats = PlanetMaterial.None;

            foreach (var body in Bodies)
            {
                if (body.LandableBool == false || body.Materials is null || body.Materials.Count <= 0)
                    continue;
                foreach (var material in body.Materials)
                {
                    mats |= material.Name;
                }
            }

            if (ContainsAllShipMaterials(mats, PremiumJumponium))
            {
                return Jumponium.Premium;
            }

            if (ContainsAllShipMaterials(mats, StandardJumponium))
            {
                return Jumponium.Standard;
            }

            if (ContainsAllShipMaterials(mats, BasicJumponium))
            {
                return Jumponium.Standard;
            }

            return Jumponium.None;
        }

        private static bool ContainsAllShipMaterials(PlanetMaterial a, PlanetMaterial b)
        {
            return (a & b) == b;
        }

        internal TreeViewBodyVM? FindTreeBody(SystemBodyVM e)
        {
            foreach (var body in TreeViewBodies)
            {
                TreeViewBodyVM? found = body.FindBody(e);
                if (found != null)
                    return found;
            }

            return null;
        }

        internal void RefreshBios()
        {
            foreach(var body in Bodies)
            {
                body.RefreshBios();
            }
            OnPropertyChanged(nameof(ScannedExoCount));
        }
        #endregion
    }
}

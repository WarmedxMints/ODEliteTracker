using ODEliteTracker.Localisation;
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
using System.Collections.ObjectModel;
using System.Windows;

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
        }

        public StarType StarType => StarSystem.StarType;
        public string StarClass => StarType == StarType.Unknown ? "?" : StarType.ToString();
        public string Name => StarSystem.Name;
        public ulong Address => StarSystem.Address;
        public SystemPositionVM Position => new(StarSystem.Position);
        public string Region => StarSystem.Region.Name;
        public string? ControllingPower => StarSystem.ControllingPower;
        public string PowerState => StarSystem.PowerState.GetText();
        public string? ControllingFaction => StarSystem.ControllingPower;
        public string? SystemAllegiance => StarSystem.SystemAllegiance;
        public string? Security => StarSystem.Security;
        public int ScannedExoCount => Bodies.Sum(x => x.ScannedExoCount);
        public ODObservableCollection<SystemBodyVM> Bodies { get; }

        private ObservableCollection<TreeViewBodyVM>? treeViewBodies;
        public ObservableCollection<TreeViewBodyVM> TreeViewBodies
        {
            get
            {
                if (treeViewBodies is null)
                {
                    treeViewBodies = [];
                    UpdateTree();
                }
                return treeViewBodies;
            }
        }

        /// <summary>
        /// Moves, adds and removes only the rows that need it, so the ones on screen stay as they are
        /// </summary>
        private void UpdateTree()
        {
            //Built the first time it's shown
            if (treeViewBodies is not { } rows)
                return;

            if (!Application.Current.Dispatcher.CheckAccess())
            {
                Application.Current.Dispatcher.Invoke(UpdateTree);
                return;
            }

            var wanted = SystemTreeBuilder.Build(Bodies);

            rows.MatchTo(wanted, x => (x.Body, x.Stars), x => (x.Body, x.Stars), x => new TreeViewBodyVM(x.Body, x.Stars));

            for (var i = 0; i < wanted.Count; i++)
                rows[i].Depth = wanted[i].Depth;
        }

        public bool HasValuableBodies => Bodies.Any(x => x.Valuable);
        /// <summary>For when the options for what is worth mapping change.</summary>
        internal void UpdateWorthMapping()
        {
            foreach (var body in Bodies.ToList())
                body.UpdateWorthMapping();
            OnPropertyChanged(nameof(HasValuableBodies));
        }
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

        public int UnsoldBodyCount => Bodies.Count(x => !x.IsNonBody && x.CommanderValue > 0);
        public int SoldBodyCount => Bodies.Count(x => !x.IsNonBody && x.DataState >= DataState.SoldFSS);
        public int LostBodyCount => Bodies.Count(x => !x.IsNonBody && x.DataState == DataState.Lost);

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

            foreach (var body in bodies)
                AddBody(body.Value, false);
            UpdateTree();

            OnPropertyChanged(nameof(EsimatedValueString));
            OnPropertyChanged(nameof(GreenSystem));
            OnPropertyChanged(nameof(HasValuableBodies));
            OnPropertyChanged(nameof(PercentageScanned));
            OnPropertyChanged(nameof(ApiPercentageKnown));
            OnPropertyChanged(nameof(StarClass));
            OnPropertyChanged(nameof(StarType));
            OnPropertyChanged(nameof(ScannedExoCount));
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
            if (e.EventType == JournalTypeEnum.Scan)
                UpdateTree();

            OnPropertyChanged(string.Empty);
            return (true, body);
        }

        internal (bool bodiesUpdated, bool bodyAdded, SystemBodyVM body) AddBody(SystemBody body, bool updateTree = true)
        {
            var known = Bodies.FirstOrDefault(x => x.BodyID == body.BodyId);

            if (known != null)
            {
                known.UpdateStatus();
                if (updateTree)
                    UpdateTree();
                OnPropertyChanged(nameof(PercentageScanned));
                OnPropertyChanged(nameof(EsimatedValueString));
                return (true, false, known);
            }
            var ret = new SystemBodyVM(body, this, settings, true);
            Bodies.AddItem(ret);
            if (updateTree)
                UpdateTree();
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
                    Jumponium.Basic => Loc.Get("Jumponium - This system contains the materials required for a basic synth"),
                    Jumponium.Standard => Loc.Get("Jumponium - This system contains the materials required for a standard synth"),
                    Jumponium.Premium => Loc.Get("Jumponium - This system contains the materials required for a premium synth"),
                    _ => Loc.Get("Jumponium - This system does not contain the materials required for a synth")
                };
            }
        }

        public bool UpdatedFromAPI { get; internal set; }
        public ulong CommanderCartoValue => StarSystem.GetCommanderCartoValue(settings.ExplorationViewSettings.IgnoredCartoDate);
        public long UnsoldExoValue => StarSystem.GetCommanderExoValue(settings.ExoViewSettings.IgnoredExoDate);
        public long UnsoldExoBonus => StarSystem.GetCommanderExoBonus(settings.ExoViewSettings.IgnoredExoDate);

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

        internal TreeViewBodyVM? FindTreeBody(SystemBodyVM e) => TreeViewBodies.FirstOrDefault(x => x.Body?.BodyID == e.BodyID);

        internal void RefreshBios()
        {
            foreach (var body in Bodies)
            {
                body.RefreshBios();
            }
            OnPropertyChanged(nameof(ScannedExoCount));
        }
        #endregion
    }
}
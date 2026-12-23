using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models.Spansh;

namespace ODEliteTracker.Models.Galaxy
{
    public class SystemBodyBase
    {
        public SystemBodyBase(StarSystem owner, ScanEvent.ScanEventArgs e)
        {
            Owner = owner;
            BodyName = e.BodyName;
            BodyId = e.BodyID;
            SemiMajorAxis = e.SemiMajorAxis;
            Eccentricity = e.Eccentricity;
            OrbitalInclination = e.OrbitalInclination;
            Periapsis = e.Periapsis;
            OrbitalPeriod = e.OrbitalPeriod;
            AscendingNode = e.AscendingNode;
            MeanAnomaly = e.MeanAnomaly;
        }

        public SystemBodyBase(StarSystem owner, LocationEvent.LocationEventArgs e)
        {
            Owner = owner;
            BodyId = e.BodyID;
            BodyName = e.Body;
        }

        public SystemBodyBase(StarSystem owner, SpanshBody e)
        {
            Owner = owner;
            BodyId = e.BodyId;
            BodyName = e.Name;
            IsBarycentre = e.Type == "Barycentre";
        }

        public SystemBodyBase(StarSystem owner, SpanshApiBody e)
        {
            Owner = owner;
            BodyId = e.EliteBodyId;
            BodyName = e.Name;
        }

        public SystemBodyBase(ScanBaryCentreEvent.ScanBaryCentreEventArgs scan, StarSystem owner)
        {
            Owner = owner;
            BodyId = scan.BodyID;
            SemiMajorAxis = scan.SemiMajorAxis;
            Eccentricity = scan.Eccentricity;
            OrbitalInclination = scan.OrbitalInclination;
            Periapsis = scan.Periapsis;
            OrbitalPeriod = scan.OrbitalPeriod / 86400;
            AscendingNode = scan.AscendingNode;
            MeanAnomaly = scan.MeanAnomaly;
            OrbitDate = scan.Timestamp;
            DistanceFromArrivalLs = scan.SemiMajorAxis / 299792458;
            BodyName = "Barycenter";
            IsBarycentre = true;
        }

        public SystemBodyBase(FSSBodySignalsEvent.FSSBodySignalsEventArgs fssBodySignals, StarSystem starSystem)
        {
            Owner = starSystem;
            BodyId = fssBodySignals.BodyID;
            BodyName = fssBodySignals.BodyName;
            ScanDate = fssBodySignals.Timestamp;
        }

        public SystemBodyBase(SAAScanCompleteEvent.SAAScanCompleteEventArgs saaScan, StarSystem starSystem)
        {
            Owner = starSystem;
            BodyId = saaScan.BodyID;
            BodyName = saaScan.BodyName;
            ScanDate = saaScan.Timestamp;
        }

        public SystemBodyBase(SAASignalsFoundEvent.SAASignalsFoundEventArgs saaSignals, StarSystem starSystem)
        {
            Owner = starSystem;
            BodyId = saaSignals.BodyID;
            BodyName = saaSignals.BodyName;
            ScanDate = saaSignals.Timestamp;
        }

        public StarSystem Owner { get; protected set; }
        /// <summary>The point two or more bodies orbit, not a body.</summary>
        public bool IsBarycentre { get; }
        public double AscendingNode { get; protected set; }
        public int BodyId { get; protected set; }
        public string BodyName { get; protected set; }
        public double Eccentricity { get; protected set; }
        public double MeanAnomaly { get; protected set; }
        /// <summary>When the body was at its mean anomaly.</summary>
        public DateTime OrbitDate { get; protected set; } = DateTime.MinValue;
        /// <summary>Journals from before 2021 don't have these two, so there is no telling where the body was.</summary>
        public bool HasOrbitPosition => OrbitDate > DateTime.MinValue && (MeanAnomaly != 0 || AscendingNode != 0);
        public double OrbitalInclination { get; protected set; }
        public double OrbitalPeriod { get; protected set; }
        public double Periapsis { get; protected set; }
        public double SemiMajorAxis { get; protected set; }
        public string BodyNameLocal
        {
            get
            {
                if (string.IsNullOrEmpty(Owner.Name))
                {
                    return BodyName;
                }

                //Main Star
                if (string.Equals(Owner.Name, BodyName, StringComparison.InvariantCultureIgnoreCase))
                {
                    return string.Empty;
                }
                return BodyName.StartsWith(Owner.Name, StringComparison.InvariantCultureIgnoreCase) && BodyName.Length > Owner.Name.Length
                    ? BodyName[(Owner.Name.Length + 1)..]
                    : BodyName;
            }
        }
        public double DistanceFromArrivalLs { get; set; }
        public DateTime ScanDate { get; protected set; } = DateTime.MinValue;
        public ScanType ScanType { get; protected set; }
        public DataState BodyDataState { get; set; }
        public ScanState ScanState { get; set; }
        public bool KnownToApi { get; internal set; }
    }
}
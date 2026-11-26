using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Extensions;
using ODEliteTracker.Models;
using ODEliteTracker.Models.CustomClasses;
using ODEliteTracker.Models.EventArgs;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODMVVM.Extensions;
using ODMVVM.Helpers;
using ODMVVM.ViewModels;
using System.Text.RegularExpressions;

namespace ODEliteTracker.ViewModels.ModelViews.Galaxy
{
    public partial class SystemBodyVM : ODObservableObject
    {

        [GeneratedRegex(@"\d+")]
        private static partial Regex BodyNameLocalSortingRegex();
        protected readonly SystemBody body;
        protected readonly SettingsStore settings;
        private readonly StarSystemVM owner;

        public SystemBodyVM(SystemBody body, StarSystemVM owner, SettingsStore settings, bool addExo = false)
        {
            this.owner = owner;
            this.body = body;
            this.settings = settings;

            if (!addExo || body.OrganicScanItems == null)
                return;

            var organics = body.OrganicScanItems.OrderBy(x => x.GenusEnglish).ThenBy(x => x.SpeciesEnglish).Select(x => new OrganicScanItemViewModel(x, settings));
            OrganicScanItems = [];
            OrganicScanItems.AddRange(organics);

            SetAlternationIndexes();
        }

        #region Shared Properties
        public StarSystemVM Owner => owner;
        public List<BodyParent> Parents => body.Parents ?? [];        
        public string SemiMajorAxis => $"{body.SemiMajorAxis / 149_597_870_700:N2} au";
        public string Eccentricity => $"{body.Eccentricity:N3}";
        public string OrbitalInclination => $"{body.OrbitalInclination:N3}°";
        public string AscendingNode => $"{body.AscendingNode:N3}";
        public string MeanAnomaly => $"{body.MeanAnomaly:N3}°";
        public string Periapsis => $"{body.Periapsis:N3}°";
        public string DistanceFromArrivalLs => $"{body.DistanceFromArrivalLs:N0} ls";
        public double DistanceFromArrival => body.DistanceFromArrivalLs;
        public int BodyID => body.BodyId;
        public string BodyName => body.BodyName;
        public string BodyNameSorting => string.IsNullOrEmpty(BodyNameLocal)
                        ? string.Empty
                        : BodyNameLocalSortingRegex().Replace(BodyNameLocal, match => match.Value.PadLeft(10, '0'));
        public string BodyNameLocal => body.BodyNameLocal;
        public string Type
        {
            get
            {
                if (body.IsStar)
                    return body.StarType.GetEnumDescription();

                if (body.IsPlanet)
                    return body.PlanetClass == PlanetClass.EarthlikeBody ? "Earth-Like World" : body.PlanetClass.GetEnumDescription();

                if (BodyName.Contains("Belt Cluster", StringComparison.InvariantCultureIgnoreCase))
                {
                    return "Ateriod Belt";
                }
                if (BodyName == "Barycenter")
                {
                    return string.Empty;
                }
                return "Non Body";
            }
        }
        public bool IsApiBody => ScanState == ScanState.SpanshSystemApi || ScanState == ScanState.SpanshDumpApi;
        public bool IsNonBody => body.IsPlanet == false && body.IsStar == false;
        public bool IsStar => body.IsStar;
        public bool IsPlanet => body.IsPlanet && ScanState >= ScanState.Fss;
        public bool WasDiscovered
        {
            get
            {
                if (IsStar || IsNonBody || ScanState < ScanState.Fss)
                    return true;
                return body.WasDiscovered;
            }
        }
        public bool HasRings => body.Rings?.Count > 0;
        public string Radius
        {
            get => settings.ExplorationViewSettings.DistanceUnit switch
            {
                Distance.Miles => $"{body.Radius * 0.62137:N0} mi",
                _ => $"{body.Radius:N0} km"
            };
        }
        public string RotationPeriod
        {
            get
            {
                if (body.RotationPeriod > 1)
                    return $"{body.RotationPeriod:N1} d ";
                return $"{body.RotationPeriod * 24:N1} h ";
            }
        }
        public string OrbitalPeriod
        {
            get
            {
                if (body.OrbitalPeriod > 1)
                    return $"{body.OrbitalPeriod:N1} d ";
                return $"{body.OrbitalPeriod * 24:N1} h ";
            }
        }
        public string AxialTilt => $"{body.AxialTilt:N3}°";
        public string SurfaceTemp
        {
            get
            {
                if (IsNonBody || ScanState < ScanState.Fss)
                    return string.Empty;

                return settings.ExplorationViewSettings.TemperatureDisplay switch
                {
                    Temperature.Celsius => $"{body.SurfaceTemp - 273.15:N0} °C",
                    Temperature.Fahrenheit => $"{(body.SurfaceTemp - 273.15) * 9 / 5 + 32:N0} °F",
                    _ => $"{body.SurfaceTemp:N0} k",
                };
            }
        }
        public string SurfacePressure
        {
            get
            {
                if (IsNonBody || ScanState < ScanState.Fss)
                    return string.Empty;

                if (body.IsStar)
                    return $"{body.Age_MY:N0} MY";

                if (HasAtmosphere)
                {
                    switch (settings.ExplorationViewSettings.PressureUnit)
                    {
                        case Pressure.Atmosphere:
                            var atm = body.SurfacePressure / 101325;
                            if (atm >= 1000)
                                return $"{atm:N0} atm";
                            if (atm >= 10)
                                return $"{atm:N2} atm";
                            if (atm >= 1)
                                return $"{atm:N3} atm";
                            if (atm >= 0.01)
                                return $"{atm:N4} atm";
                            return $"{atm:N6} atm";
                        case Pressure.Psi:
                            return $"{body.SurfacePressure / 6894.7572931783:N2} psi";
                        default:
                        case Pressure.Pascal:
                            return $"{EliteHelpers.FormatNumber(body.SurfacePressure):N0} pa";
                    }
                }
                return string.Empty;
            }
        }
        public List<PlanetRingViewModel> RingsView => body.Rings is null ? [] : [.. body.Rings.Select(x => new PlanetRingViewModel(x, body.BodyName))];
        public ScanState ScanState => body.ScanState;
        public DataState DataState => body.BodyDataState;
        public ulong Value
        {
            get
            {
                if (body.MappedValue > 0)
                    return body.MappedValue;
                if (body.EstimatedValue > 0)
                    return body.EstimatedValue;
                return 100;
            }
        }

        public ulong CommanderValue => body.GetCommanderValue(settings.ExplorationViewSettings.IgnoredCartoDate);
        public string CommanderValueString => $"{CommanderValue:N0}";
        public string ValueString => $"{Value:N0}";
        public string MappedValue => body.MappedValue.ToString("N0");
        public string FssValue => body.FssValue.ToString("N0");
        public bool Valuable => Value > settings.ExplorationViewSettings.WorthMappingValue;
        #endregion

        #region Star Properties

        public string Age_MY => body.Age_MY.ToString("N0");
        public string StarLuminosity => body.StarLuminosity.GetEnumDescription();
        public string StarTypeDescription => body.StarType.GetEnumDescription();
        public string SolarMasses => body.StellarMass.ToString("N3") ?? "1";
        public string GoverningStar => body.GoverningStar.ToString();
        #endregion

        #region Planet Properties
        public bool LandableBool => ScanState >= ScanState.Fss && body.Landable;
        public string Landable => body.Landable.ToYesNo();
        public string PlanetClassDescription => body.PlanetClass == PlanetClass.EarthlikeBody ? "Earth-Like World" : body.PlanetClass.GetEnumDescription();
        public PlanetClass PlanetClass => body.PlanetClass;  
        public bool WasFootfalled
        {
            get
            {
                if (IsStar || IsNonBody || ScanState < ScanState.Fss || LandableBool == false)
                    return true;
                return body.WasFootfalled;
            }
        }
        public bool WasMapped
        {
            get
            {
                if (IsStar || IsNonBody || ScanState < ScanState.Fss)
                    return true;
                return body.WasMapped;
            }
        }
        public string WasMappedString => WasMapped.ToYesNo();
        public string WasDiscoveredString => WasDiscovered.ToYesNo();
        public string Volcanism => body.Volcanism.GetEnumDescription();
        public bool Terraformable => body.Terraformable;        
        public int GeoSignals => body.GeoSignalCount;
        public int BiologicalSignals => body.BioSignalCount;
        public int PlanetaryMiningSignals => body.PlanetaryMiningSignalCount;
        public double SurfaceGravity => body.SurfaceGravity;
        public string Gravity => $"{body.SurfaceGravity:N2}";
        public string EarthMasses => $"{body.MassEM}";       
        public string AbsoluteMagnitude => $"{body.AbsoluteMagnitude:N4}";
        public string TidalLock => body.TidalLock.ToYesNo();
        public string TerraformStatus => body.Terraformable.ToYesNo();    
        public bool HasAtmosphere => body.AtmosphereType is not AtmosphereClass.None and not AtmosphereClass.NoAtmosphere and not AtmosphereClass.Unknown;        
        public string AtmosphereDescription => body.Atmosphere.GetEnumDescription();
        public string AtmosphereType => body.AtmosphereType.GetEnumDescription();
        public List<ScanItemComponent>? AtmosphereComposition => body.AtmosphereComposition;
        public string AtmosphereFormula
        {
            get
            {
                if (ScanState < ScanState.Fss)
                    return string.Empty;
                if (body.IsStar)
                    return $"{body.StellarMass:N3} SM";
                if (!HasAtmosphere)
                    return string.Empty;
                string ret = body.AtmosphereType switch
                {
                    AtmosphereClass.Unknown => "?",
                    AtmosphereClass.None => "",
                    AtmosphereClass.NoAtmosphere => "",
                    AtmosphereClass.SuitableForWaterBasedLife => "SWBL",
                    AtmosphereClass.AmmoniaOxygen => "NH\u2083 O\u2082",
                    AtmosphereClass.Ammonia => "NH\u2083",
                    AtmosphereClass.EarthLike => "N₂O₂",
                    AtmosphereClass.Water => "H\u2082O",
                    AtmosphereClass.CarbonDioxide => "CO\u2082",
                    AtmosphereClass.SulphurDioxide => "SO\u2082",
                    AtmosphereClass.Nitrogen => "N\u2082",
                    AtmosphereClass.WaterRich => "H\u2082O Rich",
                    AtmosphereClass.MethaneRich => "CH\u2084 Rich",
                    AtmosphereClass.AmmoniaRich => "NH\u2083 Rich",
                    AtmosphereClass.CarbonDioxideRich => "CO\u2082 Rich",
                    AtmosphereClass.Methane => "CH\u2084",
                    AtmosphereClass.Helium => "He",
                    AtmosphereClass.SilicateVapour => "Sil Vap",
                    AtmosphereClass.MetallicVapour => "Met Vap",
                    AtmosphereClass.NeonRich => "Ne Rich",
                    AtmosphereClass.ArgonRich => "Ar Rich",
                    AtmosphereClass.Neon => "Ne",
                    AtmosphereClass.Argon => "Ar",
                    AtmosphereClass.Oxygen => "O\u2082",
                    _ => "?",
                };
                return ret;
            }
        }       
        public List<ShipMaterials>? Materials => body.Materials;
        public bool HasMaterials => Materials?.Count > 0;
        public Composition Composition => body.Composition;
        public bool ComposotionHasIce => Composition.Ice > 0;
        public bool ComposotionHasMetal => Composition.Metal > 0;
        public bool ComposotionHasRock => Composition.Rock > 0;
        public ODObservableCollection<OrganicScanItemViewModel>? OrganicScanItems { get; private set; }
        public int ScannedExoCount => body.ScannedExoCount;
        #endregion

        #region UI Properties
        public bool HasUnsoldExo => OrganicScanItems?.Any(x => x.ScanStageEnum == OrganicScanStage.Analyse) ?? false;
        public string OrganicValues
        {
            get
            {
                if (OrganicScanItems == null || OrganicScanItems.Count == 0)
                    return string.Empty;

                if (body.MinExoValue == body.MaxExoValue)
                {
                    return $"{EliteHelpers.FormatNumber(body.MaxExoValue)}";
                }
                return $"{EliteHelpers.FormatNumber(body.MinExoValue)} - {EliteHelpers.FormatNumber(body.MaxExoValue)}";
            }
        }
        public PlanetImage PlanetImage
        {
            get
            {
                if (body.ScanState <= ScanState.SpanshDumpApi)
                    return PlanetImage.Default;

                return body.PlanetClass switch
                {
                    PlanetClass.MetalRichBody or PlanetClass.HighMetalContentBody or PlanetClass.RockyBody or PlanetClass.IcyBody or PlanetClass.RockyIceBody => PlanetImage.Planet,
                    PlanetClass.EarthlikeBody => PlanetImage.Earth,
                    PlanetClass.WaterWorld or PlanetClass.WaterGiant or PlanetClass.WaterGiantWithLife => PlanetImage.Water,
                    PlanetClass.AmmoniaWorld or PlanetClass.GasGiantWithWaterBasedLife or PlanetClass.GasGiantWithAmmoniaBasedLife or PlanetClass.SudarskyClassIGasGiant or PlanetClass.SudarskyClassIIGasGiant or PlanetClass.SudarskyClassIIIGasGiant or PlanetClass.SudarskyClassIVGasGiant or PlanetClass.SudarskyClassVGasGiant or PlanetClass.HeliumRichGasGiant or PlanetClass.HeliumGasGiant => PlanetImage.Gas,
                    PlanetClass.EdsmValuableBody or PlanetClass.Unknown => PlanetImage.Default,
                    _ => PlanetImage.None,
                };
            }
        }
        public PlanetImage PlanetImageRoute
        {
            get
            {
                return body.PlanetClass switch
                {
                    PlanetClass.MetalRichBody or PlanetClass.HighMetalContentBody or PlanetClass.RockyBody or PlanetClass.IcyBody or PlanetClass.RockyIceBody => PlanetImage.Planet,
                    PlanetClass.EarthlikeBody => PlanetImage.Earth,
                    PlanetClass.WaterWorld or PlanetClass.WaterGiant or PlanetClass.WaterGiantWithLife => PlanetImage.Water,
                    PlanetClass.AmmoniaWorld or PlanetClass.GasGiantWithWaterBasedLife or PlanetClass.GasGiantWithAmmoniaBasedLife or PlanetClass.SudarskyClassIGasGiant or PlanetClass.SudarskyClassIIGasGiant or PlanetClass.SudarskyClassIIIGasGiant or PlanetClass.SudarskyClassIVGasGiant or PlanetClass.SudarskyClassVGasGiant or PlanetClass.HeliumRichGasGiant or PlanetClass.HeliumGasGiant => PlanetImage.Gas,
                    PlanetClass.EdsmValuableBody or PlanetClass.Unknown => PlanetImage.Default,
                    _ => PlanetImage.None,
                };
            }
        }
        public DiscoveryStatus Status
        {
            get
            {
                if (body.BodyDataState == DataState.SoldDSS)
                    return DiscoveryStatus.MappedAndSold;
                if (body.BodyDataState == DataState.SoldFSS && Valuable && ScanState < ScanState.Dss)
                    return DiscoveryStatus.WorthMapping;
                if (ScanState == ScanState.Dss)
                    return DiscoveryStatus.MappedByUser;
                if (ScanState < ScanState.Fss)
                    return body.KnownToApi ? DiscoveryStatus.Discovered : DiscoveryStatus.UnDiscovered;
                if (body.MappedValue >= settings.ExplorationViewSettings.WorthMappingValue)
                    return DiscoveryStatus.WorthMapping;
                if (body.WasDiscovered || body.WasMapped || body.BodyDataState == DataState.SoldFSS)
                    return DiscoveryStatus.Discovered;
                return DiscoveryStatus.UnDiscovered;
            }
        }
        public bool WorthMapping => Status == DiscoveryStatus.WorthMapping && settings.ExplorationViewSettings.WorthMappDistance == 0 || DistanceFromArrival <= settings.ExplorationViewSettings.WorthMappDistance;
        public bool IsHighValueExo => body.MinExoValue > settings.ExoViewSettings.ExoValuableBodyValue;
        public bool HasUnfilteredBios => OrganicScanItems?.Any(x => !x.Filter) ?? false;
        #endregion

        internal void Update(BodyUpdatedEventArgs e)
        {
            switch (e.EventType)
            {
                case JournalTypeEnum.FSSBodySignals:
                case JournalTypeEnum.SAASignalsFound:
                    OnPropertyChanged(nameof(GeoSignals));
                    OnPropertyChanged(nameof(BiologicalSignals));
                    OnPropertyChanged(nameof(PlanetaryMiningSignals));
                    if (BiologicalSignals == 0 || OrganicScanItems == null)
                        break;

                    foreach (var item in OrganicScanItems)
                    {
                        item?.OnInfoUpdated();
                    }
                    OnPropertyChanged(nameof(IsHighValueExo));
                    OnPropertyChanged(nameof(HasUnfilteredBios));
                    SetAlternationIndexes();
                    break;
                case JournalTypeEnum.SAAScanComplete:
                    OnPropertyChanged(nameof(ValueString));
                    OnPropertyChanged(nameof(Status));
                    break;
                case JournalTypeEnum.Scan:
                    UpdateStatus();
                    break;
                default:
                    break;
            }
        }

        internal void UpdateStatus()
        {
            if (body.OrganicScanItems != null && body.OrganicScanItems.Count > 0 && (OrganicScanItems == null || OrganicScanItems.Count == 0))
            {
                OrganicScanItems ??= [];

                var newExo = body.OrganicScanItems.Select(x => new OrganicScanItemViewModel(x, settings));

                OrganicScanItems.AddRange(newExo);
            }
            OnPropertyChanged(nameof(Landable));
            OnPropertyChanged(nameof(LandableBool));
            OnPropertyChanged(nameof(PlanetClass));
            OnPropertyChanged(nameof(PlanetImage));
            OnPropertyChanged(nameof(Type));
            OnPropertyChanged(nameof(BodyNameLocal));
            OnPropertyChanged(nameof(DistanceFromArrivalLs));
            OnPropertyChanged(nameof(ValueString));
            OnPropertyChanged(nameof(WorthMapping));
            OnPropertyChanged(nameof(Valuable));
            OnPropertyChanged(nameof(DataState));
            OnPropertyChanged(nameof(ScanState));
            OnPropertyChanged(nameof(AtmosphereFormula));
            OnPropertyChanged(nameof(AtmosphereType));
            OnPropertyChanged(nameof(AtmosphereDescription));
            OnPropertyChanged(nameof(SurfacePressure));
            OnPropertyChanged(nameof(HasAtmosphere));
            OnPropertyChanged(nameof(SurfaceTemp));
            OnPropertyChanged(nameof(TerraformStatus));
            OnPropertyChanged(nameof(PlanetaryMiningSignals));
            OnPropertyChanged(nameof(BiologicalSignals));
            OnPropertyChanged(nameof(GeoSignals));
            OnPropertyChanged(nameof(HasRings));
            OnPropertyChanged(nameof(Terraformable));
            OnPropertyChanged(nameof(Volcanism));
            OnPropertyChanged(nameof(WasMapped));
            OnPropertyChanged(nameof(WasFootfalled));
            OnPropertyChanged(nameof(WasDiscovered));
            OnPropertyChanged(nameof(StarTypeDescription));
            OnPropertyChanged(nameof(SurfaceGravity));
            OnPropertyChanged(nameof(Gravity));
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(IsStar));
            OnPropertyChanged(nameof(IsPlanet));
            OnPropertyChanged(nameof(IsNonBody));
        }

        internal void UpdateUnits()
        {
            OnPropertyChanged(nameof(Radius));
            OnPropertyChanged(nameof(SurfacePressure));
            OnPropertyChanged(nameof(SurfaceTemp));
        }

        private void SetAlternationIndexes()
        {
            if (OrganicScanItems == null)
                return;

            var currentIndex = 1;
            OrganicScanItemViewModel? lastItem = null;
            foreach (var item in OrganicScanItems)
            {
                if (item.Filter)
                    continue;

                if (lastItem != null && lastItem.GenusCodex == item.GenusCodex)
                {
                    item.AlternationIndex = currentIndex;
                    lastItem = item;
                    continue;

                }
                currentIndex = currentIndex == 0 ? 1 : 0;
                item.AlternationIndex = currentIndex;
                lastItem = item;
            }

            OnPropertyChanged(nameof(ScannedExoCount));
        }

        internal void UpdateOrganicInfo(OrganicScanItem e)
        {
            if (OrganicScanItems is null || OrganicScanItems.Count == 0)
                return;

            if (body.ScanState == ScanState.Dss)
            {
                var toRemove = OrganicScanItems.Where(x => x.GenusEnglish == "Not Predicted").ToList();

                OrganicScanItems.RemoveRange(toRemove);
            }

            var item = OrganicScanItems.FirstOrDefault(x => x.Item == e);

            if (item == null)
            {
                OrganicScanItems.Add(new OrganicScanItemViewModel(e, settings));
            }
            item?.OnInfoUpdated();

            SetAlternationIndexes();
        }

        internal void RefreshBios()
        {            
            if (OrganicScanItems is null)
                return;

            OnPropertyChanged(nameof(IsHighValueExo));
            OnPropertyChanged(nameof(HasUnfilteredBios));

            foreach(var bio in OrganicScanItems)
            {
                bio.Refresh();
            }

            SetAlternationIndexes();
        }
    }
}

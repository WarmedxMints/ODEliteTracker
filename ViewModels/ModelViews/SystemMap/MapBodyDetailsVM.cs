using EliteJournalReader;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODMVVM.Helpers;
using ODMVVM.Colonisation;
using ODMVVM.SystemMap;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    /// <param name="Points">Shows the icon of those construction points after the value.</param>
    /// <param name="Change">Colours the value as good or bad. Null for the normal colour.</param>
    public sealed record MapDetail(string Label, string Value, ColonyPointType Points = ColonyPointType.None, int? Change = null)
    {
        /// <summary>Goes underneath, with the full width to itself.</summary>
        public string? Note { get; init; }
    }

    public sealed record MapDetailGroup(string Title, IReadOnlyList<MapDetail> Details, string? Note = null);

    /// <summary>What is known about the body selected on the system map.</summary>
    public sealed class MapBodyDetailsVM
    {
        private const double SolarRadiusKm = 695_500;
        private const double MetresPerAu = 149_597_870_700;
        private const double MetresPerLs = 299_792_458;

        private readonly ExplorationViewSettings units;

        public MapBodyDetailsVM(SystemBody body, MapBody mapBody, ExplorationViewSettings units)
        {
            this.units = units;
            Name = body.BodyName;
            Type = GetType(body);
            Source = GetSource(body);

            var groups = new List<MapDetailGroup>
            {
                new(Loc.Get("Body"), [.. body.IsStar ? GetStar(body) : GetPlanet(body)]),
            };

            if (body.IsPlanet)
                groups.Add(new(Loc.Get("Surface"), [.. GetSurface(body, mapBody)]));

            groups.Add(new(Loc.Get("Orbit"), [.. GetOrbit(body)]));

            foreach (var ring in body.Rings ?? [])
            {
                if (!SystemMapHelper.IsBelt(ring))
                    groups.Add(new(ShortenName(ring.Name, body.BodyName), [.. GetRing(ring)]));
            }

            AddList(groups, Loc.Get("Atmosphere"), body.AtmosphereComposition?.Select(x => new MapDetail(GetGasName(x.Name), $"{x.Percent:N2} %")));
            if (body.Composition.HasValue)
            {
                AddList(groups, Loc.Get("Composition"), new (string Name, double Amount)[] { (Loc.Get("Ice"), body.Composition.Ice), (Loc.Get("Rock"), body.Composition.Rock), (Loc.Get("Metal"), body.Composition.Metal) }
                    .Where(x => x.Amount > 0).Select(x => new MapDetail(x.Name, $"{x.Amount * 100:N1} %")));
            }
            AddList(groups, Loc.Get("Materials"), body.Materials?.OrderByDescending(x => x.Percent).Select(x => new MapDetail(x.Name.GetText(), $"{x.Percent:N2} %")));

            Groups = [.. groups.Where(x => x.Details.Count > 0)];
        }

        public MapBodyDetailsVM(SystemBody star, int beltIndex, ExplorationViewSettings units)
        {
            this.units = units;
            var belt = star.Rings![beltIndex];
            Name = belt.Name;
            Type = Loc.Get("Asteroid Belt");
            Source = GetSource(star);
            Groups = [new(Loc.Get("Belt"), [.. GetRing(belt)])];
        }

        public string Name { get; }
        public string Type { get; }
        public string Source { get; }
        public IReadOnlyList<MapDetailGroup> Groups { get; }

        private static string GetSource(SystemBody body)
        {
            if (body.IsSavedScan)
            {
                var date = body.ScanDate.ToLocalTime();
                return string.IsNullOrEmpty(body.SavedBy) ? Loc.Format($"From your scan on {date:d}") : Loc.Format($"From {body.SavedBy}'s scan on {date:d}");
            }
            return body.ScanState != ScanState.SpanshDumpApi ? Loc.Get("From your scan") : body.IsFromEdsm ? Loc.Get("From EDSM") : Loc.Get("From Spansh");
        }

        internal static string GetType(SystemBody body)
        {
            if (body.IsStar)
                return body.StarType.GetText();
            return body.PlanetClass == PlanetClass.EarthlikeBody ? Loc.Get("Earth-Like World") : body.PlanetClass.GetText();
        }

        private IEnumerable<MapDetail> GetStar(SystemBody body)
        {
            yield return new(Loc.Get("Distance"), $"{body.DistanceFromArrivalLs:N0} ls");
            if (body.StarLuminosity != StarLuminosity.None)
                yield return new(Loc.Get("Luminosity"), body.StarLuminosity.GetText());
            yield return new(Loc.Get("Mass"), Loc.Format($"{body.StellarMass:N3} solar masses"));
            yield return new(Loc.Get("Radius"), GetDistance(body.Radius));
            // Neutron stars and the like are far too small for this to mean anything
            if (body.Radius >= SolarRadiusKm / 100)
                yield return new("", Loc.Format($"{body.Radius / SolarRadiusKm:N3} solar radii"));
            yield return new(Loc.Get("Temperature"), GetTemperature(body.SurfaceTemp));
            yield return new(Loc.Get("Age"), Loc.Format($"{body.Age_MY:N0} million years"));
        }

        private IEnumerable<MapDetail> GetPlanet(SystemBody body)
        {
            yield return new(Loc.Get("Distance"), $"{body.DistanceFromArrivalLs:N0} ls");
            yield return new(Loc.Get("Mass"), Loc.Format($"{body.MassEM:N4} Earth masses"));
            yield return new(Loc.Get("Radius"), GetDistance(body.Radius));
            yield return new(Loc.Get("Gravity"), $"{body.SurfaceGravity:N2} g");
            yield return new(Loc.Get("Temperature"), GetTemperature(body.SurfaceTemp));
            if (body.Terraformable)
                yield return new(Loc.Get("Terraforming"), body.TerraformState.ToString());
        }

        private IEnumerable<MapDetail> GetSurface(SystemBody body, MapBody mapBody)
        {
            yield return new(Loc.Get("Landable"), body.Landable ? Loc.Get("Yes") : Loc.Get("No"));
            if (mapBody.HasAtmosphere)
            {
                yield return new(Loc.Get("Atmosphere"), body.AtmosphereType == AtmosphereClass.EarthLike || mapBody.Type == MapBodyType.EarthLike ? Loc.Get("Earth-Like") : body.AtmosphereType.GetText());
                yield return new(Loc.Get("Pressure"), GetPressure(body.SurfacePressure));
            }
            else if (body.HasTraceAtmosphere)
            {
                yield return new(Loc.Get("Atmosphere"), Loc.Format($"{body.AtmosphereType.GetText()} (trace)"));
            }
            if (body.Volcanism != Volcanism.None)
                yield return new(Loc.Get("Volcanism"), body.Volcanism.GetText().Replace(" Volcanism", string.Empty));
            if (body.GeoSignalCount > 0)
                yield return new(Loc.Get("Geological signals"), $"{body.GeoSignalCount}");
            if (body.BioSignalCount > 0)
                yield return new(Loc.Get("Biological signals"), $"{body.BioSignalCount}");
            if (body.PlanetaryMiningSignalCount > 0)
                yield return new(Loc.Get("Mining locations"), $"{body.PlanetaryMiningSignalCount}");
            if (body.Landable && !ClosedSystems.Contains(body.Owner.Address))
                yield return new(Loc.Get("Surface slots"), Loc.Format($"{mapBody.SurfaceSlots} (estimated)"));
        }

        private static IEnumerable<MapDetail> GetOrbit(SystemBody body)
        {
            if (body.OrbitalPeriod != 0)
            {
                yield return new(Loc.Get("Period"), GetPeriod(body.OrbitalPeriod));
                yield return new(Loc.Get("Semi-major axis"), GetOrbitDistance(body.SemiMajorAxis));
                yield return new(Loc.Get("Eccentricity"), $"{body.Eccentricity:N4}");
                yield return new(Loc.Get("Inclination"), $"{body.OrbitalInclination:N2}°");
            }
            if (body.RotationPeriod != 0)
            {
                yield return new(Loc.Get("Rotation"), $"{GetPeriod(body.RotationPeriod)}{(body.RotationPeriod < 0 ? Loc.Get(" (retrograde)") : string.Empty)}");
                // The journal has this in radians
                yield return new(Loc.Get("Axial tilt"), $"{body.AxialTilt * 180 / Math.PI:N2}°");
            }
            if (body.TidalLock)
                yield return new(Loc.Get("Tidally locked"), Loc.Get("Yes"));
        }

        private static IEnumerable<MapDetail> GetRing(EliteJournalReader.Events.PlanetRing ring)
        {
            yield return new(Loc.Get("Type"), ring.RingClass switch
            {
                "eRingClass_Icy" => Loc.Get("Icy"),
                "eRingClass_Metalic" => Loc.Get("Metallic"),
                "eRingClass_MetalRich" => Loc.Get("Metal Rich"),
                "eRingClass_Rocky" => Loc.Get("Rocky"),
                _ => Loc.Get("Unknown"),
            });
            yield return new(Loc.Get("Mass"), $"{ring.MassMT:N0} Mt");
            yield return new(Loc.Get("Inner radius"), SystemBodyHelpers.FormatMeters(ring.InnerRad));
            yield return new(Loc.Get("Outer radius"), SystemBodyHelpers.FormatMeters(ring.OuterRad));
        }

        private static void AddList(List<MapDetailGroup> groups, string title, IEnumerable<MapDetail>? details)
        {
            if (details is not null)
                groups.Add(new(title, [.. details]));
        }

        private static string ShortenName(string name, string bodyName) =>
            name.StartsWith(bodyName, StringComparison.OrdinalIgnoreCase) ? name[bodyName.Length..].Trim() : name;

        /// <summary>The journal has these as one word, such as SulphurDioxide, and Spansh with spaces.</summary>
        private static string GetGasName(string name) => string.Concat(name.Select((x, i) => i > 0 && char.IsUpper(x) && name[i - 1] != ' ' ? $" {x}" : i == 0 ? $"{char.ToUpper(x)}" : $"{x}"));

        private static string GetPeriod(double days)
        {
            days = Math.Abs(days);
            return days switch
            {
                >= 1000 => Loc.Format($"{days / 365.25:N1} years"),
                >= 1 => Loc.Format($"{days:N1} days"),
                >= 1d / 24 => Loc.Format($"{days * 24:N1} hours"),
                >= 1d / 1440 => Loc.Format($"{days * 1440:N1} minutes"),
                _ => Loc.Format($"{days * 86_400:N2} seconds"),
            };
        }

        /// <summary>A moon's orbit is a tiny part of an au, so use light seconds for those.</summary>
        private static string GetOrbitDistance(double metres)
        {
            return metres >= MetresPerAu / 10 ? $"{metres / MetresPerAu:N2} au" : $"{metres / MetresPerLs:N2} ls";
        }

        private string GetDistance(double km) => units.DistanceUnit switch
        {
            Distance.Miles => $"{km * 0.62137:N0} mi",
            _ => $"{km:N0} km",
        };

        private string GetTemperature(double kelvin) => units.TemperatureDisplay switch
        {
            Temperature.Celsius => $"{kelvin - 273.15:N0} °C",
            Temperature.Fahrenheit => $"{((kelvin - 273.15) * 9 / 5) + 32:N0} °F",
            _ => $"{kelvin:N0} K",
        };

        private string GetPressure(double pascals) => units.PressureUnit switch
        {
            Pressure.Atmosphere => $"{pascals / 101_325:N4} atm",
            Pressure.Psi => $"{pascals / 6894.757:N2} psi",
            _ => $"{pascals:N0} Pa",
        };
    }
}

using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Stores;
using ODExobiology;

namespace ODEliteTracker.Extensions
{
    public static class SystemBodyExtentions
    {
        #region Governing Star
        private const double Stefan_Boltzmann_Constant = 5.6703744191844294E-08;

        public static List<StarType> GetGoverningStar(this SystemBody body)
        {
            var relevantStars = body.Owner.Bodies.Where(x => x.Value.IsStar && x.Value.ValidStar()).ToDictionary(x => x.Value.BodyId, x => x.Value);
            if (relevantStars.Count == 0)
                return [StarType.Unknown];

            var firstNormalized = relevantStars.First().Value.StarType.NormalizeStarType();

            // Short-circuit if there is only 1 valid star, OR all valid stars normalize to the same spectral class
            if (relevantStars.Values.All(x => x.StarType.NormalizeStarType() == firstNormalized))
            {
                return body.ReturnStar(firstNormalized);
            }

            var maxFluxLuminosity = 0d;
            StarType ret = StarType.Unknown;

            foreach (var star in relevantStars.Values)
            {


                var commonParent = FindCommonParent(body, star, relevantStars);

                if (commonParent != null)
                {
                    var distanceBodyParent = GetDistanceToParent(body, commonParent, relevantStars);
                    var distanceStarParent = GetDistanceToParent(star, commonParent, relevantStars);

                    var totalDistance = distanceBodyParent + distanceStarParent;

                    if (totalDistance <= 0d || star.Radius <= 0d || star.SurfaceTemp <= 0d)
                        continue;

                    /*  The luminosity of a star is related to its radius and temperature by the formula: 
                        L = 4πR²σT⁴
                        L: is the star's luminosity, or total energy output
                        R: is the star's radius
                        T: is the star's surface temperature
                        σ: is the Stefan-Boltzmann radiation constant, which has a value of 5.67 x 10-5 ergs/(cm2 sec deg4)

                        https://pages.uoregon.edu/soper/Light/luminosity.html

                        To calc the flux and if we know the distance to the star we can do it, because there is a simple relation between
                        the distance d to the star,
                        the apparent brightness b of the star, and
                        the luminosity L of the star. 
                        The relation is b = L / 4πd²
                    */

                    // 4π cancels out; avoiding Math.Pow for squaring is also cleaner
                    double r = star.Radius;
                    double t2 = star.SurfaceTemp * star.SurfaceTemp;
                    double fluxLuminosity = (r * r * Stefan_Boltzmann_Constant * t2 * t2) / (totalDistance * totalDistance);

                    if (fluxLuminosity > maxFluxLuminosity)
                    {
                        maxFluxLuminosity = fluxLuminosity;
                        ret = star.StarType;
                    }
                }
            }

            if (ret == StarType.Unknown)
            {
                var parentStars = body.Parents?.Where(x => x.Type == ParentType.Star).Select(x => x.BodyID);

                if (parentStars is null)
                    return [ret];

                if (parentStars.Count() == 1)
                {
                    var id = parentStars.First();
                    var known = relevantStars.FirstOrDefault(x => x.Key == id).Value;

                    if (known != null)
                    {
                        return body.ReturnStar(known.StarType);
                    }

                    if (relevantStars.Count != 0)
                    {
                        var star = relevantStars.First().Value.StarType;
                        return body.ReturnStar(star);
                    }
                }
                return body.GetParentStars();
            }
            return body.ReturnStar(ret);
        }

        public static List<StarType> ReturnStar(this SystemBody body, StarType star)
        {
            var normalized = star.NormalizeStarType();
            body.GoverningStar = normalized;
            return [normalized];
        }

        public static bool ValidStar(this SystemBody body)
                => body.StarType.NormalizeStarType() != StarType.Unknown;
        private static bool IsCarbonStar(this StarType star) => star is StarType.C or StarType.CS or StarType.CN or StarType.CJ or StarType.CH or StarType.CHd;

        public static StarType NormalizeStarType(this StarType star) => star switch
        {
            // Main sequence & brown dwarfs
            StarType.O or StarType.B or StarType.A or StarType.F or StarType.G or
            StarType.K or StarType.M or StarType.L or StarType.T or StarType.Y => star,

            // Giants & Supergiants -> map to base spectral class
            StarType.A_BlueWhiteSuperGiant => StarType.A,
            StarType.B_BlueWhiteSuperGiant => StarType.B,
            StarType.F_WhiteSuperGiant => StarType.F,
            StarType.G_WhiteSuperGiant => StarType.G,
            StarType.K_OrangeGiant => StarType.K,
            StarType.M_RedGiant or StarType.M_RedSuperGiant => StarType.M,

            // Proto stars
            StarType.TTS or StarType.AeBe => star,

            // Wolf-Rayet -> map to W
            StarType.W or StarType.WN or StarType.WNC or StarType.WC or StarType.WO => StarType.W,

            // White Dwarfs -> map to D
            StarType.D or StarType.DA or StarType.DAB or StarType.DAO or StarType.DAZ or
            StarType.DAV or StarType.DB or StarType.DBZ or StarType.DBV or StarType.DO or
            StarType.DOV or StarType.DQ or StarType.DC or StarType.DCV or StarType.DX => StarType.D,

            // Neutron stars
            StarType.N => StarType.N,

            // Carbon stars (if predictor maps them to C or M/K; otherwise Unknown)
            // StarType.C or StarType.CS or StarType.CN or StarType.CJ or StarType.CH or StarType.CHd or StarType.MS or StarType.S => StarType.C,

            // Black holes, exotic, non-stellar objects
            _ => StarType.Unknown
        };

        private static double GetDistanceToParent(SystemBody body, SystemBody parent, Dictionary<int, SystemBody> starsInSystem)
        {
            var parents = GetParentsList(body, true, starsInSystem);
            double distance = 0d;

            foreach (var current in parents)
            {
                if (current.BodyId == parent.BodyId)
                    return distance;

                distance += current.SemiMajorAxis;
            }

            return distance;
        }

        private static SystemBody? FindCommonParent(SystemBody body1, SystemBody body2, Dictionary<int, SystemBody> starsInSystem)
        {
            var body1Parents = GetParentsList(body1, true, starsInSystem);
            var body2Parents = GetParentsList(body2, true, starsInSystem);

            foreach (var bp1 in body1Parents)
            {
                foreach (var bp2 in body2Parents)
                {
                    if (bp1.BodyId == bp2.BodyId)
                        return bp1;
                }
            }
            return null;
        }

        private static List<SystemBody> GetParentsList(SystemBody body, bool includeBody, Dictionary<int, SystemBody> starsInSystem)
        {
            var ret = new List<SystemBody>();

            if (includeBody)
                ret.Add(body);

            if (body.BodyId > 0)
            {
                if (body.Parents != null)
                {
                    foreach (var parent in body.Parents)
                    {
                        if (body.Owner.Bodies.TryGetValue(parent.BodyID, out var scanned))
                        {
                            ret.Add(scanned);
                            continue;
                        }

                        if (parent.BodyID == 0)
                        {
                            ret.Add(new(new ScanBaryCentreEvent.ScanBaryCentreEventArgs() { SemiMajorAxis = 0 }, body.Owner));
                            continue;
                        }
                    }
                    if (ret.Count != 0)
                        return ret;
                }

                if (starsInSystem.TryGetValue(body.BodyId, out var systemBody))
                {
                    if (systemBody.Parents != null)
                    {
                        foreach (var parent in systemBody.Parents)
                        {
                            if (systemBody.Owner.Bodies.TryGetValue(parent.BodyID, out var scanned))
                            {
                                ret.Add(scanned);
                            }
                        }
                        return ret;
                    }
                }
            }
            return ret;
        }

        public static List<StarType> GetParentStars(this SystemBody body)
        {
            if (body.Parents is null)
                return [];

            var ret = new List<StarType>();

            foreach (var parent in body.Parents)
            {
                if (parent.Type == ParentType.Star
                    && body.Owner.Bodies.TryGetValue(parent.BodyID, out var star)
                    && star.ValidStar())
                {
                    ret.Add(star.StarType.NormalizeStarType());
                }
            }

            return ret;
        }
        #endregion

        #region Exo Predictions
        public static (bool hasPredictions, Dictionary<string, bool> newCodexEntries, Dictionary<string, bool> newSpeciesEntries) GetExoPredictions(this SystemBody body, DateTime timeStamp, ExplorationCodexStore codexStore, bool forceParse = false)
        {
            Dictionary<string, bool> newCodexEntries = [];
            Dictionary<string, bool> newSpeciesEntries = [];

            if (body.BioSignalCount == 0 || !forceParse && body.CheckedForPredictions)
                return (false, newCodexEntries, newSpeciesEntries);

            body.CheckedForPredictions = true;

            var predictions = ExoData.GetPredictions(body.GetExoPlanet(timeStamp));
            var hasPredictions = predictions.Count > 0;

            if (!hasPredictions)
            {
                body.OrganicScanItems ??= [];
                bool ret = false;
                //Not Presidicted
                for (var i = 0; i < body.BioSignalCount; i++)
                {
                    body.OrganicScanItems.Add(new OrganicScanItem(body));
                    ret = true;
                }
                return (ret, newCodexEntries, newSpeciesEntries);
            }
            ProcessPredictions(body, predictions, ref newCodexEntries, ref newSpeciesEntries, codexStore);
            return (true, newCodexEntries, newSpeciesEntries);
        }

        /// <summary>
        /// Predicts again now that every body in the system has been found, as some species need a certain star or planet in the system.
        /// Only when nothing has been confirmed on the body yet
        /// </summary>
        /// <returns>True if the predictions changed</returns>
        public static bool RecheckExoPredictions(this SystemBody body, DateTime timeStamp, ExplorationCodexStore codexStore)
        {
            if (!body.CheckedForPredictions || body.BioSignalCount == 0 || body.ScanState >= ScanState.Dss
                || body.OrganicScanItems is not { Count: > 0 } items || items.Any(x => x.ScanStage != OrganicScanStage.Prediction))
                return false;

            var before = items.SelectMany(x => x.Variants).Select(x => (x.VariantCodex, x.Chance)).ToHashSet();
            var after = ExoData.GetPredictions(body.GetExoPlanet(timeStamp)).Values
                               .SelectMany(x => x).SelectMany(x => x.Variants).Select(x => (x.VariantCodex, x.Chance)).ToHashSet();

            if (before.SetEquals(after))
                return false;

            body.OrganicScanItems = null;
            body.GetExoPredictions(timeStamp, codexStore, true);
            return true;
        }

        private static ExoPlanet GetExoPlanet(this SystemBody body, DateTime timeStamp)
        {
            var isInsideNebula = false;

            //Electricae Radialem are found on icy bodies and need to be in a nebula, as do Bark Mounds which need volcanism
            if (body.PlanetClass == PlanetClass.IcyBody
                || body.Volcanism != Volcanism.None)
            {
                isInsideNebula = NebulaLookUp.IsInsideNebula(body.Owner.Position.X, body.Owner.Position.Y, body.Owner.Position.Z);
            }

            List<StarType> stars = body.GetGoverningStar();

            if (stars.Count == 0)
            {
                stars = [.. body.Owner.Bodies.Values.Where(x => x.IsStar).Select(x => x.StarType)];
            }

            var parentStars = body.GetParentStars();
            var systemStars = new HashSet<SystemStar>();
            var systemPlanets = new HashSet<PlanetClass>();
            var found = 0;

            foreach (var known in body.Owner.Bodies.Values)
            {
                if (known.IsStar)
                    systemStars.Add(new(known.StarType.IsCarbonStar() ? StarType.C : known.StarType == StarType.H ? StarType.H : known.StarType.NormalizeStarType(), known.StarLuminosity));
                else if (known.IsPlanet && known.PlanetClass != PlanetClass.Unknown)
                    systemPlanets.Add(known.PlanetClass);
                else
                    continue;
                found++;
            }

            var allBodiesKnown = body.Owner.AllBodiesFound || (body.Owner.DiscoveredBodyCount > 0 && found >= body.Owner.DiscoveredBodyCount);

            return new ExoPlanet(body.PlanetClass,
                                        body.Atmosphere,
                                        body.AtmosphereType,
                                        body.AtmosphereComposition ?? [],
                                        body.Volcanism,
                                        body.SurfaceGravity,
                                        body.SurfaceTemp,
                                        body.SurfacePressure / 101325, //convert to atm
                                        body.DistanceFromArrivalLs,
                                        body.OrbitalPeriod,
                                        body.Materials,
                                        stars,
                                        parentStars,
                                        (GalacticRegions)body.Owner.Region.Id,
                                        timeStamp,
                                        isInsideNebula,
                                        body.BioSignalCount,
                                        body.Owner.Address,
                                        systemStars,
                                        systemPlanets,
                                        allBodiesKnown,
                                        new(body.Owner.Position.X, body.Owner.Position.Y, body.Owner.Position.Z));
        }

        private static void ProcessPredictions(SystemBody body, Dictionary<string, List<ExoPrediction>> predictions, ref Dictionary<string, bool> newCodexEntries, ref Dictionary<string, bool> newSpeciesEntries, ExplorationCodexStore codexStore)
        {
            if (body.ScanState < ScanState.Dss)
            {
                ProcessPredictionsNoDssScan(body, predictions, ref newCodexEntries, ref newSpeciesEntries, codexStore);
                return;
            }

            body.OrganicScanItems ??= [];

            foreach (var prediction in predictions.Values)
            {
                foreach (var pred in prediction)
                {
                    pred.IsNewSpecies = codexStore.IsNewSpecies(pred.SpeciesCodex);

                    if (pred.IsNewSpecies && pred.IsUnlikely == false)
                    {
                        newSpeciesEntries.TryAdd(pred.FullName, false);
                    }

                    foreach (var variant in pred.Variants)
                    {
                        variant.NewCodexEntry = codexStore.IsNewCodex(variant.VariantCodex);

                        if (variant.NewCodexEntry && variant.Chance != VariantChance.Unlikely)
                        {
                            newCodexEntries.TryAdd($"{variant.EnglishName}", pred.IsNewSpecies);
                        }
                    }
                }

                var genusCodex = prediction.First().GenusCodex;
                var known = body.OrganicScanItems.FirstOrDefault(x => x.GenusCodex == genusCodex);

                //Incorrect Prediction
                if (known == null)
                {
                    foreach (var item in prediction)
                    {
                        body.OrganicScanItems.Add(new(item, body) { ScanStage = OrganicScanStage.Prediction });
                    }
                    continue;
                }

                if (known.ScanStage == OrganicScanStage.DSS)
                {
                    //remove the known item and replace it with predictions
                    body.OrganicScanItems.Remove(known);

                    var stage = prediction.Count == 1 ? OrganicScanStage.DSS : OrganicScanStage.MultiChoice;
                    foreach (var item in prediction)
                    {
                        body.OrganicScanItems.Add(new(item, body) { ScanStage = stage });
                    }
                    continue;
                }
                //Get this far and then we have a codex or tool scan
                foreach (var item in prediction)
                {
                    //we can ignore this prediction as it has been confirmed
                    if (string.Equals(item.SpeciesCodex, known.SpeciesCodex, StringComparison.InvariantCultureIgnoreCase))
                        continue;

                    //this is an incorrect species prediction
                    body.OrganicScanItems.Add(new(item, body) { ScanStage = OrganicScanStage.Prediction });
                }
            }
            body.UpdateBioMinMaxValue();
        }

        private static void ProcessPredictionsNoDssScan(SystemBody body, Dictionary<string, List<ExoPrediction>> predictions, ref Dictionary<string, bool> newCodexEntries, ref Dictionary<string, bool> newSpeciesEntries, ExplorationCodexStore codexStore)
        {
            body.OrganicScanItems ??= [];

            foreach (var prediction in predictions.Values)
            {
                foreach (var pred in prediction)
                {
                    pred.IsNewSpecies = codexStore.IsNewSpecies(pred.SpeciesCodex);

                    if (pred.IsNewSpecies && pred.IsUnlikely == false)
                    {
                        newSpeciesEntries.TryAdd(pred.FullName, false);
                    }

                    foreach (var variant in pred.Variants)
                    {
                        variant.NewCodexEntry = codexStore.IsNewCodex(variant.VariantCodex);

                        if (variant.NewCodexEntry && variant.Chance != VariantChance.Unlikely)
                        {
                            newCodexEntries.TryAdd($"{variant.EnglishName}", pred.IsNewSpecies);
                        }
                    }

                    var known = body.OrganicScanItems.FirstOrDefault(x => x.SpeciesCodex == pred.SpeciesCodex && x.ScanStage != OrganicScanStage.Prediction);
                    if (known is not null)
                    {
                        known.UpdateFromPrediction(pred);
                        continue;
                    }
                    body.OrganicScanItems.Add(new(pred, body));
                }
            }

            //The unlikely ones aren't shown, so they don't stand for a signal
            var shown = predictions.Values.Count(x => x.Any(y => y.IsUnlikely == false));

            if (shown < body.BioSignalCount)
            {
                //Add Not Predicted
                for (int i = shown; i < body.BioSignalCount; i++)
                {
                    body.OrganicScanItems.Add(new(body));
                }
            }

            body.UpdateBioMinMaxValue();
        }
        #endregion

        /// <summary>What the biology on a body could sell for</summary>
        /// <param name="baseValues">Only counts the first logged bonus for what has been sampled, see <see cref="Models.Settings.ExoViewSettings.ShowBaseValues"/></param>
        public static (long Min, long Max) GetExoValueRange(this SystemBody body, bool baseValues, bool wasFootfalled)
        {
            if (baseValues)
            {
                var bonus = body.OrganicScanItems?.Where(x => x.IsFirstLogged).Sum(x => x.Value * 4L) ?? 0;
                return (body.MinExoValue + bonus, body.MaxExoValue + bonus);
            }
            // The first to walk on it is paid five times as much
            var times = wasFootfalled ? 1 : 5;
            return (body.MinExoValue * times, body.MaxExoValue * times);
        }

        public static void UpdateBioMinMaxValue(this SystemBody body)
        {
            if (body.OrganicScanItems == null || body.OrganicScanItems.Count == 0 || body.BioSignalCount <= 0)
                return;

            var genusGroups = body.OrganicScanItems
                .Where(x => x.ScanStage != OrganicScanStage.None && x.IsHidden == false && x.IsLessLikely == false)
                .GroupBy(x => x.GenusCodex)
                .Select(g =>
                {
                    var confirmedItems = g.Where(x => x.ScanStage != OrganicScanStage.Prediction).ToList();

                    if (confirmedItems.Count > 0)
                    {
                        // If the player scanned/sampled a specific species (> DSS), ignore any leftover Prediction items in that genus
                        var exactSpecies = confirmedItems.Where(x => x.ScanStage > OrganicScanStage.DSS).ToList();
                        var pool = exactSpecies.Count > 0 ? exactSpecies : confirmedItems;

                        return new
                        {
                            IsConfirmed = true,
                            Min = pool.Min(x => x.Value),
                            Max = pool.Max(x => x.Value)
                        };
                    }

                    return new
                    {
                        IsConfirmed = false,
                        Min = g.Min(x => x.Value),
                        Max = g.Max(x => x.Value)
                    };
                })
                .ToList();

            if (genusGroups.Count == 0)
                return;

            // Lock in all confirmed genera first (DSS, MultiChoice, Codex, Log, Sample, Analyse)
            var confirmed = genusGroups.Where(x => x.IsConfirmed).ToList();
            long confirmedMin = confirmed.Sum(x => x.Min);
            long confirmedMax = confirmed.Sum(x => x.Max);

            int remainingSlots = Math.Max(0, body.BioSignalCount - confirmed.Count);

            // Once DSS is complete, ignore any ruled-out Prediction items
            if (remainingSlots == 0 || body.ScanState >= ScanState.Dss)
            {
                body.MinExoValue = confirmedMin;
                body.MaxExoValue = confirmedMax;
                return;
            }

            // Before DSS, fill remaining bio slots with the lowest/highest predicted genera
            var unconfirmed = genusGroups.Where(x => !x.IsConfirmed).ToList();

            body.MinExoValue = confirmedMin + unconfirmed
                .Select(x => x.Min)
                .OrderBy(v => v)
                .Take(remainingSlots)
                .Sum();

            body.MaxExoValue = confirmedMax + unconfirmed
                .Select(x => x.Max)
                .OrderByDescending(v => v)
                .Take(remainingSlots)
                .Sum();
        }
    }
}
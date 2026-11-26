using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Stores;
using ODExobiology;
using ODMVVM.Helpers;

namespace ODEliteTracker.Extensions
{
    public static class SystemBodyExtentions
    {
        #region Governing Star
        private const double Stefan_Boltzmann_Constant = 5.6703744191844294E-08;
        private static readonly IReadOnlyList<StarType> variantStars =
        [
            StarType.A,
            StarType.AeBe,
            StarType.B,
            StarType.D,
            StarType.F,
            StarType.G,
            StarType.K,
            StarType.L,
            StarType.M,
            StarType.N,
            StarType.O,
            StarType.T,
            StarType.TTS,
            StarType.W,
            StarType.Y,
        ];

        public static List<StarType> GetGoverningStar(this SystemBody body)
        {
            var relevantStars = body.Owner.Bodies.Where(x => x.Value.IsStar && x.Value.ValidStar()).ToDictionary(x => x.Value.BodyId, x => x.Value);

            //One valid star in system just assume it is that one
            if (relevantStars.Count == 1)
            {
                var star = relevantStars.First().Value.StarType;

                return body.ReturnStar(star);
            }

            var maxFluxLuminosity = 0d;
            StarType ret = StarType.Unknown;

            foreach (var star in relevantStars.Values)
            {
                var commonParent = FindCommonParent(body, star, relevantStars);

                if (commonParent != null)
                {
                    var distanceBodyParent = GetDistanceToParent(body, commonParent, relevantStars);
                    var distanceStarParent = GetDistanceToParent(star, commonParent, distanceBodyParent, relevantStars);

                    var totalDistance = 0d;

                    foreach (var distance in distanceStarParent.Keys)
                    {
                        totalDistance += distanceStarParent[distance];
                    }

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
                    var fluxLuminosity = 4d * Math.PI * Math.Pow(star.Radius, 2d) * Stefan_Boltzmann_Constant
                            * Math.Pow(star.SurfaceTemp, 4d) / (4d * Math.PI * Math.Pow(totalDistance, 2d));

                    if (fluxLuminosity > maxFluxLuminosity)
                    {
                        maxFluxLuminosity = fluxLuminosity;
                        ret = star.StarType;
                    }
                }
            }
            body.GoverningStar = ret;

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

        public static bool ValidStar(this SystemBody body)
        {
            if (variantStars.Contains(body.StarType))
            {
                return true;
            }

            if (Enum.TryParse<StarType>(body.StarType.ToString().FirstOrDefault().ToString(), out var result))
            {
                return variantStars.Contains(result);
            }

            return variantStars.Contains(body.StarType);
        }

        public static List<StarType> ReturnStar(this SystemBody body, StarType star)
        {
            body.GoverningStar = star;

            if (variantStars.Contains(star))
            {
                return [star];
            }
            //change stars to generic class.  Such asa DC white dwarf to D white dwarf
            if (Enum.TryParse<StarType>(star.ToString().FirstOrDefault().ToString(), out var result))
            {
                return [result];
            }

            return [star];
        }

        private static Dictionary<int, double> GetDistanceToParent(SystemBody body, SystemBody parent, Dictionary<int, SystemBody> starsInSystem)
        {
            return GetDistanceToParent(body, parent, [], starsInSystem);
        }

        private static Dictionary<int, double> GetDistanceToParent(SystemBody body, SystemBody parent, Dictionary<int, double> current, Dictionary<int, SystemBody> starsInSystem)
        {
            var parents = GetParentsList(body, true, starsInSystem);

            for (var i = 0; i < parents.Count; i++)
            {
                var body1 = parents[i];
                var body2 = i + 1 < parents.Count ? parents[i + 1] : null;

                if (body1.BodyId == parent.BodyId)
                {
                    return current;
                }
                var id = body2 == null ? -1 : body2.BodyId;

                if (current.ContainsKey(id))
                {
                    current[id] += body1.SemiMajorAxis;
                    continue;
                }

                current.Add(id, body1.SemiMajorAxis);
            }


            foreach (var bod in parents)
            {
                if (bod.BodyId == parent.BodyId)
                {
                    return current;
                }

                if (current.ContainsKey(bod.BodyId))
                {
                    current[bod.BodyId] += bod.SemiMajorAxis;
                    continue;
                }

                current.Add(bod.BodyId, bod.SemiMajorAxis);
            }
            return current;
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
                            if(systemBody.Owner.Bodies.TryGetValue(parent.BodyID, out var scanned))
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
            var parents = body.Parents?.Where(x => x.Type == ParentType.Star).Select(x => x.BodyID);

            if (parents is null)
                return [];

            var stars = body.Owner.Bodies.Values.Where(x => parents.Contains(x.BodyId) && x.ValidStar());

            var ret = new List<StarType>();

            foreach (var star in stars)
            {
                var validStar = star.ReturnStar(star.StarType);
                ret.Add(validStar.FirstOrDefault());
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

            var isInsideNebula = false;

            //Electricae Radialem are found on icy bodies and need to be in a nebula
            if (body.PlanetClass == PlanetClass.IcyBody)
            {
                isInsideNebula = NebulaLookUp.IsInsideNebula(body.Owner.Position.X, body.Owner.Position.Y, body.Owner.Position.Z);
            }

            List<StarType> stars = body.GetGoverningStar();

            if (stars.Count == 0)
            {
                stars = [.. body.Owner.Bodies.Values.Where(x => x.IsStar).Select(x => x.StarType)];
            }

            var parentStars = body.GetParentStars();

            var planet = new ExoPlanet(body.PlanetClass,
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
                                        body.Owner.Address);

            var predictions = ExoData.GetPredictions(planet);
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

                    if (pred.IsNewSpecies)
                    {
                        newSpeciesEntries.TryAdd($"{pred.GenusEnglishName} {pred.SpeciesEnglishName}", false);
                    }

                    foreach (var variant in pred.Variants)
                    {
                        variant.NewCodexEntry = codexStore.IsNewCodex(variant.VariantCodex);

                        if (variant.NewCodexEntry)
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
                        body.OrganicScanItems.Add(new(item, body) {  ScanStage = OrganicScanStage.Prediction });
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
                        body.OrganicScanItems.Add(new(item, body) {  ScanStage = stage });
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

                    if (pred.IsNewSpecies)
                    {
                        newSpeciesEntries.TryAdd($"{pred.GenusEnglishName} {pred.SpeciesEnglishName}", false);
                    }

                    foreach (var variant in pred.Variants)
                    {
                        variant.NewCodexEntry = codexStore.IsNewCodex(variant.VariantCodex);

                        if (variant.NewCodexEntry)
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

                if (predictions.Values.Count < body.BioSignalCount)
                {
                    //Add Not Predicted
                    for (int i = predictions.Values.Count; i < body.BioSignalCount; i++)
                    {
                        body.OrganicScanItems.Add(new(body));
                    }
                }               
            }
            body.UpdateBioMinMaxValue();
        }
        #endregion

        public static void UpdateBioMinMaxValue(this SystemBody body)
        {
            if (body.OrganicScanItems == null || body.OrganicScanItems.Count == 0)
                return;

            if (body.ScanState == ScanState.Dss)
            {
                body.MinExoValue = MathHelpers.GetMinSumOfValues([.. body.OrganicScanItems.Where(x => x.ScanStage != OrganicScanStage.Prediction)
                   .GroupBy(x => x.GenusCodex,
                      (k, g) => g.Aggregate((a, x) => x.Value < a.Value ? x : a))
                  .Select(x => x.Value)], body.BioSignalCount);

                body.MaxExoValue = MathHelpers.GetMaxSumOfValues([.. body.OrganicScanItems.Where(x => x.ScanStage != OrganicScanStage.Prediction)
                    .GroupBy(x => x.GenusCodex,
                            (k, g) => g.Aggregate((a, x) => x.Value > a.Value ? x : a))
                        .Select(x => x.Value)], body.BioSignalCount);

                return;
            }

            body.MinExoValue = MathHelpers.GetMinSumOfValues([.. body.OrganicScanItems.GroupBy(x => x.GenusCodex,
                        (k, g) => g.Aggregate((a, x) => x.Value < a.Value ? x : a))
                    .Select(x => x.Value)], body.BioSignalCount);

            body.MaxExoValue = MathHelpers.GetMaxSumOfValues([.. body.OrganicScanItems.GroupBy(x => x.GenusCodex,
                        (k, g) => g.Aggregate((a, x) => x.Value > a.Value ? x : a))
                    .Select(x => x.Value)], body.BioSignalCount);
        }
    }
}

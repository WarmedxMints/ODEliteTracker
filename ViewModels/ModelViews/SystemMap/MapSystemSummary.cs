using EliteJournalReader;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODMVVM.Helpers;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    /// <param name="IsDone">Null for one that is only for information.</param>
    public sealed record MapSummaryItem(string Text, bool? IsDone, string? ToolTip = null);

    /// <summary>A body with something left to do at it.</summary>
    /// <param name="Mapping">What mapping it is worth, or null if it isn't worth doing.</param>
    /// <param name="Biology">How much of it has been sampled, or null if there is nothing left to.</param>
    public sealed record MapWorthwhileBody(int Id, string Name, string Type, double Distance, uint MappedValue, string? Mapping, string? Biology)
    {
        public string DistanceText => $"{Distance:N0} ls";
        /// <summary>Its number in the route, or null if it isn't in one.</summary>
        public string? Stop { get; init; }
        /// <summary>Where the route comes from to get here.</summary>
        public string? From { get; init; }
        /// <summary>How far that is, and how long it takes.</summary>
        public string? Leg { get; init; }
    }

    /// <summary>What there is left to do in a system, and what scanning it is worth.</summary>
    public static class MapSystemSummary
    {
        /// <param name="isCurrent">The user is there, so what they haven't scanned matters even if that is all of it.</param>
        public static IReadOnlyList<MapSummaryItem> Create(StarSystem? system, IReadOnlyList<SystemBody> allBodies, IReadOnlyList<MapWorthwhileBody> worthwhile, bool isCurrent, ExplorationViewSettings settings)
        {
            var bodies = allBodies.Where(x => x.IsStar || x.IsPlanet).ToList();
            if (system is null || bodies.Count == 0 && !isCurrent)
                return [];

            var ret = new List<MapSummaryItem>();
            var scanned = bodies.Count(IsScanned);
            var total = system.DiscoveredBodyCount;
            var foundAll = system.AllBodiesFound || total > 0 && scanned >= total;

            if (isCurrent || scanned > 0 || total > 0)
            {
                ret.Add(total > 0 ? new(Loc.Get("Discovery scan done"), true) : new(Loc.Get("No discovery scan yet"), false));
                if (foundAll)
                    ret.Add(new(Loc.Get("All bodies found"), true));
                else if (total > 0)
                    ret.Add(new(Loc.Format($"{scanned} of {total} bodies scanned"), false));
            }

            AddMapping(ret, bodies, worthwhile, settings);
            AddBiology(ret, bodies, worthwhile);
            AddValues(ret, bodies, settings.IgnoredCartoDate);
            return ret;
        }

        private static bool IsScanned(SystemBody body) => body.ScanState >= ScanState.Fss;

        /// <summary>The bodies worth going to, nearest first.</summary>
        public static IReadOnlyList<MapWorthwhileBody> GetWorthwhile(IReadOnlyList<SystemBody> bodies, ExplorationViewSettings settings)
        {
            var ret = new List<MapWorthwhileBody>();
            foreach (var body in bodies.Where(x => x.IsPlanet))
            {
                var value = GetMappedValue(body);
                var isWorthMapping = value >= settings.WorthMappingValue
                                     && body.ScanState != ScanState.Dss && body.BodyDataState != DataState.SoldDSS
                                     && (settings.WorthMappingDistance == 0 || body.DistanceFromArrivalLs <= settings.WorthMappingDistance);
                var hasBiology = body.ScannedExoCount < body.BioSignalCount;

                if (isWorthMapping || hasBiology)
                {
                    ret.Add(new(body.BodyId, GetName(body), MapBodyDetailsVM.GetType(body), body.DistanceFromArrivalLs, value,
                                isWorthMapping ? Loc.Format($"{value:N0} cr") : null, hasBiology ? GetBiology(body) : null));
                }
            }
            return [.. ret.OrderBy(x => x.Distance).ThenBy(x => x.Id)];
        }

        private static string GetBiology(SystemBody body)
        {
            var sampled = Loc.Format($"{body.ScannedExoCount} of {body.BioSignalCount} sampled");
            if (body.MaxExoValue <= 0)
                return sampled;

            // The first to walk on it is paid five times as much
            var bonus = body.WasFootfalled ? 1 : 5;
            var most = EliteHelpers.FormatNumber(body.MaxExoValue * bonus);
            return body.MinExoValue == body.MaxExoValue ? $"{sampled}, {most}" : $"{sampled}, {EliteHelpers.FormatNumber(body.MinExoValue * bonus)} - {most}";
        }

        private static void AddMapping(List<MapSummaryItem> items, List<SystemBody> bodies, IReadOnlyList<MapWorthwhileBody> worthwhile, ExplorationViewSettings settings)
        {
            if (!bodies.Exists(x => x.IsPlanet))
                return;

            var count = worthwhile.Count(x => x.Mapping is not null);
            items.Add(count == 0
                ? new(Loc.Get("Nothing left worth mapping"), true, Loc.Format($"Nothing unmapped here is worth {settings.WorthMappingValue:N0} cr or more. You can change that in the Exploration options."))
                : new(Loc.Count(count, $"{count} body worth mapping", $"{count} bodies worth mapping"), false));
        }

        private static uint GetMappedValue(SystemBody body)
        {
            // The websites don't say whether anybody has mapped it, so take it that they have
            return IsScanned(body)
                ? body.MappedValue
                : MathsHelpers.GetBodyValue(DateTime.UtcNow, StarType.Unknown, body.PlanetClass, null, body.MassEM, true, true, body.Terraformable, true, true, true);
        }

        private static void AddBiology(List<MapSummaryItem> items, List<SystemBody> bodies, IReadOnlyList<MapWorthwhileBody> worthwhile)
        {
            if (!bodies.Exists(x => x.BioSignalCount > 0))
                return;

            var count = worthwhile.Count(x => x.Biology is not null);
            items.Add(count == 0
                ? new(Loc.Get("All biology sampled"), true)
                : new(Loc.Count(count, $"{count} body with biology to sample", $"{count} bodies with biology to sample"), false));
        }

        private static void AddValues(List<MapSummaryItem> items, List<SystemBody> bodies, DateTime ignoredDate)
        {
            var unsold = bodies.Sum(x => (long)x.GetCommanderSaleValue(ignoredDate));
            if (unsold > 0)
                items.Add(new(Loc.Format($"Unsold: {unsold:N0} cr"), null, Loc.Get("What your unsold scans of this system are likely to pay at a station")));

            var possible = bodies.Sum(x => (long)x.GetPossibleSaleValue());
            if (possible > unsold)
                items.Add(new(Loc.Format($"All mapped: {possible:N0} cr"), null, Loc.Get("What the known bodies here are likely to pay at a station with all of them scanned and mapped, leaving out what you have already sold")));
        }

        private static string GetName(SystemBody body) => string.IsNullOrEmpty(body.BodyNameLocal) ? body.BodyName : body.BodyNameLocal;
    }
}

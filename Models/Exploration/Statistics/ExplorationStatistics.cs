using ODEliteTracker.Localisation;

namespace ODEliteTracker.Models.Exploration.Statistics
{
    /// <summary>Everything the statistics tab shows for one range of dates.</summary>
    public sealed class ExplorationStatistics
    {
        public required IReadOnlyList<StatisticTile> Tiles { get; init; }
        public required IReadOnlyList<StatisticRow> Planets { get; init; }
        public required IReadOnlyList<StatisticRow> Stars { get; init; }
        public required IReadOnlyList<StatisticRow> Biology { get; init; }
        public required IReadOnlyList<StatisticRow> Systems { get; init; }
        public required IReadOnlyList<StatisticRow> Notable { get; init; }
        public required IReadOnlyList<StatisticRow> Records { get; init; }
        public required IReadOnlyList<StatisticRow> Codex { get; init; }
    }

    /// <summary>One of the totals along the top.</summary>
    public sealed record StatisticTile(string Name, string Value, string Note);

    /// <summary>One line of a breakdown, with the places it counted.</summary>
    public sealed class StatisticRow(string key, string name, IReadOnlyList<StatisticLocation> locations)
    {
        public string Key { get; } = key;
        public string Name { get; } = name;
        public IReadOnlyList<StatisticLocation> Locations { get; } = locations;
        /// <summary>Part of the row above it, such as a species of a genus.</summary>
        public bool IsChild { get; init; }
        /// <summary>For records, where the value matters rather than how many there are.</summary>
        public string Text { get; init; } = string.Empty;
        public int Count { get; } = locations.Count;
        public int Terraformable { get; } = locations.Count(x => x.IsTerraformable);
        public int Mapped { get; } = locations.Count(x => x.IsMapped);
        public int FirstDiscovered { get; } = locations.Count(x => x.IsFirstDiscovered);
        public int FirstMapped { get; } = locations.Count(x => x.IsFirstMapped);
        public int FirstLogged { get; } = locations.Count(x => x.IsFirstLogged);
        public int FullyScanned { get; } = locations.Count(x => x.IsFullyScanned);
        public long Value { get; } = locations.Sum(x => x.Value);
    }

    /// <summary>A system, body or biological that was counted.</summary>
    public sealed class StatisticLocation
    {
        public required ulong SystemAddress { get; init; }
        public required string SystemName { get; init; }
        /// <summary>Empty for a system.</summary>
        public string BodyName { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public required DateTime Time { get; init; }
        public long Value { get; init; }
        public bool IsTerraformable { get; init; }
        public bool IsMapped { get; init; }
        public bool IsFirstDiscovered { get; init; }
        public bool IsFirstMapped { get; init; }
        public bool IsFirstLogged { get; init; }
        public bool IsFullyScanned { get; init; }

        public bool HasBody => BodyName.Length > 0;
        public string Name => BodyName.Length > 0 ? BodyName : SystemName;
        public string DisplayTime => Time.ToLocalTime().ToString("g");
        public string GameTime => Loc.Format($"{Time.AddYears(1286):dd MMM yyyy HH:mm} game time");

        /// <summary>The same place, described as something else.</summary>
        public StatisticLocation With(string detail) => new()
        {
            SystemAddress = SystemAddress,
            SystemName = SystemName,
            BodyName = BodyName,
            Detail = detail,
            Time = Time,
            Value = Value,
            IsTerraformable = IsTerraformable,
            IsMapped = IsMapped,
            IsFirstDiscovered = IsFirstDiscovered,
            IsFirstMapped = IsFirstMapped,
            IsFirstLogged = IsFirstLogged,
            IsFullyScanned = IsFullyScanned,
        };
    }
}

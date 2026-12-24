using ODEliteTracker.Extensions;
using ODEliteTracker.Localisation;
using ODMVVM.ViewModels;
using System.ComponentModel;

namespace ODEliteTracker.Models.CommanderLogs
{
    public enum FlightEvent
    {
        Jump,
        Docked,
        [Description("Carrier Jump")]
        CarrierJump
    }

    public enum MissionState
    {
        Active,
        Completed,
        Failed,
        Abandoned,
        Expired
    }

    public enum CombatEvent
    {
        [Description("Interdicted by")]
        Interdicted,
        [Description("Escaped an interdiction by")]
        Escaped,
        [Description("You interdicted")]
        Interdiction,
        [Description("You failed to interdict")]
        InterdictionFailed,
        [Description("Destroyed by")]
        DestroyedBy,
        [Description("Destroyed")]
        Died,
        [Description("You destroyed")]
        Destroyed
    }

    public readonly record struct LogPosition(double X, double Y, double Z)
    {
        public double DistanceTo(LogPosition other)
            => Math.Sqrt(Math.Pow(X - other.X, 2) + Math.Pow(Y - other.Y, 2) + Math.Pow(Z - other.Z, 2));
    }

    public abstract class LogRow : ODObservableObject
    {
        public required DateTime Time { get; init; }
        /// <summary>For events in the same second.</summary>
        public required int Order { get; init; }
        public required string SystemName { get; init; }
        public required string StationName { get; init; }

        public bool HasSystem => SystemName.Length > 0;
        public string Location => SystemName.Length == 0 ? StationName : StationName.Length == 0 ? SystemName : $"{SystemName} - {StationName}";

        public static string GetDisplayTime(DateTime time) => time.ToLocalTime().ToString("g");
        public static string GetGameTime(DateTime time) => Loc.Format($"{time.AddYears(1286):dd MMM yyyy HH:mm} game time");

        public abstract bool Matches(string search);

        protected static bool Contains(string text, string search) => text.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }

    public sealed class FlightLogRow : LogRow
    {
        public required FlightEvent Event { get; init; }
        public required string Ship { get; init; }
        public required string ShipType { get; init; }
        public LogPosition? Position { get; init; }
        /// <summary>How far the jump was.</summary>
        public double? Jump { get; init; }

        public string EventName => Event.GetText();
        public string DisplayTime => GetDisplayTime(Time);
        public string GameTime => GetGameTime(Time);

        private double? distance;
        /// <summary>From where the commander is now.</summary>
        public double? Distance { get => distance; private set => SetProperty(ref distance, value); }

        public void UpdateDistance(LogPosition? current)
            => Distance = current is { } from && Position is { } position ? from.DistanceTo(position) : null;

        public override bool Matches(string search) => Contains(Location, search) || Contains(Ship, search) || Contains(ShipType, search);
    }

    public sealed class MissionLogRow : LogRow
    {
        public required ulong MissionId { get; init; }
        public required string Name { get; init; }
        public string Faction { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public string Target { get; set; } = string.Empty;
        public string Cargo { get; set; } = string.Empty;
        public string Rewards { get; set; } = string.Empty;
        public string Influence { get; set; } = string.Empty;
        public string Reputation { get; set; } = string.Empty;
        public int Passengers { get; set; }
        public long Reward { get; set; }
        public long Donated { get; set; }
        public DateTime? Accepted { get; set; }
        public DateTime? Expiry { get; set; }
        public DateTime? Finished { get; private set; }

        private MissionState state;
        public MissionState State => state == MissionState.Active && Expiry < DateTime.UtcNow ? MissionState.Expired : state;

        public string StateName => State.GetText();
        public DateTime LastChange => Finished ?? Time;
        public string DisplayTime => GetDisplayTime(LastChange);
        public string GameTime => GetGameTime(LastChange);

        private bool isExpanded;
        public bool IsExpanded
        {
            get => isExpanded;
            set
            {
                if (SetProperty(ref isExpanded, value))
                    OnPropertyChanged(nameof(Details));
            }
        }

        /// <summary>Made when asked for, as few are ever opened.</summary>
        public IReadOnlyList<LogLine> Details => IsExpanded ? GetDetails() : [];

        public void Finish(MissionState result, DateTime time)
        {
            state = result;
            Finished = time;
        }

        public void Refresh() => OnPropertyChanged(string.Empty);

        public override bool Matches(string search) => Contains(Name, search) || Contains(Location, search) || Contains(Faction, search) || Contains(Destination, search);

        private List<LogLine> GetDetails()
        {
            var lines = new List<LogLine>();
            void Add(string name, string value)
            {
                if (value.Length > 0)
                    lines.Add(new(name, value));
            }

            Add(Loc.Get("Faction"), Faction);
            Add(Loc.Get("Destination"), Destination);
            Add(Loc.Get("Target"), Target);
            Add(Loc.Get("Cargo"), Cargo);
            Add(Loc.Get("Passengers"), Passengers > 0 ? Passengers.ToString("N0") : string.Empty);
            Add(Loc.Get("Reward"), Reward > 0 ? $"{Reward:N0} cr" : string.Empty);
            Add(Loc.Get("Donated"), Donated > 0 ? $"{Donated:N0} cr" : string.Empty);
            Add(Loc.Get("Other Rewards"), Rewards);
            Add(Loc.Get("Influence"), Influence);
            Add(Loc.Get("Reputation"), Reputation);
            Add(Loc.Get("Accepted"), Accepted is { } accepted ? GetDisplayTime(accepted) : string.Empty);
            Add(Loc.Get("Expires"), Finished is null && Expiry is { } expiry ? GetDisplayTime(expiry) : string.Empty);
            return lines;
        }
    }

    public sealed class CombatLogRow : LogRow
    {
        public required CombatEvent Event { get; init; }
        public required string Name { get; init; }
        public required bool IsPlayer { get; init; }
        public bool IsThargoid { get; init; }
        /// <summary>The ship or rank, where the game says.</summary>
        public string Ship { get; init; } = string.Empty;
        public string Rank { get; init; } = string.Empty;
        public string Faction { get; init; } = string.Empty;
        public bool Submitted { get; init; }

        public string EventName => Event.GetText();
        public string Tag => Name.Length == 0 || IsThargoid ? string.Empty : IsPlayer ? "CMDR" : "NPC";
        public string Note => Submitted ? Loc.Get("Submitted") : string.Empty;
        /// <summary>The commander came off better.</summary>
        public bool IsGood => Event is CombatEvent.Escaped or CombatEvent.Interdiction or CombatEvent.Destroyed;
        public string DisplayTime => GetDisplayTime(Time);
        public string GameTime => GetGameTime(Time);

        public override bool Matches(string search) => Contains(Name, search) || Contains(Location, search) || Contains(Ship, search) || Contains(Faction, search);
    }

    public sealed record LogLine(string Name, string Value);

    /// <summary>A heading with lines under it.</summary>
    public sealed record LogGroup(string Name, IReadOnlyList<LogLine> Lines)
    {
        /// <summary>Shares groups out between columns of about the same length, keeping them roughly in order.</summary>
        public static IReadOnlyList<IReadOnlyList<LogGroup>> Share(IEnumerable<LogGroup> groups, int columns)
        {
            var shared = Enumerable.Range(0, columns).Select(_ => new List<LogGroup>()).ToList();
            // The heading and the space around it are worth about two lines
            foreach (var group in groups)
                shared.MinBy(x => x.Sum(y => y.Lines.Count + 2))!.Add(group);
            return shared;
        }
    }
}

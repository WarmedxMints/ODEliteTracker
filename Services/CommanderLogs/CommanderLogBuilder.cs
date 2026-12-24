using EliteJournalReader;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.CommanderLogs;

namespace ODEliteTracker.Services.CommanderLogs
{
    /// <summary>
    /// Makes the flight, mission and combat logs. They are made together, as they all need to know where the commander was.
    /// Events have to be added in the order they happened. Not thread safe.
    /// </summary>
    public sealed class CommanderLogBuilder(Func<string, string?> getCarrierName)
    {
        /// <summary>The events needed, and how much of each. Zero is all of it.</summary>
        public static IReadOnlyDictionary<JournalTypeEnum, int> EventTypes { get; } = new Dictionary<JournalTypeEnum, int>
        {
            // What is needed comes before the factions, which are most of the event
            [JournalTypeEnum.FSDJump] = 1300,
            [JournalTypeEnum.Docked] = 700,
            [JournalTypeEnum.Loadout] = 400,
            [JournalTypeEnum.Location] = 0,
            [JournalTypeEnum.CarrierJump] = 0,
            [JournalTypeEnum.SetUserShipName] = 0,
            [JournalTypeEnum.MissionAccepted] = 0,
            [JournalTypeEnum.MissionCompleted] = 0,
            [JournalTypeEnum.MissionFailed] = 0,
            [JournalTypeEnum.MissionAbandoned] = 0,
            [JournalTypeEnum.MissionRedirected] = 0,
            [JournalTypeEnum.Interdicted] = 0,
            [JournalTypeEnum.EscapeInterdiction] = 0,
            [JournalTypeEnum.Interdiction] = 0,
            [JournalTypeEnum.Died] = 0,
            [JournalTypeEnum.PVPKill] = 0,
        };

        // Tens of thousands of rows use the same few names
        private readonly Dictionary<string, string> names = new(StringComparer.Ordinal);
        private readonly Dictionary<string, LogPosition> positions = [];
        private readonly Dictionary<ulong, MissionLogRow> missions = [];
        private string systemName = string.Empty;
        private string stationName = string.Empty;
        private string shipName = string.Empty;
        private string shipType = string.Empty;
        private string shipId = string.Empty;
        private int order;

        public List<FlightLogRow> Flights { get; } = [];
        public List<MissionLogRow> Missions { get; } = [];
        public List<CombatLogRow> Combat { get; } = [];

        /// <summary>Where the commander is after the last event.</summary>
        public LogPosition? Position { get; private set; }

        /// <summary>The mission the last event changed, if it was already listed.</summary>
        public MissionLogRow? ChangedMission { get; private set; }

        public void Add(LogEvent evt)
        {
            order++;
            ChangedMission = null;

            switch (evt.Type)
            {
                case JournalTypeEnum.FSDJump:
                    var from = Position;
                    SetSystem(evt);
                    stationName = string.Empty;
                    AddFlight(evt, FlightEvent.Jump, from);
                    break;
                case JournalTypeEnum.CarrierJump:
                    from = Position;
                    SetSystem(evt);
                    stationName = IsDocked(evt) ? GetStation(evt) : string.Empty;
                    AddFlight(evt, FlightEvent.CarrierJump, from);
                    break;
                case JournalTypeEnum.Location:
                    SetSystem(evt);
                    stationName = IsDocked(evt) ? GetStation(evt) : string.Empty;
                    break;
                case JournalTypeEnum.Docked:
                    // The game leaves these blank for crew on another commander's ship
                    if (evt["StationName"].Length == 0)
                        break;
                    var name = evt["StarSystem"];
                    if (name.Length > 0 && name != systemName)
                    {
                        systemName = Keep(name);
                        Position = positions.TryGetValue(name, out var known) ? known : null;
                    }
                    stationName = GetStation(evt);
                    AddFlight(evt, FlightEvent.Docked, null);
                    break;
                case JournalTypeEnum.Loadout:
                    shipId = evt["ShipID"];
                    SetShip(evt["Ship"], evt["ShipName"]);
                    break;
                case JournalTypeEnum.SetUserShipName:
                    if (evt["ShipID"] == shipId)
                        SetShip(evt["Ship"], evt["UserShipName"]);
                    break;
                case JournalTypeEnum.MissionAccepted:
                    AcceptMission(evt);
                    break;
                case JournalTypeEnum.MissionCompleted:
                    CompleteMission(evt);
                    break;
                case JournalTypeEnum.MissionFailed:
                    EndMission(evt, MissionState.Failed);
                    break;
                case JournalTypeEnum.MissionAbandoned:
                    EndMission(evt, MissionState.Abandoned);
                    break;
                case JournalTypeEnum.MissionRedirected:
                    if (missions.TryGetValue(evt.GetId("MissionID"), out var redirected))
                    {
                        redirected.Destination = GetDestination(evt["NewDestinationSystem"], evt["NewDestinationStation"]);
                        ChangedMission = redirected;
                    }
                    break;
                case JournalTypeEnum.Interdicted:
                    AddCombat(evt, CombatEvent.Interdicted, evt["Interdictor"], evt["Interdictor_Localised"]);
                    break;
                case JournalTypeEnum.EscapeInterdiction:
                    AddCombat(evt, CombatEvent.Escaped, evt["Interdictor"], evt["Interdictor_Localised"]);
                    break;
                case JournalTypeEnum.Interdiction:
                    AddCombat(evt, evt.IsTrue("Success") ? CombatEvent.Interdiction : CombatEvent.InterdictionFailed, evt["Interdicted"], evt["Interdicted_Localised"]);
                    break;
                case JournalTypeEnum.PVPKill:
                    Combat.Add(new()
                    {
                        Time = evt.Time,
                        Order = order,
                        SystemName = systemName,
                        StationName = string.Empty,
                        Event = CombatEvent.Destroyed,
                        Name = evt["Victim"],
                        IsPlayer = true,
                        Rank = GetRank(evt["CombatRank"])
                    });
                    break;
                case JournalTypeEnum.Died:
                    AddDeath(evt);
                    break;
            }
        }

        #region Places and ships
        private void SetSystem(LogEvent evt)
        {
            systemName = Keep(evt["StarSystem"]);
            Position = null;
            if (evt.GetList("StarPos") is { Count: 3 } list)
            {
                var position = new LogPosition((double)list[0], (double)list[1], (double)list[2]);
                positions[systemName] = position;
                Position = position;
            }
        }

        private static bool IsDocked(LogEvent evt) => evt.IsTrue("Docked") || (evt.Type == JournalTypeEnum.CarrierJump && evt["StationName"].Length > 0);

        private string GetStation(LogEvent evt)
        {
            var name = LogNames.GetStation(evt["StationName"], evt["StationName_Localised"]);
            // The journal only has a carrier's ID here
            if (evt["StationType"] == "FleetCarrier" && getCarrierName(name) is { Length: > 0 } carrier)
                name = carrier;
            return Keep(name);
        }

        private void SetShip(string type, string name)
        {
            shipType = Keep(LogNames.GetTarget(type, null));
            shipName = string.IsNullOrWhiteSpace(name) ? shipType : Keep(name.Trim());
        }

        private string Keep(string text)
        {
            if (names.TryGetValue(text, out var kept))
                return kept;
            names[text] = text;
            return text;
        }

        private void AddFlight(LogEvent evt, FlightEvent type, LogPosition? from)
        {
            var isTaxi = evt.IsTrue("Taxi");
            Flights.Add(new()
            {
                Time = evt.Time,
                Order = order,
                Event = type,
                SystemName = systemName,
                StationName = stationName,
                Position = Position,
                Jump = type == FlightEvent.Docked ? null
                    : double.TryParse(evt["JumpDist"], System.Globalization.CultureInfo.InvariantCulture, out var jump) ? jump
                    : from is { } start && Position is { } end ? start.DistanceTo(end) : null,
                Ship = isTaxi ? "Taxi" : shipName,
                ShipType = isTaxi ? string.Empty : shipType
            });
        }
        #endregion

        #region Missions
        private MissionLogRow AddMission(LogEvent evt, string system, string station)
        {
            var mission = new MissionLogRow
            {
                Time = evt.Time,
                Order = order,
                MissionId = evt.GetId("MissionID"),
                Name = Keep(LogNames.GetMission(evt["Name"], evt["LocalisedName"])),
                SystemName = system,
                StationName = station,
                Faction = Keep(evt["Faction"])
            };
            missions[mission.MissionId] = mission;
            Missions.Add(mission);
            return mission;
        }

        private void AcceptMission(LogEvent evt)
        {
            var mission = AddMission(evt, systemName, stationName);
            mission.Accepted = evt.Time;
            mission.Expiry = evt.GetTime("Expiry");
            mission.Reward = evt.GetNumber("Reward");
            mission.Influence = Keep(evt["Influence"]);
            mission.Reputation = Keep(evt["Reputation"]);
            mission.Passengers = (int)evt.GetNumber("PassengerCount");
            SetDetails(mission, evt);
        }

        private void CompleteMission(LogEvent evt)
        {
            var mission = GetMission(evt);
            // The payment can change on the way, such as when it is split with a wing
            mission.Reward = evt.GetNumber("Reward");
            mission.Donated = evt.GetNumber("Donated");
            SetDetails(mission, evt);

            var rewards = new List<string>();
            foreach (var name in new[] { "CommodityReward", "MaterialsReward" })
            {
                foreach (var item in evt.GetList(name) ?? [])
                    rewards.Add($"{(int?)item["Count"] ?? 1} x {LogNames.GetCommodity((string?)item["Name"], (string?)item["Name_Localised"])}");
            }
            foreach (var permit in evt.GetList("PermitsAwarded") ?? [])
                rewards.Add(Loc.Format($"{(string?)permit} permit"));
            mission.Rewards = string.Join(", ", rewards);

            mission.Finish(MissionState.Completed, evt.Time);
        }

        private void EndMission(LogEvent evt, MissionState state) => GetMission(evt).Finish(state, evt.Time);

        private MissionLogRow GetMission(LogEvent evt)
        {
            if (!missions.TryGetValue(evt.GetId("MissionID"), out var mission))
                // Accepted before the journals start. Where is not known
                return AddMission(evt, string.Empty, string.Empty);

            ChangedMission = mission;
            return mission;
        }

        private void SetDetails(MissionLogRow mission, LogEvent evt)
        {
            if (evt.Has("DestinationSystem"))
                mission.Destination = GetDestination(evt["DestinationSystem"], evt.Has("DestinationStation") ? evt["DestinationStation"] : evt["DestinationSettlement"]);

            var target = LogNames.GetPilot(evt["Target"], evt["Target_Localised"]);
            var faction = evt["TargetFaction"];
            if (target.Length > 0 || faction.Length > 0)
                mission.Target = Keep(target.Length == 0 ? faction : faction.Length == 0 ? target : $"{target} ({faction})");

            if (evt.Has("Commodity"))
                mission.Cargo = Keep($"{Math.Max(1, evt.GetNumber("Count")):N0} x {LogNames.GetCommodity(evt["Commodity"], evt["Commodity_Localised"])}");
        }

        private string GetDestination(string systems, string station)
        {
            // Some missions list several systems
            var system = systems.Replace("$MISSIONUTIL_MULTIPLE_INNER_SEPARATOR;", ", ").Replace("$MISSIONUTIL_MULTIPLE_FINAL_SEPARATOR;", ", ");
            return Keep(system.Length == 0 ? station : station.Length == 0 ? system : $"{system} - {LogNames.GetStation(station, null)}");
        }
        #endregion

        #region Combat
        public static string GetRank(string rank) => int.TryParse(rank, out var value) && Enum.IsDefined((CombatRank)value) ? ((CombatRank)value).GetText() : rank;

        private void AddCombat(LogEvent evt, CombatEvent type, string name, string localised)
        {
            var isThargoid = evt.IsTrue("IsThargoid");
            var pilot = LogNames.GetPilot(name, localised);
            Combat.Add(new()
            {
                Time = evt.Time,
                Order = order,
                SystemName = systemName,
                StationName = string.Empty,
                Event = type,
                // Some have no name, only who they fly for
                Name = isThargoid ? "Thargoid" : new[] { pilot, evt["Power"], evt["Faction"] }.FirstOrDefault(x => x.Length > 0) ?? Loc.Get("Unknown"),
                IsPlayer = evt.IsTrue("IsPlayer"),
                IsThargoid = isThargoid,
                Rank = GetRank(evt["CombatRank"]),
                Faction = Keep(evt["Faction"]),
                Submitted = evt.IsTrue("Submitted")
            });
        }

        private void AddDeath(LogEvent evt)
        {
            const string player = "Cmdr ";

            // A wing is a list, with whoever fired last not marked
            var killers = evt.GetList("Killers")?.Select(x => ((string?)x["Name"] ?? string.Empty, string.Empty, (string?)x["Ship"] ?? string.Empty, (string?)x["Rank"] ?? string.Empty)).ToList()
                ?? [(evt["KillerName"], evt["KillerName_Localised"], evt["KillerShip"], evt["KillerRank"])];
            var isPlayer = killers.Any(x => x.Item1.StartsWith(player, StringComparison.OrdinalIgnoreCase));

            var pilots = killers.Select(x => LogNames.GetPilot(x.Item1, x.Item2))
                .Select(x => x.StartsWith(player, StringComparison.OrdinalIgnoreCase) ? x[player.Length..] : x)
                .Where(x => x.Length > 0);
            var ship = string.Join(", ", killers.Select(x => LogNames.GetTarget(x.Item3, null)).Where(x => x.Length > 0).Distinct());
            var name = string.Join(", ", pilots);
            var isThargoid = !isPlayer && ship.StartsWith("Thargo", StringComparison.Ordinal);

            Combat.Add(new()
            {
                Time = evt.Time,
                Order = order,
                SystemName = systemName,
                StationName = string.Empty,
                Event = name.Length + ship.Length > 0 ? CombatEvent.DestroyedBy : CombatEvent.Died,
                Name = isThargoid || name.Length == 0 ? ship : name,
                IsPlayer = isPlayer,
                IsThargoid = isThargoid || name.Length == 0,
                Ship = isThargoid || name.Length == 0 ? string.Empty : ship,
                Rank = isThargoid ? string.Empty : string.Join(", ", killers.Select(x => GetRank(x.Item4)).Where(x => x.Length > 0).Distinct())
            });
        }
        #endregion
    }
}

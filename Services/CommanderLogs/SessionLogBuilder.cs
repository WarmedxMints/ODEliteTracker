using EliteJournalReader;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Extensions;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.CommanderLogs;
using ODEliteTracker.Models.Exploration.Statistics;

namespace ODEliteTracker.Services.CommanderLogs
{
    /// <summary>Adds up what a commander has done since starting the game. Events have to be added in the order they happened. Not thread safe.</summary>
    /// <param name="commander">Leaves out what anyone else did, as the game can change commander without starting again. Null is for everyone.</param>
    public sealed class SessionLogBuilder(Func<string, string?> getCarrierName, string? commander = null)
    {
        private sealed class Kills
        {
            public int Npcs { get; set; }
            public int Players { get; set; }
            public long Reward { get; set; }
        }

        private sealed class Trade
        {
            public long Bought { get; set; }
            public long Spent { get; set; }
            public long Sold { get; set; }
            public long Earned { get; set; }
            public long Profit { get; set; }
        }

        private sealed class Delivery
        {
            public long Tonnes { get; set; }
            /// <summary>How many of them were bought or mined in this session, so their cost is known.</summary>
            public long Priced { get; set; }
            public long Cost { get; set; }
        }

        /// <summary>How much of a mineral there was in the asteroids that had it.</summary>
        private sealed class Yield
        {
            public int Asteroids { get; set; }
            public double Total { get; set; }
            public double Best { get; set; }
            public double Average => Total / Asteroids;
        }

        private sealed record Pilot(string Ship, string Rank, string Faction);

        // Not counted on their own, as the same ship can be scanned but never destroyed
        private readonly Dictionary<string, Pilot> scanned = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Target, string Rank), Kills> kills = [];
        private readonly Dictionary<string, (int Count, long Reward)> thargoids = [];
        private readonly Dictionary<(string Commodity, ulong Market), Trade> trades = [];
        private readonly Dictionary<ulong, (string Station, string System)> markets = [];
        private readonly Dictionary<string, int> counts = [];
        private readonly Dictionary<string, (long In, long Out)> credits = [];
        private readonly Dictionary<string, int> mined = [];
        private readonly Dictionary<string, Yield> yields = [];
        private readonly Dictionary<string, int> factions = [];
        private readonly Dictionary<string, int> missionTypes = [];
        private readonly Dictionary<string, int> merits = [];
        private readonly Dictionary<ulong, int> depots = [];
        private readonly Dictionary<(ulong Depot, string Commodity), Delivery> deliveries = [];
        private readonly Dictionary<(ulong Depot, string Commodity), long> depotPrices = [];
        /// <summary>What was bought or mined and not sold or delivered yet. It can be on a carrier.</summary>
        private readonly Dictionary<string, (long Count, long Cost)> cargo = [];
        private readonly Dictionary<string, string> commodityNames = [];
        private readonly UnsoldData unsold = new();
        private readonly HashSet<(ulong, string)> bodies = [];
        private readonly HashSet<string> systems = [];
        private readonly HashSet<(string System, long Body)> walkedOn = [];
        private Pilot? lastTarget;
        // Ships whose faction is known and that haven't been matched to a bond, the last one targeted at the end
        private readonly List<Pilot> scannedTargets = [];
        private (string Name, DateTime Time) lastPlayer;
        private DateTime? start;
        private DateTime last;
        private bool onFoot;
        private bool isOther;
        private bool isKnown;
        private bool ended;
        private string ship = string.Empty;
        private string mode = string.Empty;
        private string systemName = string.Empty;
        private string lastAsteroid = string.Empty;
        private DateTime? lastKill;
        private TimeSpan killGaps;
        private int killGapCount;
        private long microResourcesSold;
        private double distance;
        private double furthestJump;
        private double fuelUsed;
        private double fuelScooped;

        // More than this between two kills is a break from fighting
        private static readonly TimeSpan longestKillGap = TimeSpan.FromMinutes(15);
        // Hourly rates mean nothing before then
        private static readonly TimeSpan shortestRated = TimeSpan.FromMinutes(5);
        private const int LongestList = 10;

        // Selling a ship or a module isn't earning, and trade is worth its profit
        private static readonly string[] incomeSources =
            ["Bounties", "Combat Bonds", "Other Vouchers", "Search and Rescue", "Missions", "Community Goals", "Exploration Data", "Organic Data"];

        public bool IsEmpty => start is null;

        private int Get(string name) => counts.GetValueOrDefault(name);
        private void Count(string name, long number = 1) => counts[name] = Get(name) + (int)number;

        private static void Tally(Dictionary<string, int> tally, string name, long number = 1)
        {
            if (name.Length > 0)
                tally[name] = tally.GetValueOrDefault(name) + (int)number;
        }

        private void Pay(string name, long earned, long spent = 0)
        {
            var now = credits.GetValueOrDefault(name);
            credits[name] = (now.In + earned, now.Out + spent);
        }

        /// <param name="json">A line of the journal.</param>
        public void Add(string json)
        {
            JObject evt;
            try
            {
                evt = JObject.Parse(json);
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return;
            }
            if ((string?)evt["event"] is not { } name || (DateTime?)evt["timestamp"] is not { } time)
                return;

            time = DateTime.SpecifyKind(time, DateTimeKind.Utc);
            if (name is ("Commander" or "LoadGame") && !SetCommander(Text(evt, name == "Commander" ? "Name" : "Commander")))
                return;
            if (isOther)
                return;
            start ??= time;
            last = time;
            ended = name == "Shutdown";
            AddEvent(name, time, evt, json);
        }

        /// <returns>False if it is someone else.</returns>
        private bool SetCommander(string name)
        {
            isOther = commander is not null && !name.Equals(commander, StringComparison.OrdinalIgnoreCase);
            // The game can be left in the main menu for a long time first
            if (!isKnown)
                start = null;
            if (isOther)
                ended = !IsEmpty;
            isKnown |= !isOther;
            return !isOther;
        }

        private static long Number(JObject evt, string name) => (long?)(double?)evt[name] ?? 0;
        private static string Text(JObject evt, string name) => (string?)evt[name] ?? string.Empty;
        private static bool Is(JObject evt, string name) => (bool?)evt[name] == true;

        private void AddEvent(string name, DateTime time, JObject evt, string json)
        {
            switch (name)
            {
                case "LoadGame":
                    mode = Text(evt, "GameMode") is "Group" && Text(evt, "Group") is { Length: > 0 } group ? group : Text(evt, "GameMode");
                    break;
                case "Loadout":
                    ship = Text(evt, "ShipName").Trim() is { Length: > 0 } shipName ? shipName : LogNames.GetTarget(Text(evt, "Ship"), null);
                    break;

                // Travel
                case "Location":
                    SetSystem(evt);
                    AddMarket(evt);
                    onFoot = Is(evt, "OnFoot");
                    break;
                case "FSDJump":
                    SetSystem(evt);
                    var jump = (double?)evt["JumpDist"] ?? 0;
                    distance += jump;
                    furthestJump = Math.Max(furthestJump, jump);
                    fuelUsed += (double?)evt["FuelUsed"] ?? 0;
                    Count("Jumps");
                    break;
                case "CarrierJump":
                    SetSystem(evt);
                    AddMarket(evt);
                    Count(name);
                    break;
                case "Docked":
                    AddMarket(evt);
                    Count(name);
                    break;
                case "Touchdown" when Is(evt, "PlayerControlled"):
                case "JetConeBoost":
                    Count(name);
                    break;
                case "FuelScoop":
                    fuelScooped += (double?)evt["Scooped"] ?? 0;
                    break;
                case "Disembark":
                    onFoot = true;
                    if (Is(evt, "OnPlanet"))
                        walkedOn.Add((Text(evt, "SystemAddress"), Number(evt, "BodyID")));
                    break;
                case "Embark":
                    onFoot = false;
                    break;

                // Combat
                case "SupercruiseEntry":
                    scannedTargets.Clear();
                    break;
                case "ShipTargeted":
                    if (Is(evt, "TargetLocked") && Text(evt, "PilotName") is { Length: > 0 } pilot)
                    {
                        lastTarget = new(LogNames.GetTarget(Text(evt, "Ship"), Text(evt, "Ship_Localised")), Text(evt, "PilotRank"), Text(evt, "Faction"));
                        scanned[pilot] = lastTarget;
                        AddScannedTarget(lastTarget);
                    }
                    break;
                case "Bounty":
                    AddBounty(time, evt);
                    break;
                case "FactionKillBond":
                    AddBond(time, evt);
                    break;
                case "CapShipBond":
                    AddKill(Loc.Get("Capital Ship"), string.Empty, false, Number(evt, "Reward"));
                    break;
                case "PVPKill":
                    // There is a bounty as well if the player was wanted
                    var victim = Text(evt, "Victim");
                    if (victim == lastPlayer.Name && Math.Abs((time - lastPlayer.Time).TotalSeconds) < 10)
                        break;
                    var player = scanned.FirstOrDefault(x => LogNames.IsPlayer(x.Key) && LogNames.GetPilot(x.Key, null).Equals(victim, StringComparison.OrdinalIgnoreCase)).Value;
                    lastPlayer = (victim, time);
                    AddKill(player?.Ship ?? Loc.Get("Unknown Ship"), CommanderLogBuilder.GetRank(Text(evt, "CombatRank")), true, 0);
                    break;
                case "Died":
                    unsold.Lose(onFoot);
                    Count(name);
                    cargo.Clear();
                    break;
                case "Interdicted":
                case "EscapeInterdiction":
                case "Interdiction" when Is(evt, "Success"):
                case "FighterDestroyed":
                case "SRVDestroyed":
                    Count(name);
                    break;
                case "Resurrect":
                    Pay("Rebuys", 0, Number(evt, "Cost"));
                    break;
                case "RedeemVoucher":
                    Pay(Text(evt, "Type") switch { "bounty" => "Bounties", "CombatBond" => "Combat Bonds", _ => "Other Vouchers" }, Number(evt, "Amount"));
                    break;

                // Trade
                case "MarketBuy":
                    var bought = GetTrade(evt);
                    bought.Bought += Number(evt, "Count");
                    bought.Spent += Number(evt, "TotalCost");
                    AddCargo(Text(evt, "Type"), Number(evt, "Count"), Number(evt, "TotalCost"));
                    Pay("Trade", 0, Number(evt, "TotalCost"));
                    break;
                case "MarketSell":
                    var sold = GetTrade(evt);
                    sold.Sold += Number(evt, "Count");
                    sold.Earned += Number(evt, "TotalSale");
                    sold.Profit += Number(evt, "TotalSale") - Number(evt, "AvgPricePaid") * Number(evt, "Count");
                    TakeCargo(Text(evt, "Type"), Number(evt, "Count"));
                    Pay("Trade", Number(evt, "TotalSale"));
                    break;
                case "EjectCargo":
                    TakeCargo(Text(evt, "Type"), Number(evt, "Count"));
                    break;
                case "SearchAndRescue":
                    Count(name, Number(evt, "Count"));
                    Pay("Search and Rescue", Number(evt, "Reward"));
                    break;
                case "ColonisationConstructionDepot":
                    foreach (var resource in (evt["ResourcesRequired"] as JArray ?? []).OfType<JObject>())
                        depotPrices[GetDepotKey(evt, resource)] = Number(resource, "Payment");
                    break;
                case "ColonisationContribution":
                    var contributions = (evt["Contributions"] as JArray ?? []).OfType<JObject>().ToList();
                    var delivered = (int)contributions.Sum(x => Number(x, "Amount"));
                    var depot = (ulong?)evt["MarketID"] ?? 0;
                    foreach (var item in contributions)
                        AddDelivery(GetDepotKey(evt, item), item);
                    depots[depot] = depots.GetValueOrDefault(depot) + delivered;
                    Count(name, delivered);
                    break;
                case "ColonisationSystemClaim":
                    Count(name);
                    break;

                // Missions
                case "MissionAccepted":
                case "MissionFailed":
                case "MissionAbandoned":
                    Count(name);
                    break;
                case "MissionCompleted":
                    Count(name);
                    Pay("Missions", Number(evt, "Reward"), Number(evt, "Donated"));
                    Tally(missionTypes, LogNames.GetMissionType(Text(evt, "Name")));
                    break;
                case "CommunityGoalReward":
                    Pay("Community Goals", Number(evt, "Reward"));
                    break;
                case "PowerplayMerits":
                    Count(name, Number(evt, "MeritsGained"));
                    // It doesn't say where, but they are given on the spot
                    Tally(merits, systemName, Number(evt, "MeritsGained"));
                    break;

                // Exploration
                case "Scan" when Text(evt, "ScanType") != "NavBeaconDetail" && (evt.ContainsKey("StarType") || evt.ContainsKey("PlanetClass")):
                    unsold.AddScan(JournalTypeEnum.Scan, json);
                    if (bodies.Add(((ulong?)evt["SystemAddress"] ?? 0, Text(evt, "BodyName"))))
                    {
                        Count(name);
                        if ((bool?)evt["WasDiscovered"] == false)
                            Count("FirstDiscovered");
                    }
                    break;
                case "SAAScanComplete":
                    unsold.AddScan(JournalTypeEnum.SAAScanComplete, json);
                    Count(name);
                    break;
                case "FSSAllBodiesFound":
                    Count(name);
                    break;
                case "CodexEntry" when Is(evt, "IsNewEntry"):
                    Count(name);
                    break;
                case "ScanOrganic" when Text(evt, "ScanType") == "Analyse":
                    unsold.AddSample(evt, json);
                    Count(name);
                    break;
                case "SellExplorationData":
                case "MultiSellExplorationData":
                    unsold.SellSystems(evt);
                    Pay("Exploration Data", Number(evt, "TotalEarnings"));
                    break;
                case "SellOrganicData":
                    unsold.SellSamples(evt);
                    foreach (var item in evt["BioData"] as JArray ?? [])
                        Pay("Organic Data", ((long?)item["Value"] ?? 0) + ((long?)item["Bonus"] ?? 0));
                    break;

                // Mining and materials
                case "MiningRefined":
                    var mineral = LogNames.GetCommodity(Text(evt, "Type"), Text(evt, "Type_Localised"));
                    mined[mineral] = mined.GetValueOrDefault(mineral) + 1;
                    AddCargo(Text(evt, "Type"), 1, 0);
                    break;
                case "ProspectedAsteroid":
                    AddAsteroid(evt);
                    Count(name);
                    break;
                case "LaunchDrone" when Text(evt, "Type") is "Prospector" or "Collection":
                    Count(Text(evt, "Type"));
                    break;
                case "AsteroidCracked":
                case "EngineerCraft":
                case "Synthesis":
                    Count(name);
                    break;
                case "MaterialCollected":
                    Count(name, Number(evt, "Count"));
                    break;

                // Costs
                case "RefuelAll":
                case "RefuelPartial":
                    Pay("Fuel", 0, Number(evt, "Cost"));
                    break;
                case "Repair":
                case "RepairAll":
                    Pay("Repairs", 0, Number(evt, "Cost"));
                    break;
                case "BuyAmmo":
                case "RestockVehicle":
                    Pay("Ammo and Vehicles", 0, Number(evt, "Cost"));
                    break;
                case "BuyDrones":
                    Pay("Limpets", 0, Number(evt, "TotalCost"));
                    break;
                case "SellDrones":
                    Pay("Limpets", Number(evt, "TotalSale"));
                    break;
                case "ModuleBuy":
                case "ModuleBuyAndStore":
                    Pay("Outfitting", Number(evt, "SellPrice"), Number(evt, "BuyPrice"));
                    break;
                case "ModuleSell":
                case "ModuleSellRemote":
                    Pay("Outfitting", Number(evt, "SellPrice"));
                    break;
                case "FetchRemoteModule":
                    Pay("Transfers", 0, Number(evt, "TransferCost"));
                    break;
                case "ShipyardTransfer":
                    Pay("Transfers", 0, Number(evt, "TransferPrice"));
                    break;
                case "ShipyardBuy":
                    Pay("Ships", Number(evt, "SellPrice"), Number(evt, "ShipPrice"));
                    break;
                case "ShipyardSell":
                    Pay("Ships", Number(evt, "ShipPrice"));
                    break;
                case "PayFines":
                case "PayBounties":
                    Pay("Fines and Bounties", 0, Number(evt, "Amount"));
                    break;
                case "BuySuit":
                case "BuyWeapon":
                case "BuyMicroResources":
                    Pay("On Foot", 0, Number(evt, "Price"));
                    break;
                case "UpgradeSuit":
                case "UpgradeWeapon":
                    Pay("On Foot", 0, Number(evt, "Cost"));
                    break;
                case "SellMicroResources":
                    microResourcesSold += Number(evt, "Price");
                    Pay("On Foot", Number(evt, "Price"));
                    break;
                case "SellSuit":
                case "SellWeapon":
                    Pay("On Foot", Number(evt, "Price"));
                    break;
                case "BookTaxi":
                case "BookDropship":
                    Pay("Taxis", 0, Number(evt, "Cost"));
                    break;
                case "NpcCrewPaidWage":
                    Pay("Crew Wages", 0, Number(evt, "Amount"));
                    break;
            }
        }

        private void SetSystem(JObject evt)
        {
            systemName = Text(evt, "StarSystem");
            systems.Add(systemName);
        }

        private void AddMarket(JObject evt)
        {
            if ((ulong?)evt["MarketID"] is not { } id || Text(evt, "StationName").Length == 0)
                return;

            var station = LogNames.GetStation(Text(evt, "StationName"), Text(evt, "StationName_Localised"));
            if (Text(evt, "StationType") == "FleetCarrier" && getCarrierName(station) is { Length: > 0 } carrier)
                station = carrier;
            markets[id] = (station, Text(evt, "StarSystem") is { Length: > 0 } system ? system : systemName);
        }

        /// <summary>The game's name for it, which is written in different ways by different events.</summary>
        private static string GetCommodityId(string name)
        {
            var id = name.ToLowerInvariant().TrimStart('$');
            return id.EndsWith("_name;", StringComparison.Ordinal) ? id[..^6] : id;
        }

        private static (ulong, string) GetDepotKey(JObject evt, JObject commodity) => ((ulong?)evt["MarketID"] ?? 0, GetCommodityId(Text(commodity, "Name")));

        private void AddCargo(string name, long count, long cost)
        {
            var id = GetCommodityId(name);
            var now = cargo.GetValueOrDefault(id);
            cargo[id] = (now.Count + count, now.Cost + cost);
        }

        /// <returns>How many of them there was a price for, and what those cost on average.</returns>
        private (long Count, long Cost) TakeCargo(string name, long count)
        {
            var id = GetCommodityId(name);
            var now = cargo.GetValueOrDefault(id);
            var taken = Math.Min(count, now.Count);
            if (taken <= 0)
                return default;
            var cost = now.Cost * taken / now.Count;
            cargo[id] = (now.Count - taken, now.Cost - cost);
            return (taken, cost);
        }

        private void AddDelivery((ulong Depot, string Commodity) key, JObject item)
        {
            if (!deliveries.TryGetValue(key, out var delivery))
                deliveries[key] = delivery = new();
            var (count, cost) = TakeCargo(key.Commodity, Number(item, "Amount"));
            delivery.Tonnes += Number(item, "Amount");
            delivery.Priced += count;
            delivery.Cost += cost;
            commodityNames[key.Commodity] = LogNames.GetCommodity(Text(item, "Name"), Text(item, "Name_Localised"));
        }

        /// <summary>A delivery doesn't say what was paid, only the depot does, and that can come after it. Cargo from an earlier session has no profit, as its cost isn't known.</summary>
        private IEnumerable<SessionTradeRow> GetDeliveries()
        {
            foreach (var (key, delivery) in deliveries)
            {
                if (depotPrices.TryGetValue(key, out var price))
                    yield return new(key.Depot, commodityNames[key.Commodity], GetDepotName(key.Depot), markets.GetValueOrDefault(key.Depot).System ?? string.Empty,
                                     0, 0, delivery.Tonnes, delivery.Tonnes * price, delivery.Priced * price - delivery.Cost);
            }
        }

        private Trade GetTrade(JObject evt)
        {
            var key = (LogNames.GetCommodity(Text(evt, "Type"), Text(evt, "Type_Localised")), (ulong?)evt["MarketID"] ?? 0);
            if (!trades.TryGetValue(key, out var trade))
                trades[key] = trade = new();
            return trade;
        }

        private void AddAsteroid(JObject evt)
        {
            // A second limpet can hit the same one
            var materials = evt["Materials"]?.ToString() ?? string.Empty;
            if (materials == lastAsteroid)
                return;
            lastAsteroid = materials;

            foreach (var material in (evt["Materials"] as JArray ?? []).OfType<JObject>())
            {
                var name = LogNames.GetCommodity(Text(material, "Name"), Text(material, "Name_Localised"));
                if (!yields.TryGetValue(name, out var yield))
                    yields[name] = yield = new();
                var percent = (double?)material["Proportion"] ?? 0;
                yield.Asteroids++;
                yield.Total += percent;
                yield.Best = Math.Max(yield.Best, percent);
            }
        }

        private void TimeKill()
        {
            if (last - lastKill is { } gap && gap <= longestKillGap)
            {
                killGaps += gap;
                killGapCount++;
            }
            lastKill = last;
        }

        private static string GetVictimFaction(JObject evt)
            => Text(evt, "VictimFaction_Localised") is { Length: > 0 } faction ? faction : Text(evt, "VictimFaction");

        private void AddKill(string target, string rank, bool isPlayer, long reward)
        {
            TimeKill();
            if (!kills.TryGetValue((target, rank), out var kill))
                kills[(target, rank)] = kill = new();
            if (isPlayer)
                kill.Players++;
            else
                kill.Npcs++;
            kill.Reward += reward;
        }

        private void AddBounty(DateTime time, JObject evt)
        {
            var pilot = Text(evt, "PilotName");
            var isPlayer = LogNames.IsPlayer(pilot);
            // The bounty has no rank, so it is from the scan
            var rank = scanned.TryGetValue(pilot, out var scan) ? CommanderLogBuilder.GetRank(scan.Rank) : string.Empty;
            var reward = Number(evt, "TotalReward");
            if (reward == 0)
                reward = Number(evt, "Reward");

            if (isPlayer)
            {
                var name = LogNames.GetPilot(pilot, null);
                if (name == lastPlayer.Name && Math.Abs((time - lastPlayer.Time).TotalSeconds) < 10)
                    return;
                lastPlayer = (name, time);
            }
            Tally(factions, GetVictimFaction(evt));
            AddKill(LogNames.GetTarget(Text(evt, "Target"), Text(evt, "Target_Localised")), rank, isPlayer, reward);
        }

        /// <summary>Ships in a conflict zone share their names, so one targeted again before its scan finishes is found by its type and rank.</summary>
        private void AddScannedTarget(Pilot target)
        {
            var index = scannedTargets.FindLastIndex(x => x.Ship == target.Ship && x.Rank == target.Rank && (target.Faction.Length == 0 || x.Faction == target.Faction));
            if (index >= 0)
            {
                target = scannedTargets[index];
                scannedTargets.RemoveAt(index);
            }
            if (target.Faction.Length > 0)
                scannedTargets.Add(target);
        }

        private void AddBond(DateTime time, JObject evt)
        {
            var reward = Number(evt, "Reward");
            if (Text(evt, "VictimFaction") == ThargoidBonds.Faction)
            {
                var variant = ThargoidBonds.GetVariant(reward, time) ?? string.Empty;
                var (count, total) = thargoids.GetValueOrDefault(variant);
                thargoids[variant] = (count + 1, total + reward);
                TimeKill();
                return;
            }
            Tally(factions, GetVictimFaction(evt));

            // Bonds don't say what was destroyed, but it is most likely what was being shot at.
            // The faction is only there once the scan has finished, so if the last ship wasn't scanned it is more likely the one before it
            var target = lastTarget is { Faction.Length: 0 } ? scannedTargets.LastOrDefault(x => x.Faction == Text(evt, "VictimFaction")) : lastTarget;
            if (!onFoot && target is { Faction.Length: > 0 } && target.Faction == Text(evt, "VictimFaction"))
            {
                lastTarget = null;
                scannedTargets.Remove(target);
                AddKill(target.Ship, CommanderLogBuilder.GetRank(target.Rank), false, reward);
                return;
            }
            AddKill(onFoot ? Loc.Get("On Foot (conflict zone)") : Loc.Get("Unknown Ship (conflict zone)"), string.Empty, false, reward);
        }

        #region Results
        /// <param name="isOver">The game doesn't write that it has closed if it crashes.</param>
        public SessionLog Build(bool isOver = false)
        {
            var killRows = GetKills();
            var parents = killRows.Where(x => !x.IsChild).ToList();
            var thargoidKills = thargoids.Values.Sum(x => x.Count);
            var players = parents.Sum(x => x.Players);
            var delivered = GetDeliveries().ToList();
            var tradeRows = trades.Select(x =>
                {
                    var (station, system) = markets.GetValueOrDefault(x.Key.Market, (Loc.Get("Unknown"), string.Empty));
                    return new SessionTradeRow(x.Key.Market, x.Key.Commodity, station, system, x.Value.Bought, x.Value.Spent, x.Value.Sold, x.Value.Earned, x.Value.Profit);
                })
                .Concat(delivered)
                .OrderByDescending(x => x.Earned).ThenByDescending(x => x.Spent).ThenBy(x => x.Commodity).ToList();
            credits["Colonisation"] = (delivered.Sum(x => x.Earned), 0);
            var length = last - (start ?? last);
            var earned = credits.Values.Sum(x => x.In);
            var spent = credits.Values.Sum(x => x.Out);

            return new()
            {
                Summary = GetSummary(isOver || ended),
                Tiles =
                [
                    new(Loc.Get("Time Played"), SessionHistoryRow.GetDisplayLength(length), mode),
                    new(Loc.Get("Jumps"), Get("Jumps").ToString("N0"), $"{distance:N1} ly"),
                    new(Loc.Get("Kills"), (parents.Sum(x => x.Total) + thargoidKills).ToString("N0"), Loc.Format($"{players:N0} players, {thargoidKills:N0} Thargoids")),
                    new(Loc.Get("Missions Completed"), Get("MissionCompleted").ToString("N0"), Loc.Format($"{Get("MissionAccepted"):N0} accepted, {Get("MissionFailed"):N0} failed")),
                    new(Loc.Get("Trade Profit"), $"{tradeRows.Sum(x => x.Profit):N0} cr", Loc.Format($"{tradeRows.Sum(x => x.Bought):N0} t bought, {tradeRows.Sum(x => x.Sold):N0} t sold")),
                    new(Loc.Get("Credit Change"), $"{earned - spent:N0} cr", Loc.Format($"{earned:N0} earned, {spent:N0} spent")),
                ],
                Kills = killRows,
                Thargoids = [.. thargoids.OrderByDescending(x => x.Value.Reward).Select(x => new SessionThargoidRow(x.Key.Length == 0 ? Loc.Get("Unknown") : Loc.Get(x.Key), x.Value.Count, x.Value.Reward))],
                Trades = tradeRows,
                Groups = GetGroups(length, parents.Sum(x => x.Total) + thargoidKills, tradeRows.Sum(x => x.Profit))
            };
        }

        private string GetSummary(bool isOver)
        {
            var started = LogRow.GetDisplayTime(start ?? DateTime.UtcNow);
            var text = isOver ? Loc.Format($"Started {started}, ended {LogRow.GetDisplayTime(last)}") : Loc.Format($"Started {started}");
            return ship.Length == 0 ? text : $"{text}  |  {ship}";
        }

        private List<SessionKillRow> GetKills()
        {
            var rows = new List<SessionKillRow>();
            foreach (var target in kills.GroupBy(x => x.Key.Target).OrderByDescending(x => x.Sum(y => y.Value.Npcs + y.Value.Players)).ThenByDescending(x => x.Sum(y => y.Value.Reward)))
            {
                rows.Add(new(target.Key, target.Key, false, target.Sum(x => x.Value.Npcs), target.Sum(x => x.Value.Players), target.Sum(x => x.Value.Reward)));
                // Nothing to break down if none of them were scanned
                if (target.All(x => x.Key.Rank.Length == 0))
                    continue;
                foreach (var rank in target.OrderByDescending(x => x.Value.Npcs + x.Value.Players).ThenBy(x => x.Key.Rank))
                    rows.Add(new(target.Key, rank.Key.Rank.Length == 0 ? Loc.Get("Not scanned") : rank.Key.Rank, true, rank.Value.Npcs, rank.Value.Players, rank.Value.Reward));
            }
            return rows;
        }

        private List<LogGroup> GetGroups(TimeSpan length, int killCount, long tradeProfit)
        {
            var groups = new List<LogGroup>();
            var lines = new List<LogLine>();
            void Line(string name, long value, string unit = "")
            {
                if (value != 0)
                    lines.Add(new(name, value.ToString("N0") + unit));
            }
            void End(string name)
            {
                if (lines.Count > 0)
                    groups.Add(new(name, lines));
                lines = [];
            }

            void Rate(string name, double value, string format, string unit = "")
            {
                if (value > 0 && length >= shortestRated)
                    lines.Add(new(name, (value / length.TotalHours).ToString(format) + unit));
            }
            void List(string name, IEnumerable<KeyValuePair<string, int>> tally, string unit = "")
            {
                var sorted = tally.OrderByDescending(x => x.Value).ThenBy(x => x.Key).ToList();
                foreach (var item in sorted.Take(LongestList))
                    Line(item.Key, item.Value, unit);
                Line(Loc.Get("Others"), sorted.Skip(LongestList).Sum(x => x.Value), unit);
                End(name);
            }

            Rate(Loc.Get("Kills"), killCount, "N1");
            Rate(Loc.Get("Income"), incomeSources.Sum(x => credits.GetValueOrDefault(x).In) + microResourcesSold + tradeProfit, "N0", " cr");
            Rate(Loc.Get("Merits"), Get("PowerplayMerits"), "N0");
            Rate(Loc.Get("Mined"), mined.Values.Sum(), "N1", " t");
            End(Loc.Get("Per Hour"));

            Line(Loc.Get("Systems Visited"), systems.Count);
            if (furthestJump > 0)
                lines.Add(new(Loc.Get("Furthest Jump"), $"{furthestJump:N2} ly"));
            Line(Loc.Get("Neutron Boosts"), Get("JetConeBoost"));
            Line(Loc.Get("Carrier Jumps"), Get("CarrierJump"));
            Line(Loc.Get("Times Docked"), Get("Docked"));
            Line(Loc.Get("Landings"), Get("Touchdown"));
            Line(Loc.Get("Planets Walked On"), walkedOn.Count);
            if (fuelUsed > 0)
                lines.Add(new(Loc.Get("Fuel Used"), $"{fuelUsed:N1} t"));
            if (fuelScooped > 0)
                lines.Add(new(Loc.Get("Fuel Scooped"), $"{fuelScooped:N1} t"));
            End(Loc.Get("Travel"));

            if (killGapCount > 0)
            {
                var average = killGaps / killGapCount;
                lines.Add(new(Loc.Get("Average Time Between Kills"), Loc.Format($"{(int)average.TotalMinutes}m {average.Seconds:00}s")));
            }
            Line(Loc.Get("Deaths"), Get("Died"));
            Line(Loc.Get("Interdicted"), Get("Interdicted"));
            Line(Loc.Get("Interdictions Escaped"), Get("EscapeInterdiction"));
            Line(Loc.Get("Interdictions Made"), Get("Interdiction"));
            Line(Loc.Get("Fighters Lost"), Get("FighterDestroyed"));
            Line(Loc.Get("SRVs Lost"), Get("SRVDestroyed"));
            End(Loc.Get("Combat"));
            List(Loc.Get("Kills by Faction"), factions);

            Line(Loc.Get("Accepted"), Get("MissionAccepted"));
            Line(Loc.Get("Completed"), Get("MissionCompleted"));
            Line(Loc.Get("Failed"), Get("MissionFailed"));
            Line(Loc.Get("Abandoned"), Get("MissionAbandoned"));
            End(Loc.Get("Missions"));
            List(Loc.Get("Mission Types Completed"), missionTypes);

            Line(Loc.Get("Bodies Scanned"), Get("Scan"));
            Line(Loc.Get("First Discovered"), Get("FirstDiscovered"));
            Line(Loc.Get("Bodies Mapped"), Get("SAAScanComplete"));
            Line(Loc.Get("Systems Fully Scanned"), Get("FSSAllBodiesFound"));
            Line(Loc.Get("Biologicals Analysed"), Get("ScanOrganic"));
            Line(Loc.Get("New Codex Entries"), Get("CodexEntry"));
            Line(Loc.Get("Unsold Exploration Data"), unsold.GetExplorationValue(), " cr");
            Line(Loc.Get("Unsold Organic Data"), unsold.GetOrganicValue(), " cr");
            End(Loc.Get("Exploration"));

            foreach (var mineral in mined.OrderByDescending(x => x.Value))
                Line(mineral.Key, mineral.Value, " t");
            Line(Loc.Get("Asteroids Prospected"), Get("ProspectedAsteroid"));
            Line(Loc.Get("Asteroids Cracked"), Get("AsteroidCracked"));
            Line(Loc.Get("Prospector Limpets Used"), Get("Prospector"));
            Line(Loc.Get("Collector Limpets Used"), Get("Collection"));
            End(Loc.Get("Mining"));

            foreach (var (mineral, yield) in yields.OrderByDescending(x => x.Value.Asteroids).ThenByDescending(x => x.Value.Average).Take(LongestList))
                lines.Add(new(mineral, Loc.Format($"{yield.Average:N1}% (best {yield.Best:N1}%)")));
            End(Loc.Get("Average Yield When Found"));

            List(Loc.Get("Merits by System"), merits);

            Line(Loc.Get("Systems Claimed"), Get("ColonisationSystemClaim"));
            Line(Loc.Get("Delivered to Construction"), Get("ColonisationContribution"), " t");
            List(Loc.Get("Colonisation"), depots.Select(x => KeyValuePair.Create(GetDepotName(x.Key), x.Value)), " t");

            Line(Loc.Get("Merits Earned"), Get("PowerplayMerits"));
            Line(Loc.Get("Items Rescued"), Get("SearchAndRescue"));
            Line(Loc.Get("Materials Collected"), Get("MaterialCollected"));
            Line(Loc.Get("Engineering Rolls"), Get("EngineerCraft"));
            Line(Loc.Get("Syntheses"), Get("Synthesis"));
            End(Loc.Get("Other"));

            foreach (var item in credits.Where(x => x.Value.In > 0).OrderByDescending(x => x.Value.In))
                Line(GetCreditName(item.Key), item.Value.In, " cr");
            End(Loc.Get("Credits Earned"));

            foreach (var item in credits.Where(x => x.Value.Out > 0).OrderByDescending(x => x.Value.Out))
                Line(GetCreditName(item.Key), item.Value.Out, " cr");
            End(Loc.Get("Credits Spent"));
            return groups;
        }

        /// <summary>The name without what kind of construction site it is, which leaves no room for it.</summary>
        private string GetDepotName(ulong id)
        {
            if (!markets.TryGetValue(id, out var market))
                return Loc.Get("Unknown");
            var end = market.Station.IndexOf(": ", StringComparison.Ordinal);
            return end > 0 ? market.Station[(end + 2)..] : market.Station;
        }

        private static string GetCreditName(string key) => key switch
        {
            "Rebuys" => Loc.Get("Rebuys"),
            "Bounties" => Loc.Get("Bounties"),
            "Combat Bonds" => Loc.Get("Combat Bonds"),
            "Other Vouchers" => Loc.Get("Other Vouchers"),
            "Trade" => Loc.Get("Trade"),
            "Colonisation" => Loc.Get("Colonisation"),
            "Search and Rescue" => Loc.Get("Search and Rescue"),
            "Missions" => Loc.Get("Missions"),
            "Community Goals" => Loc.Get("Community Goals"),
            "Exploration Data" => Loc.Get("Exploration Data"),
            "Organic Data" => Loc.Get("Organic Data"),
            "Fuel" => Loc.Get("Fuel"),
            "Repairs" => Loc.Get("Repairs"),
            "Ammo and Vehicles" => Loc.Get("Ammo and Vehicles"),
            "Limpets" => Loc.Get("Limpets"),
            "Outfitting" => Loc.Get("Outfitting"),
            "Transfers" => Loc.Get("Transfers"),
            "Ships" => Loc.Get("Ships"),
            "Fines and Bounties" => Loc.Get("Fines and Bounties"),
            "On Foot" => Loc.Get("On Foot"),
            "Taxis" => Loc.Get("Taxis"),
            "Crew Wages" => Loc.Get("Crew Wages"),
            _ => key
        };
        #endregion
    }
}

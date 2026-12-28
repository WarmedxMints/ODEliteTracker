namespace ODEliteTracker.WebServer
{
    /// <summary>
    /// Made-up snapshots for styling the web page without game data.
    /// Turned on with <see cref="WebServerService.UseTestData"/> (Debug builds only).
    /// Every value the page styles differently (states, warnings, row colours) appears at least once.
    /// </summary>
    public static class WebTestData
    {
        private static DateTime In(double hours) => DateTime.UtcNow.AddHours(hours);

        public static StatusDto Status() => new(App.AppVersion.ToString(), "Sol | CMDR Test Data", true, DateTime.UtcNow);

        // ---------------------------------------------------------------- massacre
        public static MassacreDto Massacre()
        {
            List<MassacreStackDto> stacks =
            [
                new("Sirius Corporation", "Dark Wheel Pirates", "HIP 12345", 3, 92_400_000, 120, 34, 0,
                [
                    new(1001, "Pirates", "Dark Wheel Pirates", 40, 40, 30_000_000, true, In(0.5), "Sirius", "Patterson Enterprise", "Active"),
                    new(1002, "Pirates", "Dark Wheel Pirates", 48, 30, 32_400_000, true, In(5), "Sirius", "Patterson Enterprise", "Active"),
                    new(1003, "Pirates", "Dark Wheel Pirates", 32, 16, 30_000_000, false, In(70), "Sirius", "Patterson Enterprise", "Redirected"),
                ]),
                new("Federal Navy", "Dark Wheel Pirates", "HIP 12345", 2, 61_000_000, 80, 52, 58,
                [
                    new(1004, "Pirates", "Dark Wheel Pirates", 40, 20, 31_000_000, true, In(3), "Sol", "Abraham Lincoln", "Active"),
                    new(1005, "Pirates", "Dark Wheel Pirates", 40, 8, 30_000_000, false, In(-1), "Sol", "Abraham Lincoln", "Active"),
                ]),
                new("Alliance Office", "Black Sun Crew", "Kappa Fornacis", 1, 18_000_000, 24, 0, 0,
                [
                    new(1006, "Pirates", "Black Sun Crew", 24, 24, 18_000_000, false, In(30), "Alioth", "Irkutsk", "Redirected"),
                ]),
            ];

            List<MassacreFactionDto> factions =
            [
                new("Dark Wheel Pirates", "HIP 12345", 5, 153_400_000, 52),
                new("Black Sun Crew", "Kappa Fornacis", 1, 18_000_000, 0),
            ];

            return new MassacreDto(stacks, factions, stacks.Sum(x => x.Reward), stacks.Sum(x => x.ActiveMissions));
        }

        // ---------------------------------------------------------------- trade
        public static TradeDto Trade()
        {
            List<TradeMissionDto> jameson =
            [
                new(2001, "Delivery", "Gold", 720, 720, 0, 48_000_000, true, In(20), "Shinrarta Dezhra", "Jameson Memorial", "Lave", "Lave Station", true, "Active"),
                new(2002, "Source And Return", "Tritium", 500, 120, 120, 39_500_000, true, In(2), "Shinrarta Dezhra", "Jameson Memorial", "Shinrarta Dezhra", "Jameson Memorial", false, "Active"),
                new(2003, "Mining", "Painite", 300, 300, 300, 51_000_000, true, In(0.3), "Shinrarta Dezhra", "Jameson Memorial", "Shinrarta Dezhra", "Jameson Memorial", true, "Active"),
            ];
            List<TradeMissionDto> daedalus =
            [
                new(2004, "Delivery", "Agronomic Treatment", 200, 80, 0, 12_000_000, false, In(48), "Sol", "Daedalus", "Achenar", null, false, "Redirected"),
                new(2005, "Unknown", "Biowaste", 50, 0, 0, 900_000, false, In(-2), "Sol", "Daedalus", "Alpha Centauri", "Hutton Orbital", false, "Active"),
            ];
            List<TradeMissionDto> completed =
            [
                new(2010, "Delivery", "Silver", 400, 400, 400, 22_000_000, true, In(-5), "Sol", "Daedalus", "Lave", "Lave Station", true, "Completed"),
                new(2011, "Mining", "Low Temperature Diamonds", 250, 250, 250, 41_000_000, true, In(-30), "Sol", "Galileo", "Sol", "Galileo", true, "Completed"),
            ];

            List<TradeCommodityDto> commodities =
            [
                new("Agronomic Treatment", 1, 200, 0, 200, 12_000_000, 60_000),
                new("Biowaste", 1, 50, 0, 50, 900_000, 18_000),
                new("Gold", 1, 720, 0, 720, 48_000_000, 66_666),
                new("Painite", 1, 300, 300, 0, 51_000_000, 170_000),
                new("Tritium", 1, 500, 120, 380, 39_500_000, 79_000),
            ];

            List<TradeStationDto> stations =
            [
                new("Shinrarta Dezhra", "Jameson Memorial", jameson.Count, jameson.Sum(x => (long)x.Reward), jameson),
                new("Sol", "Daedalus", daedalus.Count, daedalus.Sum(x => (long)x.Reward), daedalus),
            ];

            return new TradeDto(commodities, stations, completed, stations.Sum(x => x.Reward));
        }

        // ---------------------------------------------------------------- colonisation
        public static ColonisationDto Colonisation()
        {
            List<ColonisationResourceDto> orbis =
            [
                new("Aluminium", "Metals", 51_000, 38_200, 12_800, 3_239),
                new("Steel", "Metals", 70_000, 69_100, 900, 3_000),
                new("CMM Composite", "Industrial Materials", 48_000, 12_000, 36_000, 6_800),
                new("Ceramic Composites", "Industrial Materials", 7_000, 6_500, 500, 500),
                new("Food Cartridges", "Foods", 900, 0, 900, 260),
                new("Liquid Oxygen", "Chemicals", 2_000, 1_200, 800, 900),
            ];
            List<ColonisationResourceDto> outpost =
            [
                new("Copper", "Metals", 250, 0, 250, 700),
                new("Titanium", "Metals", 5_000, 4_995, 5, 1_200),
                new("Water", "Chemicals", 600, 100, 500, 400),
            ];
            List<ColonisationResourceDto> failed =
            [
                new("Polymers", "Industrial Materials", 600, 200, 400, 300),
            ];

            List<ColonisationDepotDto> depots =
            [
                new(3001, "Col 285 Sector AB-C d1", "Orbis Starport (Ocellus)", 0.42, false, false, false, true, orbis.Sum(x => x.Remaining), orbis),
                new(3002, "Col 285 Sector AB-C d1", "Planetary Outpost", 0.97, false, false, false, true, outpost.Sum(x => x.Remaining), outpost),
                new(3003, "Synuefe XY-Z b2", "Civilian Outpost", 0.08, false, true, false, false, failed.Sum(x => x.Remaining), failed),
            ];

            var shopping = orbis.Concat(outpost)
                .OrderBy(x => x.Category).ThenBy(x => x.Name)
                .ToList();

            return new ColonisationDto(depots, shopping);
        }

        // ---------------------------------------------------------------- BGS
        public static BgsDto Bgs(string? tickId, bool showAll)
        {
            List<BgsTickDto> ticks =
            [
                new("tick-3", "14/12/2026 14:02", "14/12/2026 14:02", false),
                new("tick-2", "13/12/2026 13:55", "13/12/2026 13:55", true),
                new("tick-1", "12/12/2026 14:10", "12/12/2026 14:10", false),
            ];
            var selected = ticks.FirstOrDefault(x => x.Id == tickId)?.Id ?? ticks[0].Id;

            List<BgsSystemDto> systems =
            [
                new("Sol", 10477373803, "22,780,919,531", "Mother Gaia", "High", "Federation", "Jerome Archer", true, true, 1, true, true,
                [
                    new("Mother Gaia", "Boom", "Democracy", "45.2%", "5", "1,200,000", "0", "0", "0", "0", 4_500_000, 720, 1_200_000, 120, 2, 0, true, false),
                    new("Sol Workers' Party", "War", "Democracy", "22.1%", "2", "0", "8,400,000", "1", "0", "1,250,000", 0, 0, 0, 0, 0, 3, true, true),
                    new("Sol Constitution Party", "War", "Dictatorship", "21.9%", "", "0", "0", "0", "3", "0", 0, 0, 0, 0, 0, 1, true, false),
                    new("Aegis Core", "None", "Cooperative", "10.8%", "", "0", "0", "0", "0", "0", 0, 0, 0, 0, 0, 0, false, false),
                ]),
                new("Lave", 7269634680, "1,000,000,000", "Lave Radio", "Medium", "Independent", "", true, false, 0, false, true,
                [
                    new("Lave Radio", "Expansion", "Corporate", "62.0%", "++++", "350,000", "0", "0", "0", "88,000", 1_000_000, 200, 0, 0, 0, 0, true, false),
                    new("Lave Co-operative", "Investment", "Cooperative", "38.0%", "", "0", "0", "2", "0", "0", 0, 0, 0, 0, 1, 0, true, false),
                ]),
            ];
            if (showAll)
            {
                systems.Add(new("Achenar", 164098653, "10,000,000,000", "Achenar Empire League", null, "Empire", "Aisling Duval", false, false, 0, false, false,
                [
                    new("Achenar Empire League", "None", "Patronage", "70.0%", "", "0", "0", "0", "0", "0", 0, 0, 0, 0, 0, 0, false, false),
                ]));
            }

            return new BgsDto(ticks, selected, systems);
        }

        // ---------------------------------------------------------------- commander logs
        public static SessionDto Session() => new("Started 12/28/2026 6:05 PM, Open, Heavy Lifter (Type-9 Heavy)",
            [
                new("Time Played", "2h 41m", ""),
                new("Credits", "+184,220,410 cr", "68,650,460 cr an hour"),
                new("Jumps", "23", "612.4 ly"),
            ],
            [
                new("Anaconda", "Anaconda", false, 14, 1, 9_402_118),
                new("Anaconda", "Elite", true, 9, 0, 7_120_000),
                new("Anaconda", "Dangerous", true, 5, 1, 2_282_118),
                new("Python", "Python", false, 3, 0, 1_204_000),
            ],
            [new("Cyclops", 2, 16_000_000)],
            [
                new(1, "Gold", "Abraham Lincoln", "Sol", 720, 34_201_440, 0, 0, 0),
                new(2, "Gold", "Irkutsk", "Alioth", 0, 0, 720, 41_902_560, 7_701_120),
            ],
            [
                new("Missions", [new("Accepted", "12"), new("Completed", "9"), new("Reward", "102,400,000 cr")]),
                new("Travel", [new("Docked", "8"), new("Longest Jump", "31.42 ly")]),
                new("Exploration", [new("Bodies Scanned", "41")]),
            ]);

        public static StatisticsDto Statistics() => new(In(-3),
            [
                new("Bank Account", [new("Balance", "4,210,884,120 cr"), new("Current Assets", "9,801,221,004 cr"), new("Ships Owned", "18")]),
                new("Combat", [new("Bounties Claimed", "4,122"), new("Bounty Hunting Profit", "812,004,221 cr")]),
                new("Exploration", [new("Systems Visited", "11,204"), new("Greatest Distance From Start", "65,279.35 ly")]),
                new("Trading", [new("Markets Traded With", "211"), new("Market Profits", "2,410,998,120 cr")]),
            ]);

        // ---------------------------------------------------------------- exploration
        public static ExplorationDto Exploration()
        {
            List<OrganicDto> bioA =
            [
                new("Bacterium", "Bacterium Tela", "Gold", true, "200 m", "Analyse", "Unsold", 1_949_000, false),
                new("Stratum", "Stratum Tectonicas", "Emerald / Lime", false, "500 m", "Sample", "Unsold", 19_010_800, false),
                new("Tussock", "Tussock Stigmasis", "", false, "100 m", "Prediction", "Unsold", 19_010_800, true),
            ];
            List<OrganicDto> bioB =
            [
                new("Fungoida", "Fungoida Setisis", "Turquoise", true, "300 m", "Log", "Unsold", 1_670_100, false),
                new("Osseus", "Osseus Spiralis", "", false, "800 m", "Prediction", "Unsold", 2_404_700, false),
            ];
            List<OrganicDto> bioSold =
            [
                new("Concha", "Concha Labiata", "Teal", true, "150 m", "Analyse", "Sold", 2_352_400, false),
            ];

            List<BodyDto> current =
            [
                new("Test System A", 0, 0, "Unsold", "K (Yellow-Orange) Star", 0, 0, "", "Discovered", true, false, []),
                new("Test System A 1", 412, 4_400_000, "Unsold", "Earth-like World", 0, 0, "", "WorthMapping", false, false, []),
                new("Test System A 2", 880, 1_250_000, "Unsold", "High metal content world", 2, 1, "3.6M - 21.0M", "MappedByUser", false, true, bioA),
                new("Test System A 3", 1_502, 98_000, "Sold FSS", "Icy body", 0, 3, "", "Discovered", true, false, []),
                new("Test System A 4", 2_330, 640_000, "Sold DSS", "Rocky body", 2, 0, "4.1M", "MappedAndSold", true, false, bioB),
                new("Test System A 5", 4_120, 520, "Unsold", "Gas giant with water based life", 0, 0, "", "UnDiscovered", false, false, []),
                //new("Test System A 5 a", 4_125, 31_000, "Lost", "Rocky ice body", 1, 0, "2.4M", "Notable", false, false, bioSold),
            ];

            List<BodyDto> unsoldBodies =
            [
                new("Old System B 1", 120, 2_900_000, "Unsold", "Water world", 0, 0, "", "MappedByUser", false, false, []),
                new("Old System B 2 a", 340, 61_000, "Unsold", "Rocky body", 1, 0, "1.7M", "Discovered", true, false, bioB),
            ];

            var cur = new ExplorationSystemDto("Test System A", 1, 5, 6_300_000, 22_959_800, false, current);
            List<ExplorationSystemDto> unsold =
            [
                new("Old System B", 2, 2, 2_961_000, 1_670_100, true, unsoldBodies),
                cur,
            ];

            return new ExplorationDto(9_261_000, 6_945_750, 24_629_900, cur, unsold);
        }
    }
}

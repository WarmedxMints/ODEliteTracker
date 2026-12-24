using Newtonsoft.Json.Linq;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.CommanderLogs;
using System.Globalization;

namespace ODEliteTracker.Services.CommanderLogs
{
    /// <summary>The totals the game keeps, which it writes to the journal each time the commander logs in.</summary>
    public static class GameStatistics
    {
        private enum Unit
        {
            None,
            Credits,
            Tonnes,
            LightYears,
            Metres,
            Seconds,
            Decimal
        }

        private sealed record Entry(string Name, Unit Unit = Unit.None);

        // Anything the game adds later is still shown, with its name taken from the journal
        private static readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Bank_Account"] = new(Loc.Later("Balance")),
            ["Current_Wealth"] = new(Loc.Later("Current Assets"), Unit.Credits),
            ["Spent_On_Ships"] = new(Loc.Later("Spent on Ships"), Unit.Credits),
            ["Spent_On_Outfitting"] = new(Loc.Later("Spent on Outfitting"), Unit.Credits),
            ["Spent_On_Repairs"] = new(Loc.Later("Spent on Repairs"), Unit.Credits),
            ["Spent_On_Fuel"] = new(Loc.Later("Spent on Fuel"), Unit.Credits),
            ["Spent_On_Ammo_Consumables"] = new(Loc.Later("Spent on Munitions"), Unit.Credits),
            ["Insurance_Claims"] = new(Loc.Later("Insurance Claims")),
            ["Spent_On_Insurance"] = new(Loc.Later("Total Claim Costs"), Unit.Credits),
            ["Owned_Ship_Count"] = new(Loc.Later("Ships Owned")),
            ["Spent_On_Suits"] = new(Loc.Later("Spent on Suits"), Unit.Credits),
            ["Spent_On_Weapons"] = new(Loc.Later("Spent on Personal Weapons"), Unit.Credits),
            ["Spent_On_Suit_Consumables"] = new(Loc.Later("Spent on Consumables"), Unit.Credits),
            ["Suits_Owned"] = new(Loc.Later("Suits Owned")),
            ["Weapons_Owned"] = new(Loc.Later("Personal Weapons Owned")),
            ["Premium_Stock_Bought"] = new(Loc.Later("Premium Suits and Weapons Bought")),
            ["Spent_On_Premium_Stock"] = new(Loc.Later("Spent on Premium Suits and Weapons"), Unit.Credits),
            ["MercCoins_Current"] = new(Loc.Later("Current Merc Coins")),
            ["MercCoins_Total_Earned"] = new(Loc.Later("Merc Coins Earned")),
            ["MercCoins_Total_Spent"] = new(Loc.Later("Merc Coins Spent")),
            ["MercCoins_Spent_On_MercGear"] = new(Loc.Later("Merc Coins Spent on Outfitting")),
            ["MercCoins_Spent_On_Engineering"] = new(Loc.Later("Merc Coins Spent on Engineering")),
            ["Combat"] = new(Loc.Later("Combat")),
            ["Bounties_Claimed"] = new(Loc.Later("Bounties Claimed")),
            ["Bounty_Hunting_Profit"] = new(Loc.Later("Profit from Bounties"), Unit.Credits),
            ["Combat_Bonds"] = new(Loc.Later("Combat Bonds")),
            ["Combat_Bond_Profits"] = new(Loc.Later("Profit from Combat Bonds"), Unit.Credits),
            ["OnFoot_Combat_Bonds"] = new(Loc.Later("Surface Combat Bonds")),
            ["OnFoot_Combat_Bonds_Profits"] = new(Loc.Later("Profit from Surface Combat Bonds"), Unit.Credits),
            ["Assassinations"] = new(Loc.Later("Assassinations")),
            ["Assassination_Profits"] = new(Loc.Later("Profit from Assassinations"), Unit.Credits),
            ["Highest_Single_Reward"] = new(Loc.Later("Highest Single Reward"), Unit.Credits),
            ["Skimmers_Killed"] = new(Loc.Later("Skimmers Killed")),
            ["OnFoot_Vehicles_Destroyed"] = new(Loc.Later("Vehicles Destroyed on Foot")),
            ["OnFoot_Ships_Destroyed"] = new(Loc.Later("Ships Destroyed on Foot")),
            ["Dropships_Taken"] = new(Loc.Later("Dropships Taken")),
            ["Dropships_Booked"] = new(Loc.Later("Dropships Booked")),
            ["Dropships_Cancelled"] = new(Loc.Later("Dropships Cancelled")),
            ["ConflictZone_High"] = new(Loc.Later("High Intensity Conflicts")),
            ["ConflictZone_Medium"] = new(Loc.Later("Medium Intensity Conflicts")),
            ["ConflictZone_Low"] = new(Loc.Later("Low Intensity Conflicts")),
            ["ConflictZone_Total"] = new(Loc.Later("Total Conflict Zones")),
            ["ConflictZone_High_Wins"] = new(Loc.Later("High Intensity Wins")),
            ["ConflictZone_Medium_Wins"] = new(Loc.Later("Medium Intensity Wins")),
            ["ConflictZone_Low_Wins"] = new(Loc.Later("Low Intensity Wins")),
            ["ConflictZone_Total_Wins"] = new(Loc.Later("Total Wins")),
            ["Settlement_Defended"] = new(Loc.Later("Settlements Defended")),
            ["Settlement_Conquered"] = new(Loc.Later("Settlements Conquered")),
            ["OnFoot_Skimmers_Killed"] = new(Loc.Later("Skimmers Killed on Foot")),
            ["OnFoot_Scavs_Killed"] = new(Loc.Later("Scavengers Killed")),
            ["Crime"] = new(Loc.Later("Crime")),
            ["Notoriety"] = new(Loc.Later("Notoriety")),
            ["Fines"] = new(Loc.Later("Fines")),
            ["Total_Fines"] = new(Loc.Later("Total Fines"), Unit.Credits),
            ["Bounties_Received"] = new(Loc.Later("Bounties Received")),
            ["Total_Bounties"] = new(Loc.Later("Total Bounties"), Unit.Credits),
            ["Highest_Bounty"] = new(Loc.Later("Highest Bounty"), Unit.Credits),
            ["PP2_Fines"] = new(Loc.Later("Powerplay Fines")),
            ["PP2_Total_Fines"] = new(Loc.Later("Total Powerplay Fines"), Unit.Credits),
            ["PP2_Bounties_Received"] = new(Loc.Later("Powerplay Bounties Received")),
            ["PP2_Total_Bounties"] = new(Loc.Later("Total Powerplay Bounties"), Unit.Credits),
            ["PP2_Highest_Bounty"] = new(Loc.Later("Highest Powerplay Bounty"), Unit.Credits),
            ["pfb_received"] = new(Loc.Later("Pilots Federation Bounties Received")),
            ["pfb_total"] = new(Loc.Later("Total Pilots Federation Bounties"), Unit.Credits),
            ["pfb_highest"] = new(Loc.Later("Highest Pilots Federation Bounty"), Unit.Credits),
            ["Total_Cleared_Unclaimed_Bounties"] = new(Loc.Later("Unclaimed Bounties Cleared")),
            ["Total_Cleared_Unclaimed_Crimes"] = new(Loc.Later("Unclaimed Crimes Cleared")),
            ["Payoff_shipscan_Count"] = new(Loc.Later("Ship Scans Paid Off")),
            ["Payoff_shipscan_Total"] = new(Loc.Later("Paid for Ship Scans"), Unit.Credits),
            ["Payoff_contact_Count"] = new(Loc.Later("Contacts Paid Off")),
            ["Payoff_contact_Total"] = new(Loc.Later("Paid to Contacts"), Unit.Credits),
            ["Payoff_underworld_Count"] = new(Loc.Later("Underworld Payoffs")),
            ["Payoff_underworld_Total"] = new(Loc.Later("Paid to the Underworld"), Unit.Credits),
            ["Piracy_Demands_Total"] = new(Loc.Later("Piracy Demands")),
            ["Piracy_Demands_Trustworthy"] = new(Loc.Later("Piracy Demands Honoured")),
            ["Malware_Uploaded"] = new(Loc.Later("Malware Uploaded")),
            ["Settlements_State_Shutdown"] = new(Loc.Later("Settlements Shut Down")),
            ["Production_Sabotage"] = new(Loc.Later("Production Sabotaged")),
            ["Production_Theft"] = new(Loc.Later("Production Stolen")),
            ["Total_Murders"] = new(Loc.Later("Total Murders")),
            ["Citizens_Murdered"] = new(Loc.Later("Citizens Murdered")),
            ["Omnipol_Murdered"] = new(Loc.Later("Omnipol Murdered")),
            ["Guards_Murdered"] = new(Loc.Later("Guards Murdered")),
            ["Data_Stolen"] = new(Loc.Later("Data Stolen")),
            ["Goods_Stolen"] = new(Loc.Later("Goods Stolen")),
            ["Sample_Stolen"] = new(Loc.Later("Samples Stolen")),
            ["Total_Stolen"] = new(Loc.Later("Total Stolen")),
            ["Turrets_Destroyed"] = new(Loc.Later("Turrets Destroyed")),
            ["Turrets_Overloaded"] = new(Loc.Later("Turrets Overloaded")),
            ["Turrets_Total"] = new(Loc.Later("Total Turrets")),
            ["Value_Stolen_StateChange"] = new(Loc.Later("Value Stolen"), Unit.Credits),
            ["Profiles_Cloned"] = new(Loc.Later("Profiles Cloned")),
            ["Smuggling"] = new(Loc.Later("Smuggling")),
            ["Black_Markets_Traded_With"] = new(Loc.Later("Black Markets Traded With")),
            ["Black_Markets_Profits"] = new(Loc.Later("Black Market Profits"), Unit.Credits),
            ["Resources_Smuggled"] = new(Loc.Later("Resources Smuggled")),
            ["stolenGoods_Profits"] = new(Loc.Later("Stolen Goods Profit"), Unit.Credits),
            ["stolenGoods_Qty"] = new(Loc.Later("Stolen Goods Sold")),
            ["stolenGoods_Highest_Single_Transaction"] = new(Loc.Later("Highest Stolen Goods Sale"), Unit.Credits),
            ["stolenGoods_Highest_ProfitPerItem"] = new(Loc.Later("Highest Stolen Goods Profit per Item"), Unit.Credits),
            ["stolenGoods_Average_Profit"] = new(Loc.Later("Average Stolen Goods Profit"), Unit.Credits),
            ["illegalGoods_Profits"] = new(Loc.Later("Illegal Goods Profit"), Unit.Credits),
            ["illegalGoods_Qty"] = new(Loc.Later("Illegal Goods Sold")),
            ["illegalGoods_Highest_Single_Transaction"] = new(Loc.Later("Highest Illegal Goods Sale"), Unit.Credits),
            ["illegalGoods_Highest_ProfitPerItem"] = new(Loc.Later("Highest Illegal Goods Profit per Item"), Unit.Credits),
            ["illegalGoods_Average_Profit"] = new(Loc.Later("Average Illegal Goods Profit"), Unit.Credits),
            ["Trading"] = new(Loc.Later("Trading")),
            ["Markets_Traded_With"] = new(Loc.Later("Markets Traded With")),
            ["Market_Profits"] = new(Loc.Later("Market Profits"), Unit.Credits),
            ["Resources_Traded"] = new(Loc.Later("Resources Traded")),
            ["Average_Profit"] = new(Loc.Later("Average Profit"), Unit.Credits),
            ["Highest_Single_Transaction"] = new(Loc.Later("Highest Single Transaction"), Unit.Credits),
            ["Data_Sold"] = new(Loc.Later("Data Sold")),
            ["Goods_Sold"] = new(Loc.Later("Goods Sold")),
            ["Assets_Sold"] = new(Loc.Later("Assets Sold")),
            ["Mining"] = new(Loc.Later("Mining")),
            ["Mining_Profits"] = new(Loc.Later("Mining Profits"), Unit.Credits),
            ["Quantity_Mined"] = new(Loc.Later("Quantity Mined"), Unit.Tonnes),
            ["Materials_Collected"] = new(Loc.Later("Materials Collected")),
            ["Exploration"] = new(Loc.Later("Exploration")),
            ["Systems_Visited"] = new(Loc.Later("Systems Visited")),
            ["Exploration_Profits"] = new(Loc.Later("Profits from Exploration"), Unit.Credits),
            ["Planets_Scanned_To_Level_2"] = new(Loc.Later("Level 2 Detailed Scans")),
            ["Planets_Scanned_To_Level_3"] = new(Loc.Later("Level 3 Detailed Scans")),
            ["Efficient_Scans"] = new(Loc.Later("Efficiency Bonuses")),
            ["Highest_Payout"] = new(Loc.Later("Highest Payout"), Unit.Credits),
            ["Total_Hyperspace_Distance"] = new(Loc.Later("Total Hyperspace Distance"), Unit.LightYears),
            ["Total_Hyperspace_Jumps"] = new(Loc.Later("Total Hyperspace Jumps")),
            ["Greatest_Distance_From_Start"] = new(Loc.Later("Max Distance from Start"), Unit.LightYears),
            ["Time_Played"] = new(Loc.Later("Time Played"), Unit.Seconds),
            ["OnFoot_Distance_Travelled"] = new(Loc.Later("Distance Travelled on Foot"), Unit.Metres),
            ["Shuttle_Journeys"] = new(Loc.Later("Shuttle Journeys")),
            ["Shuttle_Distance_Travelled"] = new(Loc.Later("Shuttle Distance Travelled"), Unit.LightYears),
            ["Spent_On_Shuttles"] = new(Loc.Later("Spent on Shuttles"), Unit.Credits),
            ["First_Footfalls"] = new(Loc.Later("First Footfalls")),
            ["Planet_Footfalls"] = new(Loc.Later("Planets Walked On")),
            ["Settlements_Visited"] = new(Loc.Later("Settlements Visited")),
            ["Passengers"] = new(Loc.Later("Passengers")),
            ["Passengers_Missions_Accepted"] = new(Loc.Later("Missions Accepted")),
            ["Passengers_Missions_Disgruntled"] = new(Loc.Later("Disgruntled Passengers")),
            ["Passengers_Missions_Bulk"] = new(Loc.Later("Total Bulk Passengers Delivered")),
            ["Passengers_Missions_VIP"] = new(Loc.Later("Total VIPs Delivered")),
            ["Passengers_Missions_Delivered"] = new(Loc.Later("Total Delivered")),
            ["Passengers_Missions_Ejected"] = new(Loc.Later("Total Ejected")),
            ["Search_And_Rescue"] = new(Loc.Later("Search and Rescue")),
            ["SearchRescue_Traded"] = new(Loc.Later("Total Items Rescued")),
            ["SearchRescue_Profit"] = new(Loc.Later("Total Profit"), Unit.Credits),
            ["SearchRescue_Count"] = new(Loc.Later("Total Rescue Transactions")),
            ["Salvage_Legal_POI"] = new(Loc.Later("Legal Salvage Value (surface)"), Unit.Credits),
            ["Salvage_Legal_Settlements"] = new(Loc.Later("Legal Salvage Value (settlements)"), Unit.Credits),
            ["Salvage_Illegal_POI"] = new(Loc.Later("Illegal Salvage Value (surface)"), Unit.Credits),
            ["Salvage_Illegal_Settlements"] = new(Loc.Later("Illegal Salvage Value (settlements)"), Unit.Credits),
            ["Maglocks_Opened"] = new(Loc.Later("Maglocks Cut")),
            ["Panels_Opened"] = new(Loc.Later("Panels Cut")),
            ["Settlements_State_FireOut"] = new(Loc.Later("Settlement Fires Extinguished")),
            ["Settlements_State_Reboot"] = new(Loc.Later("Settlements Rebooted")),
            ["Squadron"] = new(Loc.Later("Squadron")),
            ["Squadron_Bank_Credits_Deposited"] = new(Loc.Later("Credits Deposited"), Unit.Credits),
            ["Squadron_Bank_Credits_Withdrawn"] = new(Loc.Later("Credits Withdrawn"), Unit.Credits),
            ["Squadron_Bank_Commodities_Deposited_Num"] = new(Loc.Later("Commodities Deposited"), Unit.Tonnes),
            ["Squadron_Bank_Commodities_Deposited_Value"] = new(Loc.Later("Value of Commodities Deposited"), Unit.Credits),
            ["Squadron_Bank_Commodities_Withdrawn_Num"] = new(Loc.Later("Commodities Withdrawn"), Unit.Tonnes),
            ["Squadron_Bank_Commodities_Withdrawn_Value"] = new(Loc.Later("Value of Commodities Withdrawn"), Unit.Credits),
            ["Squadron_Bank_PersonalAssets_Deposited_Num"] = new(Loc.Later("Personal Assets Deposited")),
            ["Squadron_Bank_PersonalAssets_Deposited_Value"] = new(Loc.Later("Value of Personal Assets Deposited"), Unit.Credits),
            ["Squadron_Bank_PersonalAssets_Withdrawn_Num"] = new(Loc.Later("Personal Assets Withdrawn")),
            ["Squadron_Bank_PersonalAssets_Withdrawn_Value"] = new(Loc.Later("Value of Personal Assets Withdrawn"), Unit.Credits),
            ["Squadron_Bank_Ships_Deposited_Num"] = new(Loc.Later("Ships Deposited")),
            ["Squadron_Bank_Ships_Deposited_Value"] = new(Loc.Later("Value of Ships Deposited"), Unit.Credits),
            ["Squadron_Leaderboard_aegis_highestcontribution"] = new(Loc.Later("Best Aegis Contribution")),
            ["Squadron_Leaderboard_bgs_highestcontribution"] = new(Loc.Later("Best BGS Contribution")),
            ["Squadron_Leaderboard_bounty_highestcontribution"] = new(Loc.Later("Best Bounty Contribution")),
            ["Squadron_Leaderboard_colonisation_contribution_highestcontribution"] = new(Loc.Later("Best Colonisation Contribution")),
            ["Squadron_Leaderboard_combat_highestcontribution"] = new(Loc.Later("Best Combat Contribution")),
            ["Squadron_Leaderboard_cqc_highestcontribution"] = new(Loc.Later("Best CQC Contribution")),
            ["Squadron_Leaderboard_exploration_highestcontribution"] = new(Loc.Later("Best Exploration Contribution")),
            ["Squadron_Leaderboard_mining_highestcontribution"] = new(Loc.Later("Best Mining Contribution")),
            ["Squadron_Leaderboard_powerplay_highestcontribution"] = new(Loc.Later("Best Powerplay Contribution")),
            ["Squadron_Leaderboard_trade_highestcontribution"] = new(Loc.Later("Best Trade Contribution")),
            ["Squadron_Leaderboard_trade_illicit_highestcontribution"] = new(Loc.Later("Best Illicit Trade Contribution")),
            ["Squadron_Leaderboard_operationscore_highestcontribution"] = new(Loc.Later("Best Operation Score")),
            ["Squadron_Leaderboard_podiums"] = new(Loc.Later("Podium Finishes")),
            ["TG_ENCOUNTERS"] = new(Loc.Later("Thargoid Encounters")),
            ["TG_ENCOUNTER_WAKES"] = new(Loc.Later("Wakes Scanned")),
            ["TG_ENCOUNTER_IMPRINT"] = new(Loc.Later("Imprints Found")),
            ["TG_ENCOUNTER_KILLED"] = new(Loc.Later("Thargoids Killed")),
            ["TG_ENCOUNTER_TOTAL"] = new(Loc.Later("Total Encounters")),
            ["TG_ENCOUNTER_TOTAL_LAST_SYSTEM"] = new(Loc.Later("Last Seen In")),
            ["TG_ENCOUNTER_TOTAL_LAST_TIMESTAMP"] = new(Loc.Later("Last Seen At")),
            ["TG_ENCOUNTER_TOTAL_LAST_SHIP"] = new(Loc.Later("Last Seen From")),
            ["TG_SCOUT_COUNT"] = new(Loc.Later("Scouts Destroyed")),
            ["Crafting"] = new(Loc.Later("Crafting")),
            ["Count_Of_Used_Engineers"] = new(Loc.Later("Engineers Used")),
            ["Recipes_Generated"] = new(Loc.Later("Upgrades Generated")),
            ["Recipes_Generated_Rank_1"] = new(Loc.Later("Grade 1 Upgrades Generated")),
            ["Recipes_Generated_Rank_2"] = new(Loc.Later("Grade 2 Upgrades Generated")),
            ["Recipes_Generated_Rank_3"] = new(Loc.Later("Grade 3 Upgrades Generated")),
            ["Recipes_Generated_Rank_4"] = new(Loc.Later("Grade 4 Upgrades Generated")),
            ["Recipes_Generated_Rank_5"] = new(Loc.Later("Grade 5 Upgrades Generated")),
            ["Suit_Mods_Applied"] = new(Loc.Later("Suit Modifications Applied")),
            ["Weapon_Mods_Applied"] = new(Loc.Later("Weapon Modifications Applied")),
            ["Suits_Upgraded"] = new(Loc.Later("Suits Upgraded")),
            ["Weapons_Upgraded"] = new(Loc.Later("Weapons Upgraded")),
            ["Suits_Upgraded_Full"] = new(Loc.Later("Suits Fully Upgraded")),
            ["Weapons_Upgraded_Full"] = new(Loc.Later("Weapons Fully Upgraded")),
            ["Suit_Mods_Applied_Full"] = new(Loc.Later("Suits Fully Modified")),
            ["Weapon_Mods_Applied_Full"] = new(Loc.Later("Weapons Fully Modified")),
            ["Crew"] = new(Loc.Later("Crew")),
            ["NpcCrew_TotalWages"] = new(Loc.Later("Total Wages"), Unit.Credits),
            ["NpcCrew_Hired"] = new(Loc.Later("Crew Hired")),
            ["NpcCrew_Fired"] = new(Loc.Later("Crew Fired")),
            ["NpcCrew_Died"] = new(Loc.Later("Crew Died")),
            ["Multicrew"] = new(Loc.Later("Multicrew")),
            ["Multicrew_Time_Total"] = new(Loc.Later("Total Time"), Unit.Seconds),
            ["Multicrew_Gunner_Time_Total"] = new(Loc.Later("Time as Gunner"), Unit.Seconds),
            ["Multicrew_Fighter_Time_Total"] = new(Loc.Later("Time in Fighter"), Unit.Seconds),
            ["Multicrew_Credits_Total"] = new(Loc.Later("Total Credits"), Unit.Credits),
            ["Multicrew_Fines_Total"] = new(Loc.Later("Total Fines"), Unit.Credits),
            ["CQC"] = new(Loc.Later("CQC")),
            ["CQC_Credits_Earned"] = new(Loc.Later("Credits Earned"), Unit.Credits),
            ["CQC_Time_Played"] = new(Loc.Later("Time Played"), Unit.Seconds),
            ["CQC_KD"] = new(Loc.Later("Kill to Death Ratio"), Unit.Decimal),
            ["CQC_Kills"] = new(Loc.Later("Kills")),
            ["CQC_WL"] = new(Loc.Later("Win to Loss Ratio"), Unit.Decimal),
            ["Material_Trader_Stats"] = new(Loc.Later("Material Trader")),
            ["Trades_Completed"] = new(Loc.Later("Trades Completed")),
            ["Materials_Traded"] = new(Loc.Later("Materials Traded")),
            ["Encoded_Materials_Traded"] = new(Loc.Later("Encoded Materials Traded")),
            ["Raw_Materials_Traded"] = new(Loc.Later("Raw Materials Traded")),
            ["Grade_1_Materials_Traded"] = new(Loc.Later("Grade 1 Materials Traded")),
            ["Grade_2_Materials_Traded"] = new(Loc.Later("Grade 2 Materials Traded")),
            ["Grade_3_Materials_Traded"] = new(Loc.Later("Grade 3 Materials Traded")),
            ["Grade_4_Materials_Traded"] = new(Loc.Later("Grade 4 Materials Traded")),
            ["Grade_5_Materials_Traded"] = new(Loc.Later("Grade 5 Materials Traded")),
            ["Assets_Traded_In"] = new(Loc.Later("Assets Traded In")),
            ["Assets_Traded_Out"] = new(Loc.Later("Assets Traded Out")),
            ["FLEETCARRIER"] = new(Loc.Later("Fleet Carrier")),
            ["FLEETCARRIER_EXPORT_TOTAL"] = new(Loc.Later("Commodities Exported"), Unit.Tonnes),
            ["FLEETCARRIER_IMPORT_TOTAL"] = new(Loc.Later("Commodities Imported"), Unit.Tonnes),
            ["FLEETCARRIER_TRADEPROFIT_TOTAL"] = new(Loc.Later("Trade Income"), Unit.Credits),
            ["FLEETCARRIER_TRADESPEND_TOTAL"] = new(Loc.Later("Trade Spending"), Unit.Credits),
            ["FLEETCARRIER_STOLENPROFIT_TOTAL"] = new(Loc.Later("Stolen Goods Income"), Unit.Credits),
            ["FLEETCARRIER_STOLENSPEND_TOTAL"] = new(Loc.Later("Stolen Goods Spending"), Unit.Credits),
            ["FLEETCARRIER_DISTANCE_TRAVELLED"] = new(Loc.Later("Distance Travelled"), Unit.LightYears),
            ["FLEETCARRIER_TOTAL_JUMPS"] = new(Loc.Later("Total Jumps")),
            ["FLEETCARRIER_SHIPYARD_SOLD"] = new(Loc.Later("Ships Sold")),
            ["FLEETCARRIER_SHIPYARD_PROFIT"] = new(Loc.Later("Shipyard Profit"), Unit.Credits),
            ["FLEETCARRIER_OUTFITTING_SOLD"] = new(Loc.Later("Modules Sold")),
            ["FLEETCARRIER_OUTFITTING_PROFIT"] = new(Loc.Later("Outfitting Profit"), Unit.Credits),
            ["FLEETCARRIER_REARM_TOTAL"] = new(Loc.Later("Ships Rearmed")),
            ["FLEETCARRIER_REFUEL_TOTAL"] = new(Loc.Later("Ships Refuelled")),
            ["FLEETCARRIER_REFUEL_PROFIT"] = new(Loc.Later("Refuel Profit"), Unit.Credits),
            ["FLEETCARRIER_REPAIRS_TOTAL"] = new(Loc.Later("Ships Repaired")),
            ["FLEETCARRIER_VOUCHERS_REDEEMED"] = new(Loc.Later("Vouchers Redeemed")),
            ["FLEETCARRIER_VOUCHERS_PROFIT"] = new(Loc.Later("Voucher Profit"), Unit.Credits),
            ["Exobiology"] = new(Loc.Later("Exobiology")),
            ["Organic_Genus_Encountered"] = new(Loc.Later("Genera Encountered")),
            ["Organic_Species_Encountered"] = new(Loc.Later("Species Encountered")),
            ["Organic_Variant_Encountered"] = new(Loc.Later("Variants Encountered")),
            ["Organic_Data_Profits"] = new(Loc.Later("Organic Data Profit"), Unit.Credits),
            ["Organic_Data"] = new(Loc.Later("Organic Data Sold")),
            ["First_Logged_Profits"] = new(Loc.Later("First Logged Profit"), Unit.Credits),
            ["First_Logged"] = new(Loc.Later("First Logged")),
            ["Organic_Systems"] = new(Loc.Later("Systems with Organics")),
            ["Organic_Planets"] = new(Loc.Later("Planets with Organics")),
            ["Organic_Genus"] = new(Loc.Later("Genera Analysed")),
            ["Organic_Species"] = new(Loc.Later("Species Analysed")),
        };

        private static readonly Dictionary<string, string> passengers = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Tourist"] = Loc.Later("Tourists"),
            ["Explorers"] = Loc.Later("Explorers"),
            ["Businessmen"] = Loc.Later("Business Travellers"),
            ["Refugee"] = Loc.Later("Refugees"),
            ["Medical"] = Loc.Later("Medical Passengers"),
            ["Criminal"] = Loc.Later("Criminals"),
            ["HeadOfState"] = Loc.Later("Heads of State"),
            ["PoliticalPrisoner"] = Loc.Later("Political Prisoners"),
            ["FreedomFighters"] = Loc.Later("Freedom Fighters"),
            ["ScienceTeams"] = Loc.Later("Science Teams"),
            ["Celebrities"] = Loc.Later("Celebrities"),
            ["Protestors"] = Loc.Later("Protestors"),
            ["AidWorker"] = Loc.Later("Aid Workers"),
            ["POW"] = Loc.Later("Prisoners of War"),
            ["Politicians"] = Loc.Later("Politicians"),
            ["Soldiers"] = Loc.Later("Soldiers"),
        };

        public static List<LogGroup> Read(string json)
        {
            var groups = new List<LogGroup>();
            foreach (var section in JObject.Parse(json).Properties())
            {
                if (section.Value is not JObject values)
                    continue;

                var lines = values.Properties().Select(x => new LogLine(GetName(x.Name, section.Name), GetValue(x))).ToList();
                if (lines.Count > 0)
                    groups.Add(new(GetName(section.Name, string.Empty), lines));
            }
            return groups;
        }

        private static string GetName(string key, string section)
        {
            if (entries.TryGetValue(key, out var entry))
                return Loc.Get(entry.Name);

            // Passengers_Missions_Tourist_vip_delivered
            if (key.Split('_') is ["Passengers", "Missions", var kind, var size, var end] && passengers.TryGetValue(kind, out var passenger))
            {
                var name = Loc.Get(passenger);
                switch ((size.ToLowerInvariant(), end.ToLowerInvariant()))
                {
                    case ("vip", "delivered"): return Loc.Format($"{name} Delivered (VIP)");
                    case ("vip", "ejected"): return Loc.Format($"{name} Ejected (VIP)");
                    case ("bulk", "delivered"): return Loc.Format($"{name} Delivered (bulk)");
                    case ("bulk", "ejected"): return Loc.Format($"{name} Ejected (bulk)");
                }
            }

            // Most start with the name of what they are in
            if (section.Length > 0 && key.StartsWith(section + "_", StringComparison.OrdinalIgnoreCase))
                key = key[(section.Length + 1)..];
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(LogNames.SplitWords(key));
        }

        private static string GetValue(JProperty property)
        {
            if (property.Value.Type is not (JTokenType.Integer or JTokenType.Float))
                return property.Value.ToString();

            var value = (double)property.Value;
            return entries.GetValueOrDefault(property.Name)?.Unit switch
            {
                Unit.Credits => $"{value:N0} cr",
                Unit.Tonnes => $"{value:N0} t",
                Unit.LightYears => $"{value:N2} ly",
                Unit.Metres => $"{value / 1000:N1} km",
                Unit.Seconds => Loc.Format($"{Math.Floor(value / 3600):N0}h {(int)(value / 60) % 60:00}m"),
                Unit.Decimal => value.ToString("N2"),
                _ => value.ToString(property.Value.Type == JTokenType.Float ? "N2" : "N0")
            };
        }
    }
}

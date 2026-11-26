using EFCore.BulkExtensions;
using EliteJournalReader;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using ODEliteTracker.Database.DTOs;
using ODEliteTracker.Models.Bookmarks;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.ViewModels.ModelViews.Bookmarks;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODJournalDatabase.Database.DTOs;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Helpers.IO;
using BGSIgnoredSystems = ODEliteTracker.Models.BGS.BGSIgnoredSystems;

namespace ODEliteTracker.Database
{
    public sealed class ODEliteTrackerDatabaseProvider(ODEliteTrackerDbContextFactory contextFactory) : IODDatabaseProvider
    {
        private readonly ODEliteTrackerDbContextFactory _contextFactory = contextFactory;

        #region Commander Methods
        public async Task<List<JournalCommander>> GetAllJournalCommanders(bool includeHidden = false)
        {
            using var context = _contextFactory.CreateDbContext();

            if (!context.JournalCommanders.Any())
                return [];

            if (includeHidden)
            {
                var allCmdrs = await context.JournalCommanders
                    .Select(x => new JournalCommander(x.Id, x.Name, x.JournalDir, x.LastFile, x.IsHidden, x.UseCAPI, x.MigratedTo))
                    .ToListAsync();

                var reslt = allCmdrs.OrderBy(x => x.Name.Contains("(Legacy)"))
                                    .ThenBy(x => x.Name);
                return [.. reslt];
            }

            var cmdrs = await context.JournalCommanders
                .Where(x => x.IsHidden == false)
                .Select(x => new JournalCommander(x.Id, x.Name, x.JournalDir, x.LastFile, x.IsHidden, x.UseCAPI, x.MigratedTo))
                .ToListAsync();

            var ret = cmdrs.OrderBy(x => x.Name.Contains("(Legacy)"))
                            .ThenBy(x => x.Name);

            await context.Database.CloseConnectionAsync();
            return [.. ret];
        }

        public JournalCommander AddCommander(JournalCommander cmdr, bool updateHidden = false, bool updateCAPI = false)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.JournalCommanders.FirstOrDefault(x => string.Equals(x.Name, cmdr.Name));

            if (known == null)
            {
                known = new JournalCommanderDTO
                {
                    Name = cmdr.Name,
                    LastFile = cmdr.LastFile ?? string.Empty,
                    JournalDir = cmdr.JournalPath ?? string.Empty,
                    IsHidden = cmdr.IsHidden,
                    UseCAPI = cmdr.UseCAPI
                };
                context.JournalCommanders.Add(known);
                context.SaveChanges();
                return new(known.Id, known.Name, known.JournalDir, known.LastFile, known.IsHidden, known.UseCAPI, known.MigratedTo);
            }

            known.LastFile = cmdr.LastFile ?? string.Empty;
            known.JournalDir = cmdr.JournalPath ?? string.Empty;
            known.Name = cmdr.Name;
            if (updateHidden)
                known.IsHidden = cmdr.IsHidden;
            if (updateCAPI)
                known.UseCAPI = cmdr.UseCAPI;
            context.SaveChanges();
            context.Database.CloseConnection();

            //If migrated, return the new commander instead
            if (known.MigratedTo > 0)
            {
                var newCommander = context.JournalCommanders.FirstOrDefault(x => x.Id == known.MigratedTo);

                if (newCommander != null)
                {
                    return new(newCommander.Id, newCommander.Name, newCommander.JournalDir, newCommander.LastFile, newCommander.IsHidden, newCommander.UseCAPI, newCommander.MigratedTo);
                }
            }

            return new(known.Id, known.Name, known.JournalDir, known.LastFile, known.IsHidden, known.UseCAPI, known.MigratedTo);
        }

        public JournalCommander? GetCommander(int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.JournalCommanders.FirstOrDefault(x => x.Id == cmdrId);

            if (known == null)
            {
                return null;
            }

            return new(known.Id, known.Name, known.JournalDir, known.LastFile, known.IsHidden, known.UseCAPI, known.MigratedTo);
        }

        public async Task DeleteCommander(int commanderID)
        {
            using var context = _contextFactory.CreateDbContext();

            var cmdr = context.JournalCommanders.FirstOrDefault(x => x.Id == commanderID);

            if (cmdr == null)
            {
                return;
            }

            await context.JournalEntries.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);
            await context.IgnoredBounties.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);
            await context.SpanshRoutes.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);
            await context.WatchedMarkets.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);

            context.JournalCommanders.Remove(cmdr);

            var migratedCommander = context.JournalCommanders.FirstOrDefault(x => x.MigratedTo == cmdr.Id);

            if (migratedCommander != null)
            {
                context.JournalCommanders.Remove(migratedCommander);
                await context.JournalEntries.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
                await context.IgnoredBounties.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
                await context.SpanshRoutes.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
                await context.WatchedMarkets.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
            }
            await context.SaveChangesAsync(true);
        }

        public async Task<bool> MigrateCommander(int oldID, int newID)
        {
            using var context = _contextFactory.CreateDbContext();

            var oldCommander = context.JournalCommanders.FirstOrDefault(x => x.Id == oldID);
            var newCommander = context.JournalCommanders.FirstOrDefault(x => x.Id == newID);

            if (oldCommander == null || newCommander == null)
                return false;


            await context.Database.ExecuteSqlAsync(
                @$"UPDATE JournalEntries SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};
                UPDATE IgnoredBounties SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};
                UPDATE SpanshRoutes SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};
                UPDATE WatchedMarkets SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};").ConfigureAwait(true);

            oldCommander.MigratedTo = newCommander.Id;

            await context.SaveChangesAsync();

            return true;
        }
        #endregion

        #region Journal Methods
        private ODEliteTrackerDbContext? journalContext;
        public bool HasJournalEntry(string filename, long offset, bool newContext = false)
        {
            journalContext ??= _contextFactory.CreateDbContext();

            var context = newContext ? _contextFactory.CreateDbContext() : journalContext;

            return context.JournalEntries.Any(x => x.Filename == filename && x.Offset == offset);
        }
        public void AddJournalEntries(List<JournalEntry> journalEntries)
        {
            var entriesToAdd = journalEntries
                .OrderBy(x => x.Filename)
                .ThenBy(x => x.Offset)
                .Select(x => new JournalEntryDTO(x.Filename,
                                                 x.Offset,
                                                 x.TimeStamp,
                                                 x.CommanderID,
                                                 (int)x.EventType,
                                                 x.OriginalEvent?.ToString(Formatting.None) ?? string.Empty)

                ).ToArray();


            using var context = _contextFactory.CreateDbContext();

            context.BulkInsertOrUpdate(entriesToAdd, new BulkConfig() { PropertiesToIncludeOnCompare = ["TimeStamp", "Offset"] });

            var connection = context.Database.GetDbConnection();
            connection.Open();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "pragma optimize;";
                command.ExecuteNonQuery();
            }

            //refresh our context
            journalContext = _contextFactory.CreateDbContext();
        }

        public async Task<List<JournalEntry>> GetAllJournalEntries(int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var ret = await context.JournalEntries
                .Where(x => x.CommanderID == cmdrId)
                .OrderBy(x => x.TimeStamp)
                .ThenBy(x => x.Offset)
                .Select(x => new JournalEntry(
                    x.Filename,
                    x.Offset,
                    x.CommanderID,
                    (JournalTypeEnum)x.EventTypeId,
                    JournalWatcher.GetEventData(x.EventData),
                    null))
                .ToListAsync();

            return ret;
        }

        public async Task<List<JournalEntry>> GetJournalEntriesOfType(int cmdrId, List<JournalTypeEnum> types)
        {
            return await GetJournalEntriesOfType(cmdrId, types, DateTime.MinValue);
        }

        public async Task GetJournalsStream(int cmdrId, IEnumerable<JournalTypeEnum> types, DateTime age, Func<JournalEntry, Task> callBack, IProgress<int> progress)
        {
            using var context = _contextFactory.CreateDbContext();
            var journals = context.JournalEntries.Where(x => x.CommanderID == cmdrId && x.TimeStamp.Date >= age.Date)
                                                 .Where(x => types.Contains((JournalTypeEnum)x.EventTypeId))
                                                 .OrderBy(x => x.TimeStamp)
                                                 .ThenBy(x => x.Offset)
                                                 .AsNoTrackingWithIdentityResolution();
            await StreamJournals(journals, callBack, progress);
        }

        private static async Task StreamJournals(IQueryable<JournalEntryDTO> journals, Func<JournalEntry, Task> callBack, IProgress<int> progress)
        {
            int total = await journals.CountAsync();
            double processedCount = 0;
            int lastReportedPercent = -1;
            await foreach (var x in journals.AsAsyncEnumerable())
            {
                var entry = new JournalEntry(
                    x.Filename,
                    x.Offset,
                    x.CommanderID,
                    (JournalTypeEnum)x.EventTypeId,
                    JournalWatcher.GetEventData(x.EventData),
                    null);

                await callBack(entry);
                processedCount++;
                int currentPercent = (int)((processedCount / total) * 100);

                if (currentPercent > lastReportedPercent)
                {
                    lastReportedPercent = currentPercent;
                    progress?.Report(currentPercent);
                }                  
            }
        }

        public async Task<List<JournalEntry>> GetJournalEntriesOfType(int cmdrId, List<JournalTypeEnum> types, DateTime age)
        {
            if (types.Contains(JournalTypeEnum.Fileheader) == false)
                types.Add(JournalTypeEnum.Fileheader);

            using var context = _contextFactory.CreateDbContext();

            var ret = await context.JournalEntries
                .Where(x => x.CommanderID == cmdrId
                            && x.TimeStamp.Date >= age.Date
                            && types.Contains((JournalTypeEnum)x.EventTypeId))
                .OrderBy(x => x.TimeStamp)
                .ThenBy(x => x.Offset)
                .Select(x => new JournalEntry(
                    x.Filename,
                    x.Offset,
                    x.CommanderID,
                    (JournalTypeEnum)x.EventTypeId,
                    JournalWatcher.GetEventData(x.EventData),
                    null))
                .ToListAsync();

            var firstHeader = ret.FirstOrDefault(x => x.EventType == JournalTypeEnum.Fileheader);

            if (firstHeader != null)
            {
                var index = ret.IndexOf(firstHeader);

                if (index > 0)
                {
                    ret.RemoveRange(0, index);
                }
            }
            return ret;
        }

        public Task ParseJournalEventsOfType(int cmdrId, List<JournalTypeEnum> types, Action<JournalEntry> callback, DateTime age)
        {
            using var context = _contextFactory.CreateDbContext();

            var entries = context.JournalEntries
                .Where(x => x.TimeStamp >= age && cmdrId == x.CommanderID)
                .EventTypeCompare(types)
                .OrderBy(x => x.TimeStamp)
                .ThenBy(x => x.Offset);

            foreach (var e in entries)
            {
                callback.Invoke(new JournalEntry(
                    e.Filename,
                    e.Offset,
                    e.CommanderID,
                    (JournalTypeEnum)e.EventTypeId,
                    JournalWatcher.GetEventData(e.EventData),
                    null));
            }
            return Task.CompletedTask;
        }

        public HashSet<string> GetAllReadFilenames()
        {
            var fourWeeks = DateTime.UtcNow.AddDays(-28);
            using var context = _contextFactory.CreateDbContext();

            var entries = context.JournalEntries
                .Where(x => x.EventTypeId == (int)JournalTypeEnum.Shutdown && x.TimeStamp >= fourWeeks
                || x.EventTypeId == (int)JournalTypeEnum.Fileheader && x.TimeStamp < fourWeeks)
                .Select(x => x.Filename)
                .Distinct()
                .ToHashSet();

            return entries;
        }
        #endregion

        #region Settings
        public List<SettingsDTO> GetAllSettings()
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.Settings];
        }

        public void AddSettings(List<SettingsDTO> settings)
        {
            using var context = _contextFactory.CreateDbContext();

            context.Settings.
                UpsertRange(settings)
                .On(x => x.Id)
                .Run();

            context.SaveChanges();

            context.Database.CloseConnection();
        }

        public void AddSetting(SettingsDTO settings)
        {
            using var context = _contextFactory.CreateDbContext();

            context.Settings.
                Upsert(settings)
                .On(x => x.Id)
                .Run();

            context.SaveChanges();
        }
        #endregion

        #region Database
        public async Task ResetDatabaseAsync()
        {
            using var context = _contextFactory.CreateDbContext();

            await context.Database.ExecuteSqlRawAsync(
                "DELETE FROM JournalCommanders;" +
                "DELETE FROM JournalEntries;" +
                "DELETE FROM InactiveDepots;" +
                "DELETE FROM BGSIgnoredSystems;" +
                "DELETE FROM IgnoredBounties;" +
                "DELETE FROM SpanshRoutes;" +
                "DELETE FROM WatchedMarkets;" +
                "DELETE FROM SQLITE_SEQUENCE WHERE name='CommanderIgnoredSystems';" +
                "DELETE FROM SQLITE_SEQUENCE WHERE name='CartoIgnoredSystems';" +
                "DELETE FROM SQLITE_SEQUENCE WHERE name='InactiveDepots';");

            await context.SaveChangesAsync();
            context.Database.CloseConnection();
        }
        #endregion

        #region Colonisation
        public List<ColonisationRouteSystem> GetColonisationRoute(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            var systems = context.ColonisationRouteSystems
                .Where(x => x.CommanderId == commanderId)
                .OrderBy(x => x.HopNumber)
                .Select(x => new ColonisationRouteSystem(x));
            return [.. systems];
        }

        public void SaveColonitationRoute(List<ColonisationRouteSystem> systems, int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            var commanderSystems = context.ColonisationRouteSystems.Where(x => x.CommanderId == commanderId);

            foreach (var system in commanderSystems)
            {
                context.ColonisationRouteSystems.Remove(system);
            }
            //-1 is the designation for a target system
            //0 is the start system
            var startAndEndSystems = systems.Where(x => x.HopNumber < 0);

            context.ColonisationRouteSystems.AddRange(startAndEndSystems.Select(x => new ColonisationRouteSystemDTO(
                    commanderId,
                    x.SystemAddress,
                    x.HopNumber,
                    x.SystemName,
                    x.Position.X,
                    x.Position.Y,
                    x.Position.Z,
                    x.StarClass,
                    x.Built,
                    x.Hub,
                    x.Notes,
                    x.BodyCount,
                    x.StarCount)));

            var routeSystems = systems.Where(x => x.HopNumber >= 0).ToList();
            var count = routeSystems.Count;

            for (var i = 0; i < count; i++)
            {
                var system = routeSystems[i];

                var newSystem = new ColonisationRouteSystemDTO(
                    commanderId,
                    system.SystemAddress, 
                    i + 1,
                    system.SystemName, 
                    system.Position.X,
                    system.Position.Y,
                    system.Position.Z,
                    system.StarClass,
                    system.Built,
                    system.Hub,
                    system.Notes,
                    system.BodyCount,
                    system.StarCount);

                context.ColonisationRouteSystems.Add(newSystem);
            }

            context.SaveChanges();
        }

        public List<WatchedMarket> GetWatchedMarkets(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.WatchedMarkets.Where(x => x.CommanderID == commanderId).Select(x => new WatchedMarket(x))];
        }

        public void RemoveWatchedMarket(WatchedMarket market, int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            var watchedMarket = context.WatchedMarkets.FirstOrDefault(x => x.CommanderID == commanderId && x.MarketID == market.MarketID);

            if (watchedMarket == null)
                return;

            context.WatchedMarkets.Remove(watchedMarket);

            context.SaveChanges();
        }

        public void AddWatchedMarket(WatchedMarket market, int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            context.WatchedMarkets
                .Upsert(new WatchedMarketDTO(market.Name, market.MarketID, Json.SerialiseJsonToString(market.ItemsForPurchase), commanderId))
                .On(dto => new { dto.CommanderID, dto.MarketID })
                .Run();

            context.SaveChanges();
        }

        public void SaveWatchedMarkets(List<WatchedMarket> markets, int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            var dtos = markets.Select(market => new WatchedMarketDTO(market.Name, market.MarketID, Json.SerialiseJsonToString(market.ItemsForPurchase), commanderId));

            context.WatchedMarkets
                .UpsertRange(dtos)
                .On(dto => new { dto.CommanderID, dto.MarketID })
                .Run();

            context.SaveChanges();

            //using var context = _contextFactory.CreateDbContext();

            //foreach (var market in context.WatchedMarkets.Where(x => x.CommanderID == commanderId || x.CommanderID <= 0))
            //{
            //    context.WatchedMarkets.Remove(market);
            //}

            //if (markets.Count > 0)
            //{
            //    foreach (var market in markets)
            //    {
            //        context.WatchedMarkets.Add(new WatchedMarketDTO(market.Name, market.MarketID, Json.SerialiseJsonToString(market.ItemsForPurchase), commanderId));
            //    }
            //}
            //context.SaveChanges();
        }

        public HashSet<Tuple<ulong, ulong>> GetInactiveDepots()
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.InactiveDepots.Select(x => Tuple.Create(x.MarketID, x.SystemAddress))];
        }

        public void AddInactiveDepot(ulong marketID, ulong systemAddress, string stationName)
        {
            using var context = _contextFactory.CreateDbContext();
            context.InactiveDepots.
                Upsert(new DTOs.InactiveDepotsDTO(marketID, systemAddress, stationName))
                .Run();

            context.SaveChanges();
        }

        public void RemoveInactiveDepot(ulong marketID, ulong systemAddress, string stationName)
        {
            using var context = _contextFactory.CreateDbContext();

            var knownDepot = context.InactiveDepots.FirstOrDefault(x => x.MarketID == marketID && x.SystemAddress == systemAddress && x.StationName == stationName);

            if (knownDepot != null)
            {
                context.InactiveDepots.Remove(knownDepot);
                context.SaveChanges();
            }
        }

        public HashSet<Tuple<ulong, ulong>> GetDepotShoppingList()
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.DepotShoppingList.Select(x => Tuple.Create(x.MarketID, x.SystemAddress))];
        }

        public void AddShoppingListDepot(ulong marketID, ulong systemAddress, string stationName)
        {
            using var context = _contextFactory.CreateDbContext();
            context.DepotShoppingList.
                Upsert(new DTOs.DepotShoppingListDTO(marketID, systemAddress, stationName))
                .Run();

            context.SaveChanges();
        }

        public void RemoveShoppingListDepot(ulong marketID, ulong systemAddress)
        {
            using var context = _contextFactory.CreateDbContext();

            var knownDepot = context.DepotShoppingList.FirstOrDefault(x => x.MarketID == marketID && x.SystemAddress == systemAddress);

            if (knownDepot != null)
            {
                context.DepotShoppingList.Remove(knownDepot);
                context.SaveChanges();
            }
        }

        public Dictionary<ColonisationBuild, int> GetColonisationWishList(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            return context.ColonisationWishList.Where(x => x.CommanderID == commanderId).ToDictionary(x => x.Build, x => x.Count);
        }

        public void UpdateColonisationWishList(int commanderId, Dictionary<ColonisationBuild, int> dict)
        {
            using var context = _contextFactory.CreateDbContext();

            context.ColonisationWishList.Where(x => x.CommanderID == commanderId).ExecuteDelete();

            context.ColonisationWishList.AddRange(dict.Select(x => new ColonisationBuildWishlistItemDTO() { CommanderID = commanderId, Build = x.Key, Count = x.Value }));

            context.SaveChanges();
        }
        #endregion

        #region TickData
        public async Task<bool> TryAddTick(BGSTickData data)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = await context.TickData.FirstOrDefaultAsync(x => string.Equals(x.Id, data.Id));

            if (known != null)
            {
                return false;
            }

            context.TickData.Add(data);
            await context.SaveChangesAsync();
            return true;
        }

        public async Task AddTickData(IEnumerable<BGSTickData> data)
        {
            using var context = _contextFactory.CreateDbContext();
            context.TickData.
                UpsertRange(data)
                .Run();

            await context.SaveChangesAsync();
        }

        public async Task<List<BGSTickData>> GetTickData(DateTime maxAge)
        {
            using var context = _contextFactory.CreateDbContext();

            return await context.TickData.Where(x => x.Time >= maxAge && x.Hidden == false)
                                         .OrderByDescending(x => x.Time)
                                         .ToListAsync();
        }

        internal async Task DeleteTickData(string iD)
        {
            using var context = _contextFactory.CreateDbContext();

            var data = context.TickData.FirstOrDefault(x => string.Equals(iD, x.Id));

            if (data is null)
                return;

            if (data.ManualTick == false)
            {
                data.Hidden = true;
                await context.SaveChangesAsync();
                return;
            }

            context.TickData.Remove(data);
            await context.SaveChangesAsync();
        }
        #endregion

        #region Bounties
        public Dictionary<string, DateTime> GetIgnoredBounties(int commanderID)
        {
            using var context = _contextFactory.CreateDbContext();

            return context.IgnoredBounties.Where(x => x.CommanderID == commanderID).ToDictionary(x => x.FactionName, x => x.BeforeDate);
        }

        public void DeleteIgnoredBounty(int commanderID, string factionName)
        {
            using var context = _contextFactory.CreateDbContext();

            var data = context.IgnoredBounties.FirstOrDefault(x => x.CommanderID == commanderID && string.Equals(x.FactionName, factionName));

            if (data is null)
                return;

            context.IgnoredBounties.Remove(data);
            context.SaveChanges();
        }

        public void AddIgnoredBounty(int commanderID, string factionName, DateTime beforeDate)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.IgnoredBounties.FirstOrDefault(x => x.CommanderID == commanderID && string.Equals(x.FactionName, factionName));

            if (known == null)
            {
                known = new DTOs.IgnoredBounties(commanderID, factionName, beforeDate);
                context.IgnoredBounties.Add(known);
            }

            known.BeforeDate = beforeDate;
            context.SaveChanges();
        }
        #endregion

        #region Compass Bookmarks
        public List<SystemBookmarkDTO> GetBookmarkDTOs()
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.SystemBookmarks.Include(x => x.Bookmarks)
                                              .Where(x => string.IsNullOrEmpty(x.Notes) == false || x.Bookmarks.Count > 0)];
        }

        public async Task<int> AddBookmark(SystemBookmarkVM system, BookmarkVM bookmark)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.SystemBookmarks.Include(x => x.Bookmarks).FirstOrDefault(x => x.Address == system.Address);

            var newBookmark = new BookMarkDTO()
            {
                BodyId = bookmark.BodyId,
                BodyName = bookmark.BodyName,
                BodyNameLocal = bookmark.BodyNameLocal,
                BookmarkName = bookmark.BookmarkName,
                Description = bookmark.Description,
                Latitude = bookmark.Latitude,
                Longitude = bookmark.Longitude,
            };

            if (known == null)
            {

                context.SystemBookmarks.Add(new SystemBookmarkDTO()
                {
                    Address = system.Address,
                    Name = system.Name,
                    Notes = system.Notes,
                    X = system.X,
                    Y = system.Y,
                    Z = system.Z,
                    Bookmarks = [newBookmark]
                });
                await context.SaveChangesAsync(true);

                return newBookmark.Id;
            }

            var knownBookmark = known.Bookmarks.FirstOrDefault(x => x.Id == bookmark.Id);

            if (knownBookmark != null)
            {
                knownBookmark.BodyId = bookmark.BodyId;
                knownBookmark.BodyName = bookmark.BodyName;
                knownBookmark.BodyNameLocal = bookmark.BodyNameLocal;
                knownBookmark.BookmarkName = bookmark.BookmarkName;
                knownBookmark.Description = bookmark.Description;
                knownBookmark.Latitude = bookmark.Latitude;
                knownBookmark.Longitude = bookmark.Longitude;

                await context.SaveChangesAsync(true);

                return knownBookmark.Id;
            }

            var newBkmark = new BookMarkDTO()
            {
                BodyId = bookmark.BodyId,
                BodyName = bookmark.BodyName,
                BodyNameLocal = bookmark.BodyNameLocal,
                BookmarkName = bookmark.BookmarkName,
                Description = bookmark.Description,
                Latitude = bookmark.Latitude,
                Longitude = bookmark.Longitude,
            };

            known.Notes = system.Notes;
            known.Bookmarks.Add(newBkmark);

            await context.SaveChangesAsync(true);
            return newBkmark.Id;
        }

        public async Task AddImportedBookmarks(List<SystemBookmarkDTO> systemBookmarks)
        {
            using var context = _contextFactory.CreateDbContext();

            foreach (var system in systemBookmarks)
            {
                var knownSystem = context.SystemBookmarks.Include(x => x.Bookmarks).FirstOrDefault(x => x.Address == system.Address);

                if (knownSystem == null)
                {
                    knownSystem = new SystemBookmarkDTO()
                    {
                        Address = system.Address,
                        Name = system.Name,
                        Notes = system.Notes,
                        X = system.X,
                        Y = system.Y,
                        Z = system.Z,
                        Bookmarks = []
                    };
                    context.SystemBookmarks.Add(knownSystem);
                }

                foreach (var bookmark in system.Bookmarks)
                {
                    var knownBookMark = knownSystem.Bookmarks.FirstOrDefault(x => x.BodyId == bookmark.BodyId
                                                                            && x.Latitude == bookmark.Latitude
                                                                            && x.Longitude == bookmark.Longitude);

                    if (knownBookMark != null)
                    {
                        continue;
                    }

                    knownBookMark = new BookMarkDTO()
                    {
                        BodyId = bookmark.BodyId,
                        BodyName = bookmark.BodyName,
                        BodyNameLocal = bookmark.BodyNameLocal,
                        BookmarkName = bookmark.BookmarkName,
                        Description = bookmark.Description,
                        Latitude = bookmark.Latitude,
                        Longitude = bookmark.Longitude,
                    };

                    knownSystem.Bookmarks.Add(knownBookMark);
                }
            }

            await context.SaveChangesAsync(true);
        }

        public async Task<List<SystemBookmark>> GetAllBookmarks()
        {
            using var context = _contextFactory.CreateDbContext();

            var ret = await context.SystemBookmarks
                .Include(body => body.Bookmarks)
                .Select(x => new SystemBookmark(x))
                .ToListAsync();

            return ret;
        }

        public async Task DeleteBookmark(ulong systemAddress, int bookmarkId)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.SystemBookmarks.Include(x => x.Bookmarks).FirstOrDefault(x => x.Address == systemAddress);

            if (known == null)
            {
                return;
            }

            var knownBookmark = known.Bookmarks.FirstOrDefault(x => x.Id == bookmarkId);

            if (knownBookmark == null)
            {
                return;
            }

            known.Bookmarks.Remove(knownBookmark);

            await context.SaveChangesAsync(true);
        }
        #endregion

        #region Spansh
        internal List<SpanshRouteContainer> GetSpanshRoutes(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            var ret = context.SpanshRoutes.Where(x => x.CommanderID == commanderId).Select(x => new SpanshRouteContainer(x));

            return [..ret];
        }

        internal void DeleteSpanshRoute(SpanshRouteContainer container, int selectedCommanderID)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.SpanshRoutes.Where(x => x.CommanderID == selectedCommanderID
                                            && x.CreatedDate == container.CreatedDate
                                            && x.Format == container.Format
                                            && x.RouteType == container.RouteType).FirstOrDefault();

            if (known != null)
            {
                context.SpanshRoutes.Remove(known);
                context.SaveChanges();
            }
        }

        internal void SaveSpanshRoutes(IEnumerable<SpanshRouteContainer> routes, int commanderId)
        {
            var dtos = routes.Select(x => x.GetDTO(commanderId));

            using var context = _contextFactory.CreateDbContext();

            context.SpanshRoutes.UpsertRange(dtos)
                .On(e => new { e.CommanderID, e.CreatedDate })
                .Run();

            context.SaveChanges();
        }
        #endregion

        #region BGS
        public List<BGSIgnoredSystems> GetBGSIgnoredSystems()
        {
            using var context = _contextFactory.CreateDbContext();

            var ret = context.BGSIgnoredSystems.Select(x => new BGSIgnoredSystems(x.SystemAddress, x.SystemName));

            return [.. ret];
        }

        public void SetIgnoredBGSSystems(List<BGSIgnoredSystems> systems)
        {
            using var context = _contextFactory.CreateDbContext();

            foreach (var ignored in context.BGSIgnoredSystems)
            {
                context.BGSIgnoredSystems.Remove(ignored);
            }

            if (systems.Count > 0)
            {
                foreach (var system in systems)
                {
                    context.BGSIgnoredSystems.Add(new BGSIgnoredSystemsDTO(system.Address, system.Name));
                }
            }

            context.SaveChanges();
        }
        #endregion

        #region IgnoredSystems Methods
        public Task AddIgnoreSystem(ulong address, string name, int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var cmdr = context.JournalCommanders.First(x => x.Id == cmdrId);

            var system = context.CartoIgnoredSystems.Include(x => x.Commanders).FirstOrDefault(x => x.Address == address);

            if (system == null)
            {
                context.CartoIgnoredSystems.Add(new CartoIgnoredSystemsDTO
                {
                    Address = address,
                    Name = name,
                    Commanders = [cmdr]
                });
                context.SaveChanges(true);
                return Task.CompletedTask;
            }
            if (system.Commanders.Contains(cmdr) == false)
            {
                system.Commanders.Add(cmdr);
                context.SaveChanges(true);
            }
            return Task.CompletedTask;
        }

        public Task RemoveIgnoreSystem(ulong address, int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var cmdr = context.JournalCommanders.First(x => x.Id == cmdrId);

            var system = context.CartoIgnoredSystems.Include(x => x.Commanders).FirstOrDefault(x => x.Address == address && x.Commanders.Contains(cmdr));

            if (system != null)
            {
                system.Commanders.Remove(cmdr);

                if (system.Commanders.Count == 0)
                {
                    context.CartoIgnoredSystems.Remove(system);
                }

                context.SaveChanges();
            }

            return Task.CompletedTask;
        }

        public Dictionary<ulong, string> GetIgnoredCartoSystemsDictionary(int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var cmdr = context.JournalCommanders.FirstOrDefault(x => x.Id == cmdrId);

            if (cmdr == null)
            {
                return [];
            }
            var systems = context.CartoIgnoredSystems
                .Include(x => x.Commanders)
                .Where(x => x.Commanders.Contains(cmdr));

            return systems.ToDictionary(x => x.Address, x => x.Name);
        }

        public List<IgnoredSystem> GetIgnoredCartoSystems(int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var cmdr = context.JournalCommanders.FirstOrDefault(x => x.Id == cmdrId);

            if (cmdr == null)
            {
                return [];
            }

            var ret = context.CartoIgnoredSystems
                .Include(x => x.Commanders)
                .Where(x => x.Commanders.Contains(cmdr))
                .OrderBy(x => x.Name)
                .Select(x => new IgnoredSystem(
                    x.Address,
                    x.Name,
                    cmdrId))
                    .ToList();

            return ret;
        }
        #endregion
    }
}

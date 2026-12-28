using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using NLog;
using ODEliteTracker.Database;
using ODEliteTracker.Localisation;
using ODMVVM.Events;
using ODMVVM.Helpers.IO;
using ODMVVM.Models;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace ODEliteTracker.ViewModels
{
    public sealed class LoaderViewModel : ODObservableObject
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        public LoaderViewModel(ODEliteTrackerDbContextFactory contextFactory)
        {
            this.contextFactory = contextFactory;
            _ = Initialise();
        }

        private readonly ODEliteTrackerDbContextFactory contextFactory;
        private string statusText = Loc.Get("Loading");
        public string StatusText
        {
            get => statusText;
            set
            {
                statusText = value.ToUpper();
                OnPropertyChanged(nameof(StatusText));
            }
        }

        public ODEventHandler<bool> InitialiseComplete = new();

        public async Task Initialise()
        {
            await Task.Delay(3000);
            StatusText = Loc.Get("Checking For App Updates");
            await Task.Delay(1000);

            try
            {
                var updateInfo = await GetUpdateInfo();

                if (updateInfo.Version is null)
                {
                    StatusText = Loc.Get("Unable to check for updates\nCheck your internet connection and firewall");
                    await Task.Delay(3000);
                }

                if (updateInfo.Version > App.AppVersion)
                {
                    var filename = Path.GetFileName(updateInfo.FileUrl);
                    var tempPath = Path.GetTempPath();
                    var filePath = Path.Combine(tempPath, filename);

                    var update = ODDialogService.ShowUpdateBox(null, updateInfo, filePath);

                    if (update == MessageBoxResult.Yes || update == MessageBoxResult.OK)
                    {
                        StatusText = Loc.Get("Closing");
                        await Task.Delay(1000);
                        if (update == MessageBoxResult.Yes)
                            Process.Start(filePath);

                        Application.Current.Shutdown(1);
                        return;
                    }
                }

                if (updateInfo.Version == App.AppVersion)
                {
                    StatusText = Loc.Get("Already on latest version");
                    await Task.Delay(1000);
                }
            }
            catch (Exception ex)
            {
                StatusText = Loc.Get("Error Getting Update");
                Logger.Error(ex.Message);
                if (ex?.StackTrace != null)
                {
                    Logger.Error(ex.StackTrace);
                }
                await Task.Delay(1000);
            }

            StatusText = Loc.Get("Migrating Database");
            await Task.Delay(500);
            try
            {
                var progress = new Progress<string>(status => StatusText = status);

                await Task.Run(async () =>
                {
                    using var dbContext = contextFactory.CreateDbContext();
                    dbContext.Database.SetCommandTimeout(0); // Prevent 30s timeout on large index builds

                    // Enable incremental auto_vacuum before any tables (including __EFMigrationsHistory) are created.
                    // On an existing database this is a harmless no-op; on a brand-new database it avoids a multi-GB VACUUM on first shutdown.
                    await dbContext.Database.ExecuteSqlRawAsync("PRAGMA auto_vacuum = INCREMENTAL;");

                    //Check if any migrations are actually pending (instant on normal startups)
                    var pendingMigrations = (await dbContext.Database.GetPendingMigrationsAsync()).ToList();
                    if (pendingMigrations.Count == 0)
                        return;

                    IProgress<string> reporter = progress;
                    reporter.Report(Loc.Format($"Migrating Database (0 of {pendingMigrations.Count})..."));
                    await Task.Delay(500);
                    //Get EF Core's internal IMigrator service so we can apply them one at a time
                    var migrator = dbContext.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();

                    for (int i = 0; i < pendingMigrations.Count; i++)
                    {
                        string migrationName = pendingMigrations[i];

                        //Strip the timestamp prefix (e.g., "20261202170000_AddJournalIndexes" -> "AddJournalIndexes")
                        string friendlyName = migrationName.Contains('_')
                            ? migrationName[(migrationName.IndexOf('_') + 1)..]
                            : migrationName;

                        reporter.Report(Loc.Format($"Migrating Database ({i + 1} of {pendingMigrations.Count}): {friendlyName}..."));
                        //Yield briefly so WPF actually renders the progress
                        await Task.Yield();
                        //Apply up to this specific migration
                        await migrator.MigrateAsync(migrationName);
                    }
                });
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex)
            {
                ODDialogService.ShowNoOwner(Loc.Get("Error Accessing Database"), Loc.Format($"Error message : {ex.Message}"));
                StatusText = Loc.Get("Error Accessing Database\nApplication will now close");
                Logger.Error(ex.Message);
                if (ex?.StackTrace != null)
                {
                    Logger.Error(ex.StackTrace);
                }
                await Task.Delay(2000);
                InitialiseComplete?.Invoke(this, false);
                return;
            }
            catch (Exception ex)
            {
                ODDialogService.ShowNoOwner(Loc.Get("Error Loading"), Loc.Format($"Error message : {ex.Message}"));
                StatusText = Loc.Get("Error Loading\nApplication will now close");
                Logger.Error(ex.Message);
                if (ex?.StackTrace != null)
                {
                    Logger.Error(ex.StackTrace);
                }
                await Task.Delay(2000);
                InitialiseComplete?.Invoke(this, false);
                return;
            }

            InitialiseComplete?.Invoke(this, true);
        }

        /// <summary>There is no version when the site could not be reached.</summary>
        private static async Task<UpdateInfo> GetUpdateInfo()
        {
            try
            {
                //A firewall can leave this without an answer, so don't hold up the app for long
                return await Json.GetJsonFromUrlAndDeserialise<UpdateInfo>("https://raw.githubusercontent.com", "/WarmedxMints/ODUpdates/main/ODEliteTrackerUpdate.json")
                    .WaitAsync(TimeSpan.FromSeconds(10));
            }
            catch (Exception ex)
            {
                Logger.Warn($"Unable to check for updates: {ex.Message}");
                return default;
            }
        }
    }
}
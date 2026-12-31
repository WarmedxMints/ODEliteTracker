using ODMVVM.Helpers;
using Hardcodet.Wpf.TaskbarNotification;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NLog;
using ODCapi.Services;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation.Planner;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels;
using ODEliteTracker.Views;
using ODEliteTracker.WebServer;
using ODJournalDatabase.JournalManagement;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ODEliteTracker
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App
    {
        public static Version AppVersion { get; } = GetCleanVersion();
        private readonly Logger Logger = LogManager.GetCurrentClassLogger();
#if INSTALL || DEBUG
        private static readonly string BaseDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ODEliteTracker");
#else
        public static readonly string BaseDirectory = AppDomain.CurrentDomain.BaseDirectory;
#endif

#if DEBUG
        private const string database = "ODEliteTracker - Debug.db";
        private const string unsentEvents = "UnsentEvents - Debug.json";
#else
        private const string database = "ODEliteTracker.db";
        private const string unsentEvents = "UnsentEvents.json";
#endif
        internal static readonly string UnsentEventsFile = Path.Combine(BaseDirectory, unsentEvents);
        private static readonly string connectionString = $"DataSource={Path.Combine(BaseDirectory, database)};Default Timeout=5;";

        private static readonly string CAPIAppName = $"OD Elite Tracker v{AppVersion}";

#if DEBUG
        //So a debug build can run next to a released one
        private const string InstanceName = "ODEliteTracker.Debug";
#else
        private const string InstanceName = "ODEliteTracker";
#endif

        private SingleInstance? singleInstance;
        private TaskbarIcon? trayIcon;
        private IHost? _host;
        private BuildLinkService? buildLinks;
        //One that arrived before the main window was ready
        private string? waitingLink;

        /// <summary>Has to be done before the settings pick one of them.</summary>
        private void LoadLanguages()
        {
            ODTextExtension.Translate = Loc.Get;
            ODTextExtension.Count = Loc.Count;
            foreach (var (file, problem) in Loc.LoadFrom(Path.Combine(BaseDirectory, "Languages")))
                _host!.Services.GetRequiredService<AppLogService>().Error("Languages", $"Could not read {file}: {problem}");
        }

        /// <summary>
        /// Occurs when the application is loading.
        /// </summary>
        private async void OnStartup(object sender, StartupEventArgs e)
        {
            //Must come first, before anything touches the settings or database
            var link = e.Args.FirstOrDefault(BuildLink.IsLink);

            if (AcquireSingleInstance(link) == false)
            {
                Shutdown(1);
                return;
            }

            waitingLink ??= link;
            Helpers.WineSupport.Initialise();

            //Started by a browser, which can be in any folder
            if (link != null)
                Environment.CurrentDirectory = AppContext.BaseDirectory;

            Directory.CreateDirectory(BaseDirectory);

            _host = Host
            .CreateDefaultBuilder()
            .ConfigureServices((context, services) =>
            {
                //Database
                services.AddDatabase(connectionString);
                //Windows
                services.AddWindows();
                //Navigation
                services.AddNavigation();
                //Popout
                services.AddPopOuts();
                //View Models
                services.AddViewModels();
                //Services
                services.AddServices(BaseDirectory);
                //Store
                services.AddStores();
                //http clients
                services.AddHttpClients(CAPIAppName, "OD Elite Tracker");
                //controllers
                services.AddODControllers();
                //conatiners
                services.AddContainers();
            }).Build();

            LogManager.Setup().LoadConfiguration(builder =>
            {
                // Silence noisy internal Microsoft.Extensions.Http / EF Core logs below Warning
                builder.ForLogger("Microsoft.Extensions.Http.*").FilterMaxLevel(LogLevel.Error).WriteToNil();
                builder.ForLogger("System.Net.Http.*").FilterMaxLevel(LogLevel.Error).WriteToNil();
                builder.ForLogger("Polly*").FilterMaxLevel(LogLevel.Error).WriteToNil();
                builder.ForLogger("Microsoft.EntityFrameworkCore.*").FilterMaxLevel(LogLevel.Warn).WriteToNil();

                // Write Info, Warn, and Error logs with automatic size-based rotation (keeps last 5 files of 5 MB each)
                builder.ForLogger()
                    .FilterMinLevel(LogLevel.Info)
                    .WriteToFile(
                        fileName: Path.Combine(BaseDirectory, "Logs", "Error.txt"),
                        archiveAboveSize: 5 * 1024 * 1024,
                        maxArchiveFiles: 5,
                        keepFileOpen: true);
            });
#if DEBUG
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
            PresentationTraceSources.DataBindingSource.Listeners.Add(new BindingErrorTraceListener());

            //TestCapiCallback();
#endif
            await _host.StartAsync();
            WireExternalLoggers();
            //Disable shutdown when the dialog closes
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var loaderTcs = new TaskCompletionSource<bool>();
            var updateWindow = _host.Services.GetRequiredService<LoaderWindow>();
            updateWindow.ShowActivated = false;
            updateWindow.Closed += (s, e) => loaderTcs.TrySetResult(updateWindow.IsSuccess);
            updateWindow.Show();

            if (!await loaderTcs.Task)
            {
                Shutdown(1);
                return;
            }

            ShutdownMode = ShutdownMode.OnMainWindowClose;
            var settings = _host.Services.GetRequiredService<SettingsStore>();
            LoadLanguages();
            settings.LoadSettings();

 
            var mainWindow = _host.Services.GetRequiredService<MainWindow>();
            Current.MainWindow = mainWindow;
            mainWindow.Closing += (_, _) => singleInstance?.StopListening();

            //So that it doesn't take focus from the game
            using (new ActivationBlock())
                mainWindow.Show();

            //Only for the first time. Showing it from the tray fails if it is maximised otherwise
            mainWindow.ShowActivated = true;

            if (settings.EngineeringViewSettings.OpenBuildLinks == true)
                LinkRegistration.Register();

            buildLinks = _host.Services.GetRequiredService<BuildLinkService>();

            if (waitingLink != null)
            {
                ShowRunningWindow();
                buildLinks.Open(waitingLink);
            }

            if (settings.WebServerSettings.Enabled)
            {
                var server = _host.Services.GetRequiredService<WebServerService>();
     
                _ = server.ApplyAsync();
            }

            trayIcon = TryFindResource("TrayIcon") as TaskbarIcon;
            if (trayIcon != null)
            {
                var vm = _host.Services.GetRequiredService<TrayViewModel>();
                trayIcon.DataContext = vm;
                trayIcon.DoubleClickCommand = vm.ShowWindowCommand;
                trayIcon.ToolTip = vm.TaskBarToolTip;
                trayIcon.ContextMenu = TryFindResource("TrayContextMenu") as ContextMenu;
            }

            var tbNotifiaction = _host.Services.GetRequiredService<TaskbarNofiticationService>();
            tbNotifiaction.Initilise(trayIcon);
        }

        private bool AcquireSingleInstance(string? link)
        {
            var result = SingleInstance.TryAcquire(InstanceName,
                                                   () => Dispatcher.BeginInvoke(ShowRunningWindow),
                                                   link,
                                                   received => Dispatcher.BeginInvoke(() => OpenLink(received)),
                                                   TimeSpan.FromSeconds(10),
                                                   out singleInstance);

            if (result == SingleInstanceResult.ExistingNotResponding)
            {
                MessageBox.Show(Loc.Get("OD Elite Tracker is already running but its window could not be shown.\n\nIf you can't find it, end ODEliteTracker.exe in Task Manager and try again."),
                                "OD Elite Tracker",
                                MessageBoxButton.OK,
                                MessageBoxImage.Information);
            }

            return result == SingleInstanceResult.Acquired;
        }

        /// <summary>
        /// Another copy was started, so show this one instead. This is the loader window if still starting up
        /// </summary>
        private void ShowRunningWindow()
        {
            if (MainWindow is not Window window)
                return;

            window.Show();
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Normal;
            window.Activate();
        }

        private void OpenLink(string link)
        {
            if (!BuildLink.IsLink(link))
                return;

            if (buildLinks == null)
                waitingLink = link;
            else
                buildLinks.Open(link);
        }

        private void WireExternalLoggers()
        {
            if (_host == null)
                return;

            var appLog = _host.Services.GetRequiredService<AppLogService>();
            var journalParser = _host.Services.GetRequiredService<JournalEventParser>();
            var capiService = _host.Services.GetRequiredService<CAPIService>();

            // Journal watcher / parser errors -> NLog + UI feed
            journalParser.OnError += (_, message) =>
                appLog.Error("Journal Watcher", message);

            // Events or properties Frontier have added that we don't know yet
            journalParser.OnUnknownData += (_, message) =>
                appLog.Info("Journal Watcher", message);

            // CAPI errors / status -> NLog + UI feed
            capiService.ErrorException += (_, ex) =>
                appLog.Error("CAPI", ex.Message, ex);

            capiService.StateChange += (_, state) =>
            {
                switch (state)
                {
                    case State.LoggedOut:
                        appLog.Activity("CAPI", "Logged Out");
                        break;
                    case State.AwaitingCallback:
                        appLog.Activity("CAPI", "Awaiting Callback");
                        break;
                    case State.Authorised:
                        appLog.Activity("CAPI", $"{capiService.CommanderName} Authorised");
                        break;
                    case State.NotAuthorised:
                        appLog.Activity("CAPI", "Not Authorised");
                        break;
                    case State.Cooldown:
                        appLog.Activity("CAPI", "Unreachable - 2 Minute Cooldown");
                        break;
                }
            };
            //  UI-only activity messages (won't clutter Error.txt)
            journalParser.LiveStatusChange += (_, isLive) =>
                appLog.Activity("Journal Watcher", isLive ? "Journal watcher is live" : "Journal watcher paused/scanning");
        }

        private static void TestCapiCallback()
        {
            var baseLogoBase64 = WpfHelpers.LoadWpfResourceAsBase64("Assets/Images/elite-dangerous-clean.png");
            var overlayLogoBase64 = WpfHelpers.LoadWpfResourceAsBase64("Assets/Images/OD.png");
            var customFont = WpfHelpers.LoadWpfResourceAsBase64("Assets/Fonts/Exo2-VariableFont_wght.TTF");
            string previewHtml = OAuthService.BuildCallbackHtml(
                success: true,
                commanderName: "WarmedxMints",
                appName: $"OD Elite Tracker v{AppVersion}",
                baseLogoBase64: baseLogoBase64,
                overlayLogoBase64: overlayLogoBase64,
                fontBase64: customFont);

            string previewPath = Path.Combine(Path.GetTempPath(), "capi_callback_preview.html");
            File.WriteAllText(previewPath, previewHtml);
            Process.Start(new ProcessStartInfo
            {
                FileName = previewPath,
                UseShellExecute = true
            });
        }
#if DEBUG
        public class BindingErrorTraceListener : TraceListener
        {
            public override void Write(string? message)
            {
                if (message != null)
                {
                }
            }

            public override void WriteLine(string? message)
            {
                if (message != null)
                {
                    //Debugger.Break();
                }
            }
        }
#endif
        /// <summary>
        /// Occurs when the application is closing.
        /// </summary>
        private void OnExit(object sender, ExitEventArgs e)
        {
            singleInstance?.StopListening();
            trayIcon?.Dispose();
            if (_host != null)
            {
                Task.Run(async () =>
                {
                    await _host.StopAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
                    _host.Dispose();
                }).GetAwaiter().GetResult();
            }
            LogManager.Shutdown();
            singleInstance?.Dispose();
        }


        /// <summary>
        /// Occurs when an exception is thrown by an application but not handled.
        /// </summary>
        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // For more info see https://docs.microsoft.com/en-us/dotnet/api/system.windows.application.dispatcherunhandledexception?view=windowsdesktop-6.0
            Logger.Fatal(e.Exception.Message);
            if (e.Exception?.StackTrace != null)
            {
                Logger.Fatal(e.Exception.StackTrace);
            }
        }

        private static Version GetCleanVersion()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v is null) return new Version(1, 0);

            if (v.Revision > 0) return v;
            return new Version(v.Major, v.Minor, v.Build);
        }
    }
}
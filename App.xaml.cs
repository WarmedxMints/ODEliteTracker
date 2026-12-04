using Hardcodet.Wpf.TaskbarNotification;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NLog;
using ODCapi.Services;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels;
using ODEliteTracker.Views;
using ODJournalDatabase.Database.Interfaces;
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
        private const string database = "ODEliteTracker.db";
        private static readonly string connectionString = $"DataSource={Path.Combine(BaseDirectory, database)};Default Timeout=5;";
        
        private static readonly string CAPIAppName = $"OD Elite Tracker v{AppVersion}";

        private TaskbarIcon? trayIcon;
        private IHost? _host;        

        /// <summary>
        /// Occurs when the application is loading.
        /// </summary>
        private async void OnStartup(object sender, StartupEventArgs e)
        {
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
                services.AddHttpClients(CAPIAppName);
                //controllers
                services.AddControllers();
                //conatiners
                services.AddContainers();
            }).Build();

            LogManager.Setup().LoadConfiguration(builder =>
            {
                builder.ForLogger().FilterMinLevel(LogLevel.Debug).WriteToFile(fileName: Path.Combine(BaseDirectory, "Logs", "Error.txt"));
            });
#if DEBUG
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
            PresentationTraceSources.DataBindingSource.Listeners.Add(new BindingErrorTraceListener());

            //TestCapiCallback();
#endif
            await _host.StartAsync();
            //Disable shutdown when the dialog closes
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var updateWindow = _host.Services.GetRequiredService<LoaderWindow>();
            if (updateWindow.ShowDialog() is bool v && !v)
            {
                Shutdown(1);
                return;
            }

            ShutdownMode = ShutdownMode.OnMainWindowClose;
            var settings = _host.Services.GetRequiredService<SettingsStore>();
            settings.LoadSettings();
            var mainWindow = _host.Services.GetRequiredService<MainWindow>();
            Current.MainWindow = mainWindow;

            mainWindow.Show();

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
        private async void OnExit(object sender, ExitEventArgs e)
        {
            trayIcon?.Dispose();
            if (_host != null)
            {
                await _host.StopAsync(TimeSpan.FromSeconds(3));
                _host.Dispose();
            }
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

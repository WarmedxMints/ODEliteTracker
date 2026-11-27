using Hardcodet.Wpf.TaskbarNotification;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NLog;
using ODEliteTracker.Extensions;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels;
using ODEliteTracker.Views;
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
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
#if INSTALL || DEBUG
        public readonly static string BaseDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ODEliteTracker");
#else
        public readonly static string BaseDirectory = AppDomain.CurrentDomain.BaseDirectory;
#endif
        private const string database = "ODEliteTracker.db";
        private static readonly string connectionString = $"DataSource={Path.Combine(BaseDirectory, database)};";
        
        private static readonly string CAPIAppName = $"OD Elite Tracker v{AppVersion}";

        private TaskbarIcon? trayIcon;
        private static readonly IHost _host = Host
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

        /// <summary>
        /// Gets services.
        /// </summary>
        public static IServiceProvider Services
        {
            get { return _host.Services; }
        }

        /// <summary>
        /// Occurs when the application is loading.
        /// </summary>
        private async void OnStartup(object sender, StartupEventArgs e)
        {            
            LogManager.Setup().LoadConfiguration(builder => {
                builder.ForLogger().FilterMinLevel(LogLevel.Debug).WriteToFile(fileName: Path.Combine(BaseDirectory, "Logs", "Error.txt"));
            });
#if DEBUG
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
            PresentationTraceSources.DataBindingSource.Listeners.Add(new BindingErrorTraceListener());
#endif
            await _host.StartAsync();
            //Disable shutdown when the dialog closes
            ShutdownMode = ShutdownMode.OnExplicitShutdown; 
            var updateWindow = Services.GetRequiredService<LoaderWindow>();
            if (updateWindow.ShowDialog() is bool v && !v)
            {
                Shutdown(1);
                return;
            }
           
            var settings = Services.GetRequiredService<SettingsStore>();
            settings.LoadSettings();

            ShutdownMode = ShutdownMode.OnMainWindowClose;
            var mainWindow = Services.GetRequiredService<MainWindow>();
            mainWindow.Left = settings.MainWindowPosition.Left;
            mainWindow.Top = settings.MainWindowPosition.Top;
            mainWindow.Show();

            trayIcon = TryFindResource("TrayIcon") as TaskbarIcon;
            if (trayIcon != null)
            {
                var vm = Services.GetRequiredService<TrayViewModel>();
                trayIcon.DataContext = vm;
                trayIcon.DoubleClickCommand = vm.ShowWindowCommand;
                trayIcon.ToolTip = vm.TaskBarToolTip;
                trayIcon.ContextMenu = TryFindResource("TrayContextMenu") as ContextMenu;
            }

            var tbNotifiaction = Services.GetRequiredService<TaskbarNofiticationService>();
            tbNotifiaction.Initilise(trayIcon);
        }
#if DEBUG
        public class BindingErrorTraceListener : TraceListener
        {
            public override void Write(string? message) 
            {
                if (message != null)
                {
                    //Debugger.Break();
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
            if (e.ApplicationExitCode == 0)
            {
                var settings = Services.GetRequiredService<SettingsStore>();
                settings.SaveSettings();
            }
            trayIcon?.Dispose();
            await _host.StopAsync();
            _host.Dispose();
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
            if (v.Build > 0) return new Version(v.Major, v.Minor, v.Build);

            return new Version(v.Major, v.Minor);
        }
    }
}

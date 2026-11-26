using Microsoft.Extensions.DependencyInjection;
using ODCapi.Services;
using ODEliteTracker.Database;
using ODEliteTracker.Models.Colonisation.Builds;
using ODEliteTracker.Notifications.Themes;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.Themes;
using ODEliteTracker.Themes.Overlay;
using ODEliteTracker.ViewModels;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Spansh;
using ODEliteTracker.ViewModels.PopOuts;
using ODEliteTracker.Views;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Navigation;
using ODMVVM.SharedInstance;
using System.Net.Http;
using System.Net.Http.Headers;

namespace ODEliteTracker.Extensions
{
    public static class HostBuilderExtensions
    {
        public static void AddDatabase(this IServiceCollection services, string connectionString)
        {
            services.AddSingleton<IODDatabaseProvider, ODEliteTrackerDatabaseProvider>();
            services.AddSingleton(new ODEliteTrackerDbContextFactory(connectionString));
        }

        public static void AddWindows(this IServiceCollection services)
        {
            services.AddSingleton(provider => new MainWindow(provider.GetRequiredService<NavigationService>())
            {
                DataContext = provider.GetRequiredService<MainViewModel>()
            });
            services.AddTransient(provider => new LoaderWindow()
            {
                DataContext = provider.GetRequiredService<LoaderViewModel>()
            });
        }

        public static void AddNavigation(this IServiceCollection services)
        {
            services.AddSingleton</*IODNavigationService, */NavigationService>();
            services.AddSingleton<ISharedInstancePool, SharedInstancePool>();
            services.AddSingleton<AdditionalWindowService>();
            services.AddSingleton<Func<AdditionalWindowViewModel>>(provider => provider.GetRequiredService<AdditionalWindowViewModel>);
        }

        public static void AddPopOuts(this IServiceCollection services)
        {
            services.AddSingleton<PopOutService>();
            services.AddSingleton<Func<Type, PopOutViewModel>>(provider => popOutType => (PopOutViewModel)provider.GetRequiredService(popOutType));

            services.AddTransient<ColonisationPopOut>();
            services.AddTransient<MassacrePopOutViewModel>();
            services.AddTransient<TradePopoutViewModel>();
            services.AddTransient<CompassPopOutViewModel>();
            services.AddTransient<ShoppingListPopOutVM>();
            services.AddTransient<SpanshPopOutViewModel>();
            services.AddTransient<MiningTablePopOut>();
            services.AddTransient<ProspectorPopOutViewModel>();
            services.AddTransient<MarketWatchListPopOutViewModel>();
            services.AddTransient<SettlementActivityPopOutVM>();
            services.AddTransient<StraightLineToolPopOut>();
            services.AddTransient<ShipStatsPopOutVM>();
        }

        public static void AddViewModels(this IServiceCollection services)
        {
            services.AddSingleton<MainViewModel>();

            services.AddScoped<ButtonAdderViewModel>();
            services.AddScoped<ColonisationViewModel>();
            services.AddScoped<MassacreMissionsViewModel>();
            services.AddScoped<TradeMissionViewModel>();
            services.AddScoped<SettingsViewModel>();
            services.AddScoped<BGSViewModel>();
            services.AddScoped<PowerPlayViewModel>();
            services.AddScoped<LoaderViewModel>();
            services.AddScoped<NotificationSettingsViewModel>();
            services.AddScoped<FleetCarrierViewModel>();
            services.AddScoped<PopOutControlViewModel>();   
            services.AddScoped<SpanshViewModel>();
            services.AddScoped<MiningViewModel>();
            services.AddScoped<ColonisationRoutePlannerViewModel>();
            services.AddScoped<ExplorationViewModel>();

            services.AddSingleton<LoadingViewModel>();

            services.AddTransient<AdditionalWindowViewModel>();
        }

        public static void AddServices(this IServiceCollection services, string basePath)
        {
            services.AddSingleton<ThemeManager>();
            services.AddSingleton<BuildStatsHelper>();
            services.AddSingleton<NotificationThemeManager>();
            services.AddSingleton<OverlayThemeManager>();
            services.AddSingleton<JournalEventParser>();
            services.AddSingleton<NotificationService>();
            services.AddSingleton<IManageJournalEvents, JournalManager>();
            services.AddSingleton(provider => new CAPIService(provider.GetRequiredService<OAuthService>(), basePath));            
        }

        public static void AddControllers(this IServiceCollection services)
        {
            services.AddTransient<MarketWatchListController>();
            services.AddTransient<SpanshRouteController>();
            services.AddSingleton<SpanshAPIController>();
            services.AddSingleton<StationMarketController>();
        }

        public static void AddStores(this IServiceCollection services)
        {
            services.AddSingleton<SettingsStore>();
            services.AddSingleton<ColonisationStore>();
            services.AddSingleton<SharedDataStore>();
            services.AddSingleton<MassacreMissionStore>();
            services.AddSingleton<TradeMissionStore>();
            services.AddSingleton<BGSDataStore>();
            services.AddSingleton<PowerPlayDataStore>();
            services.AddSingleton<TickDataStore>();
            services.AddSingleton<FleetCarrierDataStore>();
            services.AddSingleton<BookmarkDataStore>();
            services.AddSingleton<SpanshRouteStore>();
            services.AddSingleton<MiningDataStore>();
            services.AddSingleton<ExplorationCodexStore>();
        }

        public static void AddContainers(this IServiceCollection services)
        {
            services.AddTransient<ExplorationViewContainer>();
            services.AddTransient<ExoBioCheckListContainer>();
        }
        public static void AddHttpClients(this IServiceCollection services, string appName)
        {
            services.AddHttpClient<EdsmApiService>((httpClient) =>
            {
                httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                httpClient.BaseAddress = new Uri("https://www.edsm.net/");
            })
                .ConfigurePrimaryHttpMessageHandler(() =>
                {
                    return new SocketsHttpHandler
                    {
                        PooledConnectionLifetime = TimeSpan.FromSeconds(5),
                        ConnectTimeout = TimeSpan.FromSeconds(10),
                    };
                });

            services.AddHttpClient<EliteBGSApiService>((httpClient) =>
            {
                httpClient.BaseAddress = new Uri("https://elitebgs.app/api/ebgs/v5/");
                httpClient.DefaultRequestHeaders.Add("User-Agent", "Other");
                httpClient.DefaultRequestHeaders.Accept.Add(
                    new MediaTypeWithQualityHeaderValue("application/json"));
                httpClient.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
                {
                    NoCache = true,
                };
            })
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
                return new SocketsHttpHandler
                {
                    PooledConnectionLifetime = TimeSpan.FromSeconds(5),
                    ConnectTimeout = TimeSpan.FromSeconds(10),
                };
            });
            
            services.AddHttpClient("OAuthService", ctx =>
            {
                ctx.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
                {
                    NoCache = true,
                };
                ctx.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
                return new SocketsHttpHandler
                {
                    PooledConnectionLifetime = TimeSpan.FromSeconds(5),
                    ConnectTimeout = TimeSpan.FromSeconds(30),
                };
            });

            services.AddSingleton(client =>
            {
                var clientFactory = client.GetRequiredService<IHttpClientFactory>();
                var httpClient = clientFactory.CreateClient("OAuthService");
                return new OAuthService(httpClient, appName);
            });

            services.AddHttpClient<TickInformacerApiService>((httpClient) =>
            {
                httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                httpClient.BaseAddress = new Uri("http://tick.infomancer.uk/");
                httpClient.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
                {
                    NoCache = true,
                };
            })
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
                return new SocketsHttpHandler
                {
                    PooledConnectionLifetime = TimeSpan.FromSeconds(5),
                    ConnectTimeout = TimeSpan.FromSeconds(10),
                };
            });

            services.AddHttpClient<SpanshClient>((httpClient) =>
            {
                httpClient.BaseAddress = new Uri("https://spansh.co.uk/api/");
                httpClient.DefaultRequestHeaders.Add("User-Agent", "Other");
                httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                httpClient.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
                {
                    NoCache = true,
                };
            })
                .ConfigurePrimaryHttpMessageHandler(() =>
                {
                    return new SocketsHttpHandler
                    {
                        PooledConnectionLifetime = TimeSpan.FromSeconds(60),
                        ConnectTimeout = TimeSpan.FromSeconds(30),
                    };
                });
        }
    }
}

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using ODCapi.Services;
using ODEliteTracker.Database;
using ODEliteTracker.Helpers;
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
using ODMVVM.SharedInstance;
using Polly;
using System.Net;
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
            services.AddSingleton<MainWindow>();
            services.AddTransient<LoaderWindow>();
        }

        public static void AddNavigation(this IServiceCollection services)
        {
            services.AddSingleton<NavigationService>();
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
            services.AddTransient<BodiesPopOutVM>();
            services.AddTransient<ExoBiologyPopOutVM>();
            services.AddTransient<GameRoutePopOutVM>();
        }

        public static void AddViewModels(this IServiceCollection services)
        {
            services.AddSingleton<MainViewModel>();

            services.AddScoped<ButtonAdderViewModel>();
            services.AddScoped<ColonisationViewModel>();
            services.AddScoped<MassacreMissionsViewModel>();
            services.AddScoped<TradeMissionViewModel>();
            services.AddScoped<BGSViewModel>();
            services.AddScoped<PowerPlayViewModel>();
            services.AddScoped<FleetCarrierViewModel>();
            services.AddScoped<SpanshViewModel>();
            services.AddScoped<MiningViewModel>();
            services.AddScoped<ColonisationRoutePlannerViewModel>();
            services.AddScoped<ExplorationViewModel>();

            services.AddScoped<BookmarkManagerViewModel>();

            services.AddSingleton<PopOutControlViewModel>();
            services.AddSingleton<NotificationSettingsViewModel>();
            services.AddSingleton<SettingsViewModel>();
            services.AddSingleton<LoadingViewModel>();
            services.AddSingleton<TrayViewModel>();

            services.AddTransient<AdditionalWindowViewModel>();
            services.AddTransient<LoaderViewModel>();
        }

        public static void AddServices(this IServiceCollection services, string basePath)
        {
            services.AddSingleton<ThemeManager>();
            services.AddSingleton<BuildStatsHelper>();
            services.AddSingleton<NotificationThemeManager>();
            services.AddSingleton<OverlayThemeManager>();
            services.AddSingleton<JournalEventParser>();
            services.AddSingleton<NotificationService>();
            services.AddSingleton<TaskbarNofiticationService>();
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
            services.AddScoped<ExplorationViewContainer>();
            services.AddScoped<ExoBioCheckListContainer>();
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
                        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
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
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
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
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                    ConnectTimeout = TimeSpan.FromSeconds(30),
                };
            })
            .AddResilienceHandler("RateLimitPipeline", builder =>
            {
                builder.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = 4,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true, // Prevents synchronized retry spikes
                    Delay = TimeSpan.FromSeconds(5),

                    // Trigger on 429 (Too Many Requests) and 503 (Service Unavailable)
                    ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                                .Handle<HttpRequestException>()
                                .HandleResult(r => r.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable),

                    // Automatically honor the server's Retry-After header if present
                    DelayGenerator = static args =>
                    {
                        if (args.Outcome.Result?.Headers.RetryAfter is { } retryAfter)
                        {
                            if (retryAfter.Delta.HasValue)
                                return new ValueTask<TimeSpan?>(retryAfter.Delta.Value);

                            if (retryAfter.Date.HasValue)
                            {
                                var wait = retryAfter.Date.Value - DateTimeOffset.UtcNow;
                                return new ValueTask<TimeSpan?>(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
                            }
                        }
                        return new ValueTask<TimeSpan?>((TimeSpan?)null); // Fall back to exponential backoff
                    }
                });
            });

            var baseLogoBase64 = WpfHelpers.LoadWpfResourceAsBase64("Assets/Images/elite-dangerous-clean.png");
            var overlayLogoBase64 = WpfHelpers.LoadWpfResourceAsBase64("Assets/Images/OD.png");
            var customFont = WpfHelpers.LoadWpfResourceAsBase64("Assets/Fonts/Exo2-VariableFont_wght.TTF");
            services.AddSingleton(client =>
            {
                var clientFactory = client.GetRequiredService<IHttpClientFactory>();
                var httpClient = clientFactory.CreateClient("OAuthService");
         
                return new OAuthService(httpClient, appName, baseLogoBase64, overlayLogoBase64, customFont);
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
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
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
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                    ConnectTimeout = TimeSpan.FromSeconds(30),
                };
            });
        }        
    }
}

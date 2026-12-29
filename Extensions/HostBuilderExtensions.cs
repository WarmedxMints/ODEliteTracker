using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using ODCapi.Services;
using ODEliteTracker.Database;
using ODEliteTracker.EDDN;
using ODEliteTracker.EDSM;
using ODEliteTracker.EventServer;
using ODEliteTracker.Helpers;
using ODEliteTracker.Inara;
using ODEliteTracker.Models.Colonisation.Builds;
using ODEliteTracker.Notifications.Themes;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.Themes;
using ODEliteTracker.Themes.Overlay;
using ODEliteTracker.ViewModels;
using ODEliteTracker.ViewModels.ModelViews;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Massacre;
using ODEliteTracker.ViewModels.ModelViews.Mining;
using ODEliteTracker.ViewModels.ModelViews.Spansh;
using ODEliteTracker.ViewModels.ModelViews.Trade;
using ODEliteTracker.ViewModels.PopOuts;
using ODEliteTracker.Views;
using ODEliteTracker.WebServer;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.SharedInstance;
using ODMVVM.Services;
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
            services.AddTransient<BioRadarPopOutViewModel>();
        }

        public static void AddViewModels(this IServiceCollection services)
        {
            services.AddSingleton<MainViewModel>();

            services.AddScoped<ButtonAdderViewModel>();
            services.AddScoped<ThemesViewModel>();
            services.AddScoped<ColonisationViewModel>();
            services.AddScoped<MassacreMissionsViewModel>();
            services.AddScoped<TradeMissionViewModel>();
            services.AddScoped<BGSViewModel>();
            services.AddScoped<PowerPlayViewModel>();
            services.AddScoped<FleetCarrierViewModel>();
            services.AddScoped<SpanshViewModel>();
            services.AddScoped<MiningViewModel>();
            services.AddScoped<ColonisationRoutePlannerViewModel>();
            services.AddSingleton<ColonyRouteFinderViewModel>();
            services.AddScoped<ExplorationViewModel>();

            services.AddScoped<BookmarkManagerViewModel>();
            services.AddScoped<ToolsViewModel>();
            services.AddScoped<HistoryViewModel>();
            services.AddScoped<CommanderLogsViewModel>();
            services.AddScoped<EngineeringViewModel>();
            services.AddScoped<SystemMapViewModel>();
            services.AddScoped<ColonyPlannerViewModel>();
            services.AddScoped<FootEngineeringViewModel>();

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
            services.AddHostedService<EagerServicesBootstrapper>();

            services.AddSingleton<ThemeManager>();
            services.AddSingleton<BuildStatsHelper>();
            services.AddSingleton<NotificationThemeManager>();
            services.AddSingleton<OverlayThemeManager>();
            services.AddSingleton<JournalEventParser>();
            services.AddSingleton<NotificationHistoryService>();
            services.AddSingleton<NotificationService>();
            services.AddSingleton<AutoCopyService>();
            services.AddSingleton<TaskbarNofiticationService>();
            services.AddSingleton<AppLogService>();
            services.AddSingleton<IManageJournalEvents, JournalManager>();
            services.AddSingleton<ScreenshotConverterService>();
            services.AddSingleton(provider => new CAPIService(provider.GetRequiredService<OAuthService>(), basePath));
            services.AddSingleton<BindingsManagerService>();
            services.AddSingleton<WebSnapshotBuilder>();
            services.AddSingleton<WebCommanderLogs>();
            services.AddSingleton<WebServerService>();
            services.AddSingleton<BuildLinkService>();
            //It needs the main view model, which needs it for the status bar
            services.AddSingleton<Func<BuildLinkService>>(provider => provider.GetRequiredService<BuildLinkService>);
            services.AddSingleton(_ => new ShareLinkClient($"ODEliteTracker/{App.AppVersion}"));
            services.AddSingleton<ShortLinkService>();
        }

        public static void AddODControllers(this IServiceCollection services)
        {
            services.AddTransient<MarketWatchListController>();
            services.AddScoped<SpanshRouteController>();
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
            services.AddSingleton<EddnLogProcessor>();
            services.AddSingleton<EdsmLogProcessor>();
            services.AddSingleton<InaraLogProcessor>();
            services.AddSingleton<EventServerLogProcessor>();
            services.AddSingleton<ScreenshotLogProcessor>();
            services.AddSingleton<HistoryStore>();
            services.AddSingleton<EngineeringDataStore>();
            services.AddSingleton<EngineeringWishlistStore>();
            services.AddSingleton<FootEngineeringDataStore>();
        }

        public static void AddContainers(this IServiceCollection services)
        {
            services.AddScoped<ExplorationViewContainer>();
            services.AddScoped<ExoBioCheckListContainer>();
            services.AddScoped<BoxelMapContainer>();
            services.AddScoped<ExplorationStatisticsContainer>();
            services.AddScoped<AppLogContainer>();
            services.AddScoped<MiningCurrentSessionContainer>();
            services.AddScoped<MiningProspectorContainer>();
            services.AddScoped<MassacreStacksContainer>();
            services.AddScoped<TradeMissionsContainer>();
            services.AddScoped<ColonisationDepotsContainer>();
        }

        public static void AddHttpClients(this IServiceCollection services, string capiAppName, string appName)
        {
            services.AddHttpClient("EDSM", (httpClient) =>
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

            services.AddSingleton<EdsmSystemSearch>();

            // One shared instance, the settings view and log processor must use the same credentials and queue
            services.AddSingleton<EdsmApiService>(sp =>
            {
                var factory = sp.GetRequiredService<IHttpClientFactory>();
                return new EdsmApiService(factory.CreateClient("EDSM"), sp.GetRequiredService<AppLogService>());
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
            .AddResilienceHandler("RateLimitPipeline", (builder, context) =>
            {
                builder.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = 4,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = TimeSpan.FromSeconds(5),
                    ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                        .Handle<HttpRequestException>(ex =>
                            ex.HttpRequestError is not HttpRequestError.NameResolutionError)
                        .HandleResult(r => r.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable),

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
                        return new ValueTask<TimeSpan?>((TimeSpan?)null);
                    }
                });

                builder.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                {
                    FailureRatio = 0.5,
                    SamplingDuration = TimeSpan.FromSeconds(30),
                    MinimumThroughput = 3,
                    BreakDuration = TimeSpan.FromMinutes(2),

                    ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                        .Handle<HttpRequestException>()
                        .HandleResult(r => r.StatusCode is HttpStatusCode.ServiceUnavailable or (HttpStatusCode)418),

                    // Fires once when the circuit trips open
                    OnOpened = args =>
                    {
                        var capiService = context.ServiceProvider.GetService<CAPIService>();
                        capiService?.NotifyCircuitOpened();
                        return ValueTask.CompletedTask;
                    },
                });
            });

            var baseLogoBase64 = WpfHelpers.LoadWpfResourceAsBase64("Assets/Images/elite-dangerous-clean.png");
            var overlayLogoBase64 = WpfHelpers.LoadWpfResourceAsBase64("Assets/Images/OD.png");
            var customFont = WpfHelpers.LoadWpfResourceAsBase64("Assets/Fonts/Exo2-VariableFont_wght.TTF");
            services.AddSingleton(client =>
            {
                var clientFactory = client.GetRequiredService<IHttpClientFactory>();
                var httpClient = clientFactory.CreateClient("OAuthService");

                return new OAuthService(httpClient, capiAppName, baseLogoBase64, overlayLogoBase64, customFont);
            });

            services.AddHttpClient("EddnService", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd($"{appName}/{App.AppVersion}");
            });

            services.AddSingleton(sp =>
            {
                var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient("EddnService");

                return new EddnService(
                    httpClient,
                    appName,
                    App.AppVersion.ToString(),
                    isEddnEnabled: () =>
                    {
                        var jm = sp.GetRequiredService<IManageJournalEvents>();
                        return jm.UseEddn;
                    },
                    sp.GetRequiredService<AppLogService>())

                {
#if DEBUG
                    UseTestSchemas = false
#else
                    UseTestSchemas = false
#endif
                };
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

            services.AddHttpClient("Inara", client =>
            {
                client.BaseAddress = new Uri("https://inara.cz/inapi/v1/");
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd($"{appName}/{App.AppVersion}");
            });

            services.AddSingleton<InaraApiService>(sp =>
            {
                var factory = sp.GetRequiredService<IHttpClientFactory>();
                var appLog = sp.GetRequiredService<AppLogService>();
                var settings = sp.GetRequiredService<SettingsStore>();
                return new InaraApiService(factory.CreateClient("Inara"), appLog, settings);
            });

            services.AddHttpClient(BioFindsService.ClientName, client =>
            {
                client.BaseAddress = new Uri("https://api.warmedxmints.co.uk/");
                client.Timeout = TimeSpan.FromSeconds(10);
                client.DefaultRequestHeaders.UserAgent.ParseAdd($"{appName}/{App.AppVersion}");
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            // The maps are several times bigger without it
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip,
                UseCookies = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectTimeout = TimeSpan.FromSeconds(10),
            });

            services.AddSingleton<BioFindsService>();
            services.AddSingleton<InfluenceHistoryService>();
            services.AddSingleton<OdExplorerImportService>();
            services.AddSingleton<JournalRescanService>();

            services.AddHttpClient("EventServer", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd($"{appName}/{App.AppVersion}");
            })
            // Events only go to the address the user entered
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectTimeout = TimeSpan.FromSeconds(10),
            });

            services.AddSingleton<EventServerService>(sp =>
            {
                var settings = sp.GetRequiredService<SettingsStore>();
                return new EventServerService(sp.GetRequiredService<IHttpClientFactory>().CreateClient("EventServer"),
                                              sp.GetRequiredService<AppLogService>(),
                                              () => settings.EventServerSettings,
                                              App.UnsentEventsFile,
                                              App.AppVersion.ToString());
            });
        }
    }
}
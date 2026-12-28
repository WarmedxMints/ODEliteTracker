using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NAudio.CoreAudioApi;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels;
using ODMVVM.Events;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Threading;

namespace ODEliteTracker.WebServer
{
    /// <summary>
    /// Optional read-only web UI. Off by default. Hosts its own Kestrel instance, separate from the app's generic host.
    /// </summary>
    public sealed class WebServerService(SettingsStore settings, IServiceProvider services, AppLogService log, NotificationService notificationService, LoadingViewModel loadingViewModel, MainViewModel mainViewModel) : IDisposable
    {
        // Resolved the first time the server starts. WebSnapshotBuilder only needs the shared store up front;
        // the per-tab stores are created on demand the first time a browser requests that tab.
        // They are singletons so there is nothing to release when the server is turned off again.
        private WebSnapshotBuilder snapshots = null!;
        private WebCommanderLogs commanderLogs = null!;

#if DEBUG
        /// <summary>
        /// Debug builds only: set to true to serve made-up data from <see cref="WebTestData"/> instead of the stores,
        /// so the page's styles and colours can be worked on without game data. Restart the web server after changing it.
        /// </summary>
        public static bool UseTestData = false;
#else
        public static readonly bool UseTestData = false;
#endif

        // If the saved port cannot be used, try this many ports after it before giving up.
        private const int PortFallbackAttempts = 10;

        private static readonly TimeSpan CacheLifetime = TimeSpan.FromMilliseconds(1500);
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly SemaphoreSlim lifecycleLock = new(1, 1);
        private readonly SemaphoreSlim buildLock = new(1, 1);
        private readonly Dictionary<string, CacheEntry> cache = [];
        private readonly NotificationService notificationService = notificationService;
        private WebApplication? app;
        private byte[]? indexHtml;

        private sealed record CacheEntry(DateTime BuiltUtc, byte[] Json, string ETag);

        public bool IsRunning => app != null;
        public string? LastError { get; private set; }
        // Made each time, so it follows the language
        private Func<string> getStatus = () => Loc.Get("Not Running");
        public string Status => getStatus();
        public ODEventHandler StateChanged = new();

        private WebServerSettings Settings => settings.WebServerSettings;

        // ------------------------------------------------------------------ public control

        /// <summary>Starts, stops or restarts the server so it matches the current settings.</summary>
        public async Task ApplyAsync()
        {
            await lifecycleLock.WaitAsync();
            try
            {      
                await StopCoreAsync();

                if (!Settings.Enabled)
                    return;

                await StartCoreAsync();
            }
            finally
            {
                lifecycleLock.Release();
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public async Task SetEnabledAsync(bool enabled)
        {
            Settings.Enabled = enabled;
            settings.SaveSettings();
            await ApplyAsync();
        }

        public async Task SetAllowLanAsync(bool allow)
        {
            Settings.AllowLan = allow;
            settings.SaveSettings();
            await ApplyAsync();
        }

        public static bool IsValidPort(int port) => port is > 0 and < 65536;

        /// <summary>Saves a new port and restarts the server on it if it is running.</summary>
        public async Task SetPortAsync(int port)
        {
            if (!IsValidPort(port))
                return;
            Settings.Port = port;
            settings.SaveSettings();
            await ApplyAsync();
        }

        /// <summary>The address to give to a browser.</summary>
        public string GetShareUrl()
        {
            var host = Settings.AllowLan ? GetLanAddresses().FirstOrDefault() ?? "localhost" : "localhost";
            return $"http://{host}:{Settings.Port}/";
        }

        public static IEnumerable<string> GetLanAddresses()
        {
            var found = new List<(string Address, int Rank)>();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;

                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork)
                        continue;
                    var b = ua.Address.GetAddressBytes();
                    if (b[0] == 169 && b[1] == 254) // link-local
                        continue;
                    var isPrivate = b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31);
                    found.Add((ua.Address.ToString(), isPrivate ? 0 : 1));
                }
            }
            return found.OrderBy(x => x.Rank).Select(x => x.Address);
        }

        // ------------------------------------------------------------------ lifecycle

        private async Task StartCoreAsync()
        {
            try
            {
                LastError = null;

                await EnsureSnapshotsAsync();

                var savedPort = IsValidPort(Settings.Port) ? Settings.Port : WebServerSettings.DefaultPort;
                var lan = Settings.AllowLan;

                // The saved port may be taken by another program, or reserved by Windows (Hyper-V / WSL reserve
                // port ranges, which fails with "access denied"). Try the ports after it before giving up.
                WebApplication? web = null;
                var port = savedPort;
                Exception? bindError = null;
                for (var attempt = 0; attempt <= PortFallbackAttempts && port < 65536; attempt++, port++)
                {
                    try
                    {
                        web = await StartOnPortAsync(port, lan);
                        break;
                    }
                    catch (Exception ex) when (IsBindFailure(ex))
                    {
                        bindError ??= ex;
                        log.Activity("Web Server", $"Port {port} is not available: {ex.Message}");
                    }
                }

                if (web is null)
                {
                    var last = Math.Min(savedPort + PortFallbackAttempts, 65535);
                    string GetProblem() => Loc.Format($"Ports {savedPort}-{last} are in use or blocked");
                    LastError = GetProblem();
                    getStatus = () => Loc.Format($"Failed to Start: {GetProblem()}");
                    log.Error("Web Server", $"Web server failed to start: {Loc.InEnglish(GetProblem)}", bindError);
                    notificationService.ShowBasicNotification(new Notifications.NotificationArgs(Loc.Get("Web Server"),
                        [Loc.Get("Web Server failed to start"), LastError], NotificationOptions.WebServer));
                    return;
                }

                // Keep the port that worked so the address stays the same from now on.
                if (port != Settings.Port)
                {
                    log.Activity("Web Server", $"Port {savedPort} was unavailable, using port {port} instead");
                    Settings.Port = port;
                    settings.SaveSettings();
                }

                app = web;
                var url = GetShareUrl();
                getStatus = () => Loc.Format($"Listening on {url}");
                log.Activity("Web Server", $"Web server {Loc.InEnglish(getStatus)} ({(lan ? "network" : "this computer only")})");
                notificationService.ShowBasicNotification(new Notifications.NotificationArgs(Loc.Get("Web Server"), [Loc.Get("Web Server Started on"), url, lan ? Loc.Get("(network)") : Loc.Get("(this computer only)")], NotificationOptions.WebServer));
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                app = null;
                log.Error("Web Server", $"Web server failed to start: {ex.Message}", ex);
                var problem = ex.Message;
                getStatus = () => Loc.Format($"Failed to Start: {problem}");
                notificationService.ShowBasicNotification(new Notifications.NotificationArgs(Loc.Get("Web Server"),
                    [Loc.Get("Web Server failed to start"), ex.Message], NotificationOptions.WebServer));
            }
        }

        /// <summary>Builds and starts a server on one port. A server that fails to start is disposed before the error is rethrown.</summary>
        private async Task<WebApplication> StartOnPortAsync(int port, bool lan)
        {
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
            {
                ContentRootPath = AppContext.BaseDirectory
            });
            builder.Logging.ClearProviders();
            builder.WebHost.UseKestrel(o =>
            {
                o.AddServerHeader = false;
                if (lan)
                    o.ListenAnyIP(port);
                else
                    o.ListenLocalhost(port);
            });

            var web = builder.Build();
            web.Use(AccessMiddleware);

            MapRoutes(web);

            try
            {
                await web.StartAsync();
                return web;
            }
            catch
            {
                try { await web.DisposeAsync(); } catch { /* already failing */ }
                throw;
            }
        }

        /// <summary>True when Kestrel could not bind the port: in use, or reserved / not permitted.</summary>
        private static bool IsBindFailure(Exception? ex) => ex switch
        {
            null => false,
            AddressInUseException => true,
            SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse or SocketError.AccessDenied } => true,
            AggregateException agg => agg.InnerExceptions.Any(IsBindFailure),
            _ => IsBindFailure(ex.InnerException)
        };

        /// <summary>
        /// First start only: creates the stores on the UI thread and waits for them to load their journal history.
        /// The loading view is shown meanwhile, which also disables navigation, and is always released afterwards.
        /// </summary>
        private async Task EnsureSnapshotsAsync()
        {
            if (snapshots is not null || UseTestData)
                return;

            var dispatcher = System.Windows.Application.Current.Dispatcher;
            commanderLogs = await dispatcher.InvokeAsync(() => services.GetRequiredService<WebCommanderLogs>());

            // At launch (UiEnabled is false) the app is already on its own loading screen and the stores are
            // simply added to that load. Using the loading view again here would restore a stale view and leave it stuck.
            if (!mainViewModel.UiEnabled)
            {
                snapshots = await dispatcher.InvokeAsync(() => services.GetRequiredService<WebSnapshotBuilder>());
                return;
            }

            loadingViewModel.StartLoading(this);
            try
            {
                snapshots = await dispatcher.InvokeAsync(() => services.GetRequiredService<WebSnapshotBuilder>());

                var timeout = DateTime.UtcNow.AddSeconds(60);
                while (DateTime.UtcNow < timeout && !await dispatcher.InvokeAsync(() => snapshots.IsLive))
                    await Task.Delay(100);
            }
            finally
            {
                loadingViewModel.FinishLoading(this);
            }
        }

        private async Task StopCoreAsync()
        {
            var running = app;
            app = null;
            if (running is null)
                return;

            getStatus = () => Loc.Get("Stopping");
            try
            {
                await running.StopAsync(TimeSpan.FromSeconds(2));
                await running.DisposeAsync();
                log.Activity("Web Server", "Web server stopped");
                notificationService.ShowBasicNotification(new Notifications.NotificationArgs(Loc.Get("Web Server"), [Loc.Format($"Web Server stopped\nNo longer listening on\n{GetShareUrl()}")], NotificationOptions.WebServer));
                getStatus = () => Loc.Get("Not Running");
            }
            catch (Exception ex)
            {
                log.Error("Web Server", $"Web server failed to stop cleanly: {ex.Message}", ex);
            }
            lock (cache) cache.Clear();
        }

        public void Dispose()
        {
            try { StopCoreAsync().Wait(TimeSpan.FromSeconds(3)); } catch { /* shutting down */ }
        }

        // ------------------------------------------------------------------ security

        private async Task AccessMiddleware(HttpContext ctx, Func<Task> next)
        {
            var headers = ctx.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["X-Frame-Options"] = "DENY";
            headers["Content-Security-Policy"] = "default-src 'self'; font-src 'self' data:; img-src 'self' data:; style-src 'self' 'unsafe-inline'; script-src 'self' 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'";

            if (!HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method))
            {
                ctx.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                return;
            }

            // There is no access key, so when network access is off only accept requests addressed to this machine.
            // That stops a web page in another tab reaching the server by pointing its own hostname at 127.0.0.1.
            if (!Settings.AllowLan)
            {
                var host = ctx.Request.Host.Host;
                if (!(host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host == "127.0.0.1" || host == "[::1]" || host == "::1"))
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
            }

            await next();
        }

        // ------------------------------------------------------------------ routes

        private void MapRoutes(WebApplication web)
        {
            Console.WriteLine($"WebRootPath: {web.Environment.WebRootPath}");
            web.MapGet("/", ServeIndexAsync);
            web.MapGet("/fonts/{file}", ServeFontAsync);

            if (UseTestData)
            {
                web.MapGet("/api/status", ctx => ServeJsonAsync(ctx, "status", WebTestData.Status));
                web.MapGet("/api/massacre", ctx => ServeJsonAsync(ctx, "massacre", WebTestData.Massacre));
                web.MapGet("/api/trade", ctx => ServeJsonAsync(ctx, "trade", WebTestData.Trade));
                web.MapGet("/api/colonisation", ctx => ServeJsonAsync(ctx, "colonisation", WebTestData.Colonisation));
                web.MapGet("/api/exploration", ctx => ServeJsonAsync(ctx, "exploration", WebTestData.Exploration));
                web.MapGet("/api/session", ctx => ServeJsonAsync(ctx, "session", WebTestData.Session));
                web.MapGet("/api/statistics", ctx => ServeJsonAsync(ctx, "statistics", WebTestData.Statistics));
                web.MapGet("/api/bgs", ctx =>
                {
                    string? tick = ctx.Request.Query["tick"];
                    var all = ctx.Request.Query["all"].ToString() == "1";
                    return ServeJsonAsync(ctx, $"bgs|{tick}|{all}", () => WebTestData.Bgs(tick, all));
                });
                return;
            }

            web.MapGet("/api/status", ctx => ServeJsonAsync(ctx, "status", snapshots.Status));
            web.MapGet("/api/massacre", ctx => ServeJsonAsync(ctx, "massacre", snapshots.Massacre));
            web.MapGet("/api/trade", ctx => ServeJsonAsync(ctx, "trade", snapshots.Trade));
            web.MapGet("/api/colonisation", ctx => ServeJsonAsync(ctx, "colonisation", snapshots.Colonisation));
            web.MapGet("/api/exploration", ctx => ServeJsonAsync(ctx, "exploration", snapshots.Exploration));
            web.MapGet("/api/session", ctx => ServeJsonAsync(ctx, "session", commanderLogs.SessionAsync));
            web.MapGet("/api/statistics", ctx => ServeJsonAsync(ctx, "statistics", commanderLogs.StatisticsAsync));
            web.MapGet("/api/bgs", ctx =>
            {
                string? tick = ctx.Request.Query["tick"];
                var all = ctx.Request.Query["all"].ToString() == "1";
                return ServeJsonAsync(ctx, $"bgs|{tick}|{all}", () => snapshots.Bgs(tick, all));
            });
        }

        private async Task ServeIndexAsync(HttpContext ctx)
        {
            byte[] html;
#if DEBUG
            // In Debug builds, serve the source file straight from the project folder
            // (re-read on every request) so edits show up on a browser refresh.
            html = TryLoadIndexFromSource() ?? (indexHtml ??= LoadIndex());
#else
            html = indexHtml ??= LoadIndex();
#endif
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.Headers.CacheControl = "no-store";
            await ctx.Response.Body.WriteAsync(html);
        }

#if DEBUG
        private static byte[]? TryLoadIndexFromSource([System.Runtime.CompilerServices.CallerFilePath] string sourceFile = "")
        {
            try
            {
                var dir = Path.GetDirectoryName(sourceFile);
                if (string.IsNullOrEmpty(dir))
                    return null;
                var path = Path.Combine(dir, "wwwroot", "index.html");
                return File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
            catch (IOException)
            {
                // File may be mid-save in the editor; fall back to the embedded copy.
                return null;
            }
        }
#endif

        // Fonts from Assets\Fonts, embedded under WebFonts.<file name> (see ODEliteTracker.csproj).
        private const string FontResourcePrefix = "WebFonts.";
        private static readonly Dictionary<string, byte[]> fontCache = new(StringComparer.OrdinalIgnoreCase);

        private static async Task ServeFontAsync(HttpContext ctx)
        {
            var file = ctx.Request.RouteValues["file"] as string ?? string.Empty;
            byte[]? data;
            lock (fontCache)
            {
                if (!fontCache.TryGetValue(file, out data))
                {
                    // Only names that match an embedded font are served, so the route cannot reach anything else.
                    var asm = Assembly.GetExecutingAssembly();
                    var name = asm.GetManifestResourceNames()
                                  .FirstOrDefault(n => n.Equals(FontResourcePrefix + file, StringComparison.OrdinalIgnoreCase));
                    if (name is not null)
                    {
                        using var stream = asm.GetManifestResourceStream(name)!;
                        using var ms = new MemoryStream();
                        stream.CopyTo(ms);
                        data = ms.ToArray();
                        fontCache[file] = data;
                    }
                }
            }

            if (data is null)
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            ctx.Response.ContentType = "font/ttf";
            ctx.Response.Headers.CacheControl = "public, max-age=604800";
            await ctx.Response.Body.WriteAsync(data);
        }

        private static byte[] LoadIndex()
        {
            var asm = Assembly.GetExecutingAssembly();
            var name = asm.GetManifestResourceNames().First(n => n.EndsWith("index.html", StringComparison.OrdinalIgnoreCase));
            using var stream = asm.GetManifestResourceStream(name)!;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }

        private Task ServeJsonAsync(HttpContext ctx, string cacheKey, Func<object?> build) =>
            ServeJsonAsync(ctx, cacheKey, () => Task.FromResult(build()));

        private async Task ServeJsonAsync(HttpContext ctx, string cacheKey, Func<Task<object?>> build)
        {
            var entry = await GetOrBuildAsync(cacheKey, build);
            if (entry is null)
            {
                ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return;
            }

            ctx.Response.Headers.ETag = entry.ETag;
            ctx.Response.Headers.CacheControl = "no-cache";

            if (ctx.Request.Headers.IfNoneMatch.ToString() == entry.ETag)
            {
                ctx.Response.StatusCode = StatusCodes.Status304NotModified;
                return;
            }

            ctx.Response.ContentType = "application/json; charset=utf-8";
            await ctx.Response.Body.WriteAsync(entry.Json);
        }

        /// <summary>
        /// Snapshots are built on the WPF UI thread, the same thread the view models read the stores on.
        /// Results are cached briefly so several browsers polling together cost one build.
        /// </summary>
        private async Task<CacheEntry?> GetOrBuildAsync(string key, Func<Task<object?>> build)
        {
            lock (cache)
            {
                if (cache.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.BuiltUtc < CacheLifetime)
                    return hit;
            }

            await buildLock.WaitAsync();
            try
            {
                lock (cache)
                {
                    if (cache.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.BuiltUtc < CacheLifetime)
                        return hit;
                }

                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                if (dispatcher is null || dispatcher.HasShutdownStarted)
                    return null;

                object? snapshot;
                try
                {
                    snapshot = await await dispatcher.InvokeAsync(build, DispatcherPriority.Background);
                }
                catch (Exception ex)
                {
                    log.Error("WebServer", $"Failed to build web snapshot '{key.Split('|')[0]}': {ex.Message}", ex);
                    return null;
                }

                if (snapshot == null)
                    return null;

                var json = JsonSerializer.SerializeToUtf8Bytes(snapshot, snapshot.GetType(), JsonOptions);
                var etag = $"\"{Convert.ToHexString(SHA1.HashData(json))}\"";
                var entry = new CacheEntry(DateTime.UtcNow, json, etag);
                lock (cache) cache[key] = entry;
                return entry;
            }
            finally
            {
                buildLock.Release();
            }
        }
    }
}

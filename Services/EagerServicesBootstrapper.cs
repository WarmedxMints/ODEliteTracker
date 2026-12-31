using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ODEliteTracker.EDDN;
using ODEliteTracker.EDSM;
using ODEliteTracker.EventServer;
using ODEliteTracker.Inara;
using ODEliteTracker.Stores;

namespace ODEliteTracker.Services
{
    public sealed class EagerServicesBootstrapper(IServiceProvider sp) : IHostedService
    {
        private static readonly Type[] EagerServiceTypes =
        [
            typeof(SpanshRouteStore),
            typeof(ExplorationCodexStore),
            typeof(FleetCarrierDataStore),
            typeof(EddnLogProcessor),
            typeof(EdsmLogProcessor),
            typeof(InaraLogProcessor),
            typeof(EventServerLogProcessor),
            typeof(ScreenshotLogProcessor),
            typeof(SharedDataStore),
            typeof(RigStore),
            typeof(HistoryStore),
        ];

        public Task StartAsync(CancellationToken cancellationToken)
        {
            foreach (var type in EagerServiceTypes)
            {
                sp.GetRequiredService(type);
            }
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
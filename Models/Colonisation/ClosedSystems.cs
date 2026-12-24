using ODEliteTracker.Localisation;
using System.IO;
using System.IO.Compression;

namespace ODEliteTracker.Models.Colonisation
{
    /// <summary>Why nothing can be built in a system. In the order of the lists in the file.</summary>
    public enum ClosedReason
    {
        /// <summary>Populated before commanders could colonise.</summary>
        Established,
        Permit,
        TouristBeacon,
        /// <summary>A prison ship or the like is there, and nobody lives in the system.</summary>
        Megaship,
    }

    /// <summary>
    /// The systems the game doesn't allow building in. Those that were populated are from the whole EDDN history up to
    /// 26 February 2025, permits and megaships from Spansh, and tourist beacons from the signals sent to EDDN.
    /// </summary>
    public static class ClosedSystems
    {
        private const string ResourceName = "ClosedSystems.bin";

        private static readonly Lazy<Dictionary<ulong, ClosedReason>> systems = new(Load);

        public static bool Contains(ulong address) => systems.Value.ContainsKey(address);

        public static ClosedReason? GetReason(ulong address) => systems.Value.TryGetValue(address, out var ret) ? ret : null;

        /// <returns>Empty when it is open.</returns>
        public static string GetDescription(ulong address) => GetReason(address) switch
        {
            // As the game puts it
            ClosedReason.Established => Loc.Get("Previously established inhabited system"),
            ClosedReason.Permit => Loc.Get("Permit locked system"),
            ClosedReason.TouristBeacon => Loc.Get("Tourist beacon system"),
            ClosedReason.Megaship => Loc.Get("Megaship system with no population"),
            _ => string.Empty,
        };

        /// <summary>
        /// Has a list for each reason: how many there are, then the addresses in order, each as how much more it is than the last.
        /// The numbers are 7 bits at a time, all packed with Brotli.
        /// </summary>
        private static Dictionary<ulong, ClosedReason> Load()
        {
            using var stream = typeof(ClosedSystems).Assembly.GetManifestResourceStream(ResourceName)!;
            using var reader = new BinaryReader(new BufferedStream(new BrotliStream(stream, CompressionMode.Decompress)));

            var ret = new Dictionary<ulong, ClosedReason>();
            foreach (var reason in Enum.GetValues<ClosedReason>())
            {
                var count = reader.Read7BitEncodedInt();
                ulong address = 0;
                for (var i = 0; i < count; i++)
                {
                    address += (ulong)reader.Read7BitEncodedInt64();
                    ret.TryAdd(address, reason);
                }
            }
            return ret;
        }
    }
}

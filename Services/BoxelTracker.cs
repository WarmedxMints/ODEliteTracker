using ODEliteTracker.Models.Galaxy;

namespace ODEliteTracker.Services
{
    public static class BoxelTracker
    {
        private static readonly Position GalaxyOrigin = new(-49985.0, -40985.0, -24105.0);
        public static Dictionary<ulong, BoxelStar> KnownUnvisitedStars { get; } = new();
        public static ulong GetBoxelId(ulong systemAddress)
        {
            int tier = (int)(systemAddress & 0x7); // 0 = A .. 7 = H
            int shift = 44 - (3 * tier);           // A=44, B=41, C=38, D=35, E=32, F=29, G=26, H=23
            ulong lowerMask = (1UL << shift) - 1;
            return systemAddress & lowerMask;
        }

        public static int GetSystemIndex(ulong systemAddress)
        {
            int tier = (int)(systemAddress & 0x7);
            int shift = 44 - (3 * tier);
            return (int)(systemAddress >> shift);
        }

        public static BoxelProgress BuildSingleBoxel(ulong seedSystemAddress,
                                                     string seedSystemName,
                                                     Position seedStarPos,
                                                     IEnumerable<(ulong Address, string Name, Position Pos)> allVisitedSystems,
                                                     bool isPlayerCurrentlyInBoxel = true)
        {
            ulong boxelId = GetBoxelId(seedSystemAddress);
            int tier = (int)(seedSystemAddress & 0x7);
            double side = 10.0 * (1 << tier);

            Position minCorner = new(
                GalaxyOrigin.X + Math.Floor((seedStarPos.X - GalaxyOrigin.X) / side) * side,
                GalaxyOrigin.Y + Math.Floor((seedStarPos.Y - GalaxyOrigin.Y) / side) * side,
                GalaxyOrigin.Z + Math.Floor((seedStarPos.Z - GalaxyOrigin.Z) / side) * side);

            var boxel = new BoxelProgress
            {
                BoxelId = boxelId,
                MassCode = (char)('A' + tier),
                SideLengthLy = side,
                MinCorner = minCorner,
                MaxCorner = minCorner + new Position(side, side, side),
                DisplayName = StripSystemNumber(seedSystemName)
            };

            foreach (var (addr, name, pos) in allVisitedSystems)
            {
                if (GetBoxelId(addr) != boxelId)
                    continue;

                AddStar(boxel, addr, name, pos, isCurrent: isPlayerCurrentlyInBoxel && addr == seedSystemAddress);
            }

            if (isPlayerCurrentlyInBoxel)
            {
                AddStar(boxel, seedSystemAddress, seedSystemName, seedStarPos, isCurrent: true);
            }
            else if (!boxel.VisitedStars.ContainsKey(seedSystemAddress))
            {
                // Seed star was found via Spansh; add it as unvisited so HighestSystemIndexSeen updates
                MergeExternalSystems(boxel, new[] { (seedSystemAddress, seedSystemName, seedStarPos) });
            }

            return boxel;
        }

        private static void AddStar(BoxelProgress boxel, ulong address, string name, Position pos, bool isCurrent)
        {
            int index = GetSystemIndex(address);
            boxel.VisitedStars[address] = new BoxelStar(address, name, index, pos, isCurrent);

            if (index > boxel.HighestSystemIndexSeen)
                boxel.HighestSystemIndexSeen = index;
        }

        private static string StripSystemNumber(string starSystem)
        {
            int lastSpace = starSystem.LastIndexOf(' ');
            if (lastSpace > 0 && lastSpace + 2 < starSystem.Length && char.IsLetter(starSystem[lastSpace + 1]))
            {
                int dashAfterSpace = starSystem.IndexOf('-', lastSpace + 1);
                if (dashAfterSpace > lastSpace)
                    return starSystem[..dashAfterSpace]; // e.g. "Blae Eaec RC-U d12-45" -> "Blae Eaec RC-U d12"

                return starSystem[..(lastSpace + 2)];   // e.g. "Phimbee AA-A h12" -> "Phimbee AA-A h"
            }
            return starSystem;
        }

        public static (ulong MinSystemAddress, ulong MaxSystemAddress) GetBoxelId64Range(ulong systemAddress)
        {
            int tier = (int)(systemAddress & 0x7);
            int shift = 44 - (3 * tier);
            ulong lowerMask = (1UL << shift) - 1;

            ulong boxelId = systemAddress & lowerMask;
            ulong maxId = (boxelId | ~lowerMask) & 0x7FFF_FFFF_FFFF_FFFFUL;

            return (boxelId, maxId);
        }

        public static void MergeExternalSystems(BoxelProgress boxel, IEnumerable<(ulong Address, string Name, Position Pos)> externalSystems)
        {
            foreach (var (address, name, pos) in externalSystems)
            {
                if (GetBoxelId(address) != boxel.BoxelId)
                    continue;

                int index = GetSystemIndex(address);
                if (index > boxel.HighestSystemIndexSeen)
                    boxel.HighestSystemIndexSeen = index;

                if (!boxel.VisitedStars.ContainsKey(address))
                {
                    boxel.KnownUnvisitedStars[address] = new BoxelStar(address, name, index, pos, IsCurrent: false);
                }
            }
        }

        public static List<(int Index, string Name)> GetUndiscoveredGaps(BoxelProgress boxel)
        {
            var gaps = new List<(int Index, string Name)>();
            if (boxel.HighestSystemIndexSeen < 0)
                return gaps;

            // Collect all known indices (visited + Spansh)
            var knownIndices = new HashSet<int>();
            foreach (var star in boxel.VisitedStars.Values)
                knownIndices.Add(star.SystemIndex);
            foreach (var star in boxel.KnownUnvisitedStars.Values)
                knownIndices.Add(star.SystemIndex);

            // Determine separator: "Blae Eaec NW-V d2" -> "-" vs "Eol Prou AA-A h" -> ""
            bool needsDash = boxel.DisplayName.Contains('-') && char.IsDigit(boxel.DisplayName[^1]);

            for (int i = 0; i <= boxel.HighestSystemIndexSeen; i++)
            {
                if (knownIndices.Contains(i))
                    continue;

                string fullName = needsDash ? $"{boxel.DisplayName}-{i}" : $"{boxel.DisplayName}{i}";
                gaps.Add((i, fullName));
            }

            return gaps;
        }
    }
}
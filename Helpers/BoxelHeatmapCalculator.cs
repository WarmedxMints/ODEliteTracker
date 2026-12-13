using ODEliteTracker.Extensions;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ODEliteTracker.Helpers
{
    public static class BoxelHeatmapCalculator
    {
        public static SubOctantGridResult BuildGrid(
            BoxelProgress activeBoxel,
            char overlayMassCode,
            BoxelHeatmapMode mode,
            IEnumerable<BoxelProgress>? neighbourBoxels = null,
            bool useYSlice = false,
            double targetY = 0,
            double ySliceThicknessLy = 0,
            int maxDepth = 4) // Caps at 16x16x16 = 4,096 cells to keep 3D/2D fast
        {
            int rawDepth = char.ToUpperInvariant(activeBoxel.MassCode) - char.ToUpperInvariant(overlayMassCode);
            int depth = Math.Clamp(rawDepth, 1, maxDepth);
            int gridCount = 1 << depth;
            double cellSize = activeBoxel.SideLengthLy / gridCount;

            var visitedCounts = new int[gridCount, gridCount, gridCount];
            var unvisitedCounts = new int[gridCount, gridCount, gridCount];
            var estimatedCounts = new int[gridCount, gridCount, gridCount];

            void BinStars(IEnumerable<BoxelStar>? stars, int[,,] targetArray)
            {
                if (stars is null) return;

                foreach (var star in stars)
                {
                    if (useYSlice && Math.Abs(star.StarPos.Y - targetY) > ySliceThicknessLy)
                        continue;

                    int ix = Math.Clamp((int)((star.StarPos.X - activeBoxel.MinCorner.X) / cellSize), 0, gridCount - 1);
                    int iy = Math.Clamp((int)((star.StarPos.Y - activeBoxel.MinCorner.Y) / cellSize), 0, gridCount - 1);
                    int iz = Math.Clamp((int)((star.StarPos.Z - activeBoxel.MinCorner.Z) / cellSize), 0, gridCount - 1);
                    targetArray[ix, iy, iz]++;
                }
            }

            BinStars(activeBoxel.VisitedStars.Values, visitedCounts);
            BinStars(activeBoxel.KnownUnvisitedStars.Values, unvisitedCounts);

            // Optional: pull EstimatedTotalSystems from loaded child boxels matching this mass code
            if (neighbourBoxels is not null)
            {
                char targetMass = char.ToUpperInvariant((char)(char.ToUpperInvariant(activeBoxel.MassCode) - depth));
                foreach (var neighbour in neighbourBoxels)
                {
                    if (char.ToUpperInvariant(neighbour.MassCode) != targetMass || !neighbour.IsContainedWithin(activeBoxel))
                        continue;

                    var center = new Point3D(
                        (neighbour.MinCorner.X + neighbour.MaxCorner.X) * 0.5,
                        (neighbour.MinCorner.Y + neighbour.MaxCorner.Y) * 0.5,
                        (neighbour.MinCorner.Z + neighbour.MaxCorner.Z) * 0.5);

                    int ix = Math.Clamp((int)((center.X - activeBoxel.MinCorner.X) / cellSize), 0, gridCount - 1);
                    int iy = Math.Clamp((int)((center.Y - activeBoxel.MinCorner.Y) / cellSize), 0, gridCount - 1);
                    int iz = Math.Clamp((int)((center.Z - activeBoxel.MinCorner.Z) / cellSize), 0, gridCount - 1);
                    estimatedCounts[ix, iy, iz] = Math.Max(estimatedCounts[ix, iy, iz], neighbour.EstimatedTotalSystems);
                }
            }

            int maxKnown = 0;
            int maxUnvisited = 0;

            for (int ix = 0; ix < gridCount; ix++)
                for (int iy = 0; iy < gridCount; iy++)
                    for (int iz = 0; iz < gridCount; iz++)
                    {
                        int known = visitedCounts[ix, iy, iz] + unvisitedCounts[ix, iy, iz];
                        if (known > maxKnown) maxKnown = known;
                        if (unvisitedCounts[ix, iy, iz] > maxUnvisited) maxUnvisited = unvisitedCounts[ix, iy, iz];
                    }

            var cells = new List<SubOctantCell>();

            for (int ix = 0; ix < gridCount; ix++)
            {
                double minX = activeBoxel.MinCorner.X + ix * cellSize;
                for (int iy = 0; iy < gridCount; iy++)
                {
                    double minY = activeBoxel.MinCorner.Y + iy * cellSize;
                    double maxY = minY + cellSize;

                    // Skip vertical layers outside the active Y-slice
                    if (useYSlice && (maxY < targetY - ySliceThicknessLy || minY > targetY + ySliceThicknessLy))
                        continue;

                    for (int iz = 0; iz < gridCount; iz++)
                    {
                        int visited = visitedCounts[ix, iy, iz];
                        int unvisited = unvisitedCounts[ix, iy, iz];
                        int known = visited + unvisited;
                        int estimated = estimatedCounts[ix, iy, iz];

                        // Skip completely empty cells so 2D/3D maps stay uncluttered
                        if (known == 0 && estimated == 0)
                            continue;

                        double minZ = activeBoxel.MinCorner.Z + iz * cellSize;

                        double intensity = mode switch
                        {
                            BoxelHeatmapMode.StarDensity => maxKnown > 0 ? (double)known / maxKnown : 0.0,
                            BoxelHeatmapMode.SurveyCompletion => known > 0 ? (double)visited / known : 0.0,
                            BoxelHeatmapMode.UnvisitedYield => maxUnvisited > 0 ? (double)unvisited / maxUnvisited : 0.0,
                            _ => 0.0
                        };

                        Color color = EvaluateHeatmapColor(mode, intensity);

                        cells.Add(new SubOctantCell(
                            ix, iy, iz,
                            new Point3D(minX, minY, minZ),
                            new Point3D(minX + cellSize, maxY, minZ + cellSize),
                            visited,
                            unvisited,
                            estimated,
                            intensity,
                            color));
                    }
                }
            }

            return new SubOctantGridResult(gridCount, cellSize, maxKnown, maxUnvisited, cells);
        }

        public static Color EvaluateHeatmapColor(BoxelHeatmapMode mode, double t)
        {
            t = Math.Clamp(t, 0.0, 1.0);

            if (mode == BoxelHeatmapMode.SurveyCompletion)
            {
                // Cool slate-blue (0% visited) -> Amber (50%) -> Emerald Green (100% cleared)
                return t < 0.5
                    ? LerpColor(Color.FromRgb(45, 110, 190), Color.FromRgb(235, 175, 45), t * 2.0)
                    : LerpColor(Color.FromRgb(235, 175, 45), Color.FromRgb(45, 195, 110), (t - 0.5) * 2.0);
            }

            // Density & Unvisited Yield: Deep Teal -> Gold -> Hot Orange-Red
            return t < 0.5
                ? LerpColor(Color.FromRgb(30, 130, 165), Color.FromRgb(240, 190, 45), t * 2.0)
                : LerpColor(Color.FromRgb(240, 190, 45), Color.FromRgb(235, 70, 50), (t - 0.5) * 2.0);
        }

        private static Color LerpColor(Color a, Color b, double t)
        {
            return Color.FromRgb(
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }
    }

}
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ODEliteTracker.Models.Exploration
{
    public sealed record SubOctantCell(int Ix,
                                       int Iy,
                                       int Iz,
                                       Point3D MinCorner,
                                       Point3D MaxCorner,
                                       int VisitedCount,
                                       int UnvisitedCount,
                                       int EstimatedSystems,
                                       double Intensity,   // Normalized 0.0 -> 1.0 for coloring/opacity
                                       Color FillColor)
    {
        public int KnownTotal => VisitedCount + UnvisitedCount;
        public double CompletionRatio => KnownTotal > 0 ? (double)VisitedCount / KnownTotal : 0.0;
    }

    public sealed record SubOctantGridResult(int GridCount, double CellSizeLy, int MaxKnownInCell, int MaxUnvisitedInCell, IReadOnlyList<SubOctantCell> Cells);

    public sealed record SubOctantHoverInfo(int Ix,
                                            int Iy, // -1 in 2D column view when UseYSlice is off
                                            int Iz,
                                            Point3D MinCorner,
                                            Point3D MaxCorner,
                                            int VisitedCount,
                                            int UnvisitedCount,
                                            int EstimatedSystems)
    {
        public int KnownTotal => VisitedCount + UnvisitedCount;
        public double CompletionPercent => KnownTotal > 0 ? (double)VisitedCount / KnownTotal * 100.0 : 0.0;
    }
}
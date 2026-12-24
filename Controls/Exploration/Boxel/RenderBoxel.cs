using ODEliteTracker.Localisation;
using ODEliteTracker.Services;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ODEliteTracker.Controls.Exploration.Boxel
{
    public static class RenderBoxel
    {
        // Draws a boxel's X/Z footprint and visited stars onto a WPF Canvas
        public static void RenderBoxel2D(Canvas mapCanvas, BoxelProgress boxel, IEnumerable<(double X, double Y, double Z)> stars, double pixelsPerLy)
        {
            double left = boxel.MinCorner.X * pixelsPerLy;
            // Flip Z because +Z is North in ED, while +Y is Down in WPF Canvas
            double top = -boxel.MaxCorner.Z * pixelsPerLy;
            double size = boxel.SideLengthLy * pixelsPerLy;

            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = size,
                Height = size,
                Stroke = new SolidColorBrush(Color.FromRgb(255, 113, 0)), // ED Orange
                StrokeThickness = 1.2,
                Fill = new SolidColorBrush(Color.FromArgb(30, 0, 216, 255)),
                ToolTip = Loc.Format($"{boxel.DisplayName} ({boxel.MassCode}) — {boxel.VisitedStars.Count}/{boxel.EstimatedTotalSystems} systems ({boxel.FootprintAreaSqLy:N0} ly²)")
            };

            Canvas.SetLeft(rect, left);
            Canvas.SetTop(rect, top);
            mapCanvas.Children.Add(rect);

            foreach (var star in stars)
            {
                var dot = new System.Windows.Shapes.Ellipse
                {
                    Width = 4,
                    Height = 4,
                    Fill = Brushes.Cyan
                };
                Canvas.SetLeft(dot, (star.X * pixelsPerLy) - 2);
                Canvas.SetTop(dot, (-star.Z * pixelsPerLy) - 2);
                mapCanvas.Children.Add(dot);
            }
        }
        // Builds the 12 wireframe edges of a 3D boxel cube for HelixToolkit's LinesVisual3D
        public static Point3DCollection CreateBoxelWireframe(BoxelProgress boxel)
        {
            double x0 = boxel.MinCorner.X, y0 = boxel.MinCorner.Y, z0 = boxel.MinCorner.Z;
            double x1 = boxel.MaxCorner.X, y1 = boxel.MaxCorner.Y, z1 = boxel.MaxCorner.Z;

            // 8 corners of the cube
            Point3D c000 = new(x0, y0, z0), c100 = new(x1, y0, z0);
            Point3D c010 = new(x0, y1, z0), c110 = new(x1, y1, z0);
            Point3D c001 = new(x0, y0, z1), c101 = new(x1, y0, z1);
            Point3D c011 = new(x0, y1, z1), c111 = new(x1, y1, z1);

            // 12 edges (24 points in pairs)
            return
            [
                // Bottom face
                c000, c100,  c100, c101,  c101, c001,  c001, c000,
                // Top face
                c010, c110,  c110, c111,  c111, c011,  c011, c010,
                // Vertical pillars
                c000, c010,  c100, c110,  c101, c111,  c001, c011
            ];
        }
    }
}
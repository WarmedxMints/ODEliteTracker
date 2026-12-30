using ODMVVM.Services.GalaxyApi;
using ODEliteTracker.Services;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    /// <summary>Draws the finds as white dots on nothing, the size of the region map, so the theme's colour can be shown through them</summary>
    public static class BioFindsImage
    {
        /// <summary>Half the region map's own size, which makes a square of 100 ly about one pixel</summary>
        public const int Size = 1024;
        private const double SolX = 1012.879638671875 / 2;
        private const double SolY = 1559.544189453125 / 2;
        private const double PixelsPerLy = 202.63671875 / 10000 / 2;

        public static ImageSource Create(BioFindsMap map)
        {
            var strength = new byte[Size * Size];
            var count = map.Squares.Count / 3;
            // The few finds of a rare species would be too small to see
            var radius = count switch
            {
                <= 100 => 7,
                <= 1_000 => 5,
                <= 5_000 => 3,
                <= 20_000 => 2,
                _ => 1.2,
            };

            for (var i = 0; i + 2 < map.Squares.Count; i += 3)
            {
                var x = SolX + ((map.Squares[i] + 0.5) * map.SquareSize * PixelsPerLy);
                var y = SolY - ((map.Squares[i + 1] + 0.5) * map.SquareSize * PixelsPerLy);
                // Only shows a difference where there are many squares, as one with a single system should be seen too
                var amount = count <= 5_000 ? 1 : Math.Min(1, 0.55 + (0.15 * Math.Log2(map.Squares[i + 2])));
                AddDot(strength, x, y, radius, amount);
            }

            var pixels = new byte[strength.Length * 4];
            for (var i = 0; i < strength.Length; i++)
                pixels.AsSpan(i * 4, 4).Fill(strength[i]);

            var image = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Pbgra32, null, pixels, Size * 4);
            image.Freeze();
            return image;
        }

        private static void AddDot(byte[] strength, double x, double y, double radius, double amount)
        {
            for (var row = (int)Math.Floor(y - radius); row <= y + radius; row++)
            {
                for (var column = (int)Math.Floor(x - radius); column <= x + radius; column++)
                {
                    if (row < 0 || column < 0 || row >= Size || column >= Size)
                        continue;

                    var fromCentre = Math.Sqrt(Math.Pow(column + 0.5 - x, 2) + Math.Pow(row + 0.5 - y, 2));
                    var value = (byte)(255 * amount * Math.Clamp(radius + 0.5 - fromCentre, 0, 1));
                    ref var pixel = ref strength[(row * Size) + column];
                    pixel = Math.Max(pixel, value);
                }
            }
        }
    }
}

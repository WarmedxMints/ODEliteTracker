namespace ODEliteTracker.Services
{
    public readonly record struct BoxelInfo(
        char MassCode,
        double SideLengthLy,
        double FootprintAreaSqLy,
        double SurfaceAreaSqLy,
        double VolumeCubicLy,
        (double X, double Y, double Z) MinCorner,
        (double X, double Y, double Z) MaxCorner
    );

    public static class JournalBoxelHelper
    {
        // Stellar Forge galaxy grid origin offset (in light-years)
        private const double OriginX = -49985.0;
        private const double OriginY = -40985.0;
        private const double OriginZ = -24105.0;

        public static BoxelInfo GetBoxelInfo(ulong systemAddress, double[] starPos)
        {
            if (starPos is not { Length: 3 })
                throw new ArgumentException("StarPos must contain [X, Y, Z] coordinates.", nameof(starPos));

            // Lowest 3 bits of SystemAddress encode mass code: 0 = A (10 ly) ... 7 = H (1280 ly)
            int tier = (int)(systemAddress & 0x7);
            char massCode = (char)('A' + tier);
            double side = 10.0 * (1 << tier);

            // Snap StarPos down to the boxel's minimum corner relative to the Stellar Forge origin
            double minX = OriginX + Math.Floor((starPos[0] - OriginX) / side) * side;
            double minY = OriginY + Math.Floor((starPos[1] - OriginY) / side) * side;
            double minZ = OriginZ + Math.Floor((starPos[2] - OriginZ) / side) * side;

            return new BoxelInfo(
                MassCode: massCode,
                SideLengthLy: side,
                FootprintAreaSqLy: side * side,
                SurfaceAreaSqLy: 6.0 * side * side,
                VolumeCubicLy: side * side * side,
                MinCorner: (minX, minY, minZ),
                MaxCorner: (minX + side, minY + side, minZ + side)
            );
        }
    }

    // Example from a Journal FSDJump event:
    // "StarSystem": "Sol", "SystemAddress": 10477373803, "StarPos": [0.0, 0.0, 0.0]
    //
    // Sol has SystemAddress 10477373803 -> 10477373803 & 0x7 == 3 -> Mass Code 'D' (80 ly cube)
    // Footprint Area = 6,400 ly², Volume = 512,000 ly³
    // Bounds: X [-65, 15], Y [-25, 55], Z [-25, 55]
}
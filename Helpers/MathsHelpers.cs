
using EliteJournalReader;

namespace ODEliteTracker.Helpers
{
    public static class MathsHelpers
    {
        public static double ConvertToLinearScale(double value, double min, double mid, double max)
        {
            // Clamp the input value to ensure it stays within bounds
            if (value <= min)
                return 0.0;
            if (value >= max)
                return 1.0;

            var positionInSegment = 0d;
            // Segment 1: Between Minimum and Midway point (Maps to 0.0 - 0.5)
            if (value < mid)
            {
                positionInSegment = (value - min) / (mid - min);
                return positionInSegment * 0.5;
            }
            // Segment 2: Between Midway point and Maximum (Maps to 0.5 - 1.0)
            positionInSegment = (value - mid) / (max - mid);
            return 0.5 + (positionInSegment * 0.5);
        }

        public static double ConvertFromLinearScale(double linearValue, double min, double mid, double max)
        {
            // Clamp the input linear value to ensure it stays within bounds
            if (linearValue <= 0.0)
                return min;
            if (linearValue >= 1.0)
                return max;

            var segmentPercentage = 0d;
            // Segment 1: Linear value is between 0.0 and 0.5 (Maps to min to mid)
            if (linearValue < 0.5)
            {
                // Find the percentage of completion inside the first segment (0.0 to 1.0)
                segmentPercentage = linearValue / 0.5;
                return min + (segmentPercentage * (mid - min));
            }
            // Segment 2: Linear value is between 0.5 and 1.0 (Maps to mid to max)
            // Find the percentage of completion inside the second segment (0.0 to 1.0)
            segmentPercentage = (linearValue - 0.5) / 0.5;
            return mid + (segmentPercentage * (max - mid));
        }

        private const double HalfStep = 0.5;
        /// <summary>
        /// Converts a normalized linear value (0.0 to 1.0) into a smooth curved custom value.
        /// </summary>
        public static double FromLinearBezier(double t, double min, double mid, double max)
        {
            // Boundary & configuration checks
            if (min >= mid || mid >= max)
            {
                throw new ArgumentException("Scale constraints violated. Must ensure that: Min < Mid < Max.");
            }
            if (t <= 0.0) return min;
            if (t >= 1.0) return max;

            // Calculate local monotonic coefficients for this specific scale layout
            double delta1 = (mid - min) / HalfStep;
            double delta2 = (max - mid) / HalfStep;

            double slopeMin = delta1;
            double slopeMid = (delta1 * delta2 <= 0) ? 0 : (2.0 * delta1 * delta2) / (delta1 + delta2);

            // Evaluate based on which half of the timeline we are on
            if (t < 0.5)
            {
                double a1 = (slopeMid + slopeMin - 2.0 * delta1) / (HalfStep * HalfStep);
                double b1 = ((delta1 - slopeMin) / HalfStep) - (a1 * HalfStep);

                return (a1 * Math.Pow(t, 3)) + (b1 * Math.Pow(t, 2)) + (slopeMin * t) + min;
            }
            else
            {
                double slopeMax = delta2;
                double a2 = (slopeMax + slopeMid - 2.0 * delta2) / (HalfStep * HalfStep);
                double b2 = ((delta2 - slopeMid) / HalfStep) - (a2 * HalfStep);

                double dt = t - 0.5;
                return (a2 * Math.Pow(dt, 3)) + (b2 * Math.Pow(dt, 2)) + (slopeMid * dt) + mid;
            }
        }

        /// <summary>
        /// Converts a custom scale value back into a normalized linear value (0.0 to 1.0).
        /// </summary>
        public static double ToLinearBezier(double value, double min, double mid, double max)
        {
            // 1. Boundary & configuration checks
            if (min >= mid || mid >= max)
            {
                throw new ArgumentException("Scale constraints violated. Must ensure that: Min < Mid < Max.");
            }
            if (value <= min) return 0.0;
            if (value >= max) return 1.0;
            if (Math.Abs(value - mid) < 1e-9) return 0.5;

            // 2. Binary search bounds targeting the matching monotone curve segment
            double low = value < mid ? 0.0 : 0.5;
            double high = value < mid ? 0.5 : 1.0;

            // 28 iterations yields ultra-precise floating point results
            for (int i = 0; i < 28; i++)
            {
                double midT = (low + high) / 2.0;
                double currentVal = FromLinearBezier(midT, min, mid, max);

                if (currentVal < value) low = midT;
                else high = midT;
            }

            return (low + high) / 2.0;
        }

        #region BodyValues
        private static readonly DateTime v2_2 = new DateTime(2017, 4, 11, 7, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime v3_2 = new DateTime(2018, 8, 28, 7, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime v3_3 = new DateTime(2018, 12, 11, 7, 0, 0, DateTimeKind.Utc);


        // see https://forums.frontier.co.uk/showthread.php/232000-Exploration-value-formulae/ 
        // and https://github.com/EDSM-NET/Component/blob/master/System/Value.php for details
        public static uint GetBodyValue(DateTime scanDate, StarType starType, PlanetClass planetClass, double? stellarMass, double? massEM, bool wasDiscovered, bool wasMapped, bool terraformable, bool odyssey, bool mapped, bool withEfficiencyBonus)
        {
            if (starType != StarType.Unknown)
            {
                if (scanDate < v2_2)
                {
                    return GetStarValue_v22(starType);
                }

                if (scanDate < v3_2)
                {
                    return GetStarValue_v32(starType, stellarMass ?? 1d);
                }

                return GetStarValue_v33(starType, stellarMass ?? 1d);
            }

            if (planetClass != PlanetClass.Unknown)
            {
                if (scanDate < v2_2)
                {
                    return GetPlanetValue_v22(planetClass, terraformable);
                }

                if (scanDate < v3_2)
                {
                    return GetPlanetValue_v32(planetClass, terraformable, massEM ?? 1d);
                }

                return GetPlanetValue_v33(planetClass, massEM ?? 1d, !wasDiscovered, !wasMapped, terraformable, odyssey, mapped, withEfficiencyBonus);
            }

            return 0;
        }

        /// <summary>How much of what it is worth a fleet carrier pays for exploration data.</summary>
        public const double CarrierRate = 0.75;
        // The game pays anything from none to all of the terraforming part, and nothing in the scan says how much.
        // Over 121 real sales this gets the total closest to what was paid
        private const double TypicalTerraformingShare = 0.9;

        /// <summary>
        /// What selling a body is likely to pay at a station, where <see cref="GetBodyValue"/> is the most it can be worth.
        /// </summary>
        /// <param name="withHonkBonus">Adds the third of its value that is paid for the main star. That is only paid the first time.</param>
        public static uint GetSaleValue(DateTime scanDate, StarType starType, PlanetClass planetClass, double? stellarMass, double? massEM, bool wasDiscovered, bool wasMapped, bool terraformable, bool odyssey, bool mapped, bool withEfficiencyBonus, bool withHonkBonus)
        {
            if (scanDate < v3_2)
                return GetBodyValue(scanDate, starType, planetClass, stellarMass, massEM, wasDiscovered, wasMapped, terraformable, odyssey, mapped, withEfficiencyBonus);

            var firstDiscovery = wasDiscovered ? 1 : 2.6;

            if (starType != StarType.Unknown)
            {
                var star = GetStarValue_v33(starType, stellarMass ?? 1d) * firstDiscovery;
                return (uint)Math.Round(withHonkBonus ? star * 4 / 3 : star);
            }

            if (planetClass == PlanetClass.Unknown)
                return 0;

            double value = GetPlanetValue_v33(planetClass, massEM ?? 1d, !wasDiscovered, !wasMapped, terraformable, odyssey, mapped, withEfficiencyBonus, TypicalTerraformingShare);

            if (withHonkBonus)
            {
                var scanned = GetPlanetValue_v33(planetClass, massEM ?? 1d, false, false, terraformable, odyssey, false, false, TypicalTerraformingShare);
                value += Math.Max(scanned / 3d, 500) * firstDiscovery;
            }

            return (uint)Math.Round(value);
        }

        #region v2.2 Values
        private static uint GetStarValue_v22(StarType starType)
        {
            return starType switch
            {
                StarType.Unknown => 0,
                StarType.O => 4170,
                StarType.B => 3098,
                StarType.A => 2950,
                StarType.F => 2932,
                StarType.G => 2923,
                StarType.K or StarType.M => 2911,
                StarType.L => 2887,
                StarType.T => 2883,
                StarType.Y => 2881,
                StarType.TTS => 2900,
                StarType.AeBe => 2500,
                StarType.W or StarType.WN or StarType.WNC or StarType.WC or StarType.WO => 7794,
                StarType.CS or StarType.C or StarType.CN or StarType.CJ or StarType.CH or StarType.CHd => 2920,
                StarType.MS or StarType.S => 2000,
                StarType.D or StarType.DA or StarType.DAB or StarType.DAO or StarType.DAZ or StarType.DAV or StarType.DB or StarType.DBZ or StarType.DBV or StarType.DO or StarType.DOV or StarType.DQ or StarType.DC or StarType.DCV or StarType.DX => 26000,
                StarType.N => 43441,
                StarType.H => 61439,
                _ => 2000,
            };
        }

        private static uint GetPlanetValue_v22(PlanetClass planet, bool terraformable)
        {
            switch (planet)
            {
                case PlanetClass.MetalRichBody:
                    return 12449;
                case PlanetClass.HighMetalContentBody:
                    if (terraformable)
                    {
                        return 42000;
                    }
                    return 6670;
                case PlanetClass.RockyBody:
                    if (terraformable)
                    {
                        return 37000;
                    }
                    return 933;
                case PlanetClass.IcyBody:
                case PlanetClass.RockyIceBody:
                    return 933;
                case PlanetClass.EarthlikeBody:
                    return 67798;
                case PlanetClass.WaterWorld:
                    return 30492;
                case PlanetClass.AmmoniaWorld:
                    return 40322;
                case PlanetClass.WaterGiant:
                case PlanetClass.WaterGiantWithLife:
                case PlanetClass.GasGiantWithWaterBasedLife:
                case PlanetClass.GasGiantWithAmmoniaBasedLife:
                case PlanetClass.HeliumRichGasGiant:
                case PlanetClass.HeliumGasGiant:
                    return 2000;
                case PlanetClass.SudarskyClassIGasGiant:
                    return 3400;
                case PlanetClass.SudarskyClassIIGasGiant:
                    return 12319;
                case PlanetClass.SudarskyClassIIIGasGiant:
                    return 2339;
                case PlanetClass.SudarskyClassIVGasGiant:
                    return 2782;
                case PlanetClass.SudarskyClassVGasGiant:
                    return 2225;
                default:
                    return 0;
            }
        }
        #endregion

        #region v3.2 Values
        private static uint GetStarValue_v32(StarType starType, double stellarMass)
        {
            var k = starType switch
            {
                StarType.D or StarType.DA or StarType.DAB or StarType.DAO or StarType.DAZ or StarType.DAV or StarType.DB or StarType.DBZ or StarType.DBV or StarType.DO or StarType.DOV or StarType.DQ or StarType.DC or StarType.DCV or StarType.DX => 33737,
                StarType.N or StarType.H => 54309,
                StarType.SupermassiveBlackHole => 80.5654,
                _ => 2880,
            };
            return GetStarValue_v32_v33(k, stellarMass);
        }

        private static uint GetPlanetValue_v32(PlanetClass planetClass, bool terraformable, double massEM)
        {
            double k;
            double bonus = 0;

            switch (planetClass)
            {
                case PlanetClass.MetalRichBody:
                    k = 52292;
                    if (terraformable) { bonus = 245306; }
                    break;
                case PlanetClass.HighMetalContentBody:
                case PlanetClass.SudarskyClassIIGasGiant:
                    k = 23168;
                    if (terraformable) { bonus = 241607; }
                    break;
                case PlanetClass.EarthlikeBody:
                    k = 155581;
                    bonus = 279088;
                    break;
                case PlanetClass.WaterWorld:
                    k = 155581;
                    if (terraformable) { bonus = 279088; }
                    break;
                case PlanetClass.AmmoniaWorld:
                    k = 232619;
                    break;
                default:
                    k = 720;
                    if (terraformable) { bonus = 223971; }
                    break;
            }

            var ret = (uint)PlanetValueFormula_v32(k, massEM);

            if (terraformable || planetClass == PlanetClass.EarthlikeBody)
            {
                ret += (uint)PlanetValueFormula_v32(bonus, massEM);
            }

            return ret;
        }

        private static double PlanetValueFormula_v32(double k, double m)
        {
            return k + (3 * k * Math.Pow(m, 0.199977) / 5.3);
        }
        #endregion

        #region v3.3 Values
        private static uint GetStarValue_v33(StarType starType, double stellarMass)
        {
            var k = starType switch
            {
                StarType.D or StarType.DA or StarType.DAB or StarType.DAO or StarType.DAZ or StarType.DAV or StarType.DB or StarType.DBZ or StarType.DBV or StarType.DO or StarType.DOV or StarType.DQ or StarType.DC or StarType.DCV or StarType.DX => 14057,
                StarType.N or StarType.H => 22628,
                StarType.SupermassiveBlackHole => 33.5678,
                _ => 1200,
            };

            return GetStarValue_v32_v33(k, stellarMass);
        }

        private static uint GetPlanetValue_v33(PlanetClass planetClass, double mass, bool isFirstDiscoverer, bool isFirstMapped, bool terraformable, bool isOdyssey, bool isMapped, bool withEfficientBonus, double terraformingShare = 1)
        {
            //If a body has been mapped before but is reported to have not been discovered,
            //assume we are mapping a bubble planet and don't apply the ody bonus.
            if (!isFirstMapped && isFirstDiscoverer)
            {
                isOdyssey = false;
            }

            double k;

            switch (planetClass)
            {
                case PlanetClass.MetalRichBody:
                    k = 21790;
                    if (terraformable)
                    {
                        k += 65631 * terraformingShare;
                    }
                    break;
                case PlanetClass.AmmoniaWorld:
                    k = 96932;
                    break;
                case PlanetClass.SudarskyClassIGasGiant:
                    k = 1656;
                    break;
                case PlanetClass.SudarskyClassIIGasGiant:
                    k = 9654;
                    break;
                case PlanetClass.HighMetalContentBody:
                    k = 9654;
                    if (terraformable)
                    {
                        k += 100677 * terraformingShare;
                    }
                    break;
                case PlanetClass.WaterWorld:
                    k = 64831;
                    if (terraformable)
                    {
                        k += 116295 * terraformingShare;
                    }
                    break;
                case PlanetClass.EarthlikeBody:
                    k = 64831 + 116295;
                    break;
                default:
                    k = 300;
                    if (terraformable)
                    {
                        k += 93328 * terraformingShare;
                    }
                    break;
            }

            const double q = 0.56591828;

            double mappingMultiplier = 1;

            if (isMapped)
            {
                if (isFirstDiscoverer && isFirstMapped)
                {
                    mappingMultiplier = 3.699622554;
                }
                else
                {
                    mappingMultiplier = isFirstMapped ? 8.0956 : 3.3333333333;
                }
            }

            double value = Math.Max((k + k * q * Math.Pow(mass, 0.2)) * mappingMultiplier, 500);

            if (isMapped)
            {
                if (isOdyssey)
                {
                    value += Math.Max(value * 0.3, 555);
                }

                if (withEfficientBonus)
                {
                    value *= 1.25;
                }
            }

            value *= isFirstDiscoverer ? 2.6 : 1;

            return (uint)Math.Round(value);
        }
        #endregion

        private static uint GetStarValue_v32_v33(double k, double stellarMass)
        {
            return (uint)(k + (stellarMass * k / 66.25));
        }
        #endregion

        #region Body Methods
        public static double DistanceBetweenLongLats(double latitude, double longitude, double targetLat, double targetLong, double radius)
        {
            /* https://www.movable-type.co.uk/scripts/latlong.html
             * const R = 6371e3; // metres
             * const φ1 = lat1 * Math.PI/180; // φ, λ in radians
             * const φ2 = lat2 * Math.PI/180;
             * const Δφ = (lat2-lat1) * Math.PI/180;
             * const Δλ = (lon2-lon1) * Math.PI/180;
             * const a = Math.sin(Δφ/2) * Math.sin(Δφ/2) +
             * Math.cos(φ1) * Math.cos(φ2) *
             * Math.sin(Δλ/2) * Math.sin(Δλ/2);
             * const c = 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1-a));
             * const d = R * c; // in metres
             */

            double lat1 = Radians(latitude);
            double lat2 = Radians(targetLat);
            double deltaLong = Radians(targetLong - longitude);
            double deltaLat = Radians(targetLat - latitude);

            double a = (Math.Sin(deltaLat / 2) * Math.Sin(deltaLat / 2)) + Math.Cos(lat1) * Math.Cos(lat2) * (Math.Sin(deltaLong / 2) * Math.Sin(deltaLong / 2));
            double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));

            return radius * c;
        }

        public static double CalculateHeading(double lat1, double lon1, double lat2, double lon2)
        {
            // Convert degrees to radians
            double lat1Rad = Radians(lat1);
            double lon1Rad = Radians(lon1);
            double lat2Rad = Radians(lat2);
            double lon2Rad = Radians(lon2);

            // Calculate the difference in longitude
            double dLon = lon2Rad - lon1Rad;

            // Calculate the x and y components of the bearing vector
            double x = Math.Cos(lat2Rad) * Math.Sin(dLon);
            double y = Math.Cos(lat1Rad) * Math.Sin(lat2Rad) - Math.Sin(lat1Rad) * Math.Cos(lat2Rad) * Math.Cos(dLon);

            // Use Atan2 to find the angle (bearing)
            double heading = ToDegrees(Math.Atan2(x, y));

            // Normalize the bearing to be between 0 and 360 degrees
            heading = NormaliseDegrees(heading);

            return heading;
        }
        // Helper to normalise degrees
        public static double NormaliseDegrees(double heading)
        {
            return (heading + 360) % 360;
        }
        // Helper function to convert radians to degrees
        public static double ToDegrees(double radians)
        {
            return radians * 180 / Math.PI;
        }
        private static double Radians(double value)
        {
            return value * (Math.PI / 180.0);
        }
        #endregion
    }
}
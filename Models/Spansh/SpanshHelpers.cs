using EliteJournalReader;

namespace ODEliteTracker.Models.Spansh
{
    internal static class SpanshHelpers
    {
        //https://spansh.co.uk/api/bodies/field_values/subtype
        private static readonly Dictionary<string, PlanetClass> spanshToPlanetClass = new(StringComparer.InvariantCultureIgnoreCase)
        {
            { "Ammonia world", PlanetClass.AmmoniaWorld },
            { "Class I gas giant", PlanetClass.SudarskyClassIGasGiant },
            { "Class II gas giant", PlanetClass.SudarskyClassIIGasGiant },
            { "Class III gas giant", PlanetClass.SudarskyClassIIIGasGiant },
            { "Class IV gas giant", PlanetClass.SudarskyClassIVGasGiant },
            { "Class V gas giant", PlanetClass.SudarskyClassVGasGiant },
            { "Earth-like world", PlanetClass.EarthlikeBody },
            { "Gas giant with ammonia-based life", PlanetClass.GasGiantWithAmmoniaBasedLife },
            { "Gas giant with water-based life", PlanetClass.GasGiantWithWaterBasedLife },
            { "Helium gas giant", PlanetClass.HeliumGasGiant },
            { "Helium-rich gas giant", PlanetClass.HeliumRichGasGiant },
            { "High metal content world", PlanetClass.HighMetalContentBody },
            { "Metal-rich body", PlanetClass.MetalRichBody },
            { "Icy body", PlanetClass.IcyBody },
            { "Rocky Ice world", PlanetClass.RockyIceBody },
            { "Rocky body", PlanetClass.RockyBody },
            { "Water giant", PlanetClass.WaterGiant },
            { "Water world", PlanetClass.WaterWorld },
        };

        internal static PlanetClass SpanshToPlanetClass(string spanshPlanetType)
        {
            if (spanshToPlanetClass.TryGetValue(spanshPlanetType, out var planetClass))
            {
                return planetClass;
            }

            return PlanetClass.Unknown;
        }

        internal static TerraformState SpanshToTerraformState(string? state)
        {
            return state?.ToLowerInvariant() switch
            {
                "terraformable" or "candidate for terraforming" => TerraformState.Terraformable,
                "terraforming" or "being terraformed" => TerraformState.Terraforming,
                "terraformed" => TerraformState.Terraformed,
                _ => TerraformState.Unknown,
            };
        }

        //Spansh has "Major Water Geysers" where the journal has "major water geysers volcanism"
        internal static Volcanism SpanshToVolcanism(string? volcanism)
        {
            if (string.IsNullOrEmpty(volcanism))
                return Volcanism.None;

            return Enum.TryParse<Volcanism>($"{volcanism.Replace(' ', '_')}_volcanism", true, out var result) ? result : Volcanism.None;
        }

        internal static string SpanshToRingClass(string ringType)
        {
            return ringType switch
            {
                "Icy" => "eRingClass_Icy",
                "Metallic" => "eRingClass_Metalic",
                "Metal Rich" => "eRingClass_MetalRich",
                "Rocky" => "eRingClass_Rocky",
                _ => ringType,
            };
        }

        private static readonly Dictionary<string, StarType> spanshToStarType = new(StringComparer.OrdinalIgnoreCase)
        {
            { "O (Blue-White) Star", StarType.O },
            { "B (Blue-White) Star", StarType.B },
            { "A (Blue-White) Star", StarType.A },
            { "F (White) Star", StarType.F },
            { "G (White-Yellow) Star", StarType.G },
            { "K (Yellow-Orange) Star", StarType.K },
            { "M (Red dwarf) Star", StarType.M },

            { "L (Brown dwarf) Star", StarType.L },
            { "T (Brown dwarf) Star", StarType.T },
            { "Y (Brown dwarf) Star", StarType.Y },
            { "Herbig Ae Be Star", StarType.AeBe },
            { "Herbig Ae/Be Star", StarType.AeBe },
            { "T Tauri Star", StarType.TTS },

            { "Wolf-Rayet Star", StarType.W },
            { "Wolf-Rayet N Star", StarType.WN },
            { "Wolf-Rayet NC Star", StarType.WNC },
            { "Wolf-Rayet C Star", StarType.WC },
            { "Wolf-Rayet O Star", StarType.WO },

            { "CS Star", StarType.CS },
            { "CH Star", StarType.CH },
            { "CHd Star", StarType.CHd },
            { "C Star", StarType.C },
            { "CN Star", StarType.CN },
            { "CJ Star", StarType.CJ },
            // missing CHd

            { "MS-type Star", StarType.MS },
            { "S-type Star", StarType.S },

            { "White Dwarf (D) Star", StarType.D },
            { "White Dwarf (DA) Star", StarType.DA },
            { "White Dwarf (DAB) Star", StarType.DAB },
            { "White Dwarf (DAO) Star", StarType.DAO },
            { "White Dwarf (DO) Star", StarType.DO },
            { "White Dwarf (DOV) Star", StarType.DOV },
            { "White Dwarf (DX) Star", StarType.DX },
            { "White Dwarf (DAZ) Star", StarType.DAZ },
            { "White Dwarf (DAV) Star", StarType.DAV },
            { "White Dwarf (DB) Star", StarType.DB },
            { "White Dwarf (DBZ) Star", StarType.DBZ },
            { "White Dwarf (DBV) Star", StarType.DBV },
            // missing DO,DOV
            { "White Dwarf (DQ) Star", StarType.DQ },
            { "White Dwarf (DC) Star", StarType.DC },
            { "White Dwarf (DCV) Star", StarType.DCV },
            // missing DX
            { "Neutron Star", StarType.N },
            { "Black Hole", StarType.H },
            { "A (Blue-White super giant) Star", StarType.A_BlueWhiteSuperGiant },
            { "F (White super giant) Star", StarType.F_WhiteSuperGiant },
            { "M (Red super giant) Star", StarType.M_RedSuperGiant },
            { "M (Red giant) Star", StarType.M_RedGiant},
            { "K (Yellow-Orange giant) Star", StarType.K_OrangeGiant },
            { "Supermassive Black Hole", StarType.SupermassiveBlackHole },
            { "B (Blue-White super giant) Star", StarType.B_BlueWhiteSuperGiant },
            { "G (White-Yellow super giant) Star", StarType.G_WhiteSuperGiant },
            { "Exotic", StarType.X },
            { "Rogue Planet", StarType.RoguePlanet },
            { "Nebula", StarType.Nebula },
            { "Stellar Remnant Nebula", StarType.StellarRemnantNebula },
        };

        internal static StarType SpanshToStarType(string spanshStarType)
        {
            if (spanshToStarType.TryGetValue(spanshStarType, out var starType))
            {
                return starType;
            }

            return StarType.Unknown;
        }

        //https://spansh.co.uk/api/bodies/field_values/atmosphere
        private static readonly Dictionary<string, AtmosphereClass> spanshToAmosphereClass = new(StringComparer.InvariantCultureIgnoreCase)
        {
            { "Ammonia", AtmosphereClass.Ammonia },
            { "Ammonia and Oxygen", AtmosphereClass.AmmoniaOxygen },
            { "Ammonia-rich", AtmosphereClass.AmmoniaRich },
            { "Argon", AtmosphereClass.Argon },
            { "Argon-rich", AtmosphereClass.ArgonRich },
            { "Carbon dioxide", AtmosphereClass.CarbonDioxide },
            { "Carbon dioxide-rich", AtmosphereClass.CarbonDioxideRich },
            { "Helium", AtmosphereClass.Helium },
            { "Hot Argon", AtmosphereClass.Argon },
            { "Hot Argon-rich", AtmosphereClass.ArgonRich },
            { "Hot Carbon dioxide", AtmosphereClass.CarbonDioxide },
            { "Hot Carbon dioxide-rich", AtmosphereClass.CarbonDioxideRich },
            { "Hot Metallic vapour", AtmosphereClass.MetallicVapour },
            { "Hot Silicate vapour", AtmosphereClass.SilicateVapour },
            { "Hot Sulphur dioxide", AtmosphereClass.SulphurDioxide },
            { "Hot Water", AtmosphereClass.Water },
            { "Hot Water-rich", AtmosphereClass.WaterRich },
            { "Hot thick Ammonia", AtmosphereClass.Ammonia },
            { "Hot thick Ammonia-rich", AtmosphereClass.AmmoniaRich },
            { "Hot thick Argon", AtmosphereClass.Argon },
            { "Hot thick Argon-rich", AtmosphereClass.ArgonRich },
            { "Hot thick Carbon dioxide", AtmosphereClass.CarbonDioxide },
            { "Hot thick Carbon dioxide-rich", AtmosphereClass.CarbonDioxideRich },
            { "Hot thick Metallic vapour", AtmosphereClass.MetallicVapour },
            { "Hot thick Methane", AtmosphereClass.Methane },
            { "Hot thick Methane-rich", AtmosphereClass.MethaneRich },
            { "Hot thick Nitrogen", AtmosphereClass.Nitrogen },
            { "Hot thick Silicate vapour", AtmosphereClass.SilicateVapour },
            { "Hot thick Sulphur dioxide", AtmosphereClass.SulphurDioxide },
            { "Hot thick Water", AtmosphereClass.Water },
            { "Hot thick Water-rich", AtmosphereClass.WaterRich },
            { "Hot thin Carbon dioxide", AtmosphereClass.CarbonDioxide },
            { "Hot thin Metallic vapour", AtmosphereClass.CarbonDioxideRich },
            { "Hot thin Silicate vapour", AtmosphereClass.SilicateVapour },
            { "Hot thin Sulphur dioxide", AtmosphereClass.SulphurDioxide },
            { "Methane", AtmosphereClass.Methane },
            { "Methane-rich", AtmosphereClass.MethaneRich },
            { "Neon-rich", AtmosphereClass.NeonRich },
            { "Nitrogen", AtmosphereClass.Nitrogen },
            { "No atmosphere", AtmosphereClass.None },
            { "Oxygen", AtmosphereClass.Oxygen },
            { "Suitable for water-based life", AtmosphereClass.Water },
            { "Sulphur dioxide", AtmosphereClass.SulphurDioxide },
            { "Thick Ammonia", AtmosphereClass.Ammonia },
            { "Thick Ammonia and Oxygen", AtmosphereClass.AmmoniaOxygen },
            { "Thick Ammonia-rich", AtmosphereClass.AmmoniaRich },
            { "Thick Argon", AtmosphereClass.Argon },
            { "Thick Argon-rich", AtmosphereClass.ArgonRich },
            { "Thick Carbon dioxide", AtmosphereClass.CarbonDioxide },
            { "Thick Carbon dioxide-rich", AtmosphereClass.CarbonDioxideRich },
            { "Thick Helium", AtmosphereClass.Helium },
            { "Thick Methane", AtmosphereClass.Methane },
            { "Thick Methane-rich", AtmosphereClass.MethaneRich },
            { "Thick Nitrogen", AtmosphereClass.Nitrogen },
            { "Thick No atmosphere", AtmosphereClass.None },
            { "Thick Suitable for water-based life", AtmosphereClass.Water },
            { "Thick Sulphur dioxide", AtmosphereClass.SulphurDioxide },
            { "Thick Water", AtmosphereClass.Water },
            { "Thick Water-rich", AtmosphereClass.WaterRich },
            { "Thin Ammonia", AtmosphereClass.Ammonia },
            { "Thin Ammonia and Oxygen", AtmosphereClass.AmmoniaOxygen },
            { "Thin Ammonia-rich", AtmosphereClass.AmmoniaRich },
            { "Thin Argon", AtmosphereClass.Argon },
            { "Thin Argon-rich", AtmosphereClass.ArgonRich },
            { "Thin Carbon dioxide", AtmosphereClass.CarbonDioxide },
            { "Thin Carbon dioxide-rich", AtmosphereClass.CarbonDioxideRich },
            { "Thin Helium", AtmosphereClass.Helium },
            { "Thin Methane", AtmosphereClass.Methane },
            { "Thin Methane-rich", AtmosphereClass.MethaneRich },
            { "Thin Neon", AtmosphereClass.Neon },
            { "Thin Neon-rich", AtmosphereClass.NeonRich },
            { "Thin Nitrogen", AtmosphereClass.Nitrogen },
            { "Thin Oxygen", AtmosphereClass.Oxygen },
            { "Thin Sulphur dioxide", AtmosphereClass.SulphurDioxide },
            { "Thin Water", AtmosphereClass.Water },
            { "Thin Water-rich", AtmosphereClass.WaterRich },
            { "Water", AtmosphereClass.Water },
            { "Water-rich", AtmosphereClass.WaterRich },
        };

        internal static AtmosphereClass SpanshToAmosphereClass(string spanshAtmos)
        {
            if (spanshToAmosphereClass.TryGetValue(spanshAtmos, out var value))
            {
                return value;
            }

            return AtmosphereClass.None;
        }

        private static readonly Dictionary<string, AtmosphereDescription> spanshToAmosphereDescrption = new(StringComparer.InvariantCultureIgnoreCase)
        {
            { "Ammonia", AtmosphereDescription.ammonia_atmosphere },
            { "Ammonia and Oxygen", AtmosphereDescription.ammonia_oxygen_atmosphere },
            { "Ammonia-rich", AtmosphereDescription.ammonia_rich_atmosphere },
            { "Argon", AtmosphereDescription.argon_atmosphere },
            { "Argon-rich", AtmosphereDescription.argon_rich_atmosphere },
            { "Carbon dioxide", AtmosphereDescription.carbon_dioxide_atmosphere },
            { "Carbon dioxide-rich", AtmosphereDescription.carbon_dioxide_rich_atmosphere },
            { "Helium", AtmosphereDescription.helium_atmosphere },
            { "Hot Argon", AtmosphereDescription.hot_argon_atmosphere },
            { "Hot Argon-rich", AtmosphereDescription.hot_argon_rich_atmosphere },
            { "Hot Carbon dioxide", AtmosphereDescription.hot_carbon_dioxide_atmosphere },
            { "Hot Carbon dioxide-rich", AtmosphereDescription.hot_carbon_dioxide_rich_atmosphere },
            { "Hot Metallic vapour", AtmosphereDescription.hot_metallic_vapour_atmosphere },
            { "Hot Silicate vapour", AtmosphereDescription.hot_silicate_vapour_atmosphere },
            { "Hot Sulphur dioxide", AtmosphereDescription.hot_sulfur_dioxide_atmosphere },
            { "Hot Water", AtmosphereDescription.hot_water_atmosphere },
            { "Hot Water-rich", AtmosphereDescription.hot_water_rich_atmosphere },
            { "Hot thick Ammonia", AtmosphereDescription.hot_thick_ammonia_atmosphere },
            { "Hot thick Ammonia-rich", AtmosphereDescription.hot_thick_argon_atmosphere },
            { "Hot thick Argon", AtmosphereDescription.hot_thick_argon_atmosphere },
            { "Hot thick Argon-rich", AtmosphereDescription.hot_thick_argon_rich_atmosphere },
            { "Hot thick Carbon dioxide", AtmosphereDescription.hot_thick_carbon_dioxide_atmosphere },
            { "Hot thick Carbon dioxide-rich", AtmosphereDescription.hot_thick_carbon_dioxide_rich_atmosphere },
            { "Hot thick Metallic vapour", AtmosphereDescription.hot_thick_metallic_vapour_atmosphere },
            { "Hot thick Methane", AtmosphereDescription.hot_thick_methane_atmosphere },
            { "Hot thick Methane-rich", AtmosphereDescription.hot_thick_methane_rich_atmosphere },
            { "Hot thick Nitrogen", AtmosphereDescription.hot_thick_nitrogen_atmosphere },
            { "Hot thick Silicate vapour", AtmosphereDescription.hot_thick_silicate_vapour_atmosphere },
            { "Hot thick Sulphur dioxide", AtmosphereDescription.hot_thick_sulfur_dioxide_atmosphere },
            { "Hot thick Water", AtmosphereDescription.hot_thick_water_atmosphere },
            { "Hot thick Water-rich", AtmosphereDescription.hot_thick_water_rich_atmosphere },
            { "Hot thin Carbon dioxide", AtmosphereDescription.hot_thin_carbon_dioxide_atmosphere },
            { "Hot thin Metallic vapour", AtmosphereDescription.hot_thin_metallic_vapour_atmosphere },
            { "Hot thin Silicate vapour", AtmosphereDescription.hot_thin_silicate_vapour_atmosphere },
            { "Hot thin Sulphur dioxide", AtmosphereDescription.hot_thin_sulfur_dioxide_atmosphere },
            { "Methane", AtmosphereDescription.methane_atmosphere },
            { "Methane-rich", AtmosphereDescription.methane_rich_atmosphere },
            { "Neon-rich", AtmosphereDescription.neon_rich_atmosphere },
            { "Nitrogen", AtmosphereDescription.nitrogen_atmosphere },
            { "No atmosphere", AtmosphereDescription.None },
            { "Oxygen", AtmosphereDescription.oxygen_atmosphere },
            { "Suitable for water-based life", AtmosphereDescription.water_atmosphere },
            { "Sulphur dioxide", AtmosphereDescription.sulphur_dioxide_atmosphere },
            { "Thick Ammonia", AtmosphereDescription.thick_ammonia_atmosphere },
            { "Thick Ammonia and Oxygen", AtmosphereDescription.thick_ammonia_oxygen_atmosphere },
            { "Thick Ammonia-rich", AtmosphereDescription.thick_ammonia_rich_atmosphere },
            { "Thick Argon", AtmosphereDescription.thick_argon_atmosphere },
            { "Thick Argon-rich", AtmosphereDescription.thick_argon_rich_atmosphere },
            { "Thick Carbon dioxide", AtmosphereDescription.thick_carbon_dioxide_atmosphere },
            { "Thick Carbon dioxide-rich", AtmosphereDescription.thick_carbon_dioxide_rich_atmosphere },
            { "Thick Helium", AtmosphereDescription.thick_helium_atmosphere },
            { "Thick Methane", AtmosphereDescription.thick_methane_atmosphere },
            { "Thick Methane-rich", AtmosphereDescription.thick_methane_rich_atmosphere },
            { "Thick Nitrogen", AtmosphereDescription.thick_nitrogen_atmosphere },
            { "Thick No atmosphere", AtmosphereDescription.None },
            { "Thick Suitable for water-based life", AtmosphereDescription.thick_water_atmosphere },
            { "Thick Sulphur dioxide", AtmosphereDescription.thick_sulfur_dioxide_atmosphere },
            { "Thick Water", AtmosphereDescription.thick_water_atmosphere },
            { "Thick Water-rich", AtmosphereDescription.thick_water_rich_atmosphere },
            { "Thin Ammonia", AtmosphereDescription.thin_ammonia_atmosphere },
            { "Thin Ammonia and Oxygen", AtmosphereDescription.thin_ammonia_oxygen_atmosphere },
            { "Thin Ammonia-rich", AtmosphereDescription.thin_ammonia_rich_atmosphere },
            { "Thin Argon", AtmosphereDescription.thin_argon_atmosphere },
            { "Thin Argon-rich", AtmosphereDescription.thin_argon_rich_atmosphere },
            { "Thin Carbon dioxide", AtmosphereDescription.thin_carbon_dioxide_atmosphere },
            { "Thin Carbon dioxide-rich", AtmosphereDescription.thin_carbon_dioxide_rich_atmosphere },
            { "Thin Helium", AtmosphereDescription.thin_helium_atmosphere },
            { "Thin Methane", AtmosphereDescription.thin_methane_atmosphere },
            { "Thin Methane-rich", AtmosphereDescription.thin_methane_rich_atmosphere },
            { "Thin Neon", AtmosphereDescription.thin_neon_atmosphere },
            { "Thin Neon-rich", AtmosphereDescription.thin_neon_rich_atmosphere },
            { "Thin Nitrogen", AtmosphereDescription.thin_nitrogen_atmosphere },
            { "Thin Oxygen", AtmosphereDescription.thin_oxygen_atmosphere },
            { "Thin Sulphur dioxide", AtmosphereDescription.thin_sulfur_dioxide_atmosphere },
            { "Thin Water", AtmosphereDescription.thin_water_atmosphere },
            { "Thin Water-rich", AtmosphereDescription.thin_water_rich_atmosphere },
            { "Water", AtmosphereDescription.water_atmosphere },
            { "Water-rich", AtmosphereDescription.water_rich_atmosphere },
        };

        internal static AtmosphereDescription SpanshToAmosphereDesc(string spanshAtmos)
        {
            if (spanshToAmosphereDescrption.TryGetValue(spanshAtmos, out var value))
            {
                return value;
            }

            return AtmosphereDescription.None;
        }
    }
}
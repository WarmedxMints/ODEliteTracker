using ODEliteTracker.ViewModels.ModelViews.Colonisation;

namespace ODEliteTracker.Models.Colonisation.Builds
{
    public sealed class Agriculture_Small : BuildStats
    {
        public Agriculture_Small() : base(ColonisationBuild.SettlementAgriSmall, new()
        {
            { "$copper_name;", 21 },
            { "$aluminium_name;", 559 },
            { "$fruitandvegetables_name;", 63 },
            { "$grain_name;", 77 },
            { "$foodcartridges_name;", 42 },
            { "$polymers_name;", 91 },
            { "$pesticides_name;", 126 },
            { "$cropharvesters_name;", 210 },
            { "$computercomponents_name;", 14 },
            { "$terrainenrichmentsystems_name;", 70 },
            { "$biowaste_name;", 280 },
            { "$ceramiccomposites_name;", 28 },
            { "$surfacestabilisers_name;", 56 },
            { "$buildingfabricators_name;", 42 },
            { "$structuralregulators_name;", 56 },
            { "$evacuationshelter_name;", 14 },
            { "$liquidoxygen_name;", 224 },
            { "$emergencypowercells_name;", 84 },
            { "$survivalequipment_name;", 14 },
            { "$steel_name;", 768 }
        })
        { }
    }
    public sealed class Agriculture_Medium : BuildStats
    {
        public Agriculture_Medium() : base(ColonisationBuild.SettlementAgriMedium, new()
        {
            { "$copper_name;", 42 * 2},
            { "$aluminium_name;", 1118 * 2},
            { "$fruitandvegetables_name;", 126 * 2},
            { "$grain_name;", 154 * 2},
            { "$foodcartridges_name;", 84 * 2},
            { "$polymers_name;", 182 * 2},
            { "$pesticides_name;", 252 * 2},
            { "$cropharvesters_name;", 420 * 2},
            { "$computercomponents_name;", 28 * 2},
            { "$terrainenrichmentsystems_name;", 140 * 2},
            { "$biowaste_name;", 560 * 2},
            { "$ceramiccomposites_name;", 56 * 2},
            { "$surfacestabilisers_name;", 112 * 2},
            { "$buildingfabricators_name;", 84 * 2},
            { "$structuralregulators_name;", 112 * 2},
            { "$evacuationshelter_name;", 28 * 2},
            { "$liquidoxygen_name;", 448 * 2},
            { "$emergencypowercells_name;", 168 * 2},
            { "$survivalequipment_name;", 28 * 2},
            { "$steel_name;", 1536 * 2}
        })
        { }
    }

    public sealed class Agriculture_Large : BuildStats
    {
        public Agriculture_Large() : base(ColonisationBuild.SettlementAgriLarge, new()
        {
            { "$copper_name;", 63 * 3},
            { "$aluminium_name;", 1677 * 3},
            { "$fruitandvegetables_name;", 189 * 3},
            { "$grain_name;", 231 * 3},
            { "$foodcartridges_name;", 126 * 3},
            { "$polymers_name;", 273 * 3},
            { "$pesticides_name;", 378 * 3},
            { "$cropharvesters_name;", 630 * 3},
            { "$computercomponents_name;", 42 * 3},
            { "$terrainenrichmentsystems_name;", 210 * 3},
            { "$biowaste_name;", 840 * 3},
            { "$ceramiccomposites_name;", 84 * 3},
            { "$surfacestabilisers_name;", 168 * 3},
            { "$buildingfabricators_name;", 126 * 3},
            { "$structuralregulators_name;", 168 * 3},
            { "$evacuationshelter_name;", 42 * 3},
            { "$liquidoxygen_name;", 672 * 3},
            { "$emergencypowercells_name;", 252 * 3},
            { "$survivalequipment_name;", 42 * 3},
            { "$steel_name;", 2304 * 3}
        })
        { }
    }

    public sealed class Extraction_Small : BuildStats
    {
        public Extraction_Small() : base(ColonisationBuild.SettlementExtractionSmall, new()
        {
            { "$copper_name;", 30 },
            { "$aluminium_name;", 632 },
            { "$fruitandvegetables_name;", 30 },
            { "$foodcartridges_name;", 45 },
            { "$polymers_name;", 118 },
            { "$computercomponents_name;", 30 },
            { "$hazardousenvironmentsuits_name;", 15 },
            { "$robotics_name;", 59 },
            { "$bioreducinglichen_name;", 162 },
            { "$ceramiccomposites_name;", 59 },
            { "$surfacestabilisers_name;", 89 },
            { "$geologicalequipment_name;", 52 },
            { "$buildingfabricators_name;", 59 },
            { "$mutomimager_name;", 45 },
            { "$structuralregulators_name;", 74 },
            { "$evacuationshelter_name;", 30 },
            { "$liquidoxygen_name;", 177 },
            { "$emergencypowercells_name;", 96 },
            { "$survivalequipment_name;", 15 },
            { "$steel_name;", 1028 }
        })
        { }
    }
    public sealed class Extraction_Medium : BuildStats
    {
        public Extraction_Medium() : base(ColonisationBuild.SettlementExtractionMedium, new()
        {
            { "$copper_name;", 60 * 2},
            { "$aluminium_name;", 1264 * 2},
            { "$fruitandvegetables_name;", 60 * 2},
            { "$foodcartridges_name;", 90 * 2},
            { "$polymers_name;", 236 * 2},
            { "$computercomponents_name;", 60 * 2},
            { "$hazardousenvironmentsuits_name;", 30 * 2},
            { "$robotics_name;", 118 * 2},
            { "$bioreducinglichen_name;", 324 * 2},
            { "$ceramiccomposites_name;", 118 * 2},
            { "$surfacestabilisers_name;", 178 * 2},
            { "$geologicalequipment_name;", 104 * 2},
            { "$buildingfabricators_name;", 118 * 2},
            { "$mutomimager_name;", 90 * 2},
            { "$structuralregulators_name;", 148 * 2},
            { "$evacuationshelter_name;", 60 * 2},
            { "$liquidoxygen_name;", 354 * 2},
            { "$emergencypowercells_name;", 192 * 2},
            { "$survivalequipment_name;", 30 * 2},
            { "$steel_name;", 2056 * 2}
        })
        { }
    }
    public sealed class Extraction_Large : BuildStats
    {
        public Extraction_Large() : base(ColonisationBuild.SettlementExtractionLarge, new()
        {
            { "$copper_name;", 90 * 3},
            { "$aluminium_name;", 1896 * 3},
            { "$fruitandvegetables_name;", 90 * 3},
            { "$foodcartridges_name;", 135 * 3},
            { "$polymers_name;", 354 * 3},
            { "$computercomponents_name;", 90 * 3},
            { "$hazardousenvironmentsuits_name;", 45 * 3},
            { "$robotics_name;", 177 * 3},
            { "$bioreducinglichen_name;", 486 * 3},
            { "$ceramiccomposites_name;", 177 * 3},
            { "$surfacestabilisers_name;", 267 * 3},
            { "$geologicalequipment_name;", 156 * 3},
            { "$buildingfabricators_name;", 177 * 3},
            { "$mutomimager_name;", 135 * 3},
            { "$structuralregulators_name;", 222 * 3},
            { "$evacuationshelter_name;", 90 * 3},
            { "$liquidoxygen_name;", 531 * 3},
            { "$emergencypowercells_name;", 288 * 3},
            { "$survivalequipment_name;", 45 * 3},
            { "$steel_name;", 3084 * 3}
        })
        { }
    }

    public sealed class Industrial_Small : BuildStats
    {
        public Industrial_Small() : base(ColonisationBuild.SettlementIndustrialSmall, new()
        {
            { "$copper_name;", 28 },
            { "$aluminium_name;", 585 },
            { "$fruitandvegetables_name;", 28 },
            { "$foodcartridges_name;", 41 },
            { "$polymers_name;", 109 },
            { "$semiconductors_name;", 14 },
            { "$superconductors_name;", 14 },
            { "$heliostaticfurnaces_name;", 82 },
            { "$mineralextractors_name;", 164 },
            { "$computercomponents_name;", 28 },
            { "$hazardousenvironmentsuits_name;", 14 },
            { "$robotics_name;", 55 },
            { "$advancedcatalysers_name;", 41 },
            { "$resonatingseparators_name;", 14 },
            { "$ceramiccomposites_name;", 55 },
            { "$surfacestabilisers_name;", 68 },
            { "$thermalcoolingunits_name;", 14 },
            { "$buildingfabricators_name;", 55 },
            { "$structuralregulators_name;", 68 },
            { "$evacuationshelter_name;", 21 },
            { "$liquidoxygen_name;", 272 },
            { "$emergencypowercells_name;", 28 },
            { "$microcontrollers_name;", 14 },
            { "$survivalequipment_name;", 14 },
            { "$steel_name;", 1019 }
        })
        { }
    }
    public sealed class Industrial_Medium : BuildStats
    {
        public Industrial_Medium() : base(ColonisationBuild.SettlementIndustrialMedium, new()
        {
            { "$copper_name;", 56 * 2},
            { "$aluminium_name;", 1170 * 2},
            { "$fruitandvegetables_name;", 56 * 2},
            { "$foodcartridges_name;", 82 * 2},
            { "$polymers_name;", 218 * 2},
            { "$semiconductors_name;", 28 * 2},
            { "$superconductors_name;", 28 * 2},
            { "$heliostaticfurnaces_name;", 164 * 2},
            { "$mineralextractors_name;", 328 * 2},
            { "$computercomponents_name;", 56 * 2},
            { "$hazardousenvironmentsuits_name;", 28 * 2},
            { "$robotics_name;", 110 * 2},
            { "$advancedcatalysers_name;", 82 * 2},
            { "$resonatingseparators_name;", 28 * 2},
            { "$ceramiccomposites_name;", 110 * 2},
            { "$surfacestabilisers_name;", 136 * 2},
            { "$thermalcoolingunits_name;", 28 * 2},
            { "$buildingfabricators_name;", 110 * 2},
            { "$structuralregulators_name;", 136 * 2},
            { "$evacuationshelter_name;", 42 * 2},
            { "$liquidoxygen_name;", 544 * 2},
            { "$emergencypowercells_name;", 56 * 2},
            { "$microcontrollers_name;", 28 * 2},
            { "$survivalequipment_name;", 28 * 2},
            { "$steel_name;", 2038 * 2}
        })
        { }
    }
    public sealed class Industrial_Large : BuildStats
    {
        public Industrial_Large() : base(ColonisationBuild.SettlementIndustrialLarge, new()
        {
            { "$copper_name;", 84 * 3},
            { "$aluminium_name;", 1755 * 3},
            { "$fruitandvegetables_name;", 84 * 3},
            { "$foodcartridges_name;", 123 * 3},
            { "$polymers_name;", 327 * 3},
            { "$semiconductors_name;", 42 * 3},
            { "$superconductors_name;", 42 * 3},
            { "$heliostaticfurnaces_name;", 246 * 3},
            { "$mineralextractors_name;", 492 * 3},
            { "$computercomponents_name;", 84 * 3},
            { "$hazardousenvironmentsuits_name;", 42 * 3},
            { "$robotics_name;", 165 * 3},
            { "$advancedcatalysers_name;", 123 * 3},
            { "$resonatingseparators_name;", 42 * 3},
            { "$ceramiccomposites_name;", 165 * 3},
            { "$surfacestabilisers_name;", 204 * 3},
            { "$thermalcoolingunits_name;", 42 * 3},
            { "$buildingfabricators_name;", 165 * 3},
            { "$structuralregulators_name;", 204 * 3},
            { "$evacuationshelter_name;", 63 * 3},
            { "$liquidoxygen_name;", 816 * 3},
            { "$emergencypowercells_name;", 84 * 3},
            { "$microcontrollers_name;", 42 * 3},
            { "$survivalequipment_name;", 42 * 3},
            { "$steel_name;", 3057 * 3}
        })
        { }
    }

    public sealed class Military_Small : BuildStats
    {
        public Military_Small() : base(ColonisationBuild.SettlementMiltarySmall, new()
        {
            { "$copper_name;", 30 },
            { "$aluminium_name;", 593 },
            { "$fruitandvegetables_name;", 24 },
            { "$foodcartridges_name;", 36 },
            { "$polymers_name;", 119 },
            { "$basicmedicines_name;", 36 },
            { "$computercomponents_name;", 42 },
            { "$battleweapons_name;", 24 },
            { "$reactivearmour_name;", 24 },
            { "$combatstabilisers_name;", 36 },
            { "$ceramiccomposites_name;", 60 },
            { "$surfacestabilisers_name;", 60 },
            { "$buildingfabricators_name;", 60 },
            { "$structuralregulators_name;", 101 },
            { "$evacuationshelter_name;", 36 },
            { "$liquidoxygen_name;", 172 },
            { "$cmmcomposite_name;", 356 },
            { "$emergencypowercells_name;", 24 },
            { "$microcontrollers_name;", 12 },
            { "$militarygradefabrics_name;", 24 },
            { "$survivalequipment_name;", 24 },
            { "$steel_name;", 949 }
        })
        { }
    }
    public sealed class Military_Medium : BuildStats
    {
        public Military_Medium() : base(ColonisationBuild.SettlementMiltaryMedium, new()
        {
            { "$copper_name;", 60 * 2},
            { "$aluminium_name;", 1186 * 2},
            { "$fruitandvegetables_name;", 48 * 2},
            { "$foodcartridges_name;", 72 * 2},
            { "$polymers_name;", 238 * 2},
            { "$basicmedicines_name;", 72 * 2},
            { "$computercomponents_name;", 84 * 2},
            { "$battleweapons_name;", 48 * 2},
            { "$reactivearmour_name;", 48 * 2},
            { "$combatstabilisers_name;", 72 * 2},
            { "$ceramiccomposites_name;", 120 * 2},
            { "$surfacestabilisers_name;", 120 * 2},
            { "$buildingfabricators_name;", 120 * 2},
            { "$structuralregulators_name;", 202 * 2},
            { "$evacuationshelter_name;", 72 * 2},
            { "$liquidoxygen_name;", 344 * 2},
            { "$cmmcomposite_name;", 712 * 2},
            { "$emergencypowercells_name;", 48 * 2},
            { "$microcontrollers_name;", 24 * 2},
            { "$militarygradefabrics_name;", 48 * 2},
            { "$survivalequipment_name;", 48 * 2},
            { "$steel_name;", 1898 * 2}
        })
        { }
    }
    public sealed class Military_Large : BuildStats
    {
        public Military_Large() : base(ColonisationBuild.SettlementMiltaryLarge, new()
        {
            { "$copper_name;", 90 * 3},
            { "$aluminium_name;", 1779 * 3},
            { "$fruitandvegetables_name;", 72 * 3},
            { "$foodcartridges_name;", 108 * 3},
            { "$polymers_name;", 357 * 3},
            { "$basicmedicines_name;", 108 * 3},
            { "$computercomponents_name;", 126 * 3},
            { "$battleweapons_name;", 72 * 3},
            { "$reactivearmour_name;", 72 * 3},
            { "$combatstabilisers_name;", 108 * 3},
            { "$ceramiccomposites_name;", 180 * 3},
            { "$surfacestabilisers_name;", 180 * 3},
            { "$buildingfabricators_name;", 180 * 3},
            { "$structuralregulators_name;", 303 * 3},
            { "$evacuationshelter_name;", 108 * 3},
            { "$liquidoxygen_name;", 516 * 3},
            { "$cmmcomposite_name;", 1068 * 3},
            { "$emergencypowercells_name;", 72 * 3},
            { "$microcontrollers_name;", 36 * 3},
            { "$militarygradefabrics_name;", 72 * 3},
            { "$survivalequipment_name;", 72 * 3},
            { "$steel_name;", 2847 * 3}
        })
        { }
    }
}
using ODEliteTracker.ViewModels.ModelViews.Colonisation;

namespace ODEliteTracker.Models.Colonisation.Builds
{
    public sealed class ExtractionHub : BuildStats
    {
        public ExtractionHub() : base(ColonisationBuild.HubExtraction, new()
        {
            { "$copper_name;", 84 },
            { "$aluminium_name;", 2352 },
            { "$fruitandvegetables_name;", 34 },
            { "$foodcartridges_name;", 51 },
            { "$polymers_name;", 672 },
            { "$powergenerators_name;", 26 },
            { "$computercomponents_name;", 38 },
            { "$hazardousenvironmentsuits_name;", 126 },
            { "$robotics_name;", 252 },
            { "$bioreducinglichen_name;", 714 },
            { "$ceramiccomposites_name;", 252 },
            { "$surfacestabilisers_name;", 756 },
            { "$geologicalequipment_name;", 210 },
            { "$buildingfabricators_name;", 210 },
            { "$mutomimager_name;", 160 },
            { "$structuralregulators_name;", 504 },
            { "$evacuationshelter_name;", 51 },
            { "$emergencypowercells_name;", 42 },
            { "$survivalequipment_name;", 26 },
            { "$steel_name;", 3359 }
        })
        { }
    }

    public sealed class CivilianHub : BuildStats
    {
        public CivilianHub() : base(ColonisationBuild.HubCivilian, new()
        {
            { "$copper_name;", 68 },
            { "$aluminium_name;", 2433 },
            { "$fruitandvegetables_name;", 42 },
            { "$foodcartridges_name;", 68 },
            { "$polymers_name;", 630 },
            { "$pesticides_name;", 378 },
            { "$agriculturalmedicines_name;", 235 },
            { "$powergenerators_name;", 26 },
            { "$cropharvesters_name;", 210 },
            { "$computercomponents_name;", 21 },
            { "$terrainenrichmentsystems_name;", 126 },
            { "$biowaste_name;", 630 },
            { "$ceramiccomposites_name;", 126 },
            { "$surfacestabilisers_name;", 588 },
            { "$buildingfabricators_name;", 84 },
            { "$structuralregulators_name;", 336 },
            { "$evacuationshelter_name;", 68 },
            { "$emergencypowercells_name;", 42 },
            { "$survivalequipment_name;", 38 },
            { "$steel_name;", 3775 }
        })
        { }
    }


    public sealed class ExplorationHub : BuildStats
    {
        public ExplorationHub() : base(ColonisationBuild.HubExploration, new()
        {
            { "$copper_name;", 178 },
            { "$aluminium_name;", 2483 },
            { "$fruitandvegetables_name;", 36 },
            { "$foodcartridges_name;", 54 },
            { "$polymers_name;", 666 },
            { "$powergenerators_name;", 32 },
            { "$computercomponents_name;", 49 },
            { "$hazardousenvironmentsuits_name;", 249 },
            { "$ceramiccomposites_name;", 134 },
            { "$surfacestabilisers_name;", 1419 },
            { "$geologicalequipment_name;", 621 },
            { "$buildingfabricators_name;", 89 },
            { "$structuralregulators_name;", 267 },
            { "$evacuationshelter_name;", 36 },
            { "$emergencypowercells_name;", 45 },
            { "$survivalequipment_name;", 18 },
            { "$steel_name;", 3547 }
        })
        { }
    }

    public sealed class OutpostHub : BuildStats
    {
        public OutpostHub() : base(ColonisationBuild.HubOutpost, new()
        {
            { "$copper_name;", 78 },
            { "$aluminium_name;", 2797 },
            { "$fruitandvegetables_name;", 87 },
            { "$foodcartridges_name;", 174 },
            { "$polymers_name;", 724 },
            { "$powergenerators_name;", 25 },
            { "$computercomponents_name;", 25 },
            { "$ceramiccomposites_name;", 145 },
            { "$surfacestabilisers_name;", 1061 },
            { "$buildingfabricators_name;", 290 },
            { "$structuralregulators_name;", 338 },
            { "$evacuationshelter_name;", 49 },
            { "$emergencypowercells_name;", 49 },
            { "$survivalequipment_name;", 29 },
            { "$steel_name;", 4051 }
        })
        { }
    }

    public sealed class ScientificHub : BuildStats
    {
        public ScientificHub() : base(ColonisationBuild.HubScientific, new()
        {
            { "$copper_name;", 112 },
            { "$aluminium_name;", 2581 },
            { "$fruitandvegetables_name;", 36 },
            { "$foodcartridges_name;", 54 },
            { "$polymers_name;", 712 },
            { "$semiconductors_name;", 72 },
            { "$superconductors_name;", 72 },
            { "$basicmedicines_name;", 72 },
            { "$powergenerators_name;", 36 },
            { "$computercomponents_name;", 67 },
            { "$hazardousenvironmentsuits_name;", 156 },
            { "$advancedcatalysers_name;", 170 },
            { "$ceramiccomposites_name;", 223 },
            { "$surfacestabilisers_name;", 534 },
            { "$geologicalequipment_name;", 401 },
            { "$buildingfabricators_name;", 178 },
            { "$mutomimager_name;", 107 },
            { "$structuralregulators_name;", 445 },
            { "$evacuationshelter_name;", 36 },
            { "$emergencypowercells_name;", 63 },
            { "$microcontrollers_name;", 49 },
            { "$medicaldiagnosticequipment_name;", 161 },
            { "$survivalequipment_name;", 27 },
            { "$steel_name;", 3560 }
        })
        { }

    }

    public sealed class MilitaryHub : BuildStats
    {
        public MilitaryHub() : base(ColonisationBuild.HubMilitary, new()
        {
            { "$copper_name;", 105 },
            { "$aluminium_name;", 2414 },
            { "$fruitandvegetables_name;", 42 },
            { "$foodcartridges_name;", 125 },
            { "$polymers_name;", 708 },
            { "$basicmedicines_name;", 109 },
            { "$powergenerators_name;", 38 },
            { "$computercomponents_name;", 75 },
            { "$battleweapons_name;", 42 },
            { "$reactivearmour_name;", 42 },
            { "$combatstabilisers_name;", 25 },
            { "$ceramiccomposites_name;", 375 },
            { "$surfacestabilisers_name;", 583 },
            { "$buildingfabricators_name;", 333 },
            { "$structuralregulators_name;", 542 },
            { "$evacuationshelter_name;", 75 },
            { "$cmmcomposite_name;", 333 },
            { "$emergencypowercells_name;", 63 },
            { "$microcontrollers_name;", 55 },
            { "$militarygradefabrics_name;", 42 },
            { "$survivalequipment_name;", 50 },
            { "$steel_name;", 3746 }
        })
        { }
    }

    public sealed class RefineryHub : BuildStats
    {
        public RefineryHub() : base(ColonisationBuild.HubRefinery, new()
        {
            { "$copper_name;", 93 },
            { "$aluminium_name;", 2697 },
            { "$fruitandvegetables_name;", 38 },
            { "$foodcartridges_name;", 56 },
            { "$polymers_name;", 744 },
            { "$powergenerators_name;", 28 },
            { "$computercomponents_name;", 42 },
            { "$hazardousenvironmentsuits_name;", 117 },
            { "$robotics_name;", 419 },
            { "$advancedcatalysers_name;", 112 },
            { "$resonatingseparators_name;", 84 },
            { "$ceramiccomposites_name;", 279 },
            { "$surfacestabilisers_name;", 558 },
            { "$thermalcoolingunits_name;", 103 },
            { "$buildingfabricators_name;", 233 },
            { "$structuralregulators_name;", 465 },
            { "$evacuationshelter_name;", 56 },
            { "$emergencypowercells_name;", 47 },
            { "$survivalequipment_name;", 28 },
            { "$steel_name;", 3720 }
        })
        { }
    }

    public sealed class HighTechHub : BuildStats
    {
        public HighTechHub() : base(ColonisationBuild.HubHighTech, new()
        {
            { "$copper_name;", 113 },
            { "$aluminium_name;", 2512 },
            { "$fruitandvegetables_name;", 36 },
            { "$foodcartridges_name;", 54 },
            { "$polymers_name;", 673 },
            { "$semiconductors_name;", 108 },
            { "$superconductors_name;", 108 },
            { "$powergenerators_name;", 27 },
            { "$computercomponents_name;", 68 },
            { "$robotics_name;", 449 },
            { "$ceramiccomposites_name;", 225 },
            { "$surfacestabilisers_name;", 539 },
            { "$thermalcoolingunits_name;", 211 },
            { "$buildingfabricators_name;", 135 },
            { "$structuralregulators_name;", 404 },
            { "$evacuationshelter_name;", 45 },
            { "$cmmcomposite_name;", 270 },
            { "$emergencypowercells_name;", 59 },
            { "$microcontrollers_name;", 90 },
            { "$survivalequipment_name;", 27 },
            { "$steel_name;", 3768 }
        })
        { }
    }

    public sealed class IndustrialHub : BuildStats
    {
        public IndustrialHub() : base(ColonisationBuild.HubIndustrial, new()
        {
            { "$copper_name;", 83 },
            { "$aluminium_name;", 2407 },
            { "$fruitandvegetables_name;", 34 },
            { "$foodcartridges_name;", 50 },
            { "$polymers_name;", 664 },
            { "$semiconductors_name;", 75 },
            { "$superconductors_name;", 75 },
            { "$powergenerators_name;", 25 },
            { "$heliostaticfurnaces_name;", 415 },
            { "$mineralextractors_name;", 415 },
            { "$computercomponents_name;", 38 },
            { "$hazardousenvironmentsuits_name;", 83 },
            { "$robotics_name;", 332 },
            { "$ceramiccomposites_name;", 249 },
            { "$surfacestabilisers_name;", 498 },
            { "$thermalcoolingunits_name;", 117 },
            { "$buildingfabricators_name;", 208 },
            { "$structuralregulators_name;", 498 },
            { "$evacuationshelter_name;", 50 },
            { "$cmmcomposite_name;", 166 },
            { "$emergencypowercells_name;", 42 },
            { "$microcontrollers_name;", 50 },
            { "$survivalequipment_name;", 25 },
            { "$steel_name;", 3320 }
        })
        { }
    }
}
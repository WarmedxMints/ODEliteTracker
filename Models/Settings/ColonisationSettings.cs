using Newtonsoft.Json;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODMVVM.Events;
using System.ComponentModel;
using System.Windows;

namespace ODEliteTracker.Models.Settings
{
    public enum ColonisationRouteClipboardBehavior
    {
        [Description("Do Nothing")]
        DoNothing,
        [Description("Copy Next If Not Built")]
        CopyIfNotBuilt,
        [Description("Copy Next System")]
        CopyNext,
        [Description("Copy Previous System")]
        CopyPrevious,
    }
    public enum ColonySorting
    {
        Name,
        MostBuilds,
        FewestBuilds,
    }
    /// <summary>A system the user wants to find again in the planner, which doesn't have to be theirs.</summary>
    public sealed class PlannerBookmark
    {
        public ulong Address { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
    }
    public sealed class ColonisationSettings
    {
        public ODEventHandler<CommoditySorting> CommoditySortingChanged = new();
        public ODEventHandler<CommoditySorting> ShoppingListSortingChanged = new();
        public ODEventHandler StraightLineStarPosChanged = new();
        public ODEventHandler StraightLineEndPosChanged = new();

        private CommoditySorting colonisationCommoditySorting = CommoditySorting.Category;
        public CommoditySorting ColonisationCommoditySorting
        {
            get => colonisationCommoditySorting;
            internal set
            {
                if (value != colonisationCommoditySorting)
                {
                    colonisationCommoditySorting = value;
                    CommoditySortingChanged?.Invoke(this, ColonisationCommoditySorting);
                }
            }
        }

        private CommoditySorting shoppingListSorting = CommoditySorting.Category;
        public CommoditySorting ShoppingListSorting
        {
            get => shoppingListSorting;
            internal set
            {
                if (value != shoppingListSorting)
                {
                    shoppingListSorting = value;
                    ShoppingListSortingChanged?.Invoke(this, ShoppingListSorting);
                }
            }
        }

        private CommoditySorting watchedMarketSorting = CommoditySorting.Category;
        private Position? lineStart;
        private Position? lineEnd;

        public CommoditySorting WatchedMarketSorting
        {
            get => watchedMarketSorting;
            internal set
            {
                if (value != watchedMarketSorting)
                {
                    watchedMarketSorting = value;
                }
            }

        }

        public BuildItemSorting BuildTotalSorting { get; set; } = BuildItemSorting.Category;
        public int SelectedDepotTab { get; set; }
        public GridSize ColonisationGridSize { get; set; } = new() { GridLengths = [new(1, GridUnitType.Star), new(15, GridUnitType.Pixel), new(292.5, GridUnitType.Pixel)] };
        public ColonisationBuild SelectedBuild { get; set; } = ColonisationBuild.OutpostP;

        #region Colony list
        public HashSet<ulong> FavouriteColonies { get; set; } = [];
        public bool FavouriteColoniesOnly { get; set; }
        public ColonySorting ColonySorting { get; set; } = ColonySorting.Name;
        /// <summary>Those with fewer builds aren't listed, unless they are favourites.</summary>
        public int ColonyMinBuilds { get; set; }
        public List<PlannerBookmark> PlannerBookmarks { get; set; } = [];
        #endregion

        #region Routeplanner Settings
        public Position? LineStart { get => lineStart; set { lineStart = value; StraightLineStarPosChanged?.Invoke(this, System.EventArgs.Empty); } }
        public Position? LineEnd { get => lineEnd; set { lineEnd = value; StraightLineEndPosChanged?.Invoke(this, System.EventArgs.Empty); } }
        public ulong SelectedPlannerAddress { get; set; }
        public bool CheckSpansh { get; set; }
        public bool AutoSelect { get; set; }
        public ColonisationRouteClipboardBehavior RouteClipboardBehavior { get; set; } = ColonisationRouteClipboardBehavior.DoNothing;
        public bool RouteCopyOnGalaxyMap { get; set; }
        [JsonIgnore]
        public AutoCopyMode RouteAutoCopyMode => RouteClipboardBehavior == ColonisationRouteClipboardBehavior.DoNothing ? AutoCopyMode.None
                                                 : RouteCopyOnGalaxyMap ? AutoCopyMode.GalaxyMap : AutoCopyMode.Arrive;
        public bool FilterBeforeLastCompletedHub { get; set; } = true;
        /// <summary>For the route finder.</summary>
        public bool CollectPlottedRoutes { get; set; } = true;
        /// <summary>Only begins from stations of one faction, so that it controls every colony on the way.</summary>
        public bool FactionBridge { get; set; }
        public string BridgeFaction { get; set; } = string.Empty;
        public bool UseUnfinishedColonies { get; set; }
        #endregion
    }
}
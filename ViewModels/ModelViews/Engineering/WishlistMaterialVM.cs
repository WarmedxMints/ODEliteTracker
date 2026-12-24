using ODEliteTracker.Controls;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;
using System.Windows.Media;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    public enum WishlistMaterialState
    {
        /// <summary>Some have to be found, even after trading.</summary>
        Short,
        /// <summary>Trading covers what is missing.</summary>
        Trade,
        Ready
    }

    /// <summary>A material the wishlist needs. Made again whenever anything changes.</summary>
    /// <param name="traders">The nearest traders for this type of material.</param>
    public sealed class WishlistMaterialVM(WishlistMaterial material, IReadOnlyList<string> traders)
    {
        public string Name => material.Material.EnglishName;
        public int Grade => material.Material.Grade;
        public Geometry? GradeIcon => AppIcons.GetMaterialGrade(Grade);
        public int Owned => material.Owned;
        public int Needed => material.Needed;

        public WishlistMaterialState State => material.StillShort > 0 ? WishlistMaterialState.Short
                                              : material.Short > 0 ? WishlistMaterialState.Trade
                                              : WishlistMaterialState.Ready;

        public string Status
        {
            get
            {
                if (State == WishlistMaterialState.Ready)
                    return string.Empty;

                var trade = material.Trades.Count switch
                {
                    0 => string.Empty,
                    1 => Loc.Format($"trade {material.Trades[0].Paid} {material.Trades[0].From.EnglishName}"),
                    _ => Loc.Format($"{material.Trades.Count} trades")
                };

                if (State == WishlistMaterialState.Trade)
                    return trade.Length == 0 ? Loc.Get("Covered by other trades") : $"{char.ToUpper(trade[0])}{trade[1..]}";

                return trade.Length == 0 ? Loc.Format($"Find {material.StillShort}") : Loc.Format($"Find {material.StillShort}, {trade}");
            }
        }

        private string Type => material.Material.Type switch
        {
            MaterialType.ThargoidManufactured or MaterialType.ThargoidEncoded => Loc.Get("Thargoid"),
            MaterialType.GuardianManufactured or MaterialType.GuardianEncoded => Loc.Get("Guardian"),
            _ => material.Material.Type.ToString()
        };

        //For the tooltip
        public string Details => Loc.Format($"{Type}, grade {Grade}");
        public string Storage => material.Material.MaxCount is { } max ? Loc.Format($"{Owned} of {max} in storage") : Loc.Format($"{Owned} in storage");
        public bool HasTrades => material.Trades.Count > 0;
        public IReadOnlyList<string> Trades => [.. material.Trades.Select(x => Loc.Format($"{x.Paid} {x.From.EnglishName} for {x.Received}"))];
        public bool HasTraders => traders.Count > 0;
        public IReadOnlyList<string> Traders => traders;
        public IReadOnlyList<string> Sources => MaterialSources.GetSources(material.Material.FDEVName);
        public IReadOnlyList<string> Uses => [.. material.Uses.Select(x => Loc.Format($"{x.Count} for {WishlistItemVM.GetDescription(x.Item)}"))];
    }
}

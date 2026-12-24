using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Controls;
using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    public enum FootMaterialState
    {
        /// <summary>Some have to be found.</summary>
        Short,
        /// <summary>What is on the commander's carrier covers the rest.</summary>
        Carrier,
        Ready
    }

    /// <summary>A material the foot wishlist needs. Made again whenever anything changes.</summary>
    public sealed class FootMaterialVM(FootWishlistMaterial material)
    {
        public string Name => material.Material.Name;
        public FootMaterialType MaterialType => material.Material.Type;
        public string Type => FootItemVM.GetTypeName(MaterialType);
        public ODIconKind Icon => FootItems.Get(material.Material.FDEVName) is { } item ? FootItemVM.GetIcon(item) : FootItemVM.GetIcon(MaterialType);

        public int Owned => material.InLocker;
        public int Needed => material.Needed;

        public FootMaterialState State => Owned >= Needed ? FootMaterialState.Ready
                                          : Owned + material.OnCarrier >= Needed ? FootMaterialState.Carrier
                                          : FootMaterialState.Short;

        public string Status => State switch
        {
            FootMaterialState.Ready => string.Empty,
            FootMaterialState.Carrier => Loc.Format($"Take {Needed - Owned} from your carrier"),
            _ when material.OnCarrier > 0 => Loc.Format($"Find {Needed - Owned - material.OnCarrier}, {material.OnCarrier} on your carrier"),
            _ => Loc.Format($"Find {Needed - Owned}")
        };

        public string Storage => Loc.Format($"{Owned} in your ship locker, {material.OnCarrier} on your carrier");
        public IReadOnlyList<string> Uses => [.. material.Uses.Select(x => Loc.Format($"{x.Count} for {FootWishlistItemVM.GetDescription(x.Item)}"))];
    }
}

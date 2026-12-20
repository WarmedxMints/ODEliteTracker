using ODEliteTracker.Controls;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Services;
using ODEliteTracker.ViewModels.ModelViews.Shared;
using ODMVVM.Commands;
using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Input;
using System.Windows.Media;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>A ship material and how much room there is for more.</summary>
    public sealed class ShipMaterialVM(ShipMaterial material) : ODObservableObject
    {
        public string FDEVName => material.FDEVName;
        public string Name => material.EnglishName;
        public int Grade => material.Grade;
        public Geometry? GradeIcon => AppIcons.GetMaterialGrade(Grade);
        public int Max => material.MaxCount ?? 0;
        public IReadOnlyList<string> Sources => MaterialSources.GetSources(material.FDEVName);

        public int Owned { get; private set; }
        public int Free => Math.Max(0, Max - Owned);
        public string Space => Free == 0 ? "Full" : $"{Free} free";
        /// <summary>By every wishlist.</summary>
        public int Needed { get; private set; }
        public bool IsNeeded => Needed > 0;
        public bool IsShort => Owned < Needed;
        public IReadOnlyList<string> Uses { get; private set; } = [];

        public void Update(int owned, IReadOnlyList<MaterialNeed> needs)
        {
            var uses = needs.Select(x => $"{x.Count} for {x.Wishlist}").ToList();

            if (owned == Owned && uses.SequenceEqual(Uses))
                return;

            Owned = owned;
            Needed = needs.Sum(x => x.Count);
            Uses = uses;
            //Everything that can change does so together
            OnPropertyChanged(string.Empty);
        }
    }

    public sealed record ShipMaterialGroupVM(string Name, IReadOnlyList<ShipMaterialVM> Materials);

    public sealed class ShipMaterialCardVM(string name, IReadOnlyList<ShipMaterialGroupVM> groups) : ODObservableObject
    {
        public string Name => name;
        public IReadOnlyList<ShipMaterialGroupVM> Groups => groups;
        public IEnumerable<ShipMaterialVM> Materials => groups.SelectMany(x => x.Materials);
        public string Summary { get; private set; } = string.Empty;

        public void UpdateSummary()
        {
            Summary = $"{Materials.Sum(x => x.Owned):N0} of {Materials.Sum(x => x.Max):N0}";
            OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>The nearest traders for a type of material.</summary>
    public sealed class ShipMaterialTradersVM(string name) : ODObservableObject
    {
        public string Name => name;
        public IReadOnlyList<MaterialTraderVM> Traders { get; private set; } = [];

        public void Update(IEnumerable<MaterialTraderVM> nearest)
        {
            var traders = nearest.ToList();

            if (traders.Select(GetKey).SequenceEqual(Traders.Select(GetKey)))
                return;

            Traders = traders;
            OnPropertyChanged(nameof(Traders));

            static (string, string, string) GetKey(MaterialTraderVM trader) => (trader.SystemName, trader.StationName, trader.Distance);
        }
    }

    /// <summary>The ship materials tab.</summary>
    public sealed class ShipMaterialsVM
    {
        private const int TraderCount = 3;

        private readonly ICommand copyCommand;

        public ShipMaterialsVM(Action<string> copy)
        {
            copyCommand = new ODRelayCommand<string>(x => copy(x));
            //Three columns that come out about the same height
            Columns = [[Create("Raw", MaterialType.Raw), Create("Guardian", MaterialType.GuardianManufactured, MaterialType.GuardianEncoded)],
                       [Create("Manufactured", MaterialType.Manufactured)],
                       [Create("Encoded", MaterialType.Encoded), Create("Thargoid", MaterialType.ThargoidManufactured, MaterialType.ThargoidEncoded)]];
        }

        public IReadOnlyList<IReadOnlyList<ShipMaterialCardVM>> Columns { get; }
        /// <summary>In the same order as the columns.</summary>
        public IReadOnlyList<ShipMaterialTradersVM> Traders { get; } = [new("Raw"), new("Manufactured"), new("Encoded")];

        private static ShipMaterialCardVM Create(string name, params MaterialType[] types) =>
            new(name, [.. EliteShipMaterialHelper.Materials.Where(x => types.Contains(x.Type))
                                                           .GroupBy(x => x.Category)
                                                           .OrderBy(x => x.Key)
                                                           .Select(x => new ShipMaterialGroupVM(GetCategoryName(x.Key),
                                                               [.. x.OrderBy(y => y.Grade).ThenBy(y => y.EnglishName, StringComparer.CurrentCulture).Select(y => new ShipMaterialVM(y))]))]);

        private static string GetCategoryName(MaterialCategory category) => category switch
        {
            >= MaterialCategory.Category1 and <= MaterialCategory.Category7 => $"Category {category - MaterialCategory.Category1 + 1}",
            MaterialCategory.MechanicalComponents => "Mechanical Components",
            MaterialCategory.EmissionData => "Emission Data",
            MaterialCategory.WakeScans => "Wake Scans",
            MaterialCategory.ShieldData => "Shield Data",
            MaterialCategory.EncryptionFiles => "Encryption Files",
            MaterialCategory.DataArchives => "Data Archives",
            MaterialCategory.EncodedFirmware => "Encoded Firmware",
            MaterialCategory.GuardianManufactured or MaterialCategory.ThargoidManufactured => "Manufactured",
            MaterialCategory.GuardianData or MaterialCategory.ThargoidData => "Encoded",
            _ => category.ToString()
        };

        public void UpdateMaterials(Func<string, int> getOwned, IReadOnlyDictionary<string, IReadOnlyList<MaterialNeed>> needed)
        {
            foreach (var card in Columns.SelectMany(x => x))
            {
                foreach (var material in card.Materials)
                    material.Update(getOwned(material.FDEVName), needed.GetValueOrDefault(material.FDEVName, []));

                card.UpdateSummary();
            }
        }

        public void UpdateTraders(IEnumerable<MaterialTrader> raw, IEnumerable<MaterialTrader> manufactured, IEnumerable<MaterialTrader> encoded, Position? position)
        {
            foreach (var (card, traders) in Traders.Zip([raw, manufactured, encoded]))
                card.Update(position == null ? [] : traders.Take(TraderCount).Select(x => new MaterialTraderVM(x, position, copyCommand)));
        }
    }
}

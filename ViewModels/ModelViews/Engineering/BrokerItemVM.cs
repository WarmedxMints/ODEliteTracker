using ODEliteTracker.Controls;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Services;
using ODMVVM.Commands;
using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Input;
using System.Windows.Media;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>How many of a commodity the commander can get to.</summary>
    public readonly record struct CommodityStock(int Ship, int Carrier)
    {
        public int Total => Ship + Carrier;
        public string Text => (Ship, Carrier) switch
        {
            (_, 0) => Loc.Format($"{Ship} in your ship"),
            (0, _) => Loc.Format($"{Carrier} on your carrier"),
            _ => Loc.Format($"{Ship} in your ship and {Carrier} on your carrier")
        };
    }

    /// <summary>Part of a broker's price.</summary>
    /// <param name="GradeIcon">Null for a commodity.</param>
    /// <param name="Sources">Where to find it.</param>
    public sealed record BrokerCostVM(string Name, Geometry? GradeIcon, int Owned, int Needed, string? Status, IReadOnlyList<string> Sources)
    {
        public bool IsReady => Owned >= Needed;
        public bool HasSources => Sources.Count > 0;

        public static BrokerCostVM Create(MaterialCost cost, Func<string, int> owned)
        {
            var material = EliteShipMaterialHelper.GetMaterial(cost.FDEVName);
            return new(material.EnglishName, AppIcons.GetMaterialGrade(material.Grade), owned(cost.FDEVName), cost.Count, null, MaterialSources.GetSources(cost.FDEVName));
        }

        public static BrokerCostVM Create(MaterialCost cost, Func<string, CommodityStock> owned)
        {
            var stock = owned(cost.FDEVName);
            return new(EliteCommodityHelpers.GetCommodityFromPartial(cost.FDEVName, cost.FDEVName).EnglishName, null, stock.Total, cost.Count,
                       stock.Carrier > 0 ? stock.Text : null, []);
        }
    }

    /// <param name="IsBest">It is the end of the shortest trip.</param>
    public sealed record BrokerPlaceVM(string Name, string Distance, bool IsBest, ICommand CopyCommand);

    /// <summary>Something technology brokers sell, and whether the commander has had it.</summary>
    public sealed class BrokerItemVM : ODObservableObject
    {
        private readonly Action<BrokerItem, bool> mark;
        private readonly Action<string> copy;
        private Position? position;

        public BrokerItemVM(BrokerItem item, Action<BrokerItem, bool> mark, Action<BrokerItem> add, Action<BrokerItem> showSites,
                            SpanshClient spansh, Action<string> copy)
        {
            Item = item;
            this.mark = mark;
            this.copy = copy;
            AddCommand = new ODRelayCommand(_ => add(item));
            ShowSitesCommand = new ODRelayCommand(_ => showSites(item));
            Sellers = new(item, spansh, copy);
            Sellers.BrokerChanged += ShowPlaces;
        }

        public BrokerItem Item { get; }
        public string Name => Item.Name;
        public bool IsPurchase => Item.IsPurchase;
        public bool IsUnlock => !Item.IsPurchase;
        /// <summary>The heading it is under.</summary>
        public string Section => Item.Section switch
        {
            BrokerSection.GuardianModules => Loc.Get("Guardian modules"),
            BrokerSection.GuardianWeapons => Loc.Get("Guardian weapons"),
            BrokerSection.GuardianFighters => Loc.Get("Guardian fighters"),
            BrokerSection.HumanTechnology => Loc.Get("Human technology"),
            _ => Loc.Get("Pre-engineered, paid for each time")
        };

        public string Kind => IsPurchase ? Loc.Get("A purchase. It comes already engineered, and you pay this for each one.")
            : Item.IsEverySize ? Loc.Get("An unlock. You pay this once, and can then buy every size at outfitting.")
            : Loc.Get("An unlock. You pay this once, and can then buy it at outfitting.");

        public string SoldAt => GetSoldAt(Item.SoldAt);

        /// <summary>Null if there is nothing to say.</summary>
        public string? Note => Item.SoldAt == BrokerTypes.Azimuth ? Loc.Get("Only sold at Prospect's Deep in Mbooni, which needs a permit from Azimuth Biotech.")
            : Item.SoldAt.HasFlag(BrokerTypes.Azimuth) ? Loc.Get("Prospect's Deep in Mbooni charges about a tenth less, but needs a permit from Azimuth Biotech.")
            : null;

        /// <summary>Whether its parts are from Guardian sites.</summary>
        public bool IsGuardian => Item.IsGuardian;

        public BrokerUnlock Unlock { get; private set; } = BrokerUnlock.None;
        public bool IsUnlocked => Unlock.IsUnlocked;
        /// <summary>Only what the commander marked can be changed back.</summary>
        public bool CanMark => IsUnlock && Unlock.Proof is BrokerProof.None or BrokerProof.Marked;

        public bool IsMarked
        {
            get => IsUnlocked;
            set
            {
                if (CanMark && value != IsUnlocked)
                    mark(Item, value);
            }
        }

        public int TimesBought { get; private set; }
        /// <summary>For the list.</summary>
        public string Status { get; private set; } = string.Empty;
        /// <summary>For the details.</summary>
        public string History { get; private set; } = string.Empty;
        /// <summary>Everything for one is in storage.</summary>
        public bool IsAffordable { get; private set; }

        public IReadOnlyList<BrokerCostVM> Costs { get; private set; } = [];
        public IReadOnlyList<BrokerPlaceVM> Places { get; private set; } = [];
        public bool HasPlaces => Places.Count > 0;

        public ICommand AddCommand { get; }
        public ICommand ShowSitesCommand { get; }

        /// <summary>Where to buy the commodities.</summary>
        public BrokerSellersVM Sellers { get; }

        /// <summary>Everything but the places, which are only for the one that is shown.</summary>
        public void Update(BrokerUnlock unlock, IReadOnlyList<BrokerDeal> deals, Func<string, int> material, Func<string, CommodityStock> commodity)
        {
            Unlock = unlock;
            Sellers.Update(commodity);
            TimesBought = IsPurchase ? deals.Count : 0;
            Costs = [.. Item.Materials.Select(x => BrokerCostVM.Create(x, material)), .. Item.Commodities.Select(x => BrokerCostVM.Create(x, commodity))];
            IsAffordable = Costs.All(x => x.IsReady);

            Status = IsPurchase ? TimesBought == 0 ? Loc.Get("Not bought") : Loc.Count(TimesBought, $"Bought {TimesBought} time", $"Bought {TimesBought} times")
                : IsUnlocked ? Loc.Get("Unlocked") : Loc.Get("Not recorded");

            History = IsPurchase ? TimesBought == 0 ? Loc.Get("Your journals have no purchases of this.") : Loc.Format($"Last bought on {deals[^1].Time.ToLocalTime():d}")
                : unlock.Proof switch
                {
                    BrokerProof.Recorded => Loc.Format($"Unlocked on {unlock.Time?.ToLocalTime():d}"),
                    BrokerProof.Owned => Loc.Get("You own one, or have bought one, so it must be unlocked."),
                    BrokerProof.Marked => Loc.Get("You marked this as unlocked."),
                    _ => Loc.Get("Your journals don't show this being unlocked. If it was before your oldest journal, tick the box.")
                };

            OnPropertyChanged(string.Empty);
        }

        public void UpdatePlaces(Position? position, string? system)
        {
            this.position = position;
            Sellers.SetPosition(position, system);
            ShowPlaces();
        }

        private void ShowPlaces()
        {
            var nearest = position == null ? [] : BrokerStations.GetNearest(Item.SoldAt, position.X, position.Y, position.Z, 5).ToList();

            //The end of the trip is often not one of the nearest
            if (position != null && Sellers.Broker is { } best && !nearest.Contains(best))
                nearest.Insert(0, best);

            Places = [.. nearest.Select(x => new BrokerPlaceVM(
                $"{x.System} / {x.Name}",
                $"{x.DistanceFrom(position!.X, position.Y, position.Z):N1} ly, {x.Arrival:N0} ls",
                x == Sellers.Broker,
                new ODRelayCommand(_ => copy(x.System))))];

            OnPropertyChanged(nameof(Places));
            OnPropertyChanged(nameof(HasPlaces));
        }

        public static string GetSoldAt(BrokerTypes types)
        {
            var names = new List<string>();

            if (types.HasFlag(BrokerTypes.Human))
                names.Add(Loc.Get("Human technology brokers"));
            if (types.HasFlag(BrokerTypes.Guardian))
                names.Add(Loc.Get("Guardian technology brokers"));
            if (types.HasFlag(BrokerTypes.Sirius))
                names.Add(Loc.Get("Sirius Corporation megaships"));
            if (types.HasFlag(BrokerTypes.Rescue))
                names.Add(Loc.Get("Rescue megaships"));
            if (types.HasFlag(BrokerTypes.Azimuth))
                names.Add("Prospect's Deep");

            return string.Join(", ", names);
        }
    }
}

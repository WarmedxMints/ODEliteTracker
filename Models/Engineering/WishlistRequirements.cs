using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>Why a material is needed, and how many for it.</summary>
    /// <param name="Item">Null if it is for something from a technology broker.</param>
    public sealed record WishlistUse(EngineeringWishlistItem? Item, int Count, BrokerItem? Broker = null);

    public sealed record WishlistMaterial(ShipMaterial Material, int Needed, int Owned, IReadOnlyList<WishlistUse> Uses,
                                          IReadOnlyList<MaterialTradeStep> Trades, int StillShort)
    {
        public int Short => Math.Max(0, Needed - Owned);
    }

    /// <param name="FDEVName">Without the $ and _name; of some events.</param>
    public sealed record WishlistCommodity(string FDEVName, int Needed, IReadOnlyList<WishlistUse> Uses);

    /// <summary>What a wishlist takes, compared with what the commander has.</summary>
    public sealed record WishlistRequirements(IReadOnlyList<WishlistMaterial> Materials, IReadOnlyList<WishlistCommodity> Commodities, int MercCoins)
    {
        /// <param name="progress">What the chosen ship already has, from <see cref="WishlistMatcher"/>.</param>
        /// <param name="brokers">What is left to get from technology brokers.</param>
        public static WishlistRequirements Create(EngineeringWishlist wishlist, Func<string, int> owned, Func<string, EngineerStanding?> getStanding,
                                                  IReadOnlyDictionary<EngineeringWishlistItem, IReadOnlyList<ModuleProgress>> progress, IReadOnlyList<BrokerNeed> brokers)
        {
            var uses = new Dictionary<string, List<WishlistUse>>(StringComparer.OrdinalIgnoreCase);
            var mercCoins = 0;

            foreach (var item in wishlist.Items)
            {
                var cost = GetCost(item, progress[item], EngineerChoice.Find(item, getStanding).Rank);
                mercCoins += cost.MercCoins;

                foreach (var (name, count) in cost.Materials)
                    AddUse(name, new(item, count));
            }

            foreach (var (item, left) in brokers.Where(x => x.Left > 0))
            {
                foreach (var material in item.Materials)
                    AddUse(material.FDEVName, new(null, material.Count * left, item));
            }

            var needed = uses.ToDictionary(x => x.Key, x => x.Value.Sum(y => y.Count), StringComparer.OrdinalIgnoreCase);
            var plan = MaterialTradePlanner.Plan(needed, owned);

            var materials = needed.Select(x => new WishlistMaterial(EliteShipMaterialHelper.GetMaterial(x.Key), x.Value, owned(x.Key), uses[x.Key],
                                                                    [.. plan.TradesFor(x.Key)], plan.StillShort.GetValueOrDefault(x.Key)))
                                  //Ones to go and find, then ones to trade for, then ones already held
                                  .OrderByDescending(x => x.StillShort > 0)
                                  .ThenByDescending(x => x.Short > 0)
                                  .ThenBy(x => x.Material.Type)
                                  .ThenByDescending(x => x.Material.Grade)
                                  .ThenBy(x => x.Material.EnglishName, StringComparer.CurrentCulture);

            var commodities = brokers.Where(x => x.Left > 0)
                                     .SelectMany(x => x.Item.Commodities, (need, cost) => (cost.FDEVName, Use: new WishlistUse(null, cost.Count * need.Left, need.Item)))
                                     .GroupBy(x => x.FDEVName, StringComparer.OrdinalIgnoreCase)
                                     .Select(x => new WishlistCommodity(x.Key, x.Sum(y => y.Use.Count), [.. x.Select(y => y.Use)]));

            return new([.. materials], [.. commodities], mercCoins);

            void AddUse(string name, WishlistUse use)
            {
                if (!uses.TryGetValue(name, out var known))
                    uses[name] = known = [];

                known.Add(use);
            }
        }

        /// <summary>The materials left to use for a whole wishlist.</summary>
        public static IReadOnlyDictionary<string, int> GetNeeded(EngineeringWishlist wishlist, Func<string, EngineerStanding?> getStanding,
                                                                 IReadOnlyDictionary<EngineeringWishlistItem, IReadOnlyList<ModuleProgress>> progress, IReadOnlyList<BrokerNeed> brokers) =>
            wishlist.Items.SelectMany(x => GetCost(x, progress[x], EngineerChoice.Find(x, getStanding).Rank).Materials)
                          .Concat(brokers.SelectMany(x => x.Item.Materials, (need, cost) => KeyValuePair.Create(cost.FDEVName, cost.Count * need.Left)))
                          .GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                          .ToDictionary(x => x.Key, x => x.Sum(y => y.Value), StringComparer.OrdinalIgnoreCase);

        /// <summary>What is left for all of an item's modules. Includes the price of merc coin modules that still have to be bought.</summary>
        public static EngineeringCost GetCost(EngineeringWishlistItem item, IEnumerable<ModuleProgress> progress, int engineerRank)
        {
            var materials = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var mercCoins = 0;

            var blueprint = EngineeringRecipes.GetBlueprint(item.Blueprint);

            foreach (var module in progress)
            {
                if (blueprint != null)
                {
                    var cost = EngineeringRecipes.GetCost(blueprint, item.Grade, module.Grade, module.Quality, engineerRank);
                    mercCoins += cost.MercCoins + (module.Grade == 0 ? blueprint.MercModulePrice ?? 0 : 0);

                    foreach (var (name, count) in cost.Materials)
                        Add(name, count);
                }

                if (module.HasEffect)
                    continue;

                foreach (var material in EngineeringRecipes.GetEffect(item.Effect)?.Materials ?? [])
                    Add(material.FDEVName, material.Count);
            }

            return new(materials, mercCoins);

            void Add(string name, int count) => materials[name] = materials.GetValueOrDefault(name) + count;
        }
    }
}

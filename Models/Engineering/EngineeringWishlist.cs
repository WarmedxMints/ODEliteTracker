using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    public sealed class EngineeringWishlist
    {
        public string Name { get; set; } = string.Empty;
        public List<EngineeringWishlistItem> Items { get; set; } = [];
        /// <summary>Unlocks and purchases from technology brokers.</summary>
        public List<BrokerWishlistItem> BrokerItems { get; set; } = [];
        /// <summary>The ship to take finished engineering off for, or null for none.</summary>
        public int? ShipId { get; set; }
    }

    public sealed class EngineeringWishlistItem
    {
        public EngineeringModule Module { get; set; }
        /// <summary>Journal name of the exact module, if it came from a build. Null for any size.</summary>
        public string? Item { get; set; }
        /// <summary>Journal name. Empty for only an experimental effect, or a module that is being left as it is.</summary>
        public string Blueprint { get; set; } = string.Empty;
        /// <summary>Every grade up to this one is included. 0 without a blueprint.</summary>
        public int Grade { get; set; }
        /// <summary>Journal name, or null for none.</summary>
        public string? Effect { get; set; }
        public int Count { get; set; } = 1;
    }

    /// <summary>Everything saved for one commander.</summary>
    public sealed class EngineeringWishlists
    {
        public List<EngineeringWishlist> Lists { get; set; } = [];
        public int Selected { get; set; }
    }
}

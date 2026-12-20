namespace ODEliteTracker.Models.Engineering
{
    public sealed class FootWishlist
    {
        /// <summary>For <see cref="CompareWith"/>, every suit and weapon the commander has.</summary>
        public const long AllGear = -1;

        public string Name { get; set; } = string.Empty;
        public List<FootWishlistItem> Items { get; set; } = [];
        /// <summary>The loadout to take finished work off for, <see cref="AllGear"/>, or null for none.</summary>
        public long? CompareWith { get; set; }
    }

    /// <summary>A suit or weapon to upgrade and modify.</summary>
    public sealed class FootWishlistItem
    {
        /// <summary>Journal name, without the class.</summary>
        public string Gear { get; set; } = string.Empty;
        public int Grade { get; set; }
        /// <summary>Journal names. Never more than the grade has slots for.</summary>
        public List<string> Modifications { get; set; } = [];
    }

    /// <summary>Everything saved for one commander.</summary>
    public sealed class FootWishlists
    {
        public List<FootWishlist> Lists { get; set; } = [];
        public int Selected { get; set; }
    }
}

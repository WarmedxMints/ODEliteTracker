using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>Something to get from a technology broker.</summary>
    public sealed class BrokerWishlistItem
    {
        /// <summary>From <see cref="TechBrokers"/>.</summary>
        public string Id { get; set; } = string.Empty;
        /// <summary>Always 1 for an unlock.</summary>
        public int Count { get; set; } = 1;
        /// <summary>Only what is bought after this counts. In UTC.</summary>
        public DateTime Added { get; set; }
    }

    /// <summary>How many of an item are still to be paid for.</summary>
    public sealed record BrokerNeed(BrokerItem Item, int Left);

    public enum BrokerProof
    {
        None,
        /// <summary>The commander said so.</summary>
        Marked,
        /// <summary>They have one, or have bought one with credits.</summary>
        Owned,
        /// <summary>The broker's own event.</summary>
        Recorded
    }

    /// <param name="Time">Only for a recorded one.</param>
    public sealed record BrokerUnlock(BrokerProof Proof, DateTime? Time = null)
    {
        public static BrokerUnlock None { get; } = new(BrokerProof.None);
        public bool IsUnlocked => Proof != BrokerProof.None;
    }

    /// <summary>Something paid for at a technology broker.</summary>
    public sealed record BrokerDeal(string Id, DateTime Time);

    /// <summary>What one commander has said they have unlocked.</summary>
    public sealed class MarkedUnlocks
    {
        public HashSet<string> Items { get; set; } = [];
    }
}

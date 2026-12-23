using System.ComponentModel;

namespace ODEliteTracker.Models.Settings
{
    public enum AutoCopySource
    {
        [Description("Spansh Route")]
        Spansh,
        [Description("Colonisation Route")]
        Colonisation,
        [Description("Boxel Map")]
        BoxelMap
    }

    public sealed class AutoCopySettings
    {
        /// <summary>Empty until it's changed. Use <see cref="GetOrder"/>, which has all of them.</summary>
        public List<AutoCopySource> Order { get; set; } = [];

        /// <summary>
        /// The first one with a system to copy is used
        /// </summary>
        public List<AutoCopySource> GetOrder() => [.. Order.Where(Enum.IsDefined).Union(Enum.GetValues<AutoCopySource>())];

        public void Move(AutoCopySource source, int places)
        {
            var order = GetOrder();
            var index = order.IndexOf(source);
            var target = Math.Clamp(index + places, 0, order.Count - 1);
            order.RemoveAt(index);
            order.Insert(target, source);
            Order = order;
        }
    }
}

using ODEliteTracker.Localisation;
using ODMVVM.Colonisation;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    public sealed class ColonyEconomyVM
    {
        private const double FullWidth = 156;

        // The same as in the build stats of the colonisation view
        private static readonly Dictionary<ColonyEconomy, Brush> brushes = new()
        {
            [ColonyEconomy.Agriculture] = CreateBrush(0x80FF00),
            [ColonyEconomy.Extraction] = CreateBrush(0xFF0000),
            [ColonyEconomy.Industrial] = CreateBrush(0xFFFF00),
            [ColonyEconomy.HighTech] = CreateBrush(0x00FFFF),
            [ColonyEconomy.Military] = CreateBrush(0xE500E5),
            [ColonyEconomy.Refinery] = CreateBrush(0xFF8000),
            [ColonyEconomy.Contraband] = CreateBrush(0x0045FF),
            [ColonyEconomy.Tourism] = CreateBrush(0x6600E5),
            [ColonyEconomy.Terraforming] = CreateBrush(0x00A070),
        };

        public ColonyEconomyVM(ColonyEconomyTotal total, double largest, IEnumerable<ColonyLink> links)
        {
            Name = GetName(total.Economy);
            Brush = brushes[total.Economy];
            Value = Format(total.Value);
            BarWidth = Math.Max(FullWidth * total.Value / largest, 1);
            Parts = [.. CreateParts([.. links.Where(x => x.Economy == total.Economy)])];
        }

        public string Name { get; }
        public Brush Brush { get; }
        public string Value { get; }
        public double BarWidth { get; }
        /// <summary>Where it all comes from.</summary>
        public IReadOnlyList<string> Parts { get; }

        public static string GetName(ColonyEconomy economy) => economy switch
        {
            ColonyEconomy.HighTech => Loc.Get("High Tech"),
            ColonyEconomy.Contraband => Loc.Get("Contraband"),
            _ => Loc.Get(economy.ToString()),
        };

        private static IEnumerable<string> CreateParts(List<ColonyLink> links)
        {
            foreach (var link in links.Where(x => x.Type != ColonyLinkType.Weak).OrderBy(x => x.Type).ThenByDescending(x => x.Value))
            {
                var source = link.Type == ColonyLinkType.Own ? Loc.Get("Its own") : Loc.Format($"Strong link, {GetSource(link.Source)}");
                yield return link.Reason.Length > 0 ? $"{Format(link.Value)}  {source} ({link.Reason})" : $"{Format(link.Value)}  {source}";
            }

            var weak = links.Where(x => x.Type == ColonyLinkType.Weak).ToList();
            if (weak.Count > 0)
                yield return $"{Format(weak.Sum(x => x.Value))}  {Loc.Count(weak.Count, $"{weak.Count} weak link", $"{weak.Count} weak links")}: {string.Join(", ", weak.Select(x => GetSource(x.Source)))}";
        }

        /// <summary>The journal has 1 for 100%.</summary>
        private static string Format(double value) => $"{value * 100:0}%";

        private static string GetSource(ColonyBuild build) => build.Name.Length > 0 ? build.Name : build.Asset.Name;

        private static SolidColorBrush CreateBrush(int rgb)
        {
            var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>What a port has of each economy.</summary>
    public sealed class ColonyPortVM
    {
        public ColonyPortVM(ColonyPort port, string bodyName)
        {
            Id = port.Build.Id;
            Name = port.Build.Name.Length > 0 ? port.Build.Name : port.Build.Asset.Name;
            Description = $"{port.Build.Asset.Name}, {bodyName}";
            Note = port.IsMain ? string.Empty : Loc.Get("Another port here gets the links, so this only has its own economies");
            var largest = port.Totals.Count == 0 ? 1 : port.Totals[0].Value;
            Economies = [.. port.Totals.Select(x => new ColonyEconomyVM(x, largest, port.Links))];
        }

        public Guid Id { get; }
        public string Name { get; }
        public string Description { get; }
        public string Note { get; }
        public IReadOnlyList<ColonyEconomyVM> Economies { get; }
    }
}

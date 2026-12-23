using EliteJournalReader.Events;
using System.Text.RegularExpressions;

namespace ODEliteTracker.ViewModels.ModelViews.Galaxy
{
    /// <summary>
    /// Works out which body orbits which and lists them in the order the tree shows them.
    /// Bodies that orbit a group of stars go under a barycentre row holding those stars and anything else that orbits them.
    /// </summary>
    public static partial class SystemTreeBuilder
    {
        /// <param name="Stars">The stars around a barycentre, null for a body.</param>
        public sealed record TreeRow(SystemBodyVM? Body, string? Stars, int Depth);

        private sealed class Node(SystemBodyVM? body, string[]? stars)
        {
            public SystemBodyVM? Body { get; } = body;
            public string[]? Stars { get; } = stars;
            public string Name => Body?.BodyNameLocal ?? string.Empty;
            public List<Node> Children { get; } = [];
            public int Order { get; set; } = body?.BodyID ?? int.MaxValue;
        }

        //"BC 4" orbits something that orbits both B and C
        [GeneratedRegex(@"^([A-Z]{2,}) \d")]
        private static partial Regex StarGroupRegex();
        [GeneratedRegex(@"^([A-Z])( |$)")]
        private static partial Regex StarRegex();

        public static List<TreeRow> Build(IEnumerable<SystemBodyVM> bodies)
        {
            var nodes = bodies.Where(x => !x.IsNonBody)
                              .DistinctBy(x => x.BodyID)
                              .OrderBy(x => x.BodyID)
                              .Select(x => new Node(x, null))
                              .ToList();
            var byId = nodes.ToDictionary(x => x.Body!.BodyID);
            var byName = nodes.DistinctBy(x => x.Name).ToDictionary(x => x.Name);

            var unplaced = new List<Node>();
            foreach (var node in nodes)
            {
                if (FindParent(node, byId, byName) is { } parent)
                    parent.Children.Add(node);
                else
                    unplaced.Add(node);
            }

            var groups = new Dictionary<string, Node>();
            var remaining = new List<Node>();
            foreach (var node in unplaced)
            {
                if (GetStarGroup(node, unplaced) is not { } stars)
                {
                    remaining.Add(node);
                    continue;
                }
                var key = string.Join("+", stars);
                if (!groups.TryGetValue(key, out var group))
                    groups[key] = group = new Node(null, stars);
                group.Children.Add(node);
            }

            var top = new List<Node>();
            foreach (var node in remaining)
            {
                var star = StarRegex().Match(node.Name) is { Success: true } match ? match.Groups[1].Value : node.Name;
                Smallest(groups.Values.Where(x => x.Stars!.Contains(star))).Add(node);
            }
            foreach (var group in groups.Values)
            {
                Smallest(groups.Values.Where(x => x.Stars!.Length > group.Stars!.Length && group.Stars.All(x.Stars.Contains))).Add(group);
            }

            foreach (var node in top)
                SetOrder(node);

            var rows = new List<TreeRow>();
            AddRows(top, 0);
            return rows;

            List<Node> Smallest(IEnumerable<Node> holding) => holding.MinBy(x => x.Stars!.Length)?.Children ?? top;

            void AddRows(List<Node> list, int depth)
            {
                foreach (var node in list.OrderBy(x => x.Order))
                {
                    rows.Add(new(node.Body, node.Stars is null ? null : GetName(node.Stars), depth));
                    AddRows(node.Children, depth + 1);
                }
            }
        }

        private static Node? FindParent(Node node, Dictionary<int, Node> byId, Dictionary<string, Node> byName)
        {
            var parents = node.Body!.Parents;

            //Nearest first. One that hasn't been scanned is passed over for the next one out
            foreach (var parent in parents)
            {
                if (parent.Type != ParentType.Null && byId.TryGetValue(parent.BodyID, out var found) && found != node)
                    return found;
            }

            if (parents.Any(x => x.Type != ParentType.Null) || parents.Count == 0)
            {
                //Bodies from the API don't say what they orbit, but "A 2 b" orbits "A 2"
                var name = node.Name;
                for (var space = name.LastIndexOf(' '); space > 0; space = name.LastIndexOf(' ', space - 1))
                {
                    if (byName.TryGetValue(name[..space], out var found))
                        return found;
                }

                //The only star in a system has the system's name, which leaves nothing for its local name
                if (!node.Body.IsStar && char.IsDigit(name.FirstOrDefault()) && byName.TryGetValue(string.Empty, out var main) && main.Body!.IsStar)
                    return main;
            }
            return null;
        }

        private static string[]? GetStarGroup(Node node, List<Node> unplaced)
        {
            if (StarGroupRegex().Match(node.Name) is { Success: true } match)
                return [.. match.Groups[1].Value.Select(x => x.ToString())];

            //Systems with their own names for bodies have to go by the barycentres
            if (node.Body!.IsStar || StarRegex().IsMatch(node.Name))
                return null;

            foreach (var parent in node.Body.Parents.Where(x => x.Type == ParentType.Null))
            {
                var stars = unplaced.Where(x => x.Body!.IsStar && x.Body.Parents.Any(y => y.Type == ParentType.Null && y.BodyID == parent.BodyID))
                                    .Select(x => x.Name)
                                    .Order()
                                    .ToArray();
                if (stars.Length > 1)
                    return stars;
            }
            return null;
        }

        private static string GetName(string[] stars) => stars.All(x => x.Length == 1) ? string.Concat(stars) : string.Join(" + ", stars);

        private static int SetOrder(Node node)
        {
            foreach (var child in node.Children)
            {
                var order = SetOrder(child);
                if (node.Body is null)
                    node.Order = Math.Min(node.Order, order);
            }
            return node.Order;
        }
    }
}

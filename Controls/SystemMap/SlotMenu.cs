using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation.Planner;
using ODEliteTracker.ViewModels;
using ODEliteTracker.ViewModels.ModelViews.SystemMap;
using ODMVVM.Colonisation;
using ODMVVM.SystemMap;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.SystemMap
{
    /// <summary>The menu for a slot on the colony planner's map. Only has what can go in that slot.</summary>
    public static class SlotMenu
    {
        public static ContextMenu Create(ColonyPlannerViewModel planner, MapSlotEventArgs slot)
        {
            var menu = new ContextMenu();
            if (slot.Build is { } used && planner.FindBuild(used.Id) is { } build)
            {
                AddTitle(menu, used.Name);
                var change = AddItem(menu, Loc.Get("Change to"));
                AddAssets(change, planner.GetAssets(slot.Body, slot.Type), info => planner.ChangeType(build, info));

                var status = AddItem(menu, Loc.Get("Status"));
                foreach (var choice in ColonyBuildVM.StatusChoices)
                    AddItem(status, choice.Name, () => build.Status = choice);

                AddItem(menu, Loc.Get("Remove"), () => planner.Remove(build));
                return menu;
            }

            var name = slot.Body.Name.Length > 0 ? slot.Body.Name : Loc.Get("Star");
            AddTitle(menu, slot.Type switch
            {
                MapSlotType.Orbital => Loc.Format($"Add in orbit of {name}"),
                MapSlotType.Surface => Loc.Format($"Add on the surface of {name}"),
                _ => Loc.Format($"Add at {name}"),
            });
            AddAssets(menu, planner.GetAssets(slot.Body, slot.Type), info => planner.AddBuild(info, slot.Body.Id));
            return menu;
        }

        public static ContextMenu CreateShare(ColonyPlannerViewModel planner)
        {
            var menu = new ContextMenu();
            AddItem(menu, Loc.Get("Copy Share Code"), () => planner.CopyCodeCommand.Execute(null));
            AddItem(menu, Loc.Get("Copy Link"), () => planner.CopyLinkCommand.Execute(null)).ToolTip = Loc.Get("A short link. What you share is kept on our server");
            AddItem(menu, Loc.Get("Open Link"), () => planner.OpenLinkCommand.Execute(null));
            AddItem(menu, Loc.Get("Copy Long Link"), () => planner.CopyLongLinkCommand.Execute(null)).ToolTip = Loc.Get("Everything is in the link itself, so nothing is sent to our server");
            AddItem(menu, Loc.Get("Export to File"), () => planner.ExportCommand.Execute(null));
            return menu;
        }

        private static void AddAssets(ItemsControl parent, IReadOnlyList<ColonyAssetInfo> assets, Action<ColonyAssetInfo> pick)
        {
            foreach (var kind in assets.GroupBy(x => x.Asset.Kind).OrderBy(x => x.Key))
            {
                var item = AddItem(parent, ColonyPlannerViewModel.GetKindName(kind.Key));
                foreach (var tier in kind.GroupBy(x => x.Asset.Tier).OrderBy(x => x.Key))
                {
                    // The sizes of a settlement can be of different tiers
                    if (kind.Key == ColonyAssetKind.Settlement)
                        break;
                    AddTitle(item, Loc.Format($"Tier {tier.Key}"));
                    foreach (var info in tier)
                        AddItem(item, info.Name, () => pick(info));
                }

                if (kind.Key != ColonyAssetKind.Settlement)
                    continue;

                foreach (var group in kind.GroupBy(x => x.Asset.Group))
                {
                    var sizes = AddItem(item, group.Key);
                    foreach (var tier in group.GroupBy(x => x.Asset.Tier).OrderBy(x => x.Key))
                    {
                        AddTitle(sizes, Loc.Format($"Tier {tier.Key}"));
                        foreach (var info in tier)
                            AddItem(sizes, info.Name[group.Key.Length..].Trim(' ', '[', ']'), () => pick(info));
                    }
                }
            }
        }

        private static MenuItem AddItem(ItemsControl parent, string text, Action? action = null)
        {
            var item = new MenuItem { Header = text };
            item.SetResourceReference(System.Windows.FrameworkElement.StyleProperty, "EliteMenuStyle");
            if (action is not null)
                item.Click += (_, _) => action();
            parent.Items.Add(item);
            return item;
        }

        private static void AddTitle(ItemsControl parent, string text)
        {
            var title = new Separator { Tag = text };
            title.SetResourceReference(System.Windows.FrameworkElement.StyleProperty, "AssestMenuSeparatorStyle");
            parent.Items.Add(title);
        }
    }
}

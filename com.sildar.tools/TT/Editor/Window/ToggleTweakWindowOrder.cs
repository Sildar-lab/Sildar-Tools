using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The shared order of toggles, radials, Choice cards and presets inside a menu (drag and drop between all kinds).
    // The order is stored in ToggleTweakProjectData.itemOrder; each list (toggles, presets) is kept in the same order.
    public partial class ToggleTweakWindow
    {
        // The items of a menu ("" = root menu) in display order, filtered by the search and status filter.
        private List<object> ItemsOfMenu(string groupId)
        {
            return VisibleItems(MenuPieces(groupId));
        }

        // The items (not the sub-menus) of a list of pieces that pass the search and the status filter.
        private List<object> VisibleItems(List<object> pieces)
        {
            var result = new List<object>();
            foreach (object piece in pieces)
            {
                var toggle = piece as ToggleConfiguration;
                if (toggle != null)
                {
                    if (MatchesSearch(toggle))
                        result.Add(toggle);
                    continue;
                }
                var preset = piece as PresetConfiguration;
                if (preset != null && MatchesPresetFilter(preset))
                    result.Add(preset);
            }
            return result;
        }

        // Everything inside a menu ("" = root menu) in the shared order, sub-menus (ToggleGroup) and items
        // (ToggleConfiguration / PresetConfiguration) mixed, not filtered. Both lists (Menus tab, Tree Menu) draw from this.
        private List<object> MenuPieces(string groupId)
        {
            groupId = groupId ?? "";
            var byId = new Dictionary<string, object>();
            foreach (ToggleGroup group in projectData.groups)
                if (group != null && !string.IsNullOrEmpty(group.Id))
                    byId[group.Id] = group;
            foreach (ToggleConfiguration toggle in projectData.toggles)
                if (toggle != null && (toggle.groupId ?? "") == groupId)
                    byId[toggle.Id] = toggle;
            foreach (PresetConfiguration preset in projectData.presets)
                if (preset != null && (preset.groupId ?? "") == groupId)
                    byId[preset.Id] = preset;
            var result = new List<object>();
            foreach (string id in GameObjectToggleBuilder.MenuChildrenOrder(projectData, groupId))
            {
                object piece;
                if (byId.TryGetValue(id, out piece))
                    result.Add(piece);
            }
            return result;
        }

        // Records a moved item or sub-menu in the shared order (see GameObjectToggleBuilder.PlaceInSharedOrder).
        private void PlaceInSharedOrder(string id, string menuId, string besideId, bool after)
        {
            GameObjectToggleBuilder.PlaceInSharedOrder(projectData, id, menuId, besideId, after);
        }

        private VisualElement BuildMenuItem(object item)
        {
            var toggle = item as ToggleConfiguration;
            return toggle != null ? BuildToggleBox(toggle) : BuildPresetItem((PresetConfiguration)item);
        }

        private static string ItemId(object item)
        {
            var toggle = item as ToggleConfiguration;
            return toggle != null ? toggle.Id : ((PresetConfiguration)item).Id;
        }

        private static string ItemGroupId(object item)
        {
            var toggle = item as ToggleConfiguration;
            return toggle != null ? toggle.groupId : ((PresetConfiguration)item).groupId;
        }

        // Puts the item in a menu and marks it as moved: Apply then puts the menu controls in the new order and changes
        // nothing else (no FX layer). An item that was never applied stays "not applied" (its full Apply comes first).
        private static void SetItemPlace(object item, string groupId)
        {
            var toggle = item as ToggleConfiguration;
            if (toggle != null)
            {
                toggle.groupId = groupId;
                MarkMoved(toggle);
                return;
            }
            var preset = (PresetConfiguration)item;
            preset.groupId = groupId;
            MarkMoved(preset);
        }

        internal static void MarkMoved(ToggleConfiguration toggle)
        {
            if (toggle.applied)
                toggle.menuMoved = true;
        }

        internal static void MarkMoved(PresetConfiguration preset)
        {
            if (preset.applied)
                preset.menuMoved = true;
        }

        private bool IsKnownItem(object item)
        {
            var toggle = item as ToggleConfiguration;
            if (toggle != null)
                return projectData.toggles.Contains(toggle);
            var preset = item as PresetConfiguration;
            return preset != null && projectData.presets.Contains(preset);
        }

        // The IDs of all toggles and presets in their current display order.
        private List<string> GetFullItemOrder()
        {
            var ranked = new List<KeyValuePair<long, string>>();
            foreach (ToggleConfiguration toggle in projectData.toggles)
                if (toggle != null)
                    ranked.Add(new KeyValuePair<long, string>(projectData.ToggleRank(toggle), toggle.Id));
            foreach (PresetConfiguration preset in projectData.presets)
                if (preset != null)
                    ranked.Add(new KeyValuePair<long, string>(projectData.PresetRank(preset), preset.Id));
            return ranked.OrderBy(x => x.Key).Select(x => x.Value).ToList();
        }

        // Keeps the toggles list and the presets list in the order of itemOrder.
        private void SortItemListsByOrder()
        {
            List<string> order = projectData.itemOrder;
            List<ToggleConfiguration> toggles = projectData.toggles.OrderBy(t => t == null ? int.MaxValue : order.IndexOf(t.Id)).ToList();
            projectData.toggles.Clear();
            projectData.toggles.AddRange(toggles);
            List<PresetConfiguration> presets = projectData.presets.OrderBy(p => p == null ? int.MaxValue : order.IndexOf(p.Id)).ToList();
            projectData.presets.Clear();
            projectData.presets.AddRange(presets);
        }

        // The dragged item goes before or after the target. Both can be of any kind and in any menu.
        private void MoveItemBeside(object dragged, object target, bool after)
        {
            if (dragged == target || !IsKnownItem(dragged) || !IsKnownItem(target))
                return;

            // The menu of the target may be full: a "-->" sub-menu is offered (null = the user cancelled).
            string resolvedGroup = ResolveItemTarget(ItemGroupId(dragged), ItemGroupId(target) ?? "");
            if (resolvedGroup == null)
                return;

            Undo.RecordObject(projectData, dragged is PresetConfiguration ? "Toggle Tweak: Move Preset" : "Toggle Tweak: Move Toggle");
            List<string> order = GetFullItemOrder();
            order.Remove(ItemId(dragged));
            order.Insert(order.IndexOf(ItemId(target)) + (after ? 1 : 0), ItemId(dragged));
            projectData.itemOrder = order;
            SortItemListsByOrder();
            SetItemPlace(dragged, resolvedGroup);
            // Beside the target: when the menu was full the item went into a "-->" sub-menu, then it goes last there.
            PlaceInSharedOrder(ItemId(dragged), resolvedGroup, resolvedGroup == (ItemGroupId(target) ?? "") ? ItemId(target) : null, after);
            MarkDirty();
            RebuildList();
        }
    }
}

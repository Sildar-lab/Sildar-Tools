using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Sildar.ToggleTweak.Editor
{
    // Data upgrades that need the editor (a backup copy of the data asset first). EnsureIds (runtime) brings data to
    // version 1; this brings it to ToggleTweakProjectData.CurrentDataVersion. Redesign plan Stage 2b.
    internal static partial class GameObjectToggleBuilder
    {
        // Version 2: in a Choice card, rows that change the same property become one row with a value per option
        // (Back Hair: 9 rows -> 3). Every option keeps exactly the value it had (same rule as ChoiceSource). Old fields stay
        // as they were and are no longer used for these rows. Returns true when the data changed.
        internal static bool UpgradeData(ToggleTweakProjectData project)
        {
            if (project == null || project.dataVersion >= ToggleTweakProjectData.CurrentDataVersion)
                return false;

            // Version 2 step: only for data made before version 2 (version 2 data must not merge its rows again).
            List<ToggleConfiguration> cards = project.dataVersion >= 2 ? new List<ToggleConfiguration>() : project.toggles
                .Where(t => t != null && t.kind == ToggleKind.Choice && t.actions != null &&
                            t.actions.Where(a => a != null && !a.HasOptionValues).GroupBy(BindingKey).Any(g => g.Count() > 1))
                .ToList();

            string path = AssetDatabase.GetAssetPath(project);
            if (cards.Count > 0 && !string.IsNullOrEmpty(path))
            {
                string folder = ToggleAssetManager.EnsureFolder(
                    ToggleAssetManager.TrashFolder(project) + "/" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + "_before_upgrade_v2");
                if (!AssetDatabase.CopyAsset(path, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + System.IO.Path.GetFileName(path))))
                    return false; // no backup, no upgrade (tried again next time)
            }

            Undo.RecordObject(project, "Toggle Tweak: Upgrade data");
            foreach (ToggleConfiguration card in cards)
                MergeChoiceRows(card);
            // Version 3 step: write today's order of every menu into the shared order (additive, nothing else changes).
            if (project.dataVersion < 3)
                project.sharedOrder = BuildSharedOrder(project);
            project.dataVersion = ToggleTweakProjectData.CurrentDataVersion;
            EditorUtility.SetDirty(project);
            return true;
        }

        // Version 3: today's applied order of every menu as ids, the same rule as ControlRank (SortOwnerControls): sub-menus
        // first in group order, then toggles, Choice cards and presets in the item order. "-->" overflow groups are left out
        // (they stay last). Root menu = "" first, then one entry per group in group order.
        internal static List<MenuOrderEntry> BuildSharedOrder(ToggleTweakProjectData project)
        {
            var result = new List<MenuOrderEntry>();
            var menuIds = new List<string> { "" };
            menuIds.AddRange(project.groups.Where(g => g != null).Select(g => g.Id));
            foreach (string menuId in menuIds)
            {
                var ids = new List<string>();
                foreach (ToggleGroup group in project.groups)
                {
                    if (group == null || (group.parentGroupId ?? "") != menuId)
                        continue;
                    bool isOverflow = IsOverflowGroup(group);
                    if (!isOverflow)
                        ids.Add(group.Id);
                }
                var items = new List<KeyValuePair<long, string>>();
                foreach (ToggleConfiguration toggle in project.toggles)
                    if (toggle != null && (toggle.groupId ?? "") == menuId)
                        items.Add(new KeyValuePair<long, string>(project.ToggleRank(toggle), toggle.Id));
                foreach (PresetConfiguration preset in project.presets)
                    if (preset != null && (preset.groupId ?? "") == menuId)
                        items.Add(new KeyValuePair<long, string>(project.PresetRank(preset), preset.Id));
                // OrderBy is stable: equal ranks keep list order.
                ids.AddRange(items.OrderBy(x => x.Key).Select(x => x.Value));
                result.Add(new MenuOrderEntry { menuId = menuId, ids = ids });
            }
            return result;
        }

        private static bool IsOverflowGroup(ToggleGroup group)
        {
            return group != null && group.groupName == ToggleTweakWindow.OverflowGroupName && !string.IsNullOrEmpty(group.parentGroupId);
        }

        // The children of a menu ("" = root menu) in the order the window draws them: group ids (sub-menus) and toggle / preset
        // ids mixed. Source = the shared order. Members it does not list (new, imported) follow in the old rule (sub-menus, then
        // items by item order); "-->" overflow groups are always last. Ids in the shared order that are not in the menu are skipped.
        internal static List<string> MenuChildrenOrder(ToggleTweakProjectData project, string menuId)
        {
            menuId = menuId ?? "";
            var legacy = new List<string>();
            var overflow = new List<string>();
            foreach (ToggleGroup group in project.groups)
            {
                if (group == null || string.IsNullOrEmpty(group.Id) || (group.parentGroupId ?? "") != menuId)
                    continue;
                (IsOverflowGroup(group) ? overflow : legacy).Add(group.Id);
            }
            var items = new List<KeyValuePair<long, string>>();
            foreach (ToggleConfiguration toggle in project.toggles)
                if (toggle != null && (toggle.groupId ?? "") == menuId)
                    items.Add(new KeyValuePair<long, string>(project.ToggleRank(toggle), toggle.Id));
            foreach (PresetConfiguration preset in project.presets)
                if (preset != null && (preset.groupId ?? "") == menuId)
                    items.Add(new KeyValuePair<long, string>(project.PresetRank(preset), preset.Id));
            legacy.AddRange(items.OrderBy(x => x.Key).Select(x => x.Value));

            var members = new HashSet<string>(legacy);
            var result = new List<string>();
            var seen = new HashSet<string>();
            List<string> shared = project.SharedOrderOf(menuId);
            if (shared != null)
                foreach (string id in shared)
                    if (members.Contains(id) && seen.Add(id))
                        result.Add(id);
            foreach (string id in legacy)
                if (seen.Add(id))
                    result.Add(id);
            result.AddRange(overflow);
            return result;
        }

        // Puts an item or a sub-menu (id) in the shared order of a menu, before or after another child (besideId null or not
        // found = at the end). The target menu's entry is first written in full from what the window draws, so the place is
        // relative to what the user sees. The id leaves every other menu's entry. "-->" overflow groups are never listed.
        // The caller has already set the item's groupId (or the group's parentGroupId) and recorded the Undo step.
        internal static void PlaceInSharedOrder(ToggleTweakProjectData project, string id, string menuId, string besideId, bool after)
        {
            menuId = menuId ?? "";
            if (string.IsNullOrEmpty(id))
                return;
            if (project.sharedOrder == null)
                project.sharedOrder = new List<MenuOrderEntry>();
            ToggleGroup asGroup = project.groups.Find(g => g != null && g.Id == id);
            if (IsOverflowGroup(asGroup))
                return;

            List<string> current = MenuChildrenOrder(project, menuId)
                .Where(x => !IsOverflowGroup(project.groups.Find(g => g != null && g.Id == x))).ToList();
            foreach (MenuOrderEntry other in project.sharedOrder)
                if (other != null)
                    other.ids.RemoveAll(x => x == id);
            current.RemoveAll(x => x == id);
            int index = besideId != null ? current.IndexOf(besideId) : -1;
            if (index < 0)
                current.Add(id);
            else
                current.Insert(index + (after ? 1 : 0), id);

            MenuOrderEntry entry = project.sharedOrder.Find(e => e != null && (e.menuId ?? "") == menuId);
            if (entry == null)
            {
                entry = new MenuOrderEntry { menuId = menuId };
                project.sharedOrder.Add(entry);
            }
            entry.ids = current;
        }

        // One row per property (binding) in a Choice card, with the value of every option (0 and the card's options).
        // includeSingle: also an old-style row that is alone for its property becomes a per-option row ("Per-option rows" button).
        internal static void MergeChoiceRows(ToggleConfiguration card, bool includeSingle = false)
        {
            var values = new List<int> { 0 };
            values.AddRange(CardOptions(card).Select(o => o.value).Where(v => v != 0));
            values = values.Distinct().OrderBy(v => v).ToList();

            var result = new List<ToggleAction>();
            var done = new HashSet<string>();
            foreach (ToggleAction action in card.actions)
            {
                if (action == null)
                    continue;
                string key = BindingKey(action);
                if (action.HasOptionValues || !done.Add(key))
                {
                    if (action.HasOptionValues)
                        result.Add(action);
                    continue;
                }
                List<ToggleAction> rows = card.actions.Where(a => a != null && !a.HasOptionValues && BindingKey(a) == key).ToList();
                if (rows.Count < 2 && !includeSingle)
                {
                    result.Add(action);
                    continue;
                }
                ToggleAction merged = action.ShallowCopy();
                merged.choiceValues = new List<int>(action.choiceValues ?? new List<int>());
                merged.optionValues = values.Select(v =>
                {
                    ToggleAction source = ChoiceSource(rows, v, out bool isOn);
                    return OptionValueOf(source, isOn, v);
                }).ToList();
                result.Add(merged);
            }
            card.actions = result;
            card.applied = false;
        }

        // True when a Choice card still has an old-style row (On for a list of values) that can become a per-option row.
        internal static bool HasOldStyleChoiceRows(ToggleConfiguration card)
        {
            return card != null && card.kind == ToggleKind.Choice && card.actions != null &&
                   card.actions.Any(a => a != null && !a.HasOptionValues);
        }
    }
}

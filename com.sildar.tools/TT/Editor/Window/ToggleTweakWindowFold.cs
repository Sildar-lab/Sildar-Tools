using System.Linq;
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Window code for collapsing groups (menus and sub-menus) and toggles.
    // The collapsed state is stored in the data asset, so it is kept after you close Unity.
    public partial class ToggleTweakWindow
    {
        private const float FoldWidth = ToggleTweakUi.FoldWidth;
        private const float BadgeWidth = ToggleTweakUi.BadgeWidth;

        // Status filter of the list: 0 = All, 1 = Not applied, 2 = Needs attention.
        [SerializeField] private int statusFilter;

        // While you search, nothing is collapsed, so every match is visible.
        private bool IsSearching()
        {
            return !string.IsNullOrEmpty(searchText) || statusFilter != 0;
        }

        private bool IsCollapsedView(ToggleGroup group)
        {
            return !IsSearching() && group.collapsed;
        }

        private bool IsCollapsedView(ToggleConfiguration toggle)
        {
            return !IsSearching() && toggle.collapsed;
        }

        private bool IsCollapsedView(PresetConfiguration preset)
        {
            return !IsSearching() && preset.collapsed;
        }

        
// A group is hidden when one of its parent groups is collapsed.
        private bool IsHiddenByCollapsedParent(ToggleGroup group)
        {
            if (IsSearching())
                return false;

            var seen = new HashSet<ToggleGroup>();
            ToggleGroup parent = GameObjectToggleBuilder.FindGroup(projectData, group.parentGroupId);
            while (parent != null && seen.Add(parent))
            {
                if (parent.collapsed)
                    return true;
                parent = GameObjectToggleBuilder.FindGroup(projectData, parent.parentGroupId);
            }

            return false;
        }

        // The text of a fold button: ">" = folded, "v" = open (no tooltip).
        private static void SetFoldState(Button button, bool folded)
            => ToggleTweakUi.SetFoldState(button, folded);

        // Small arrow button: ">" = collapsed, "v" = open.
        private Button MakeFoldButton(bool collapsed, Action onClick)
            => ToggleTweakUi.MakeFoldButton(collapsed, onClick);

        private void SetGroupCollapsed(ToggleGroup group, bool collapsed)
        {
            group.collapsed = collapsed;
            MarkDirty();
            RebuildList();
        }

        private void SetToggleCollapsed(ToggleConfiguration toggle, bool collapsed)
        {
            toggle.collapsed = collapsed;
            MarkDirty();
            RebuildList();
        }

        // Collapse All / Expand All: groups and toggles.
        private void SetAllCollapsed(bool collapsed)
        {
            if (projectData == null)
                return;

            foreach (ToggleGroup group in projectData.groups)
                if (group != null)
                    group.collapsed = collapsed;

            foreach (ToggleConfiguration toggle in projectData.toggles)
                if (toggle != null)
                    toggle.collapsed = collapsed;

            foreach (PresetConfiguration preset in projectData.presets)
                if (preset != null)
                    preset.collapsed = collapsed;

            MarkDirty();
            RebuildList();
        }

        // The "Collapse All" and "Expand All" button pair, put at position "index" of the row (0 = far left), so it sits right above the list it folds
        // (TT ADR 2026-11-23-tt-buttons-next-to-their-content). The button after the pair keeps a 4 px gap.
        // No tooltips (STYLE.md: what they do is obvious).
        private static void InsertFoldAllButtons(VisualElement row, int index, Action onCollapse, Action onExpand)
        {
            Button collapse = MakeFoldIconButton("d_scrollup", "Collapse All", onCollapse, index == 0 ? 0f : 6f);
            Button expand = MakeFoldIconButton("d_scrolldown", "Expand All", onExpand);
            expand.style.marginRight = 4;
            row.Insert(index, expand);
            row.Insert(index, collapse);
        }

        // Small fixed-width icon button for the fold buttons (Core has the one copy).
        private static Button MakeFoldIconButton(string iconName, string fallbackText, Action onClick, float marginLeft = -1f)
            => ToggleTweakUi.MakeFoldIconButton(iconName, fallbackText, onClick, marginLeft);

        // Options of the Menus filter popup. The index is the value of statusFilter. The first three keep their old numbers.
        private static readonly List<string> MenuFilterOptions = new List<string>
        {
            "All", "Not applied", "Needs attention", "Bool (B)", "Float (F)", "Int (I)", "Preset (P)", "Has rules", "Has warnings"
        };

        private Label menuCountLabel;
        private HashSet<string> menuRuleIds = new HashSet<string>();
        private HashSet<string> menuWarningIds = new HashSet<string>();

        // The rule sets for the filters Has rules and Has warnings. Read only.
        private void PrepareMenuFilter()
        {
            menuRuleIds = new HashSet<string>();
            menuWarningIds = new HashSet<string>();
            if (statusFilter < 7 || projectData == null || projectData.rules == null)
                return;
            foreach (ToggleRule rule in projectData.rules)
            {
                if (rule == null || rule.toggleIds == null)
                    continue;
                bool warn = statusFilter == 8 && GetRuleWarnings(rule).Count > 0;
                foreach (string id in rule.toggleIds)
                {
                    if (string.IsNullOrEmpty(id))
                        continue;
                    menuRuleIds.Add(id);
                    if (warn)
                        menuWarningIds.Add(id);
                }
            }
        }

        // The small count under the toolbar, only while a search or filter is active.
        private void UpdateMenuCount()
        {
            if (menuCountLabel == null)
                return;
            bool active = IsSearching();
            menuCountLabel.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            if (!active || projectData == null)
                return;
            int total = 0;
            int shown = 0;
            foreach (ToggleConfiguration toggle in projectData.toggles)
                if (toggle != null)
                {
                    total++;
                    if (MatchesSearch(toggle))
                        shown++;
                }
            foreach (PresetConfiguration preset in projectData.presets)
                if (preset != null)
                {
                    total++;
                    if (MatchesPresetFilter(preset))
                        shown++;
                }
            menuCountLabel.text = shown + " of " + CountText(total, "item", "items");
        }

        private bool MatchesStatusFilter(ToggleConfiguration toggle)
        {
            if (statusFilter == 0)
                return true;

            if (statusFilter <= 2)
            {
                ToggleStatus status = GameObjectToggleBuilder.GetStatus(toggle, avatarRoot);
                if (statusFilter == 1)
                    return status == ToggleStatus.NotApplied;

                // Needs attention: the toggle has a problem or its layer is missing.
                return status != ToggleStatus.Applied && status != ToggleStatus.NotApplied;
            }

            switch (statusFilter)
            {
                case 3:
                case 4:
                case 5:
                {
                    ToggleParameterKind kind = GameObjectToggleBuilder.GetKind(projectData, toggle);
                    if (statusFilter == 4)
                        return kind == ToggleParameterKind.Slider || kind == ToggleParameterKind.Puppet;
                    if (statusFilter == 5)
                        return kind == ToggleParameterKind.ChoiceCard;
                    return kind != ToggleParameterKind.Slider && kind != ToggleParameterKind.Puppet && kind != ToggleParameterKind.ChoiceCard;
                }
                case 7:
                    return menuRuleIds.Contains(toggle.Id);
                case 8:
                    return menuWarningIds.Contains(toggle.Id);
                default:
                    return false;
            }
        }

        // With a filter, a group is shown only if it or a group inside it has a matching toggle.
        private bool GroupHasVisibleToggles(ToggleGroup group, HashSet<ToggleGroup> seen)
        {
            if (!seen.Add(group))
                return false;

            // A search for the name of a group shows the group, also when it is empty.
            if (statusFilter == 0 && !string.IsNullOrEmpty(searchText) &&
                (group.groupName ?? "").IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            foreach (ToggleConfiguration toggle in projectData.toggles)
                if (toggle != null && toggle.groupId == group.Id && MatchesSearch(toggle))
                    return true;

            if (PresetsOfMenu(group.Id).Any(MatchesPresetFilter))
                return true;

            foreach (ToggleGroup child in projectData.groups)
                if (child != null && child != group && child.parentGroupId == group.Id &&
                    GroupHasVisibleToggles(child, seen))
                    return true;

            return false;
        }


    }
}

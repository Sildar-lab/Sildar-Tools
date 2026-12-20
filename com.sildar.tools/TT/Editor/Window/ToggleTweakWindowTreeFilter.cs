using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // A reusable search and filter bar (Search field + one popup) and the filter of the Tree Menu tab.
    // The bar is built once per tab build; changes are reported by callbacks so the tab can rebuild only its list.
    public partial class ToggleTweakWindow
    {
        // Tree Menu own state (independent from the Menus tab search and filter). Memory only.
        private string treeSearchText = "";
        private int treeFilter;
        // Also list the controls of the avatar's menu files that are not in Toggle Tweak (dim, read only). Memory only, off by default.
        private bool showOutsideItems;
        private Label treeCountLabel;
        private HashSet<string> treeRuleIds = new HashSet<string>();
        private HashSet<string> treeWarningIds = new HashSet<string>();

        // Options of the Tree Menu filter popup. The index is the value of treeFilter.
        private static readonly List<string> TreeFilterOptions = new List<string>
        {
            "All", "Bool (B)", "Float (F)", "Int (I)", "Preset (P)", "Not applied", "Has rules", "Has warnings"
        };

        // Generic bar. filterOptions: labels given by the caller, the first one is the 'no filter' option (All).
        // onSearchChanged gets the new text, onFilterChanged gets the index of the chosen option.
        // countLabel: a small grey label under the bar. The caller sets its text and shows or hides it.
        // addToToolbar (optional): adds more elements (for example buttons) to the same toolbar row.
        private VisualElement BuildSearchFilterBar(string searchValue, List<string> filterOptions, int selectedFilter,
            string filterTooltip, Action<string> onSearchChanged, Action<int> onFilterChanged, out Label countLabel,
            Action<VisualElement> addToToolbar = null, string searchTooltip = null)
        {
            var bar = new VisualElement();
            bar.style.flexShrink = 0;

            var toolbar = new VisualElement();
            ToggleTweakUi.Row(toolbar);
            toolbar.style.flexShrink = 0;
            toolbar.style.flexWrap = Wrap.Wrap;
            toolbar.style.paddingTop = 1;
            toolbar.style.paddingBottom = 2;

            var search = new TextField { value = searchValue ?? "", label = "Search" };
            if (!string.IsNullOrEmpty(searchTooltip))
                search.tooltip = searchTooltip;
            search.labelElement.style.minWidth = 50;
            search.labelElement.style.width = 50;
            ToggleTweakUi.Flex(search, 1, 1);
            RelaxMinWidth(search);
            // Set after RelaxMinWidth, which also sets the minimum width of the field itself to 0.
            search.style.minWidth = 120;
            search.RegisterValueChangedCallback(evt =>
            {
                if (onSearchChanged != null)
                    onSearchChanged(evt.newValue);
            });
            toolbar.Add(search);

            var popup = new PopupField<string>("", filterOptions, Mathf.Clamp(selectedFilter, 0, filterOptions.Count - 1));
            popup.style.width = 120f;
            popup.style.minWidth = 120f;
            popup.style.flexShrink = 0;
            popup.tooltip = filterTooltip ?? "";
            popup.RegisterValueChangedCallback(evt =>
            {
                if (onFilterChanged != null)
                    onFilterChanged(filterOptions.IndexOf(evt.newValue));
            });
            toolbar.Add(popup);
            if (addToToolbar != null)
                addToToolbar(toolbar);
            bar.Add(toolbar);

            countLabel = new Label();
            countLabel.style.fontSize = 10;
            countLabel.style.color = ToggleTweakStyle.DimText;
            countLabel.style.marginLeft = 3;
            countLabel.style.marginBottom = 2;
            countLabel.style.display = DisplayStyle.None;
            bar.Add(countLabel);
            return bar;
        }

        private VisualElement BuildTreeFilterBar()
        {
            Label count;
            VisualElement bar = BuildSearchFilterBar(treeSearchText, TreeFilterOptions, treeFilter,
                "Show only toggles and presets of this kind or status.\nHas rules: the toggle is in a rule.\nHas warnings: the toggle is in a rule with warnings.",
                text =>
                {
                    treeSearchText = text ?? "";
                    RebuildTreeList(false);
                },
                index =>
                {
                    treeFilter = Mathf.Clamp(index, 0, TreeFilterOptions.Count - 1);
                    RebuildTreeList(false);
                },
                out count,
                toolbar =>
                {
                    Toggle outside = ToggleTweakUi.MakeLabeledCheck("Show Hidden", showOutsideItems);
                    outside.tooltip = "Also list menu controls that are not in Toggle Tweak (read only), and every VRCFury / Modular Avatar toggle.";
                    outside.style.flexShrink = 0;
                    outside.style.marginLeft = 6;
                    outside.RegisterValueChangedCallback(evt =>
                    {
                        showOutsideItems = evt.newValue;
                        RebuildTreeList(false);
                    });
                    toolbar.Add(outside);
                });
            treeCountLabel = count;
            return bar;
        }

        private bool TreeFilterActive
        {
            get { return !string.IsNullOrEmpty(treeSearchText) || treeFilter > 0; }
        }

        // The rule sets for the filters Has rules and Has warnings. Read only.
        private void PrepareTreeFilter()
        {
            treeRuleIds = new HashSet<string>();
            treeWarningIds = new HashSet<string>();
            if (projectData == null)
                return;
            // Has warnings also lists toggles with problems (no actions, missing targets, ...), so they are found fast.
            if (treeFilter == 7)
                foreach (KeyValuePair<string, List<string>> issue in toggleIssueTexts)
                    if (issue.Value != null && issue.Value.Count > 0)
                        treeWarningIds.Add(issue.Key);
            if (projectData.rules == null)
                return;
            foreach (ToggleRule rule in projectData.rules)
            {
                if (rule == null || rule.toggleIds == null)
                    continue;
                bool warn = treeFilter == 7 && GetRuleWarnings(rule).Count > 0;
                foreach (string id in rule.toggleIds)
                {
                    if (string.IsNullOrEmpty(id))
                        continue;
                    treeRuleIds.Add(id);
                    if (warn)
                        treeWarningIds.Add(id);
                }
            }
        }

        private static bool TreeNameMatches(string name, string text)
        {
            return (name ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool TreeItemMatches(object item)
        {
            var toggle = item as ToggleConfiguration;
            var preset = item as PresetConfiguration;
            if (toggle == null && preset == null)
                return false;

            if (!string.IsNullOrEmpty(treeSearchText) &&
                !TreeNameMatches(toggle != null ? toggle.toggleName : preset.presetName, treeSearchText))
                return false;

            switch (treeFilter)
            {
                case 1:
                case 2:
                case 3:
                    return KindFilterMatches(toggle, treeFilter);
                case 4:
                    return preset != null;
                case 5:
                    if (toggle != null)
                        return GameObjectToggleBuilder.GetStatus(toggle, avatarRoot) != ToggleStatus.Applied;
                    return preset.NeedsApply;
                case 6:
                    return toggle != null && treeRuleIds.Contains(toggle.Id);
                case 7:
                    return toggle != null && treeWarningIds.Contains(toggle.Id);
                default:
                    return true;
            }
        }

        // The kind filters 1-3 of the Tree Menu and Animation tabs (Bool, Float, Int). A preset (toggle null) never matches.
        private bool KindFilterMatches(ToggleConfiguration toggle, int filter)
        {
            if (toggle == null)
                return false;
            ToggleParameterKind kind = GameObjectToggleBuilder.GetKind(projectData, toggle);
            if (filter == 2)
                return kind == ToggleParameterKind.Slider || kind == ToggleParameterKind.Puppet;
            if (filter == 3)
                return kind == ToggleParameterKind.ChoiceCard;
            return kind != ToggleParameterKind.Slider && kind != ToggleParameterKind.Puppet && kind != ToggleParameterKind.ChoiceCard;
        }

        // The controls of the menu that are not in Toggle Tweak (null = root menu), when the switch is on. Read only.
        // The kind and status filters only describe tool items, so they hide these rows. The search text filters them by name.
        // ListForeignControls per menu, cached for one tree rebuild (cleared at the start of RebuildTreeList).
        private readonly Dictionary<string, List<GameObjectToggleBuilder.ForeignControl>> foreignControlsCache = new Dictionary<string, List<GameObjectToggleBuilder.ForeignControl>>();
        private int treeOutsideShown;

        private List<GameObjectToggleBuilder.ForeignControl> CachedForeignControls(ToggleGroup group)
        {
            string key = group == null ? "" : group.Id;
            List<GameObjectToggleBuilder.ForeignControl> list;
            if (!foreignControlsCache.TryGetValue(key, out list))
            {
                list = GameObjectToggleBuilder.ListForeignControls(projectData, group, avatarRoot);
                foreignControlsCache[key] = list;
            }
            return list;
        }

        private List<GameObjectToggleBuilder.ForeignControl> TreeOutsideItems(ToggleGroup group)
        {
            var result = new List<GameObjectToggleBuilder.ForeignControl>();
            if (!showOutsideItems || treeFilter > 0)
                return result;
            foreach (GameObjectToggleBuilder.ForeignControl item in CachedForeignControls(group))
                if (string.IsNullOrEmpty(treeSearchText) || TreeNameMatches(item.control.name, treeSearchText))
                    result.Add(item);
            return result;
        }

        // The items of a menu in the tree, reduced by the tree search and filter (all items when none is active).
        private List<object> TreeVisibleItems(string groupId)
        {
            List<object> items = TreeItemsOf(groupId);
            if (!TreeFilterActive)
                return items;
            var result = new List<object>();
            foreach (object item in items)
                if (TreeItemMatches(item))
                    result.Add(item);
            return result;
        }

        private HashSet<string> ComputeTreeVisibleGroups(out int total, out int shown)
        {
            treeOutsideShown = 0;
            bool hasText = !string.IsNullOrEmpty(treeSearchText);
            return ComputeVisibleGroups(treeSearchText, TreeItemMatches, group =>
            {
                int outsideMatches = hasText ? TreeOutsideItems(group).Count : 0;
                treeOutsideShown += outsideMatches;
                return outsideMatches;
            }, out total, out shown);
        }

        // The menus to show while a search or filter is active (Tree Menu and Animation tabs): menus with a matching
        // name or matching item, and all menus on the way to the root. Also counts the matching items and all items.
        // outsideMatches (optional): the matching rows of a menu that are not tool items (null = root menu); a menu with any is shown.
        private HashSet<string> ComputeVisibleGroups(string text, Func<object, bool> itemMatches,
            Func<ToggleGroup, int> outsideMatches, out int total, out int shown)
        {
            var visible = new HashSet<string>();
            total = 0;
            shown = 0;
            bool hasText = !string.IsNullOrEmpty(text);

            foreach (object item in TreeItemsOf(""))
            {
                total++;
                if (itemMatches(item))
                    shown++;
            }

            if (outsideMatches != null)
                outsideMatches(null);

            foreach (KeyValuePair<ToggleGroup, int> entry in GetGroupsInDisplayOrder())
            {
                ToggleGroup group = entry.Key;
                bool show = hasText && TreeNameMatches(group.groupName, text);
                if (outsideMatches != null && outsideMatches(group) > 0)
                    show = true;
                foreach (object item in TreeItemsOf(group.Id))
                {
                    total++;
                    if (itemMatches(item))
                    {
                        shown++;
                        show = true;
                    }
                }
                if (!show)
                    continue;

                string current = group.Id;
                while (!string.IsNullOrEmpty(current) && visible.Add(current))
                {
                    ToggleGroup parent = GameObjectToggleBuilder.FindGroup(projectData, current);
                    if (parent == null)
                        break;
                    current = parent.parentGroupId;
                }
            }
            return visible;
        }

        private void UpdateTreeCountLabel(bool active, int shown, int total)
        {
            if (treeCountLabel == null)
                return;
            treeCountLabel.text = shown + " of " + CountText(total, "item", "items")
                + (treeOutsideShown > 0 ? " + " + treeOutsideShown + " outside" : "");
            treeCountLabel.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}

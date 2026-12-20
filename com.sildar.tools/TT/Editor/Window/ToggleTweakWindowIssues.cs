using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Validation issues linked to the toggle or group they belong to:
    // a warning icon on the row, and clickable lines in the validation message.
    public partial class ToggleTweakWindow
    {
        private class IssueEntry
        {
            public string text;
            public ToggleConfiguration toggle;
            public ToggleGroup group;
            // Set when the target of this action was not found (offers "Find object").
            public ToggleAction brokenAction;
            // Set when a menu control uses an undefined parameter.
            public MenuParameterIssue menuIssue;
            // Set when a material property is not marked as Animated (Poiyomi).
            public AnimatedMarkIssue animatedIssue;
        }

        private readonly List<IssueEntry> issueEntries = new List<IssueEntry>();
        private readonly Dictionary<string, List<string>> toggleIssueTexts = new Dictionary<string, List<string>>();
        private readonly Dictionary<string, int> groupIssueCounts = new Dictionary<string, int>();

        // The row element of each toggle and group (by ID), used to scroll to it.
        private readonly Dictionary<string, VisualElement> rowElements = new Dictionary<string, VisualElement>();
        // The row colour before a Show flash, so a second Show within 1.5 s restores the real one.
        private readonly Dictionary<VisualElement, StyleColor> flashOriginal = new Dictionary<VisualElement, StyleColor>();

        private IssueEntry AddIssue(string text, ToggleConfiguration toggle, ToggleGroup group)
        {
            var entry = new IssueEntry { text = text, toggle = toggle, group = group };
            issueEntries.Add(entry);
            return entry;
        }

        // Builds the lookup tables after the issue list is complete.
        private void RebuildIssueMaps()
        {
            toggleIssueTexts.Clear();
            groupIssueCounts.Clear();

            foreach (IssueEntry entry in issueEntries)
            {
                if (entry.toggle != null)
                    AddToggleIssue(entry.toggle, entry.text);
                else if (entry.group != null)
                    CountGroupIssue(entry.group.Id);
            }

            // A toggle that was applied, but whose layer is gone, also needs attention.
            foreach (ToggleConfiguration toggle in projectData.toggles)
            {
                if (toggle == null || toggleIssueTexts.ContainsKey(toggle.Id ?? ""))
                    continue;
                if (GameObjectToggleBuilder.GetStatus(toggle, avatarRoot) == ToggleStatus.MissingFromAvatar)
                    AddToggleIssue(toggle, string.IsNullOrEmpty(toggle.layerName)
                        ? "The DBT entry (or FX layer) of this toggle is missing in the avatar. Apply again."
                        : "The FX layer of this toggle is missing in the avatar. Apply again.");
            }
        }

        private void AddToggleIssue(ToggleConfiguration toggle, string text)
        {
            string key = toggle.Id ?? "";
            if (!toggleIssueTexts.TryGetValue(key, out List<string> list))
            {
                list = new List<string>();
                toggleIssueTexts[key] = list;
            }

            list.Add(text);
            CountGroupIssue(toggle.groupId);
        }

        // The group and all its parent groups get the issue in their count.
        private void CountGroupIssue(string groupId)
        {
            var seen = new HashSet<string>();
            while (!string.IsNullOrEmpty(groupId) && seen.Add(groupId))
            {
                groupIssueCounts[groupId] = (groupIssueCounts.TryGetValue(groupId, out int n) ? n : 0) + 1;
                ToggleGroup group = GameObjectToggleBuilder.FindGroup(projectData, groupId);
                groupId = group != null ? group.parentGroupId : null;
            }
        }

        private static VisualElement MakeWarningIcon(string tooltip)
        {
            var icon = new Label("!");
            icon.tooltip = tooltip;
            ToggleTweakUi.Size(icon, 16, 16);
            icon.style.minWidth = 16;
            icon.style.flexShrink = 0;
            icon.style.unityTextAlign = TextAnchor.MiddleCenter;
            icon.style.unityFontStyleAndWeight = FontStyle.Bold;
            icon.style.color = ToggleTweakStyle.DarkText;
            icon.style.backgroundColor = ToggleTweakStyle.IssueOrange;
            ToggleTweakStyle.Round(icon, 8);
            icon.style.paddingLeft = 0;
            icon.style.paddingRight = 0;
            icon.style.marginLeft = 1;
            return icon;
        }

        // The warning icon of a toggle. It is placed directly left of the status dot. Null when there is no problem.
        private VisualElement MakeToggleWarning(ToggleConfiguration toggle)
        {
            if (toggleIssueTexts.TryGetValue(toggle.Id ?? "", out List<string> list) && list.Count > 0)
            {
                VisualElement icon = MakeWarningIcon(string.Join("\n", list.Take(5).ToArray()) + "\n\nClick: open this card in the Menus tab.");
                icon.style.marginLeft = 0;
                MakeWarningClickable(icon, () => GoToIssue(toggle.Id, toggle.groupId, toggle));
                return icon;
            }
            return null;
        }

        // The warning icon of one material row, left of its "x": the Animated / Renamed problem of THIS row's property.
        // Click goes where the card icon goes. Null when this row has no problem.
        private VisualElement MakeActionWarning(ToggleConfiguration toggle, ToggleAction action)
        {
            if (toggle == null || action == null || avatarRoot == null || action.actionType != ToggleActionType.MaterialProperty)
                return null;
            if (GameObjectToggleBuilder.ValidateMaterialPropertyName(action.materialProperty) != null)
                return null;
            Renderer renderer = GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath);
            AnimatedMarkIssue issue = ShaderAdapters.CheckActionOnRenderer(action, renderer);
            if (issue == null || string.IsNullOrEmpty(issue.text) || IsAnimatedByFx(issue))
                return null;
            VisualElement icon = MakeWarningIcon(issue.text + "\n\nClick: open this card in the Menus tab.");
            icon.style.marginLeft = 2;
            icon.style.marginRight = 2;
            MakeWarningClickable(icon, () => GoToIssue(toggle.Id, toggle.groupId, toggle));
            return icon;
        }

        private VisualElement MakeGroupWarning(ToggleGroup group)
        {
            if (!groupIssueCounts.TryGetValue(group.Id, out int count) || count <= 0)
                return null;
            VisualElement icon = MakeWarningIcon(CountText(count, "issue", "issues") + " in this menu or in the menus and toggles inside it." +
                "\n\nClick: show the next one in the Menus tab.");
            icon.style.marginLeft = 6;
            ToggleGroup captured = group;
            MakeWarningClickable(icon, () => GoToNextIssueIn(captured));
            return icon;
        }

        // The "!" acts like a button; the click does not reach the row (drag grip, drop target, name click).
        private static void MakeWarningClickable(VisualElement icon, System.Action onClick)
        {
            icon.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            icon.RegisterCallback<MouseDownEvent>(evt => evt.StopPropagation());
            icon.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                onClick();
            });
        }

        // Shows a problem row in the Menus tab (from any tab): its menus unfold, a card with the problem opens,
        // the list scrolls to it and it flashes (JumpFromTree).
        private void GoToIssue(string key, string groupId, ToggleConfiguration toggle)
        {
            if (toggle != null && toggle.collapsed)
            {
                toggle.collapsed = false;
                MarkDirty();
            }
            JumpFromTree(key, groupId);
        }

        // The menu "!" walks through the problems inside the menu, one per click, in list order.
        private string issueWalkGroupId;
        private int issueWalkIndex;

        private void GoToNextIssueIn(ToggleGroup group)
        {
            var targets = new List<KeyValuePair<object, ToggleGroup>>();
            var inside = new HashSet<string> { group.Id };
            foreach (KeyValuePair<ToggleGroup, int> entry in GetGroupsInDisplayOrder())
            {
                ToggleGroup g = entry.Key;
                if (g != group && !inside.Contains(g.parentGroupId ?? ""))
                    continue;
                inside.Add(g.Id);
                if (issueEntries.Any(e => e.toggle == null && e.group == g))
                    targets.Add(new KeyValuePair<object, ToggleGroup>(g, g));
                foreach (object item in TreeItemsOf(g.Id))
                {
                    var toggle = item as ToggleConfiguration;
                    if (toggle != null && toggleIssueTexts.TryGetValue(toggle.Id ?? "", out List<string> list) && list.Count > 0)
                        targets.Add(new KeyValuePair<object, ToggleGroup>(toggle, g));
                }
            }
            if (targets.Count == 0)
                return;

            issueWalkIndex = issueWalkGroupId == group.Id ? (issueWalkIndex + 1) % targets.Count : 0;
            issueWalkGroupId = group.Id;
            object target = targets[issueWalkIndex].Key;
            var targetToggle = target as ToggleConfiguration;
            if (targetToggle != null)
                GoToIssue(targetToggle.Id, targetToggle.groupId, targetToggle);
            else
            {
                var targetGroup = (ToggleGroup)target;
                GoToIssue(targetGroup.Id, targetGroup.parentGroupId, null);
            }
        }

        private void RegisterRow(string key, VisualElement element)
        {
            if (!string.IsNullOrEmpty(key))
                rowElements[key] = element;
        }

        // Click on an issue in the validation message: open the groups that contain
        // the toggle, scroll to it and show it with a short highlight.
        private void ShowIssue(IssueEntry entry)
        {
            ShowRow(entry.toggle, entry.group);
        }

        // Go to the Toggles tab, clear the list filters that would hide
        // the item, then open its groups, scroll to it and highlight it.
        private void RevealInToggles(ToggleConfiguration toggle, ToggleGroup group)
        {
            // SelectTab: also refreshes the footer help and stops a preview / the Animation window bridge (audit TABS-1).
            SelectTab(TabState.Menus);
            searchText = "";
            statusFilter = 0;
            RebuildContent();
            ShowRow(toggle, group);
        }

        private void ShowRow(ToggleConfiguration toggle, ToggleGroup group)
        {
            string key = toggle != null ? toggle.Id : group != null ? group.Id : null;
            if (string.IsNullOrEmpty(key))
                return;

            string groupId = toggle != null ? toggle.groupId : group.parentGroupId;
            bool changed = false;
            var seen = new HashSet<string>();
            while (!string.IsNullOrEmpty(groupId) && seen.Add(groupId))
            {
                ToggleGroup parentGroup = GameObjectToggleBuilder.FindGroup(projectData, groupId);
                if (parentGroup == null)
                    break;
                if (parentGroup.collapsed)
                {
                    parentGroup.collapsed = false;
                    changed = true;
                }
                groupId = parentGroup.parentGroupId;
            }

            if (changed)
            {
                MarkDirty();
                RebuildList();
            }

            rootVisualElement.schedule.Execute(() =>
            {
                if (!rowElements.TryGetValue(key, out VisualElement element) || element == null || listArea == null)
                    return;

                listArea.ScrollTo(element);

                // A second Show within 1.5 s must not save the orange as the original: keep the first colour on the element.
                StyleColor original;
                if (!flashOriginal.TryGetValue(element, out original))
                {
                    original = element.style.backgroundColor;
                    flashOriginal[element] = original;
                }
                element.style.backgroundColor = ToggleTweakStyle.FlashOrange;
                element.schedule.Execute(() =>
                {
                    element.style.backgroundColor = original;
                    flashOriginal.Remove(element);
                }).ExecuteLater(1500);
            }).ExecuteLater(60);
        }
    }
}

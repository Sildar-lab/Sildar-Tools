using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The Tree Menu tab: the whole avatar menu as one tree (Root menu, menus, sub-menus, toggles and presets).
    // It only reads the data. A drag in the tree uses the same move code as the Menus tab.
    public partial class ToggleTweakWindow
    {
        // Menus that are folded in the tree. Only in memory: it is not saved and not shared with the Menus tab.
        private readonly HashSet<string> treeFolded = new HashSet<string>();

        // True while listArea holds the tree (RebuildList then draws the tree, not the Menus list).
        private bool treeListActive;

        // Indent per menu level in the Tree Menu and Animation tabs (5 px: the blue bar already shows the level).
        private const float TreeIndent = 5f;

        private VisualElement BuildTreeMenuTab()
        {
            VisualElement area = MakeTabArea(out _);

            // Fold state of the tree only (memory). It does not change the Menus tab. The buttons sit left of the Search field.
            area.Add(WithFoldButtons(WithClipsSwitch(BuildTreeFilterBar(), false),
                () =>
                {
                    foreach (KeyValuePair<ToggleGroup, int> entry in GetGroupsInDisplayOrder())
                        treeFolded.Add(entry.Key.Id);
                    rulesFolded = true;
                    RebuildTreeList();
                },
                () =>
                {
                    treeFolded.Clear();
                    rulesFolded = false;
                    RebuildTreeList();
                }));

            listArea = new ScrollView(ScrollViewMode.Vertical);
            listArea.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            ToggleTweakUi.Flex(listArea, 1, 1);
            area.Add(listArea);

            treeListActive = true;
            RebuildTreeList();
            return area;
        }

        // The items of a menu in the shared order, without the search text and status filter of the Menus tab.
        private List<object> TreeItemsOf(string groupId)
        {
            string savedSearch = searchText;
            int savedFilter = statusFilter;
            searchText = "";
            statusFilter = 0;
            try
            {
                return ItemsOfMenu(groupId);
            }
            finally
            {
                searchText = savedSearch;
                statusFilter = savedFilter;
            }
        }

        // The name of the avatar's main menu asset, or "Root menu" when there is no avatar or no main menu.
        private string RootMenuTitle()
        {
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor = avatarRoot != null ? AvatarDescriptorUtility.GetDescriptor(avatarRoot) : null;
            VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu mainMenu = descriptor != null ? descriptor.expressionsMenu : null;
            return mainMenu != null && !string.IsNullOrEmpty(mainMenu.name) ? mainMenu.name : "Root menu";
        }

        // The magnifier of a menu bar: pings the menu asset in the Project window (same helper as the toggle rows).
        private static Button MakeShowMenuButton(UnityEngine.Object asset)
        {
            UnityEngine.Object target = asset;
            Button button = ToggleTweakUi.MakePingButton(() => target,
                target != null ? "Show this menu asset in the Project window" : "No menu asset yet. Press Apply Menu first.");
            button.style.marginLeft = 6;
            button.style.marginRight = 0;
            button.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            button.RegisterCallback<PointerUpEvent>(evt => evt.StopPropagation());
            button.RegisterCallback<MouseDownEvent>(evt => evt.StopPropagation());
            return button;
        }

        // Counts the ValidateProject runs of the Tree list (a test reads it).
        [System.NonSerialized] internal int treeValidationRuns;

        // revalidate false: the search field and the filters only change what is listed, so the last problem lists stay.
        // (A first rebuild with no validation yet still validates.)
        private void RebuildTreeList(bool revalidate = true)
        {
            if (listArea == null || projectData == null)
                return;

            Vector2 savedScroll = listArea.scrollOffset;
            listArea.Clear();
            foreignControlsCache.Clear();
            // Fresh problem lists for the warning icons and the "Has warnings" filter (the same check as the Menus tab).
            if (revalidate || !haveValidation)
            {
                ValidateProject();
                haveValidation = true;
                treeValidationRuns++;
            }

            bool filterOn = TreeFilterActive;
            HashSet<string> visibleGroups = null;
            int totalItems = 0;
            int shownItems = 0;
            PrepareTreeFilter();
            if (filterOn)
                visibleGroups = ComputeTreeVisibleGroups(out totalItems, out shownItems);
            UpdateTreeCountLabel(filterOn, shownItems, totalItems);

            List<object> rootItems = TreeVisibleItems("");

            var root = new VisualElement();
            var rootBar = new VisualElement();
            StyleMainMenuBar(rootBar);
            var rootTitle = new Label(RootMenuTitle());
            StyleMainMenuTitle(rootTitle);
            rootTitle.tooltip = "Drop a menu, toggle or preset here to put it in the root menu.";
            rootBar.Add(rootTitle);
            rootBar.Add(MakeRowSpacer());
            Label rootSlots = MakeSlotsLabel(null);
            StyleMainMenuCount(rootSlots);
            rootBar.Add(rootSlots);
            {
                Label rootOutside = MakeOutsideCountLabel(null);
                if (rootOutside != null)
                    rootBar.Add(rootOutside);
                var rootDescriptor = avatarRoot != null ? AvatarDescriptorUtility.GetDescriptor(avatarRoot) : null;
                rootBar.Add(MakeShowMenuButton(rootDescriptor != null ? rootDescriptor.expressionsMenu : null));
            }
            MakeDropTarget(rootBar, "");
            KeepTreeBackground(rootBar, ToggleTweakStyle.Shade);
            root.Add(rootBar);

            var rootChildren = new VisualElement();
            rootChildren.style.marginLeft = TreeIndent;
            root.Add(rootChildren);

            treeChildrenOf.Clear();
            treeChildrenOf[""] = rootChildren;
            FillMenuTree(rootChildren, visibleGroups, BuildTreeGroupNode);

            foreach (object item in rootItems)
                rootChildren.Add(TagTreeRow(BuildTreeItemRow(item), ItemId(item)));
            foreach (GameObjectToggleBuilder.ForeignControl outside in TreeOutsideItems(null))
                rootChildren.Add(BuildTreeOutsideRow(outside));
            // Menus and items sit in the shared order, mixed (the Menus tab draws the same order).
            foreach (KeyValuePair<string, VisualElement> entry in treeChildrenOf)
                ReorderTreeChildren(entry.Value, entry.Key);

            listArea.Add(root);
            VisualElement external = filterOn ? null : BuildExternalTreeSection();
            if (external != null)
                listArea.Add(external);
            listArea.Add(BuildRulesSection());
            EnsureDropLine();
            UpdateApplyAllDot();

            if (savedScroll.y > 0f)
                RestoreListScroll(listArea, savedScroll);
        }

        // The box that holds the rows of each menu in the Tree Menu tab (menu id, "" = root), filled while the tree is built.
        private readonly Dictionary<string, VisualElement> treeChildrenOf = new Dictionary<string, VisualElement>();

        private static VisualElement TagTreeRow(VisualElement row, string id)
        {
            row.userData = id;
            return row;
        }

        // Puts the menu nodes and item rows (tagged with their id) of one box in the shared order. Rows without a tag
        // (controls from outside the tool) stay at the end.
        private void ReorderTreeChildren(VisualElement container, string menuId)
        {
            var tagged = new Dictionary<string, VisualElement>();
            var others = new List<VisualElement>();
            foreach (VisualElement child in container.Children())
            {
                string id = child.userData as string;
                if (id != null && !tagged.ContainsKey(id))
                    tagged[id] = child;
                else
                    others.Add(child);
            }
            if (tagged.Count < 2)
                return;
            var ordered = new List<VisualElement>();
            foreach (string id in GameObjectToggleBuilder.MenuChildrenOrder(projectData, menuId))
            {
                VisualElement element;
                if (tagged.TryGetValue(id, out element))
                {
                    ordered.Add(element);
                    tagged.Remove(id);
                }
            }
            ordered.AddRange(tagged.Values);
            container.Clear();
            foreach (VisualElement element in ordered)
                container.Add(element);
            foreach (VisualElement element in others)
                container.Add(element);
        }

        private delegate VisualElement TreeGroupNodeBuilder(ToggleGroup group, int depth, out VisualElement children);

        // Adds the menu nodes in display order (Tree Menu and Animation tabs): each sub-menu goes into the children box of
        // its parent node, top menus into rootChildren. visibleGroups (null = all): the menus to show while filtering.
        private void FillMenuTree(VisualElement rootChildren, HashSet<string> visibleGroups, TreeGroupNodeBuilder buildNode)
        {
            // containers[depth] = where the sub-menus of the latest menu at that depth go.
            var containers = new List<VisualElement>();
            foreach (KeyValuePair<ToggleGroup, int> entry in GetGroupsInDisplayOrder())
            {
                ToggleGroup group = entry.Key;
                int depth = entry.Value;
                if (visibleGroups != null && !visibleGroups.Contains(group.Id))
                    continue;
                if (containers.Count > depth)
                    containers.RemoveRange(depth, containers.Count - depth);
                VisualElement parentBox = depth > 0 && containers.Count >= depth ? containers[depth - 1] : rootChildren;

                VisualElement children;
                VisualElement groupNode = buildNode(group, depth, out children);
                groupNode.userData = group.Id;
                parentBox.Add(groupNode);
                while (containers.Count < depth)
                    containers.Add(rootChildren);
                containers.Add(children);
            }
        }

        // One menu: its bar (grip, folder icon, fold arrow, name, slots) and, below it, its items and sub-menus.
        private VisualElement BuildTreeGroupNode(ToggleGroup group, int depth, out VisualElement children)
        {
            ToggleGroup captured = group;
            bool folded = !TreeFilterActive && treeFolded.Contains(captured.Id);

            // The padding of this node is the gap that accepts a dragged menu (before or after this menu).
            var node = new VisualElement();
            node.style.paddingTop = GroupGap / 2f;
            node.style.paddingBottom = GroupGap / 2f;

            VisualElement header = MakeTreeGroupHeader(depth);

            header.Add(MakeDragGrip("Drag to move this menu.\nDrop it on another menu to move the menu into it, or on the 'Root menu' bar to move it to the root menu.",
                captured, () => captured.groupName));
            // No folder icon here: the fold arrow already marks a menu, and the row stays short on the left.
            header.Add(MakeFoldButton(folded, () =>
            {
                if (!treeFolded.Remove(captured.Id))
                    treeFolded.Add(captured.Id);
                RebuildTreeList();
            }));

            Label name = MakeTreeName(string.IsNullOrEmpty(captured.groupName) ? "(no name)" : captured.groupName,
                true, "Show this menu in the Menus tab.",
                () => JumpFromTree(captured.Id, captured.parentGroupId));
            header.Add(name);

            // Right side, left to right: slots, "!", outside count, magnifier, red remove (the spacer pushes them to the edge).
            header.Add(MakeRowSpacer());
            Label slots = MakeSlotsLabel(captured);
            slots.style.marginLeft = 4;
            header.Add(slots);
            // The same "!" as the Menus tab: problems in this menu or in the menus and toggles inside it.
            VisualElement groupWarning = MakeGroupWarning(captured);
            if (groupWarning != null)
                header.Add(groupWarning);
            Label outsideCount = MakeOutsideCountLabel(captured);
            if (outsideCount != null)
                header.Add(outsideCount);
            header.Add(MakeShowMenuButton(captured.subMenu));
            AddDeleteMenuButton(header, captured);

            MakeDropTarget(header, captured.Id);
            KeepTreeBackground(header, ToggleTweakStyle.MenuBarBgAt(depth));
            node.Add(header);
            MakeGroupGapTarget(node, captured, depth);

            children = new VisualElement();
            children.style.marginLeft = TreeIndent;
            children.style.display = folded ? DisplayStyle.None : DisplayStyle.Flex;
            node.Add(children);
            treeChildrenOf[captured.Id] = children;

            if (!folded)
            {
                foreach (object item in TreeVisibleItems(captured.Id))
                    children.Add(TagTreeRow(BuildTreeItemRow(item), ItemId(item)));
                foreach (GameObjectToggleBuilder.ForeignControl outside in TreeOutsideItems(captured))
                    children.Add(BuildTreeOutsideRow(outside));
            }
            return node;
        }

        // The empty bar of a menu node in the Tree Menu and Animation tabs (the caller adds the fold arrow, name, ...).
        private VisualElement MakeTreeGroupHeader(int depth)
        {
            var header = new VisualElement();
            StyleGroupBox(header, depth);
            ToggleTweakUi.Row(header);
            header.style.backgroundColor = ToggleTweakStyle.MenuBarBgAt(depth);
            ToggleTweakUi.Pad(header, 2, 4, 2, 2);
            header.style.overflow = Overflow.Hidden;
            return header;
        }

        // A small grey 'N outside' label for a menu that holds controls Toggle Tweak did not make (null when none).
        private Label MakeOutsideCountLabel(ToggleGroup group)
        {
            int count = CachedForeignControls(group).Count;
            if (count == 0)
                return null;
            var label = new Label(count + " outside");
            label.tooltip = CountText(count, "control", "controls") + " in this menu file " + (count == 1 ? "is" : "are") + " not in Toggle Tweak. Turn on 'Show Hidden' to see them.";
            label.style.fontSize = 10;
            label.style.color = ToggleTweakStyle.Grey;
            label.style.marginLeft = 4;
            label.style.flexShrink = 0;
            return label;
        }

        // A control of the avatar's menu file that is not in Toggle Tweak. Dim and read only: no drag, no drop, no Undo.
        // Click: show the menu file that holds it (for a sub-menu control, the sub-menu file).
        private VisualElement BuildTreeOutsideRow(GameObjectToggleBuilder.ForeignControl item)
        {
            VRCExpressionsMenu.Control control = item.control;
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.marginTop = 1;
            ToggleTweakUi.Pad(row, 1, 3, 1, 3);
            row.style.overflow = Overflow.Hidden;
            row.style.backgroundColor = ToggleTweakStyle.BoxTint;
            row.style.opacity = 0.55f;
            ToggleTweakStyle.Round(row, 3);

            string pageName = item.page != null ? item.page.name : "?";
            var badge = new Label("outside");
            badge.tooltip = "Not in Toggle Tweak. It is in the menu file '" + pageName + "'. Read only.";
            badge.style.fontSize = 10;
            badge.style.backgroundColor = ToggleTweakStyle.NameChip;
            badge.style.color = ToggleTweakStyle.LightGrey;
            ToggleTweakUi.Pad(badge, 1, 4, 1, 4);
            badge.style.marginRight = 4;
            badge.style.flexShrink = 0;
            ToggleTweakStyle.Round(badge, 3);
            row.Add(badge);

            string typeText;
            switch (control.type)
            {
                case VRCExpressionsMenu.Control.ControlType.Toggle: typeText = "Toggle"; break;
                case VRCExpressionsMenu.Control.ControlType.Button: typeText = "Button"; break;
                case VRCExpressionsMenu.Control.ControlType.RadialPuppet: typeText = "Radial"; break;
                case VRCExpressionsMenu.Control.ControlType.SubMenu: typeText = "Sub-menu"; break;
                case VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet: typeText = "2-Axis"; break;
                default: typeText = "4-Axis"; break;
            }
            string tip = "Not in Toggle Tweak. It is in the menu file '" + pageName + "'. Read only. Click to show the file.";
            UnityEngine.Object target = item.page;
            if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu != null)
            {
                target = control.subMenu;
                tip += "\n" + CountText(control.subMenu.controls != null ? control.subMenu.controls.Count : 0, "control", "controls") + " inside.";
            }
            string display = string.IsNullOrEmpty(control.name) ? "(no name)" : control.name;
            row.Add(MakeTreeName(display + " (" + typeText + ")", false, tip, () =>
            {
                if (target == null)
                    return;
                UnityEditor.EditorUtility.FocusProjectWindow();
                AssetShow.Show(target);
            }));
            row.Add(MakeRowSpacer());
            row.Add(MakeStatusDot(ToggleTweakStyle.Grey, "Outside Toggle Tweak"));
            return row;
        }

        // A toggle or preset: grip, kind badge, name and the status dot (the text is the tooltip).
        private VisualElement BuildTreeItemRow(object item)
        {
            var toggle = item as ToggleConfiguration;
            var preset = item as PresetConfiguration;

            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.marginTop = 1;
            ToggleTweakUi.Pad(row, 1, 3, 1, 3);
            row.style.overflow = Overflow.Hidden;
            row.style.backgroundColor = ToggleTweakStyle.BoxTint;
            ToggleTweakStyle.Round(row, 3);

            string displayName;
            string groupId;
            string key;
            Color dotColor;
            string dotTip;
            if (toggle != null)
            {
                row.Add(MakeKindBadge(toggle));
                displayName = toggle.toggleName;
                groupId = toggle.groupId;
                key = toggle.Id;
                bool applied = !IsPendingToggle(toggle);
                dotColor = applied ? ToggleTweakStyle.Green : ToggleTweakStyle.Orange;
                dotTip = GetStatusText(toggle);
            }
            else
            {
                row.Add(MakePresetBadge(preset));
                displayName = preset.presetName;
                groupId = preset.groupId;
                key = preset.Id;
                dotColor = !preset.NeedsApply ? ToggleTweakStyle.Green : ToggleTweakStyle.Orange;
                dotTip = !preset.NeedsApply ? "Applied" : "Not applied";
            }

            row.Add(MakeTreeName(string.IsNullOrEmpty(displayName) ? "(no name)" : displayName, false,
                toggle != null ? "Show this toggle in the Menus tab." : "Show this preset in the Menus tab.", () => JumpFromTree(key, groupId)));
            // DBT / Layer chip (and the orange Sync chip) right after the name.
            if (toggle != null)
            {
                VisualElement dbtChip = MakeToggleChip(toggle, true);
                if (dbtChip != null)
                    row.Add(dbtChip);
            }
            // Right side, left to right: "?" (the problems), status dot, +R, magnifier. The spacer pushes them to the edge.
            row.Add(MakeRowSpacer());
            if (toggle != null)
            {
                // The same "!" as the Menus tab (tooltip = the problems).
                VisualElement warning = MakeToggleWarning(toggle);
                if (warning != null)
                    row.Add(warning);
            }
            row.Add(MakeStatusDot(dotColor, dotTip));
            if (toggle != null && toggle.kind == ToggleKind.Toggle)
                row.Add(MakeQuickRuleButton(toggle));
            if (toggle != null)
                row.Add(MakeTreePingButton(toggle));

            MakeReorderTarget(row, item);
            return WrapWithRuleLines(row, toggle);
        }

        // The magnifier of a toggle row: pings the first object the toggle changes (read at click time, never selects).
        private Button MakeTreePingButton(ToggleConfiguration toggle)
        {
            Button ping = ToggleTweakUi.MakePingButton(() =>
            {
                List<UnityEngine.Object> now = TreePingTargets(toggle);
                return now.Count > 0 ? now[0] : null;
            });
            int count = TreePingTargets(toggle).Count;
            if (count > 1)
                ping.tooltip = "Show the first of the " + count + " objects of this toggle in the Hierarchy";
            ping.style.marginLeft = 4;
            return ping;
        }

        // The distinct objects (renderers for material actions) of a toggle's actions, in action order.
        private List<UnityEngine.Object> TreePingTargets(ToggleConfiguration toggle)
        {
            var targets = new List<UnityEngine.Object>();
            if (avatarRoot == null || toggle.actions == null)
                return targets;
            foreach (ToggleAction action in toggle.actions)
            {
                if (action == null)
                    continue;
                bool material = action.actionType == ToggleActionType.MaterialProperty || action.actionType == ToggleActionType.MaterialSwap;
                UnityEngine.Object target = material
                    ? (UnityEngine.Object)GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath)
                    : GameObjectToggleBuilder.ResolveTarget(avatarRoot, action.targetPath);
                if (target != null && !targets.Contains(target))
                    targets.Add(target);
            }
            return targets;
        }

        private static Label MakeTreeName(string text, bool bold, string tooltip, System.Action onClick)
        {
            var label = new Label(text);
            label.tooltip = tooltip;
            // Does not grow: the row's chips follow the name; a MakeRowSpacer pushes the row's controls (warning, status, buttons) to the right edge.
            ToggleTweakUi.Flex(label, 0, 1);
            label.style.minWidth = 0;
            ToggleTweakUi.Ellipsis(label, true);
            if (bold)
            {
                label.style.unityFontStyleAndWeight = FontStyle.Bold;
                label.style.fontSize = 13;
            }
            label.RegisterCallback<ClickEvent>(evt => onClick());
            return label;
        }

        // MakeDropTarget clears the background when a drag leaves. This puts the bar color back.
        private static void KeepTreeBackground(VisualElement element, Color color)
        {
            element.RegisterCallback<DragLeaveEvent>(evt => element.style.backgroundColor = color);
            element.RegisterCallback<DragExitedEvent>(evt => element.style.backgroundColor = color);
            element.RegisterCallback<DragPerformEvent>(evt => element.style.backgroundColor = color);
        }

        // Click on an item: go to the Menus tab, unfold the menus that hold it (from groupId up to the root menu),
        // scroll to its row and highlight it for a short time. The Menus search and filter are cleared.
        private void JumpFromTree(string key, string groupId)
        {
            if (string.IsNullOrEmpty(key) || projectData == null)
                return;

            // The click happens inside the tree. The tab is changed after the event is finished.
            rootVisualElement.schedule.Execute(() =>
            {
                bool changed = false;
                var seen = new HashSet<string>();
                string current = groupId;
                while (!string.IsNullOrEmpty(current) && seen.Add(current))
                {
                    ToggleGroup parentGroup = GameObjectToggleBuilder.FindGroup(projectData, current);
                    if (parentGroup == null)
                        break;
                    if (parentGroup.collapsed)
                    {
                        parentGroup.collapsed = false;
                        changed = true;
                    }
                    current = parentGroup.parentGroupId;
                }
                if (changed)
                    MarkDirty();

                searchText = "";
                statusFilter = 0;
                SelectTab("");
                RebuildContent();
                ScrollListToRow(key);

                rootVisualElement.schedule.Execute(() =>
                {
                    VisualElement element;
                    if (!rowElements.TryGetValue(key, out element) || element == null)
                        return;
                    StyleColor original = element.style.backgroundColor;
                    element.style.backgroundColor = ToggleTweakStyle.FlashOrange;
                    element.schedule.Execute(() => element.style.backgroundColor = original).ExecuteLater(1500);
                }).ExecuteLater(300);
            });
        }
    }
}

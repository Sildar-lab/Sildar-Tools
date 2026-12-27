using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The Toggle Tweak window, parts of the Menus tab list (moved from ToggleTweakWindow.cs, code-cleanup): the box of a
    // menu's items after a sub-menu (BuildGroupRunRow), slot count and status of a menu, the main menu header, the root
    // box, the icon field, small layout helpers (MakeFixedPopup, SizeFixed, CountText) and the card status text (GetStatusText).
    public partial class ToggleTweakWindow
    {
        // The items of a menu that come after one of its sub-menus (shared order): a box of their own below that sub-menu,
        // at the level of the menu, dropping into it works like on the menu's own box. Null when the search hides them all.
        private VisualElement BuildGroupRunRow(ToggleGroup group, int depth, List<object> run)
        {
            List<object> items = VisibleItems(run);
            if (items.Count == 0)
                return null;

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.paddingTop = GroupGap / 2f;
            row.style.paddingBottom = GroupGap / 2f;
            for (int level = 0; level < depth; level++)
                row.Add(MakeGuide());

            var box = new Box();
            StyleMenuGroupBox(box);
            MakeDropTarget(box, group.Id);
            row.Add(box);
            foreach (object item in items)
            {
                VisualElement itemBox = BuildMenuItem(item);
                itemBox.style.marginLeft = MenuChildIndent;
                itemBox.style.marginRight = MenuChildIndent;
                box.Add(itemBox);
            }
            return row;
        }


        // The "Slots 2 / 8" label of a menu. One calculation for the menu bar and the Tree Menu tab.
        // group = null is the root menu (its controls: root toggles and presets, and the menus whose parent is the root).
        private Label MakeSlotsLabel(ToggleGroup group)
        {
            string groupId = group != null ? group.Id : "";
            // Menu space: the group's sub-menus and toggles (planned, also not applied yet) and the
            // controls in its menu file that Toggle Tweak did not make.
            int subMenus = projectData.groups.Count(g => g != null && g != group && (g.parentGroupId ?? "") == groupId);
            int directToggles = projectData.toggles.Where(t => t != null && (t.groupId ?? "") == groupId).Sum(GameObjectToggleBuilder.MenuSlotsOf) +
                                projectData.presets.Count(p => p != null && (p.groupId ?? "") == groupId);
            int foreign = GameObjectToggleBuilder.CountForeignControls(projectData, group, avatarRoot);
            int used = subMenus + directToggles + foreign;
            int max = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.MAX_CONTROLS;
            var slotsLabel = new Label("Slots " + used + " / " + max +
                                       (used > max ? (group == null ? " - 'More' menu will be added" : " - too many items") : used == max ? " (full)" : ""));
            slotsLabel.tooltip = "Sub-menus: " + subMenus + ", toggles and presets: " + directToggles +
                                 (foreign > 0 ? ", other controls already in the menu file: " + foreign : "") +
                                 ". A menu page has " + max + " slots. " + (group == null ? "With more, Apply adds a 'More' menu." : "When it is full, you are asked to make a '" + OverflowGroupName + "' sub-menu.");
            slotsLabel.style.flexShrink = 0;
            slotsLabel.style.marginLeft = 6;
            if (used > max)
                slotsLabel.style.color = ToggleTweakStyle.Orange;
            return slotsLabel;
        }

        // The right side of line 2 of a menu bar, in this order (ADR docs/adr/2026-11-23-tt-buttons-next-to-their-content.md, menu bar exception): warning, status dot, Apply, "+", "++", red "-".
        // The icon field sits on line 1 (BuildGroupBar).
        private void AddGroupStatus(VisualElement groupHeader, ToggleGroup group, VisualElement groupWarning)
        {
            ToggleGroup capturedGroup = group;

            // Status of the toggles of this group and its sub-groups.
            // Green = all applied. Orange = some are not. Grey = no toggles yet.
            HashSet<string> subtree = GetSubtreeGroupIds(group);
            List<ToggleConfiguration> inside = projectData.toggles.Where(t => t != null && subtree.Contains(t.groupId ?? "")).ToList();
            List<PresetConfiguration> presetsInside = projectData.presets.Where(p => p != null && subtree.Contains(p.groupId ?? "")).ToList();
            int count = inside.Count + presetsInside.Count;
            int appliedCount = inside.Count(t => !IsPendingToggle(t)) +
                               presetsInside.Count(p => !p.NeedsApply);

            if (groupWarning != null)
                groupHeader.Add(groupWarning);
            groupHeader.Add(MakeStatusDot(count == 0 ? ToggleTweakStyle.Grey
                : appliedCount == count ? ToggleTweakStyle.Green : ToggleTweakStyle.Orange));

            var applyMenu = MakeSmallButton("Apply",
                null,
                () => ApplyMenu(capturedGroup), 4f);
            ToggleTweakUi.StyleApplyButton(applyMenu);
            groupHeader.Add(applyMenu);

            AddPlusButton(groupHeader, capturedGroup);
            groupHeader.Add(MakeMenuMultiAddButton(capturedGroup));

            AddDeleteMenuButton(groupHeader, capturedGroup);
        }


        // The slim bar at the top of the Menus tab: name of the avatar's main menu and its slots. A menu, toggle or preset dropped here goes to the root menu.
        private VisualElement BuildMainMenuHeader()
        {
            var bar = new VisualElement();
            StyleMainMenuBar(bar);
            bar.style.marginBottom = 2;
            var title = new Label(RootMenuTitle());
            StyleMainMenuTitle(title);
            bar.Add(title);
            // Far right, left to right: green "+" (Menu, Toggle, Preset), blue "++", then Slots. Apply all is in the action bar.
            bar.Add(MakeRowSpacer());
            // Remove extras (clip extras of all cards) is a Check tab line (AddClipExtrasLine).
            Button plus = MakeAddButton(null);
            plus.style.height = 18;
            plus.style.marginTop = 0;
            plus.style.marginBottom = 0;
            bar.Add(plus);
            Button many = MakeMenuMultiAddButton(null);
            many.style.height = 18;
            many.style.marginTop = 0;
            many.style.marginBottom = 0;
            bar.Add(many);
            Label slots = MakeSlotsLabel(null);
            StyleMainMenuCount(slots);
            bar.Add(slots);
            MakeDropTarget(bar, "");
            Color shade = ToggleTweakStyle.Shade;
            bar.RegisterCallback<DragLeaveEvent>(evt => bar.style.backgroundColor = shade);
            bar.RegisterCallback<DragPerformEvent>(evt => bar.style.backgroundColor = shade);
            return bar;
        }

        // The root menu: toggles and presets that are not in any menu, listed after the menus. No header: the
        // main menu bar at the top is the drop place for the root. Returns null when there is nothing to show.
        private VisualElement BuildRootBox(List<object> pieces)
        {
            List<object> rootItems = VisibleItems(pieces);
            if (rootItems.Count == 0)
                return null;

            var rootBox = new VisualElement();
            rootBox.style.marginTop = 6;
            foreach (object item in rootItems)
                rootBox.Add(BuildMenuItem(item));
            MakeDropTarget(rootBox, "");
            return rootBox;
        }

        // Small field for an icon. You can drag a texture from the Project window onto it.
        private ObjectField MakeIconField(Texture2D current, string tooltip, Action<Texture2D> onChange)
        {
            var field = new ObjectField { objectType = typeof(Texture2D), allowSceneObjects = false, value = current };
            field.tooltip = tooltip;
            field.style.width = IconWidth;
            field.style.minWidth = IconWidth;
            field.style.maxWidth = IconWidth;
            field.style.flexShrink = 0;
            field.style.marginLeft = 0;
            field.style.marginRight = 4;
            // A pick leaves the picker open: the list is redrawn only after it closes, so the next pick still reaches a live field.
            Texture2D lastIcon = current;
            field.RegisterValueChangedCallback(evt =>
            {
                var picked = evt.newValue as Texture2D;
                if (picked == lastIcon)
                    return;
                lastIcon = picked;
                onChange(picked);
                RebuildListAfterPicker();
            });
            return field;
        }

        // The icon field with a camera button at its right: it opens the Icon Maker for this target. A saved picture goes
        // through the same onChange as a pick or a drop (one Undo step); the field shows it at once.
        private VisualElement MakeIconField(Texture2D current, string tooltip, Action<Texture2D> onChange, IconTarget target)
        {
            ObjectField field = MakeIconField(current, tooltip, onChange);
            if (target == null)
                return field;
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.flexShrink = 0;
            field.style.marginRight = 0;
            Button camera = ToggleTweakUi.MakeSmallButton("", "Make the icon from a photo of the avatar.", () =>
            {
                IconMakerWindow.Open(target, avatarRoot, projectData.assetRoot, saved =>
                {
                    field.SetValueWithoutNotify(saved);
                    onChange(saved);
                    RebuildListAfterPicker();
                }, field.value as Texture2D);
            }, 2f);
            StyleCameraButton(camera, CameraGapLeft);
            camera.style.marginRight = CameraGapRight;
            camera.name = "tt-icon-camera";
            if (avatarRoot == null || projectData == null)
            {
                camera.SetEnabled(false);
                camera.tooltip = "Needs an avatar with Toggle Tweak data.";
            }
            else if (string.IsNullOrEmpty(target.Key))
            {
                camera.SetEnabled(false);
                camera.tooltip = "Needs a saved toggle: its Id is empty.";
            }
            row.Add(field);
            row.Add(camera);
            return row;
        }

        // Lets an icon field (from MakeIconField with a target: a row of field + camera) shrink in a tight cell: the field gives
        // up width down to IconFieldMinWidth, the camera stays. Used by the Choice option chips, two per line.
        private static void LetIconFieldShrink(VisualElement iconField)
        {
            iconField.style.flexShrink = 1;
            if (iconField is ObjectField bare)
            {
                bare.style.flexShrink = 1;
                bare.style.minWidth = IconFieldMinWidth;
                return;
            }
            iconField.style.minWidth = IconFieldRowMinWidth;
            if (iconField.childCount > 0 && iconField[0] is ObjectField inner)
            {
                inner.style.flexShrink = 1;
                inner.style.minWidth = 0;
            }
        }

        // The area of a tab: it fills the window. "top" is its first row (no title); the caller adds its buttons and then adds the row.
        private static VisualElement MakeTabArea(out VisualElement top) { return ToolWindowChrome.MakeTabArea(out top); }

        // Collapse All / Expand All at the left of the Search field (CT rule: the fold buttons sit next to the list they fold).
        // filterBar is a BuildSearchFilterBar result; its first child is the toolbar row.
        private static VisualElement WithFoldButtons(VisualElement filterBar, Action onCollapse, Action onExpand)
        {
            InsertFoldAllButtons(filterBar[0], 0, onCollapse, onExpand);
            return filterBar;
        }

        // The "Clips" switch at the end of the Tree Menu search bar: on = the clips of each toggle (the old Animation tab),
        // off = the menu tree. Both views keep their own search, filter and fold state.
        private VisualElement WithClipsSwitch(VisualElement filterBar, bool clipsOn)
        {
            Toggle clips = ToggleTweakUi.MakeLabeledCheck("Clips", clipsOn);
            clips.tooltip = "Show the clips Toggle Tweak made for each toggle instead of the menu tree.";
            clips.style.flexShrink = 0;
            clips.style.marginLeft = 6;
            clips.RegisterValueChangedCallback(evt =>
            {
                SelectTab(evt.newValue ? "animation" : "tree");
                RebuildContent();
            });
            filterBar[0].Add(clips);
            return filterBar;
        }

        // A flexible gap in a row: what comes after it (a status dot, a count, a remove button) stays at the right edge.
        private static VisualElement MakeRowSpacer()
        {
            var spacer = new VisualElement();
            ToggleTweakUi.Flex(spacer, 1, 1);
            return spacer;
        }

        // Column that shares the free width with other flexible columns.
        private static void SizeFlexible(VisualElement element)
            => ToggleTweakUi.SizeFlexible(element);

        // Column with a fixed width that never grows or shrinks.
        private static void SizeFixed(VisualElement element, float width)
            => ToggleTweakUi.SizeFixed(element, width);

        // A PopupField with a fixed width that never shrinks. columnSize true uses the SizeFixed
        // column style (no grow, 2 px side margins) and then removes the left margin.
        private static PopupField<T> MakeFixedPopup<T>(List<T> list, int index, float width, string tooltip,
            System.Action<T> onChange, System.Func<T, string> format = null, bool columnSize = false)
        {
            var popup = format == null
                ? new PopupField<T>("", list, index)
                : new PopupField<T>("", list, index, format, format);
            if (columnSize)
            {
                SizeFixed(popup, width);
            }
            else
            {
                popup.style.width = width;
                popup.style.minWidth = width;
                popup.style.flexShrink = 0;
            }
            popup.style.marginLeft = 0;
            popup.tooltip = tooltip;
            popup.RegisterValueChangedCallback(evt => onChange(evt.newValue));
            return popup;
        }

        // Unity fields have built-in minimum widths (label and input). Remove them so the
        // field can shrink to the width the layout gives it.
        private static void RelaxMinWidth(VisualElement field)
            => ToggleTweakUi.RelaxMinWidth(field);

        // Text with a count and the right singular or plural word, for example 1 toggle or 3 toggles.
        internal static string CountText(int count, string one, string many)
        {
            return count + " " + (count == 1 ? one : many);
        }

        // Why a row is orange, for the tooltip of its name (dots have none, STYLE.md). Null when the dot says it all
        // (applied, or simply not applied yet; the help text says orange = press Apply).
        private string StatusReason(ToggleConfiguration toggle)
        {
            if (CountUnsupportedActions(toggle) > 0)
                return "Some actions are not used by " + (toggle.kind == ToggleKind.Puppet ? "puppets" : "Radial toggles") +
                       ". Remove them before Apply.";
            switch (GameObjectToggleBuilder.GetStatus(toggle, avatarRoot))
            {
                case ToggleStatus.NoActions:
                case ToggleStatus.InvalidActions:
                case ToggleStatus.MissingFromAvatar:
                    return GetStatusText(toggle) + ".";
                case ToggleStatus.Applied:
                    return IsOutOfDateApplied(toggle) ? "Changed after the last Apply. Apply again." : null;
                default:
                    return null;
            }
        }

        private string GetStatusText(ToggleConfiguration toggle)
        {
            switch (GameObjectToggleBuilder.GetStatus(toggle, avatarRoot))
            {
                case ToggleStatus.NoAvatar:
                    return "No avatar";
                case ToggleStatus.NoActions:
                    return "No actions";
                case ToggleStatus.InvalidActions:
                    return "Actions invalid";
                case ToggleStatus.Applied:
                    return IsOutOfDateApplied(toggle) ? "Apply again" : "Applied";
                case ToggleStatus.MissingFromAvatar:
                    return string.IsNullOrEmpty(toggle.layerName) ? "FX layer or DBT entry missing" : "FX layer missing";
                default:
                    return string.IsNullOrEmpty(toggle.parameterName) ? "Not applied" : "Apply again";
            }
        }
    }
}

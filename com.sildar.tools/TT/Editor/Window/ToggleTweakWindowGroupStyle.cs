using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Visual style helpers that make groups look different from toggles:
    // a colored header bar, a colored line for each nesting level, a folder icon,
    // and a rename-on-demand name.
    public partial class ToggleTweakWindow
    {
        private const float GuideWidth = 6f;


        private static readonly Color[] LevelColors =
        {
            ToggleTweakStyle.Blue,
            ToggleTweakStyle.GroupLevelOrange,
            ToggleTweakStyle.GroupLevelGreen,
            ToggleTweakStyle.GroupLevelViolet
        };

        private static Color GetLevelColor(int depth)
        {
            return LevelColors[Mathf.Abs(depth) % LevelColors.Length];
        }

        // Applies the group look to a group box: a blue line on the left.
        private static void StyleGroupBox(VisualElement box, int depth)
        {
            // Every menu and sub-menu has the blue line. Each level is 1 px thinner (4, 3, 2, then 1).
            box.style.borderLeftWidth = Mathf.Max(1, 4 - Mathf.Max(0, depth));
            box.style.borderLeftColor = ToggleTweakStyle.Blue;
            box.style.borderTopLeftRadius = 3;
            box.style.borderBottomLeftRadius = 3;
            ToggleTweakUi.Flex(box, 1, 1);
            box.style.minWidth = 0;
        }

        // Menus tab only: the box of a menu has NO line. Only the menu bar has the blue line (BuildGroupBar).
        // The Tree Menu and Animation tabs keep StyleGroupBox.
        private static void StyleMenuGroupBox(VisualElement box)
        {
            box.style.borderLeftWidth = 0;
            box.style.borderRightWidth = 0;
            box.style.borderTopWidth = 0;
            box.style.borderBottomWidth = 0;
            ToggleTweakUi.Pad(box, 0);
            ToggleTweakUi.Flex(box, 1, 1);
            box.style.minWidth = 0;
        }

        private const float MenuNameFontSize = 14f;
        private const float MainMenuSlotsFontSize = 12f;
        private const float MainMenuRowMinHeight = 26f;

        // The main menu row (Menus, Tree Menu and Animation tabs): the same look in all three.
        private static void StyleMainMenuBar(VisualElement bar)
        {
            ToggleTweakUi.Row(bar);
            bar.style.backgroundColor = ToggleTweakStyle.Shade;
            bar.style.borderLeftWidth = 4;
            bar.style.borderLeftColor = ToggleTweakStyle.Grey;
            ToggleTweakUi.Pad(bar, 2, 4, 2, 6);
            bar.style.minHeight = MainMenuRowMinHeight;
            bar.style.overflow = Overflow.Hidden;
        }

        private static void StyleMainMenuTitle(Label title)
        {
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.fontSize = MenuNameFontSize;
            title.style.unityTextAlign = TextAnchor.MiddleLeft;
            // Does not grow: every caller adds a MakeRowSpacer after the title, which pushes the bar's buttons and count to the right edge (ADR 2026-11-23).
            ToggleTweakUi.Flex(title, 0, 1);
            title.style.minWidth = 0;
            ToggleTweakUi.Margin(title, 0);
            ToggleTweakUi.Pad(title, 0);
            ToggleTweakUi.Ellipsis(title, true);
        }

        private static void StyleMainMenuCount(Label count)
        {
            count.style.fontSize = MainMenuSlotsFontSize;
            count.style.unityTextAlign = TextAnchor.MiddleRight;
            count.style.flexShrink = 0;
            ToggleTweakUi.Margin(count, 0, 0, 0, 6);
            ToggleTweakUi.Pad(count, 0);
            count.style.whiteSpace = WhiteSpace.NoWrap;
        }

        // Menus tab only: indent of the toggles, presets and the Parent row inside a menu (no line there).
        private const float MenuChildIndent = 4f;

        // Menus tab only: the header of a toggle or preset card. A dark grey, a little lighter than a menu bar of depth 0 (MenuBarBgAt),
        // so the menu rows stay stronger.
        private static Color CardHeaderBg => ToggleTweakUi.CardHeaderBg; // a property: follows the Editor theme

        // The dark menu bar. The blue line is on its left edge: 4, 3, 2, then 1 px by level.
        // It has two lines (see BuildGroupBar), so it is a column.
        private static void StyleGroupHeader(VisualElement header, int depth)
        {
            header.style.flexDirection = FlexDirection.Column;
            header.style.backgroundColor = ToggleTweakStyle.MenuBarBgAt(depth);
            header.style.borderLeftWidth = Mathf.Max(1, 4 - Mathf.Max(0, depth));
            header.style.borderLeftColor = ToggleTweakStyle.Blue;
            // A thin outline on the other three sides, like the toggle cards.
            header.style.borderTopWidth = 1;
            header.style.borderRightWidth = 1;
            header.style.borderBottomWidth = 1;
            header.style.borderTopColor = ToggleTweakStyle.FoldedBoxBorder;
            header.style.borderRightColor = ToggleTweakStyle.FoldedBoxBorder;
            header.style.borderBottomColor = ToggleTweakStyle.FoldedBoxBorder;
            ToggleTweakUi.Pad(header, 4, 4, 4, 3);
            ToggleTweakStyle.Round(header, 3);
        }

        // The space for each parent level, so the nesting stays visible
        // beside all the groups that are inside a parent group.
        private static VisualElement MakeGuide()
        {
            var guide = new VisualElement();
            guide.style.width = GuideWidth;
            guide.style.minWidth = GuideWidth;
            guide.style.flexShrink = 0;
            guide.style.marginTop = 0;
            guide.style.marginLeft = 0;
            guide.style.marginRight = 0;
            // No colored line: the guide only keeps the space that shows the nesting.
            return guide;
        }

        private static VisualElement MakeFolderIcon(int depth)
        {
            var image = new Image();
            Texture folder = EditorGUIUtility.IconContent("Folder Icon").image;
            image.image = folder;
            image.tooltip = "Menu (becomes a sub-menu)";
            ToggleTweakUi.Size(image, 16, 16);
            image.style.minWidth = 16;
            image.style.flexShrink = 0;
            image.style.marginRight = 3;
            image.style.unityBackgroundImageTintColor = GetLevelColor(depth);
            return image;
        }

        // Group name: bold text. A click on "Rename" (or a double click on the name)
        // changes it into a text field.
        private VisualElement BuildGroupNameElement(ToggleGroup group, int depth)
        {
            ToggleGroup captured = group;

            var holder = new VisualElement();
            ToggleTweakUi.Row(holder);
            ToggleTweakUi.Flex(holder, 1, 1);
            holder.style.minWidth = 0;

            var label = new Label(string.IsNullOrEmpty(group.groupName) ? "(no name)" : group.groupName);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            // Menu names are bigger than the toggle and preset text (11): menu 14, sub-menu 13.
            label.style.fontSize = depth <= 0 ? MenuNameFontSize : 13;
            label.style.flexShrink = 1;
            ToggleTweakUi.Ellipsis(label, true);
            label.tooltip = "This menu becomes a sub-menu with this name in the avatar's Expressions Menu.";

            var renameButton = MakeSmallButton("Rename", "Change the name of this menu.", null, 6f);
            renameButton.style.fontSize = 10;
            renameButton.style.paddingTop = 0;
            renameButton.style.paddingBottom = 0;
            renameButton.style.marginTop = 0;
            renameButton.style.marginBottom = 0;
            renameButton.style.height = 16;

            Action startRename = () =>
            {
                holder.Clear();
                var field = new TextField { value = captured.groupName, isDelayed = true };
                field.style.flexGrow = 1;
                field.style.minWidth = 0;
                bool done = false;
                field.RegisterValueChangedCallback(evt =>
                {
                    if (done) return;
                    done = true;
                    Undo.RecordObject(projectData, "Toggle Tweak: Rename Toggle Menu");
                    captured.groupName = evt.newValue;
                    MarkGroupNeedsApply(captured);
                    MarkDirty();
                    RebuildListAfterClick();
                });
                field.RegisterCallback<FocusOutEvent>(evt =>
                {
                    if (done) return;
                    done = true;
                    rootVisualElement.schedule.Execute(RebuildListAfterClick);
                });
                holder.Add(field);
                field.schedule.Execute(() => field.Focus());
            };

            renameButton.clicked += startRename;
            label.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.clickCount == 2)
                    startRename();
            });

            holder.Add(label);
            holder.Add(renameButton);
            return holder;
        }

        // A red "-" button for a row (Remove). The handler asks for confirmation before it removes anything.
        private static Button MakeRemoveButton(string tooltip, Action onClick)
            => ToggleTweakUi.MakeRemoveButton(tooltip, onClick);

        // The small grey "x" button that removes one row, action or option. Same size and colors everywhere.
        // Default margins suit action rows (4 px left gap, 5 px on the right); a Choice option chip passes its own.
        // The 5 px right gap = card header padding (2) + default button margin (3): the "x" right edge is flush with the red "-" above.
        private static Button MakeSmallRemoveButton(string tooltip, Action onClick, float marginLeft = 4f, float marginRight = 5f)
            => ToggleTweakUi.MakeSmallRemoveButton(tooltip, onClick, marginLeft, marginRight);

        // Moves the menu into another menu ("" = root menu).
        private void SetGroupParent(ToggleGroup group, string parentId)
        {
            if ((parentId ?? "") == (group.parentGroupId ?? ""))
                return;

            // A full menu offers a "-->" sub-menu (null = the user cancelled).
            string resolvedParent = ResolveGroupTarget(group, parentId ?? "");
            if (resolvedParent == null)
                return;

            Undo.RecordObject(projectData, "Toggle Tweak: Change Menu Parent");
            group.parentGroupId = resolvedParent;
            PlaceInSharedOrder(group.Id, resolvedParent, null, true);

            // The sub-menu control moves to the new parent on the next apply.
            MarkGroupNeedsApply(group);
            MarkDirty();
            RebuildList();
        }

        // The menu bar of a group, in two lines:
        // Line 1: [drag grip] [folder] [fold] [name] [Rename] [menu file field] [icon field] [Slots n / 8]; the two fields share the free width evenly.
        // Line 2: [parent menu] ... [warning] [dot] [Apply] [+] [++]  gap  [-]. It wraps as a last resort.
        // The blue line is on the left edge of the bar only.
        private VisualElement BuildGroupBar(ToggleGroup group, int depth)
        {
            ToggleGroup captured = group;
            var bar = new VisualElement();
            StyleGroupHeader(bar, depth);

            var top = new VisualElement();
            ToggleTweakUi.Row(top);
            top.style.minWidth = 0;

            // The grip is the drag handle of the menu: drop the menu onto another menu to put it inside,
            // or onto the main menu bar at the top to put it in the root menu.
            top.Add(MakeDragGrip("Drag to move this menu.\nDrop it on a menu or on the Root menu bar to move it inside.",
                captured, () => captured.groupName));
            top.Add(MakeFolderIcon(depth));
            top.Add(MakeFoldButton(group.collapsed, () => SetGroupCollapsed(captured, !captured.collapsed)));
            VisualElement nameElement = BuildGroupNameElement(captured, depth);
            ToggleTweakUi.Flex(nameElement, 0, 1);
            // The name keeps room for a short name + Rename, so the two fields on its right shrink first.
            nameElement.style.minWidth = 100;
            top.Add(nameElement);
            top.Add(BuildGroupMenuField(captured));
            // The icon field shares the free width of line 1 evenly with the menu file field (same grow, basis 0).
            VisualElement iconField = MakeGroupIconField(captured);
            iconField.style.width = StyleKeyword.Auto;
            iconField.style.maxWidth = StyleKeyword.None;
            ToggleTweakUi.Flex(iconField, 1, 1);
            iconField.style.flexBasis = 0;
            RelaxMinWidth(iconField);
            iconField.style.minWidth = 40;
            // With the camera button the row holds the field and the button: the field takes the shrinking, so the
            // button stays inside the row (a fixed 110 px field pushed it over "Slots").
            if (iconField.childCount > 1 && iconField[0] is UnityEditor.UIElements.ObjectField inner)
            {
                inner.style.width = StyleKeyword.Auto;
                inner.style.maxWidth = StyleKeyword.None;
                inner.style.minWidth = 0;
                ToggleTweakUi.Flex(inner, 1, 1);
                iconField.style.minWidth = IconFieldRowMinWidth;
            }
            iconField.style.height = 18;
            iconField.style.marginLeft = 6;
            iconField.style.marginRight = 6;
            top.Add(iconField);
            // Slots n / 8 at the very far right of line 1. It does not shrink or wrap.
            Label slotsLabel = MakeSlotsLabel(captured);
            slotsLabel.style.flexShrink = 0;
            slotsLabel.style.whiteSpace = WhiteSpace.NoWrap;
            top.Add(slotsLabel);
            bar.Add(top);

            RegisterRow(captured.Id, bar);

            // Line 2: parent name (left, shrinks first), the menu's buttons right after it, the red remove button at the far right.
            var line2 = new VisualElement();
            ToggleTweakUi.Row(line2);
            line2.style.minWidth = 0;
            line2.style.marginTop = 3;

            var left = new VisualElement();
            ToggleTweakUi.Row(left);
            ToggleTweakUi.Flex(left, 0, 100);
            left.style.minWidth = 0;
            left.style.overflow = Overflow.Hidden;
            // The parent name button stays visible when the menu is folded.
            // It starts under the folder icon of line 1 (grip width + grip margin).
            VisualElement parentButton = BuildGroupParentButton(captured);
            parentButton.style.marginLeft = GripWidth + 2f;
            left.Add(parentButton);
            line2.Add(left);

            var right = new VisualElement();
            ToggleTweakUi.Row(right);
            right.style.flexWrap = Wrap.Wrap;
            right.style.flexShrink = 1;
            // Auto pushes the buttons to the right side, next to the red remove button.
            right.style.marginLeft = StyleKeyword.Auto;
            line2.Add(right);
            AddGroupStatus(right, captured, MakeGroupWarning(captured));
            // The remove button (added last) leaves the group and sits at the right edge, a small gap after "++"
            // so it is harder to click by mistake.
            VisualElement remove = right.childCount > 0 ? right[right.childCount - 1] : null;
            if (remove is Button)
            {
                remove.RemoveFromHierarchy();
                remove.style.marginLeft = 12;
                remove.style.height = 18;
                remove.style.marginTop = 0;
                remove.style.marginBottom = 0;
                line2.Add(remove);
            }

            // The same height for all buttons of the line.
            foreach (VisualElement child in right.Children())
            {
                if (child is Button)
                {
                    child.style.height = 18;
                    child.style.marginTop = 0;
                    child.style.marginBottom = 0;
                }
            }
            bar.Add(line2);
            return bar;
        }

        // The "+" button that adds a control to the menu.
        private void AddPlusButton(VisualElement parent, ToggleGroup group)
        {
            parent.Add(MakeAddButton(group));
        }

        // The ONE grey "+" button for every menu bar and for the main menu row (group = null is the root).
        private Button MakeAddButton(ToggleGroup group)
        {
            Button plus = null;
            plus = new Button(() => ShowAddControlMenu(group, plus.worldBound)) { text = "+" };
            plus.tooltip = group == null ? "Add a Toggle, Preset or Menu, or open Eyes setup." : "Add a Toggle, Preset or Menu.";
            StyleBarButton(plus, ToggleTweakStyle.BarButtonGrey, Color.white);
            plus.style.paddingLeft = 0;
            plus.style.paddingRight = 0;
            ToggleTweakUi.SetButtonIcon(plus, "Toolbar Plus");
            return plus;
        }

        // The red "-" button (Remove): removes the menu with everything inside it from the avatar and the list, no files (after a confirmation).
        private void AddDeleteMenuButton(VisualElement parent, ToggleGroup group)
        {
            ToggleGroup captured = group;
            parent.Add(MakeRemoveButton(
                "Remove this menu and everything in it from the avatar and the list. Files stay. Asks first.",
                () => DeleteMenu(captured)));
        }

        // Same size and look rules for the "+" and "-" buttons of the menu bar.
        private static void StyleBarButton(Button button, Color background, Color textColor)
            => ToggleTweakUi.StyleBarButton(button, background, textColor);

        private void ShowAddControlMenu(ToggleGroup group, Rect bounds)
        {
            var menu = new GenericMenu();
            // The ONE add menu. group = null is the root: it uses the same handlers the old main-row "+" used.
            if (group == null)
            {
                menu.AddItem(new GUIContent("Toggle"), false, CreateToggle);
                menu.AddItem(new GUIContent("Preset"), false, AddPreset);
                menu.AddItem(new GUIContent("Menu"), false, CreateGroup);
                // Eyes setup (blink, headpat and eye poke reactions) lives here since Settings lost its button; same rule as before.
                menu.AddSeparator("");
                var eyes = new GUIContent("Eyes setup...");
                if (CanOpenBlinkSetup())
                    menu.AddItem(eyes, false, OpenBlinkSetup);
                else
                    menu.AddDisabledItem(eyes);
            }
            else
            {
                menu.AddItem(new GUIContent("Toggle"), false, () => CreateToggleIn(group));
                menu.AddItem(new GUIContent("Preset"), false, () => CreatePresetIn(group));
                menu.AddItem(new GUIContent("Menu"), false, () => CreateGroupIn(group));
            }
            menu.DropDown(bounds);
        }

        // The icon field of the sub-menu control (on the right of the menu bar, between the status dot and "+").
        private VisualElement MakeGroupIconField(ToggleGroup group)
        {
            ToggleGroup captured = group;
            VisualElement field = MakeIconField(
                captured.icon,
                "Icon in the menu. Drag a texture here. VRChat recommends 256x256 or smaller.",
                newIcon =>
                {
                    Undo.RecordObject(projectData, "Toggle Tweak: Change Menu Icon");
                    captured.icon = newIcon;
                    MarkGroupNeedsApply(captured);
                    MarkDirty();
                },
                IconTarget.For(projectData, captured));
            field.style.marginLeft = 4;
            return field;
        }

        // The parent menu of a menu ("Root menu" = the avatar's main menu), as a small name button.
        private VisualElement BuildGroupParentButton(ToggleGroup group)
        {
            ToggleGroup captured = group;
            // The shared menu picker. Cancelling the question about a full menu leaves the real parent in place,
            // and the button text is read again after the handler.
            return MakeMenuPicker(
                () => captured.parentGroupId ?? "",
                () =>
                {
                    List<string> choices = GetParentChoices(captured);
                    string now = captured.parentGroupId ?? "";
                    if (!choices.Contains(now))
                        choices.Add(now);
                    return choices;
                },
                newId => SetGroupParent(captured, newId ?? ""),
                12f);
        }

    }
}

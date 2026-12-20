using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The blue '++' (Add many at once) of the menu bars and of the main menu bar: opens the multi-pick windows in menu mode.
    // Add creates ONE new toggle per picked item in that menu (root for the main bar), each with exactly one action built like the
    // single add. Chooser: GameObjects, BlendShapes, Materials (property), Components (no Material swaps).
    // All toggles of one pick are made in ONE Undo step. A menu that has no more room stops the loop (ResolveRoomIn, which may offer
    // a '-->' sub-menu): one dialog tells how many were made. An item is skipped when a toggle of the same menu (or of its
    // '-->' sub-menus) already has an identical single action (SameAction).
    public partial class ToggleTweakWindow
    {
        // One toggle to create: name, its one action and the default state.
        private class MenuNewToggle
        {
            public string name;
            public ToggleAction action;
            public bool defaultEnabled = true;
        }

        // The grey '++' button of a menu bar (group = null: the main menu bar).
        private Button MakeMenuMultiAddButton(ToggleGroup group)
        {
            string groupId = group != null ? group.Id : "";
            Button button = null;
            button = new Button(() => ShowMenuMultiAddMenu(groupId, button.worldBound)) { text = "Cards" };
            button.tooltip = "Make one toggle card for each item you pick.";
            ToggleTweakUi.StyleBarButton(button, ToggleTweakStyle.BarButtonGrey, Color.white);
            // Hierarchy icon (same as the card button, Sildar 2026-11-28); text "Cards" stays only when the icon is missing.
            ToggleTweakUi.SetButtonIcon(button, "d_UnityEditor.HierarchyWindow");
            return button;
        }

        private void ShowMenuMultiAddMenu(string groupId, Rect bounds)
        {
            var menu = new GenericMenu();
            AddMultiKindItem(menu, "GameObjects...", true, () => OpenMenuGameObjectsPicker(groupId));
            AddMultiKindItem(menu, "BlendShapes...", true, () => OpenMenuBlendShapesPicker(groupId));
            AddMultiKindItem(menu, "Materials...", true, () => OpenMenuMaterialsPicker(groupId));
            AddMultiKindItem(menu, "Components...", true, () => OpenMenuComponentsPicker(groupId));
            menu.DropDown(bounds);
        }

        // The menu for an opener (group stays null for the main menu); false (and a dialog when the avatar is missing) when the picker cannot open.
        private bool MenuPickerReady(string groupId, out ToggleGroup group, out string menuName)
        {
            group = null;
            menuName = RootMenuTitle();
            if (string.IsNullOrEmpty(menuName))
                menuName = "the main menu";
            if (projectData == null)
                return false;
            if (avatarRoot == null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Select the avatar in the Settings tab first.", "OK");
                return false;
            }
            if (!string.IsNullOrEmpty(groupId))
            {
                group = GameObjectToggleBuilder.FindGroup(projectData, groupId);
                if (group == null)
                    return false;
                menuName = string.IsNullOrEmpty(group.groupName) ? "this menu" : group.groupName;
            }
            return true;
        }

        // True when a toggle of this menu (groupId "" = root) has exactly this one action already.
        private bool MenuHasSingle(string groupId, ToggleAction candidate)
        {
            if (projectData == null || projectData.toggles == null)
                return false;
            // The menu and its '-->' overflow sub-menus: a full menu puts new toggles there (ResolveRoomIn).
            var ids = new HashSet<string> { groupId ?? "" };
            ToggleGroup current = string.IsNullOrEmpty(groupId) ? null : GameObjectToggleBuilder.FindGroup(projectData, groupId);
            for (int guard = 0; current != null && guard < 16; guard++)
            {
                current = FindOverflowChild(current);
                if (current == null || !ids.Add(current.Id ?? ""))
                    break;
            }
            return projectData.toggles.Any(t => t != null && ids.Contains(t.groupId ?? "") && t.actions != null &&
                                                t.actions.Count == 1 && SameAction(t.actions[0], candidate));
        }

        private bool MenuPickIsUsable()
        {
            return this != null && projectData != null && avatarRoot != null;
        }

        // True (and the 'Nothing Added' dialog) when a pick can no longer be used: the picker became invalid, or the window,
        // data or avatar is gone.
        private bool MenuPickAborted(Func<bool> valid, int pickedCount)
        {
            if ((valid != null && !valid()) || !MenuPickIsUsable())
            {
                ReportNothingCreated(pickedCount);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ GameObjects

        private void OpenMenuGameObjectsPicker(string groupId)
        {
            ToggleGroup group;
            string menuName;
            if (!MenuPickerReady(groupId, out group, out menuName))
                return;
            Func<bool> valid = MakePickerValidity();
            Func<GameObject, bool> isAdded = go => MenuHasSingle(groupId, MakeGameObjectAction(go));
            List<MultiPickItem> items = MultiPickSources.BuildGameObjects(avatarRoot, isAdded);
            MultiPickWindow.Open("New toggles from GameObjects", "New toggles in " + menuName,
                "Check objects, then Add: one new toggle each. Use Selection checks what is selected in the Hierarchy.",
                items, picked => OnMenuGameObjectsPicked(groupId, picked, valid), null, valid);
        }

        private void OnMenuGameObjectsPicked(string groupId, List<MultiPickItem> picked, Func<bool> valid)
        {
            if (picked == null || MenuPickAborted(valid, picked.Count))
                return;
            var list = new List<MenuNewToggle>();
            foreach (MultiPickItem item in picked)
            {
                var go = item.payload as GameObject;
                if (go == null || !IsValidTarget(go))
                    continue;
                list.Add(new MenuNewToggle { name = go.name, action = MakeGameObjectAction(go), defaultEnabled = go.activeSelf });
            }
            CreateTogglesInMenu(groupId, list, picked.Count);
        }

        // ------------------------------------------------------------------ BlendShapes

        private void OpenMenuBlendShapesPicker(string groupId)
        {
            ToggleGroup group;
            string menuName;
            if (!MenuPickerReady(groupId, out group, out menuName))
                return;
            Func<bool> valid = MakePickerValidity();
            Func<string, string, bool> isAdded = (path, shape) => MenuHasSingle(groupId, MakeBlendShapeAction(path, shape));
            List<MultiPickItem> items = MultiPickSources.BuildBlendShapes(avatarRoot, isAdded);
            if (items.Count == 0)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar has no mesh with blend shapes to pick.", "OK");
                return;
            }
            MultiPickWindow.Open("New toggles from BlendShapes", "New toggles in " + menuName,
                "Check shapes (On 100, Off 0), then Add: one new toggle each. Checking a mesh checks all its shapes.",
                items, picked => OnMenuBlendShapesPicked(groupId, picked, valid), null, valid);
        }

        private void OnMenuBlendShapesPicked(string groupId, List<MultiPickItem> picked, Func<bool> valid)
        {
            if (picked == null || MenuPickAborted(valid, picked.Count))
                return;
            var list = new List<MenuNewToggle>();
            foreach (MultiPickItem item in picked)
            {
                var pick = item.payload as BlendShapePick;
                // The renderer must still be on the avatar.
                if (pick != null && GameObjectToggleBuilder.GetRenderer(avatarRoot, pick.targetPath) != null)
                    list.Add(new MenuNewToggle { name = pick.shapeName, action = MakeBlendShapeAction(pick.targetPath, pick.shapeName) });
            }
            CreateTogglesInMenu(groupId, list, picked.Count);
        }

        // ------------------------------------------------------------------ Components

        private void OpenMenuComponentsPicker(string groupId)
        {
            ToggleGroup group;
            string menuName;
            if (!MenuPickerReady(groupId, out group, out menuName))
                return;
            Func<bool> valid = MakePickerValidity();
            Func<GameObject, string, bool> isAdded = (go, type) => MenuHasSingle(groupId, MakeComponentAction(go, type, true));
            List<MultiPickItem> items = MultiPickSources.BuildComponents(avatarRoot, isAdded);
            if (items.Count == 0)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar has no components that can be turned on and off.", "OK");
                return;
            }
            // Footer: the mode for all new toggles (the single row's default is "On when on").
            bool[] activeWhenOn = { true };
            Action<VisualElement> footer = MakeComponentModeFooter("toggles", activeWhenOn);
            MultiPickWindow.Open("New toggles from Components", "New toggles in " + menuName,
                "Check components, then Add: one new toggle each. Use Selection checks those on the selected objects.",
                items, picked => OnMenuComponentsPicked(groupId, picked, activeWhenOn[0], valid), footer, valid);
        }

        private void OnMenuComponentsPicked(string groupId, List<MultiPickItem> picked, bool activeWhenOn, Func<bool> valid)
        {
            if (picked == null || MenuPickAborted(valid, picked.Count))
                return;
            var list = new List<MenuNewToggle>();
            foreach (MultiPickItem item in picked)
            {
                var component = item.payload as Component;
                if (component == null || !IsValidTarget(component.gameObject) || !GameObjectToggleBuilder.CanToggleComponent(component))
                    continue;
                string type = component.GetType().FullName;
                list.Add(new MenuNewToggle
                {
                    name = component.gameObject.name + " - " + GameObjectToggleBuilder.ComponentLabel(type),
                    action = MakeComponentAction(component.gameObject, type, activeWhenOn)
                });
            }
            CreateTogglesInMenu(groupId, list, picked.Count);
        }

        // ------------------------------------------------------------------ Materials (property)

        private void OpenMenuMaterialsPicker(string groupId)
        {
            ToggleGroup group;
            string menuName;
            if (!MenuPickerReady(groupId, out group, out menuName))
                return;
            Func<bool> valid = MakePickerValidity();
            Func<string, string, bool> isAdded = (path, property) => MenuHasSingle(groupId, MakeMaterialPropertyAction(path, "", property));
            MaterialsWindow.OpenAddMenu(projectData, avatarRoot, menuName, isAdded, result => OnMenuMaterialsPicked(groupId, result, valid), valid);
        }

        // One toggle per row (renderer and property). The row is built like OnMaterialsPicked does.
        private void OnMenuMaterialsPicked(string groupId, MaterialAddResult result, Func<bool> valid)
        {
            if (result == null || MenuPickAborted(valid, result.rows.Count))
                return;
            var list = new List<MenuNewToggle>();
            foreach (MaterialPropertyRow row in result.rows)
            {
                if (row == null || row.pick == null)
                    continue;
                // The renderer must still be on the avatar.
                Renderer renderer = GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, row.targetPath);
                if (renderer == null)
                    continue;
                ToggleAction action = MakeMaterialPropertyAction(row.targetPath,
                    GameObjectToggleBuilder.GetRendererTypeName(renderer) ?? row.rendererTypeName, row.property);
                MaterialPickValues.ApplyTo(action, row.pick);
                if (row.pick.isColor)
                {
                    UpdateColorKind(action, true, "");
                    action.onColor = row.pick.onColor;
                }
                string rendName = row.targetPath.Substring(row.targetPath.LastIndexOf('/') + 1);
                string propName = string.IsNullOrEmpty(row.pick.label) ? row.property : row.pick.label;
                list.Add(new MenuNewToggle { name = rendName + " " + propName, action = action });
            }
            CreateTogglesInMenu(groupId, list, result.rows.Count);
        }

        // ------------------------------------------------------------------ create

        private static void ReportNothingCreated(int pickedCount)
        {
            if (pickedCount > 0)
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Nothing was added: the menu or the avatar is gone, or the items are already in the menu as toggles.", "OK");
        }

        // The name, made unique among the toggles of this menu (" 2", " 3", ...).
        private string UniqueToggleNameIn(string groupId, string baseName)
        {
            string id = groupId ?? "";
            string name = string.IsNullOrEmpty(baseName) ? "New Toggle" : baseName;
            Func<string, bool> taken = n => projectData.toggles.Any(t => t != null && (t.groupId ?? "") == id && t.toggleName == n);
            if (!taken(name))
                return name;
            for (int i = 2; i < 10000; i++)
            {
                string candidate = name + " " + i;
                if (!taken(candidate))
                    return candidate;
            }
            return name;
        }

        // Makes one toggle per item in the menu (groupId empty = root), like CreateToggleIn does for one: room check (ResolveRoomIn),
        // defaults, the toggle shown, all in ONE Undo step, one redraw. Stops when the menu has no room.
        private void CreateTogglesInMenu(string groupId, List<MenuNewToggle> items, int pickedCount)
        {
            if (!MenuPickIsUsable() || items == null || items.Count == 0)
            {
                ReportNothingCreated(pickedCount);
                return;
            }
            ToggleGroup start = null;
            if (!string.IsNullOrEmpty(groupId))
            {
                start = GameObjectToggleBuilder.FindGroup(projectData, groupId);
                if (start == null)
                {
                    ReportNothingCreated(pickedCount);
                    return;
                }
            }

            int toMake = items.Count(i => i != null && i.action != null && !MenuHasSingle(groupId, i.action));
            if (toMake > 256)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, toMake + " toggles at once is too many (VRChat has 256 bits of synced parameters). Pick fewer items.", "OK");
                return;
            }
            if (toMake > 8)
            {
                string where = start != null ? "'" + start.groupName + "'" : "the main menu";
                string more = start != null ? " When the menu is full, sub-menus \"" + OverflowGroupName + "\" are offered." : " The main menu gets More pages.";
                if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Create " + toMake + " new toggles in " + where + "? Each one uses one synced parameter bit." + more,
                                                 "Create " + toMake, "Cancel"))
                    return;
            }

            const string undoName = "Toggle Tweak: Create Toggles";
            int created = 0;
            int notCreated = 0;
            bool full = false;
            string firstId = null;
            int undoGroup = UndoGroup.Begin(undoName);
            try
            {
                Undo.RecordObject(projectData, undoName);
                foreach (MenuNewToggle item in items)
                {
                    if (item == null || item.action == null)
                        continue;
                    // Already there as a single-action toggle of this menu: skipped (not counted).
                    if (MenuHasSingle(groupId, item.action))
                        continue;
                    if (full)
                    {
                        notCreated++;
                        continue;
                    }
                    // A full menu offers a "-->" sub-menu (may ask); the root menu has no limit here.
                    ToggleGroup room = start;
                    if (start != null && !ResolveRoomIn(start, null, out room))
                    {
                        full = true;
                        notCreated++;
                        continue;
                    }
                    string roomId = room != null ? room.Id : "";
                    var toggle = new ToggleConfiguration
                    {
                        toggleName = UniqueToggleNameIn(roomId, item.name),
                        defaultEnabled = item.defaultEnabled
                    };
                    toggle.actions.Add(item.action);
                    toggle.applied = false;
                    toggle.EnsureId();
                    toggle.collapsed = false;
                    if (room != null)
                    {
                        toggle.groupId = room.Id;
                        room.collapsed = false;
                    }
                    projectData.toggles.Add(toggle);
                    if (firstId == null)
                        firstId = toggle.Id;
                    created++;
                }
                if (created > 0)
                    MarkDirty();
            }
            finally
            {
                Undo.SetCurrentGroupName(undoName);
                Undo.CollapseUndoOperations(undoGroup);
            }

            if (created > 0)
                RevealNewRow(firstId);
            if (notCreated > 0)
            {
                // Nothing made: ResolveRoomIn already told the user why (or the user cancelled), no second dialog.
                if (created > 0)
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The menu is full: " + created + " created, " + notCreated + " not created (no room in the menu, or cancelled).", "OK");
            }
            else if (created == 0)
                ReportNothingCreated(pickedCount);
            else
                ReportAdded(created, pickedCount - created);
        }
    }
}

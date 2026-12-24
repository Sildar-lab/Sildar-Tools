using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The '++' button (Add many at once): a chooser of multi-selection windows that add several action rows to a toggle:
    // GameObjects, BlendShapes, Materials (the Materials window, on every card kind) and Components.
    // Material swaps have no multi-select (decision).
    public partial class ToggleTweakWindow
    {
        // The '++' button of the add-action row (always shown, plain look like the "+" buttons).
        private Button MakeMultiAddButton(ToggleConfiguration toggle)
        {
            string toggleId = toggle.Id;
            Button button = null;
            // Same plain look as the "+" buttons of the add row.
            button = MakeSmallButton("Rows", "Add a row for each item you pick.", () => ShowMultiAddMenu(toggleId, button.worldBound));
            // Hierarchy icon (same as the menu-bar button, Sildar 2026-11-28); text "Rows" stays only when the icon is missing.
            ToggleTweakUi.SetButtonIcon(button, "d_UnityEditor.HierarchyWindow");
            return button;
        }

        private ToggleConfiguration FindToggleForMultiAdd(string toggleId)
        {
            if (projectData == null || projectData.toggles == null || string.IsNullOrEmpty(toggleId))
                return null;
            return projectData.toggles.FirstOrDefault(x => x != null && x.Id == toggleId);
        }

        // The chooser: one item per kind. Kinds that are not ready (or not allowed for the card type) are disabled.
        private void ShowMultiAddMenu(string toggleId, Rect bounds)
        {
            ToggleConfiguration toggle = FindToggleForMultiAdd(toggleId);
            if (toggle == null)
                return;
            bool slider = toggle.kind == ToggleKind.Slider || toggle.kind == ToggleKind.Puppet;
            var menu = new GenericMenu();
            // Names only: a kind that does not fit the card is just greyed.
            AddMultiKindItem(menu, "GameObjects...", !slider, () => OpenGameObjectsPicker(toggleId));
            AddMultiKindItem(menu, "BlendShapes...", true, () => OpenBlendShapesPicker(toggleId));
            // Every card kind uses the same Add window; a Float card edits its rows' Off / On in the card.
            AddMultiKindItem(menu, "Materials...", true, () => OpenMaterialsPicker(toggleId));
            AddMultiKindItem(menu, "Components...", !slider, () => OpenComponentsPicker(toggleId));
            menu.DropDown(bounds);
        }

        private static void AddMultiKindItem(GenericMenu menu, string label, bool available, GenericMenu.MenuFunction onClick)
        {
            if (available && onClick != null)
                menu.AddItem(new GUIContent(label), false, onClick);
            else
                menu.AddDisabledItem(new GUIContent(label));
        }

        // ------------------------------------------------------------------ shared by the openers

        // The toggle for an opener; false (and a dialog when the avatar is missing) when the picker cannot open.
        private bool PickerReady(string toggleId, out ToggleConfiguration toggle)
        {
            toggle = FindToggleForMultiAdd(toggleId);
            if (toggle == null)
                return false;
            if (avatarRoot == null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Select the avatar in the Settings tab first.", "OK");
                return false;
            }
            return true;
        }

        // The rows of one kind the toggle already has (they are shown greyed in the picker).
        // The rows of this type the card has NOW (asked again while a picker is open; cached a quarter second, the picker
        // asks once per row; audit POP-8). Empty when the card is gone.
        private Func<List<ToggleAction>> LiveExisting(string toggleId, ToggleActionType type)
        {
            List<ToggleAction> cache = null;
            double cachedAt = -1;
            return () =>
            {
                double now = EditorApplication.timeSinceStartup;
                if (cache == null || now - cachedAt > 0.25)
                {
                    ToggleConfiguration live = projectData != null ? projectData.toggles.FirstOrDefault(t => t != null && t.Id == toggleId) : null;
                    cache = live != null ? ExistingOfType(live, type) : new List<ToggleAction>();
                    cachedAt = now;
                }
                return cache;
            };
        }

        private static List<ToggleAction> ExistingOfType(ToggleConfiguration toggle, ToggleActionType type)
        {
            return (toggle.actions ?? new List<ToggleAction>()).Where(a => a != null && a.actionType == type).ToList();
        }

        // The picker closes itself when the avatar or the project data is not the one it was opened for.
        private Func<bool> MakePickerValidity()
        {
            GameObject avatarAtOpen = avatarRoot;
            var dataAtOpen = projectData;
            return () => this != null && avatarAtOpen != null && avatarRoot == avatarAtOpen && projectData == dataAtOpen;
        }

        private static string ToggleNameOf(ToggleConfiguration toggle)
        {
            return string.IsNullOrEmpty(toggle.toggleName) ? "this toggle" : toggle.toggleName;
        }

        private static void ReportNothingAdded(int pickedCount, int addedCount)
        {
            if (pickedCount > 0 && addedCount == 0)
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Nothing was added: the toggle or the avatar is gone, or the rows are already in the toggle.", "OK");
        }

        // A short note over the window that fades: "3 added, 2 skipped" (skipped = already there or not usable).
        private void ReportAdded(int added, int skipped)
        {
            if (added > 0)
                ShowNotification(new GUIContent(added + " added" + (skipped > 0 ? ", " + skipped + " skipped" : "")));
        }

        // The common end of every picker: adds the rows and tells how many were added (or that nothing was).
        private void FinishPick(string toggleId, int pickedCount, List<ToggleAction> rows)
        {
            int added = AddActionsFromPicks(toggleId, rows);
            ReportNothingAdded(pickedCount, added);
            ReportAdded(added, pickedCount - added);
        }

        // ------------------------------------------------------------------ GameObjects

        private ToggleAction MakeGameObjectAction(GameObject target)
        {
            return new ToggleAction
            {
                actionType = ToggleActionType.GameObject,
                targetPath = AvatarDescriptorUtility.PathOf(target.transform, avatarRoot.transform)
            };
        }

        private void OpenGameObjectsPicker(string toggleId)
        {
            ToggleConfiguration toggle;
            if (!PickerReady(toggleId, out toggle))
                return;
            // Objects the toggle already uses as GameObject actions are shown checked and greyed.
            Func<List<ToggleAction>> existingNow = LiveExisting(toggleId, ToggleActionType.GameObject);
            Func<GameObject, bool> isAdded = go =>
            {
                List<ToggleAction> existing = existingNow();
                if (existing.Count == 0)
                    return false;
                ToggleAction candidate = MakeGameObjectAction(go);
                return existing.Any(a => SameAction(a, candidate));
            };
            List<MultiPickItem> items = MultiPickSources.BuildGameObjects(avatarRoot, isAdded);
            MultiPickWindow.Open("Add GameObjects", "Add GameObjects to " + ToggleNameOf(toggle),
                "Check the objects this toggle shows or hides. Use selection checks what is selected in the Hierarchy.",
                items, picked => OnGameObjectsPicked(toggleId, picked), null, MakePickerValidity());
        }

        private void OnGameObjectsPicked(string toggleId, List<MultiPickItem> picked)
        {
            if (picked == null)
                return;
            if (this == null || projectData == null || avatarRoot == null)
            {
                ReportNothingAdded(picked.Count, 0);
                return;
            }
            var rows = new List<ToggleAction>();
            foreach (MultiPickItem item in picked)
            {
                var go = item.payload as GameObject;
                if (go != null && IsValidTarget(go))
                    rows.Add(MakeGameObjectAction(go));
            }
            FinishPick(toggleId, picked.Count, rows);
        }

        // ------------------------------------------------------------------ BlendShapes

        // Same defaults as the single "+ BlendShape" (onValue 100, offValue 0 come from the ToggleAction class).
        private static ToggleAction MakeBlendShapeAction(string rendererPath, string shapeName)
        {
            return new ToggleAction
            {
                actionType = ToggleActionType.BlendShape,
                targetPath = rendererPath,
                blendShapeName = shapeName
            };
        }

        private void OpenBlendShapesPicker(string toggleId)
        {
            ToggleConfiguration toggle;
            if (!PickerReady(toggleId, out toggle))
                return;
            Func<List<ToggleAction>> existingNow = LiveExisting(toggleId, ToggleActionType.BlendShape);
            Func<string, string, bool> isAdded = (path, shape) =>
            {
                List<ToggleAction> existing = existingNow();
                if (existing.Count == 0)
                    return false;
                ToggleAction candidate = MakeBlendShapeAction(path, shape);
                return existing.Any(a => SameAction(a, candidate));
            };
            List<MultiPickItem> items = MultiPickSources.BuildBlendShapes(avatarRoot, isAdded);
            if (items.Count == 0)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar has no mesh with blend shapes to pick.", "OK");
                return;
            }
            MultiPickWindow.Open("Add BlendShapes", "Add BlendShapes to " + ToggleNameOf(toggle),
                "Check the shapes this toggle sets (On 100, Off 0). Checking a mesh checks all its shapes.",
                items, picked => OnBlendShapesPicked(toggleId, picked), null, MakePickerValidity());
        }

        private void OnBlendShapesPicked(string toggleId, List<MultiPickItem> picked)
        {
            if (picked == null)
                return;
            if (this == null || projectData == null || avatarRoot == null)
            {
                ReportNothingAdded(picked.Count, 0);
                return;
            }
            var rows = new List<ToggleAction>();
            foreach (MultiPickItem item in picked)
            {
                var pick = item.payload as BlendShapePick;
                // The renderer must still be on the avatar.
                if (pick != null && GameObjectToggleBuilder.GetRenderer(avatarRoot, pick.targetPath) != null)
                    rows.Add(MakeBlendShapeAction(pick.targetPath, pick.shapeName));
            }
            FinishPick(toggleId, picked.Count, rows);
        }

        // ------------------------------------------------------------------ Components

        // Like the single "+ Component" (ChooseFirstComponent): target path of the object and the component's full type name.
        private ToggleAction MakeComponentAction(GameObject target, string componentType, bool activeWhenOn)
        {
            return new ToggleAction
            {
                actionType = ToggleActionType.Component,
                targetPath = AvatarDescriptorUtility.PathOf(target.transform, avatarRoot.transform),
                componentType = componentType,
                activeWhenOn = activeWhenOn
            };
        }

        private void OpenComponentsPicker(string toggleId)
        {
            ToggleConfiguration toggle;
            if (!PickerReady(toggleId, out toggle))
                return;
            Func<List<ToggleAction>> existingNow = LiveExisting(toggleId, ToggleActionType.Component);
            Func<GameObject, string, bool> isAdded = (go, type) =>
            {
                List<ToggleAction> existing = existingNow();
                if (existing.Count == 0)
                    return false;
                ToggleAction candidate = MakeComponentAction(go, type, true);
                return existing.Any(a => SameAction(a, candidate));
            };
            List<MultiPickItem> items = MultiPickSources.BuildComponents(avatarRoot, isAdded);
            if (items.Count == 0)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar has no components that can be turned on and off.", "OK");
                return;
            }
            // Footer: the mode for all new rows (the single row's default is "On when on").
            bool[] activeWhenOn = { true };
            Action<VisualElement> footer = MakeComponentModeFooter("rows", activeWhenOn);
            MultiPickWindow.Open("Add Components", "Add Components to " + ToggleNameOf(toggle),
                "Check the components this toggle turns on and off. Use selection checks those on the selected objects.",
                items, picked => OnComponentsPicked(toggleId, picked, activeWhenOn[0]), footer, MakePickerValidity());
        }

        // The Components picker footer: one mode popup for all new items ("rows" or "toggles"), written to activeWhenOn[0].
        private static Action<VisualElement> MakeComponentModeFooter(string newItems, bool[] activeWhenOn)
        {
            return slot =>
            {
                var mode = new PopupField<string>("", new List<string> { EnableWhenOn, DisableWhenOn }, 0);
                mode.tooltip = "For all new " + newItems + ".\nOn when on: the component is on with the toggle.\nOff when on: it is off with the toggle.";
                mode.style.minWidth = 110;
                mode.RegisterValueChangedCallback(evt => activeWhenOn[0] = evt.newValue == EnableWhenOn);
                slot.Add(mode);
            };
        }

        private void OnComponentsPicked(string toggleId, List<MultiPickItem> picked, bool activeWhenOn)
        {
            if (picked == null)
                return;
            if (this == null || projectData == null || avatarRoot == null)
            {
                ReportNothingAdded(picked.Count, 0);
                return;
            }
            var rows = new List<ToggleAction>();
            foreach (MultiPickItem item in picked)
            {
                var component = item.payload as Component;
                if (component != null && IsValidTarget(component.gameObject) && GameObjectToggleBuilder.CanToggleComponent(component))
                    rows.Add(MakeComponentAction(component.gameObject, component.GetType().FullName, activeWhenOn));
            }
            FinishPick(toggleId, picked.Count, rows);
        }

        // ------------------------------------------------------------------ add

        // The same thing twice: same kind, same target and the same part (shape, property, slot or component type).
        private static bool SameAction(ToggleAction a, ToggleAction b)
        {
            if (a == null || b == null || a.actionType != b.actionType || a.targetPath != b.targetPath)
                return false;
            switch (a.actionType)
            {
                case ToggleActionType.BlendShape: return a.blendShapeName == b.blendShapeName;
                case ToggleActionType.MaterialProperty: return a.materialProperty == b.materialProperty;
                case ToggleActionType.MaterialSwap: return a.materialSlot == b.materialSlot;
                case ToggleActionType.Component: return a.componentType == b.componentType;
                default: return true;
            }
        }

        // Adds the rows to the toggle in ONE Undo step. Duplicates (SameAction) and kinds the card type cannot use are skipped.
        // Returns the number of rows added.
        private int AddActionsFromPicks(string toggleId, List<ToggleAction> rows)
        {
            ToggleConfiguration toggle = FindToggleForMultiAdd(toggleId);
            if (toggle == null || rows == null || rows.Count == 0)
                return 0;

            var fresh = new List<ToggleAction>();
            bool follows = toggle.liveSetup && GameObjectToggleBuilder.ReadLiveCard(projectData, toggle, avatarRoot).follows;
            foreach (ToggleAction row in rows)
            {
                if (row == null || IsUnsupportedForKind(toggle, row) || follows && IsUnusedWhenFollowing(row))
                    continue;
                if ((toggle.actions != null && toggle.actions.Any(a => SameAction(a, row))) || fresh.Any(a => SameAction(a, row)))
                    continue;
                fresh.Add(row);
            }
            if (fresh.Count == 0)
                return 0;

            const string undoName = "Toggle Tweak: Add Toggle Actions";
            int undoGroup = UndoGroup.Begin(undoName);
            try
            {
                Undo.RecordObject(projectData, undoName);
                if (toggle.actions == null)
                    toggle.actions = new List<ToggleAction>();
                foreach (ToggleAction row in fresh)
                {
                    if (toggle.kind == ToggleKind.Choice)
                        AssignNewRowChoiceValue(toggle, row);
                    else if (toggle.kind == ToggleKind.Puppet)
                        SeedPuppetRow(row, false);
                    toggle.actions.Add(row);
                }
                toggle.applied = false;
                MarkDirty();
            }
            finally
            {
                Undo.SetCurrentGroupName(undoName);
                Undo.CollapseUndoOperations(undoGroup);
            }
            RebuildList();
            return fresh.Count;
        }
    }
}

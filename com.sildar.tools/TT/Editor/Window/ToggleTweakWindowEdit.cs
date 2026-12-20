using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Editing a card with Undo: EditToggle (record, change, mark not applied, save, redraw), MarkGroupNeedsApply, and
    // keeping the Menus list scroll on the edited or new row (RevealNewRow, ScrollListToRow). The redraw waits while a
    // mouse button is down, so a click on a list button is not lost (RebuildListAfterClick).
    public partial class ToggleTweakWindow
    {
        // Changes one toggle with Undo, marks it as not applied, saves the data and redraws the list.
        // redraw = false: the caller draws the list later (a color picker is open and its swatch must stay).
        private void EditToggle(ToggleConfiguration toggle, string undoName, Action change, bool redraw = true)
        {
            Undo.RecordObject(projectData, undoName);
            change();
            toggle.applied = false;
            MarkDirty();
            if (redraw)
                RebuildListAfterClick();
        }

        // Same for a preset.
        private void EditToggle(PresetConfiguration preset, string undoName, Action change, bool redraw = true)
        {
            Undo.RecordObject(projectData, undoName);
            change();
            preset.applied = false;
            MarkDirty();
            if (redraw)
                RebuildListAfterClick();
        }

        // A typed field saves when it loses focus, and a mouse press on a button takes the focus. Drawing the list at
        // that moment replaced the pressed button (a menu's Apply, a preset's Apply) before the mouse came up, so that
        // first click did nothing. While a mouse button is down in the window the list is drawn after it comes up (the
        // click runs first); the edit itself is saved at once.
        // NonSerialized: a script reload keeps a window's private fields, but the root and its callbacks are new.
        [NonSerialized] private bool pointerHeld;
        [NonSerialized] private bool listRebuildAfterPointer;
        [NonSerialized] private bool pointerTrackingOn;
        private const long PointerRebuildFallbackMs = 3000;

        // Called from CreateGUI. The callbacks sit on the window root, so they stay when the content is drawn again.
        private void TrackPointerForListRebuild()
        {
            if (pointerTrackingOn)
                return;
            pointerTrackingOn = true;
            rootVisualElement.RegisterCallback<PointerDownEvent>(evt => pointerHeld = true, TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<PointerUpEvent>(evt => PointerReleased(), TrickleDown.TrickleDown);
            // A click into a text field sends no PointerUp up here (Unity 2022), only the older MouseUp.
            rootVisualElement.RegisterCallback<MouseUpEvent>(evt => PointerReleased(), TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<PointerCancelEvent>(evt => PointerReleased(), TrickleDown.TrickleDown);
            // A drag (card order, a texture onto an icon field) ends with a drop, not always with a PointerUp here.
            rootVisualElement.RegisterCallback<DragPerformEvent>(evt => PointerReleased(), TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<DragExitedEvent>(evt => PointerReleased(), TrickleDown.TrickleDown);
        }

        private void PointerReleased()
        {
            pointerHeld = false;
            if (listRebuildAfterPointer)
                rootVisualElement.schedule.Execute(FlushListRebuild);
        }

        private void RebuildListAfterClick()
        {
            if (!pointerHeld)
            {
                RebuildList();
                return;
            }
            if (listRebuildAfterPointer)
                return;
            listRebuildAfterPointer = true;
            // The mouse can come up outside the window (no PointerUp here): draw the list anyway a moment later.
            rootVisualElement.schedule.Execute(FlushListRebuild).StartingIn(PointerRebuildFallbackMs);
        }

        private void FlushListRebuild()
        {
            if (!listRebuildAfterPointer)
                return;
            listRebuildAfterPointer = false;
            pointerHeld = false;
            RebuildList();
        }

        // A change to a menu (name, icon, parent) must be applied again: mark the toggles and presets
        // of the menu and of the menus inside it as not applied (their menu controls use the menu data).
        private void MarkGroupNeedsApply(ToggleGroup group)
        {
            HashSet<string> subtree = GetSubtreeGroupIds(group);
            foreach (ToggleConfiguration member in projectData.toggles)
                if (member != null && subtree.Contains(member.groupId ?? ""))
                    member.applied = false;
            foreach (PresetConfiguration preset in projectData.presets)
                if (preset != null && subtree.Contains(preset.groupId ?? ""))
                    preset.applied = false;
        }

        // A new row (toggle, menu or preset): the search text and the filter must not hide it. The list is drawn,
        // then scrolled to the row.
        private void RevealNewRow(string key)
        {
            if (!string.IsNullOrEmpty(searchText) || statusFilter != 0)
            {
                searchText = "";
                statusFilter = 0;
                RebuildContent();
            }
            else
            {
                RebuildList();
            }
            ScrollListToRow(key);
        }

        private bool listRebuildWaitsForPicker;

        // The Unity object picker stays open after a pick. A rebuilt list would leave the picker bound to a field that
        // is gone, and the next pick would be lost. So the list is redrawn when the picker has closed.
        private void RebuildListAfterPicker()
        {
            if (listRebuildWaitsForPicker)
                return;
            listRebuildWaitsForPicker = true;
            IVisualElementScheduledItem wait = null;
            wait = rootVisualElement.schedule.Execute(() =>
            {
                if (IsObjectPickerOpen())
                    return;
                wait.Pause();
                listRebuildWaitsForPicker = false;
                RebuildList();
            }).Every(150);
        }

        private static bool IsObjectPickerOpen() => ToggleTweakUi.IsObjectPickerOpen();

        // A new ScrollView starts at the top. Put the old position back as soon as the content has its size
        // (a position set before that is cut to 0).
        private static void RestoreListScroll(ScrollView area, Vector2 offset)
        {
            EventCallback<GeometryChangedEvent> restore = null;
            restore = evt =>
            {
                area.contentContainer.UnregisterCallback(restore);
                area.scrollOffset = offset;
            };
            area.contentContainer.RegisterCallback(restore);
            area.schedule.Execute(() => area.scrollOffset = offset).ExecuteLater(30);
        }

        // A new row (a new toggle): scroll the list so the row is at the top of the view. The layout of the
        // rebuilt list is not ready at once, so the position is set again a little later.
        private void ScrollListToRow(string key)
        {
            rootVisualElement.schedule.Execute(() => ScrollListToRowNow(key)).ExecuteLater(60);
            rootVisualElement.schedule.Execute(() => ScrollListToRowNow(key)).ExecuteLater(250);
        }

        private void ScrollListToRowNow(string key)
        {
            if (listArea == null || !rowElements.TryGetValue(key, out VisualElement row) || row == null)
                return;
            float top = row.worldBound.y - listArea.contentContainer.worldBound.y;
            float max = Mathf.Max(0f, listArea.contentContainer.layout.height - listArea.contentViewport.layout.height);
            if (float.IsNaN(top) || float.IsNaN(max))
                return;
            listArea.scrollOffset = new Vector2(0f, Mathf.Clamp(top - 4f, 0f, max));
        }
    }
}

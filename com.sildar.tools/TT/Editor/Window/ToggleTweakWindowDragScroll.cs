using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Menus tab: while a toggle, preset or menu is dragged, the list scrolls by itself when the pointer is
    // within 40 px of its top or bottom edge. The nearer the edge, the faster. It stops when the drag ends,
    // is cancelled, or the list is built again. The drop rules are not touched.
    public partial class ToggleTweakWindow
    {
        private const float AutoScrollEdge = 40f;
        private const float AutoScrollSlowest = 3f;
        private const float AutoScrollFastest = 18f;
        // Without a drag update for this long, the drag is taken as finished.
        private const double AutoScrollStaleSeconds = 1.2;

        // AttachDrag calls this when a drag starts. The window that is open reacts.
        private static System.Action dragStartedHook;

        private IVisualElementScheduledItem autoScrollItem;
        private bool autoScrollActive;
        private bool autoScrollTrackersAdded;
        private float autoScrollPointerY = float.NaN;
        private double autoScrollLastSeen;

        // Called by CreateGUI. The callbacks sit on the window root, so the pointer is also followed above and below the list.
        private void SetUpDragAutoScroll()
        {
            dragStartedHook = OnDragStartedForAutoScroll;
            if (autoScrollTrackersAdded)
                return;
            autoScrollTrackersAdded = true;

            rootVisualElement.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                if (!autoScrollActive)
                    return;
                autoScrollPointerY = evt.mousePosition.y;
                autoScrollLastSeen = EditorApplication.timeSinceStartup;
            }, TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<DragPerformEvent>(evt => StopDragAutoScroll(), TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<DragExitedEvent>(evt => StopDragAutoScroll(), TrickleDown.TrickleDown);
        }

        // Called by OnDisable.
        private void ReleaseDragAutoScroll()
        {
            StopDragAutoScroll();
            if (dragStartedHook == (System.Action)OnDragStartedForAutoScroll)
                dragStartedHook = null;
        }

        private void OnDragStartedForAutoScroll()
        {
            // Only the Menus tab (not the Tree Menu and Animation tabs).
            if (listArea == null || listArea.panel == null || treeListActive || animListActive)
                return;

            StopDragAutoScroll();
            autoScrollActive = true;
            autoScrollPointerY = float.NaN;
            autoScrollLastSeen = EditorApplication.timeSinceStartup;
            autoScrollItem = listArea.schedule.Execute(AutoScrollTick).Every(16);
        }

        private void StopDragAutoScroll()
        {
            autoScrollActive = false;
            autoScrollPointerY = float.NaN;
            if (autoScrollItem != null)
            {
                autoScrollItem.Pause();
                autoScrollItem = null;
            }
        }

        private void AutoScrollTick()
        {
            if (!autoScrollActive)
                return;
            if (listArea == null || listArea.panel == null || treeListActive || animListActive ||
                EditorApplication.timeSinceStartup - autoScrollLastSeen > AutoScrollStaleSeconds)
            {
                StopDragAutoScroll();
                return;
            }
            if (float.IsNaN(autoScrollPointerY))
                return;

            Rect area = listArea.worldBound;
            float fromTop = autoScrollPointerY - area.yMin;
            float fromBottom = area.yMax - autoScrollPointerY;
            float direction = 0f;
            float closeness = 0f;
            if (fromTop < AutoScrollEdge)
            {
                direction = -1f;
                closeness = Mathf.Clamp01((AutoScrollEdge - fromTop) / AutoScrollEdge);
            }
            else if (fromBottom < AutoScrollEdge)
            {
                direction = 1f;
                closeness = Mathf.Clamp01((AutoScrollEdge - fromBottom) / AutoScrollEdge);
            }
            if (direction == 0f)
                return;

            float speed = Mathf.Lerp(AutoScrollSlowest, AutoScrollFastest, closeness);
            float maxY = Mathf.Max(0f, listArea.contentContainer.layout.height - listArea.contentViewport.layout.height);
            Vector2 offset = listArea.scrollOffset;
            offset.y = Mathf.Clamp(offset.y + direction * speed, 0f, maxY);
            listArea.scrollOffset = offset;
        }
    }
}

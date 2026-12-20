using System.Linq;
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Window code for drag grips, drag and drop targets and the move helpers.
    public partial class ToggleTweakWindow
    {
        private const string DragKey = "ToggleTweakToggle";

        private static bool IsDraggingToggle()
        {
            return DragAndDrop.GetGenericData(DragKey) is ToggleConfiguration;
        }

        private static bool IsDraggingPreset()
        {
            return DragAndDrop.GetGenericData(DragKey) is PresetConfiguration;
        }

        private const float GripWidth = 10f;
        // Left margin of the grip + badge of a toggle header and a preset header (the same left edge).
        private const float HeaderLeftMargin = 4f;

        // A press and a move of 6 pixels on "handle" starts a drag of "data".
        private static void AttachDrag(VisualElement handle, object data, Func<string> dragTitle)
        {
            bool pressed = false;
            Vector2 pressPosition = Vector2.zero;

            handle.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0)
                    return;
                pressed = true;
                pressPosition = evt.position;
                handle.CapturePointer(evt.pointerId);
            });

            handle.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!pressed || ((Vector2)evt.position - pressPosition).magnitude < 6f)
                    return;

                pressed = false;
                handle.ReleasePointer(evt.pointerId);

                DragAndDrop.PrepareStartDrag();
                DragAndDrop.SetGenericData(DragKey, data);
                DragAndDrop.objectReferences = new UnityEngine.Object[0];
                DragAndDrop.StartDrag(dragTitle());

                // Menus tab: the list scrolls by itself near its top and bottom edge during the drag.
                if (dragStartedHook != null)
                    dragStartedHook();
            });

            handle.RegisterCallback<PointerUpEvent>(evt =>
            {
                pressed = false;
                if (handle.HasPointerCapture(evt.pointerId))
                    handle.ReleasePointer(evt.pointerId);
            });
        }

        // The drag handle: six small dots (2 columns, 3 rows). Made of boxes, so it needs no font or image.
        private static VisualElement MakeDragGrip(string tooltip, object data, Func<string> dragTitle)
        {
            var grip = new VisualElement();
            grip.tooltip = tooltip;
            ToggleTweakUi.Size(grip, GripWidth, 16f);
            grip.style.minWidth = GripWidth;
            grip.style.flexShrink = 0;
            grip.style.flexDirection = FlexDirection.Row;
            grip.style.flexWrap = Wrap.Wrap;
            grip.style.alignContent = Align.Center;
            grip.style.justifyContent = Justify.Center;
            grip.style.marginRight = 2;
            for (int i = 0; i < 6; i++)
            {
                var dot = new VisualElement();
                dot.pickingMode = PickingMode.Ignore;
                ToggleTweakUi.Size(dot, 2, 2);
                ToggleTweakUi.Margin(dot, 1);
                dot.style.backgroundColor = ToggleTweakStyle.LightGrey;
                grip.Add(dot);
            }

            AttachDrag(grip, data, dragTitle);
            return grip;
        }

        // A drag grip, then a small colored letter badge that shows the type. Only the grip drags.
        private static VisualElement MakeDragBadge(string text, string tooltip, Color color, float marginLeft,
            object data, Func<string> dragTitle)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.flexShrink = 0;
            row.style.marginLeft = marginLeft;

            row.Add(MakeDragGrip("Drag to move.\nDrop it on a menu to put it inside, or on another row to change the order.", data, dragTitle));

            var badge = new Label(text);
            badge.tooltip = tooltip;
            ToggleTweakUi.Size(badge, BadgeWidth, 16f);
            badge.style.minWidth = BadgeWidth;
            badge.style.flexShrink = 0;
            badge.style.marginRight = 3;
            badge.style.unityTextAlign = TextAnchor.MiddleCenter;
            badge.style.unityFontStyleAndWeight = FontStyle.Bold;
            badge.style.color = Color.white;
            badge.style.backgroundColor = color;
            ToggleTweakStyle.Round(badge, 3);
            row.Add(badge);
            return row;
        }

        private void MovePresetToGroup(PresetConfiguration preset, string groupId)
        {
            groupId = groupId ?? "";
            if ((preset.groupId ?? "") == groupId)
                return;

            // The menu may be full: a "-->" sub-menu is offered (null = the user cancelled).
            string resolvedGroup = ResolveItemTarget(preset.groupId, groupId);
            if (resolvedGroup == null)
                return;

            Undo.RecordObject(projectData, "Toggle Tweak: Move Preset Menu");
            SetItemPlace(preset, resolvedGroup);
            PlaceInSharedOrder(preset.Id, resolvedGroup, null, true);
            MarkDirty();
            RebuildListAfterClick();
        }

        // ------------------------------------------------------------ reorder (drop before / after)

        // ONE blue line shows where a dragged toggle, preset or menu will land. It is a single element, so two lines
        // can never show at the same time. It sits in the list, at the top or bottom edge of the hovered element.
        private VisualElement sharedDropLine;

        // Makes the shared line and puts it at the end of the list (hidden). RebuildList clears the list, so this runs after it.
        private void EnsureDropLine()
        {
            if (listArea == null)
                return;
            if (sharedDropLine == null)
            {
                sharedDropLine = new VisualElement();
                sharedDropLine.pickingMode = PickingMode.Ignore;
                sharedDropLine.style.position = Position.Absolute;
                sharedDropLine.style.height = 3;
                sharedDropLine.style.backgroundColor = ToggleTweakStyle.DropLine;
                sharedDropLine.style.display = DisplayStyle.None;
            }
            if (sharedDropLine.parent != listArea.contentContainer)
                listArea.contentContainer.Add(sharedDropLine);
        }

        private void ShowDropLine(VisualElement element, bool after, float inset = 0f)
        {
            if (listArea == null || element == null)
                return;
            EnsureDropLine();
            Rect box = element.worldBound;
            Rect origin = listArea.contentContainer.worldBound;
            float y = (after ? box.yMax - inset : box.yMin + inset) - origin.yMin;
            sharedDropLine.style.left = box.xMin - origin.xMin;
            sharedDropLine.style.width = box.width;
            sharedDropLine.style.top = y - 1.5f;
            sharedDropLine.style.display = DisplayStyle.Flex;
        }

        private void HideDropLine(VisualElement element)
        {
            if (sharedDropLine != null)
                sharedDropLine.style.display = DisplayStyle.None;
        }

        // Accepts the drop as a move. At the drop the visual mode reads None, so it is set to Move first.
        private static void AcceptDragAsMove()
        {
            DragAndDrop.visualMode = DragAndDropVisualMode.Move;
            DragAndDrop.AcceptDrag();
        }

        // Unity ends its own drag handling about 0.2 s after a drop and undoes a change that was made before that
        // (seen in tests: a move made 1 ms after the drop was undone by itself, a move made 100 ms after stayed).
        // So the change of a drop runs a little later.
        private const long DropChangeDelayMs = 300;

        private void RunAfterDrop(System.Action change)
        {
            rootVisualElement.schedule.Execute(change).ExecuteLater(DropChangeDelayMs);
        }

        // A row inside a card (an action row or a preset row). It can only be dropped in the same list.
        private class RowDragData
        {
            public System.Collections.IList list;
            public object item;
        }

        private static VisualElement MakeRowGrip(System.Collections.IList list, object item, Func<string> dragTitle)
        {
            return MakeDragGrip("Drag to change the order of the rows.", new RowDragData { list = list, item = item }, dragTitle);
        }

        // A row of a card: drop a row of the SAME list on its top half to put it before, on its bottom half to put it after.
        // edit = how the owner records the change (EditToggle with Undo, applied = false, MarkDirty, RebuildList).
        private void MakeRowReorderTarget(VisualElement row, System.Collections.IList list, object item, Action<Action> edit)
        {
            Func<Vector2, bool> isAfter = mouse => row.WorldToLocal(mouse).y > row.layout.height * 0.5f;
            row.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                var dragged = DragAndDrop.GetGenericData(DragKey) as RowDragData;
                if (dragged == null)
                    return;
                evt.StopPropagation();
                if (dragged.list != list || dragged.item == item)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                    HideDropLine(row);
                    return;
                }
                DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                ShowDropLine(row, isAfter(evt.mousePosition));
            });
            row.RegisterCallback<DragLeaveEvent>(evt => HideDropLine(row));
            row.RegisterCallback<DragExitedEvent>(evt => HideDropLine(row));
            row.RegisterCallback<DragPerformEvent>(evt =>
            {
                var dragged = DragAndDrop.GetGenericData(DragKey) as RowDragData;
                if (dragged == null)
                    return;
                evt.StopPropagation();
                HideDropLine(row);
                if (dragged.list != list || dragged.item == item)
                    return;
                bool after = isAfter(evt.mousePosition);
                AcceptDragAsMove();
                object moved = dragged.item;
                RunAfterDrop(() => TryMoveInList(list, moved, item, after, edit));
            });
        }

        // Moves `moved` before (after = false) or after `target` inside the same list, through `edit` (Undo, applied = false,
        // redraw). Returns false when nothing moves (an item that is not in the list, or the drop would keep its place).
        internal static bool TryMoveInList(System.Collections.IList list, object moved, object target, bool after, Action<Action> edit)
        {
            int from = list.IndexOf(moved);
            int to = list.IndexOf(target);
            if (from < 0 || to < 0)
                return false;
            int dest = after ? to + 1 : to;
            if (dest == from || dest == from + 1)
                return false;
            edit(() =>
            {
                list.RemoveAt(from);
                list.Insert(dest > from ? dest - 1 : dest, moved);
            });
            return true;
        }

        // The toggle, radial, Choice card or preset that is being dragged (null for anything else, such as a menu).
        private static object GetDraggedItem()
        {
            object data = DragAndDrop.GetGenericData(DragKey);
            return data is ToggleConfiguration || data is PresetConfiguration ? data : null;
        }

        // A toggle or preset row: drop any toggle, radial, Choice card or preset on its top half to put it
        // before, on its bottom half to put it after. MoveItemBeside does the move.
        private void MakeReorderTarget(VisualElement box, object target)
        {
            Func<Vector2, bool> isAfter = mouse => box.WorldToLocal(mouse).y > box.layout.height * 0.5f;

            // A dragged sub-menu may also go beside this row (when its menu accepts the sub-menu); else the
            // menu box around the row gets the drop (sub-menu INTO that menu).
            System.Func<ToggleGroup> draggedGroupHere = () =>
            {
                var group = DragAndDrop.GetGenericData(DragKey) as ToggleGroup;
                return group != null && CanPlaceGroupInMenu(group, ItemGroupId(target)) ? group : null;
            };

            box.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                ToggleGroup draggedGroup = draggedGroupHere();
                if (draggedGroup != null)
                {
                    evt.StopPropagation();
                    DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                    ShowDropLine(box, isAfter(evt.mousePosition));
                    return;
                }
                object dragged = GetDraggedItem();
                if (dragged == null)
                    return;
                evt.StopPropagation();
                if (dragged == target)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                    HideDropLine(box);
                    return;
                }
                DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                ShowDropLine(box, isAfter(evt.mousePosition));
            });
            box.RegisterCallback<DragLeaveEvent>(evt => HideDropLine(box));
            box.RegisterCallback<DragExitedEvent>(evt => HideDropLine(box));
            box.RegisterCallback<DragPerformEvent>(evt =>
            {
                ToggleGroup draggedGroup = draggedGroupHere();
                if (draggedGroup != null)
                {
                    evt.StopPropagation();
                    HideDropLine(box);
                    bool groupAfter = isAfter(evt.mousePosition);
                    AcceptDragAsMove();
                    RunAfterDrop(() => MoveGroupBesideItem(draggedGroup, target, groupAfter));
                    return;
                }
                object dragged = GetDraggedItem();
                if (dragged == null)
                    return;
                evt.StopPropagation();
                HideDropLine(box);
                if (dragged == target)
                    return;
                bool after = isAfter(evt.mousePosition);
                AcceptDragAsMove();
                RunAfterDrop(() => MoveItemBeside(dragged, target, after));
            });
        }

        private const float GroupGap = 6f;

        // The gap between two menus: drop a menu there to put it before or after a menu. The padding of the row
        // is the gap (half above, half below), so a drop is accepted there. The shared blue line shows the place.
        private void MakeGroupGapTarget(VisualElement row, ToggleGroup target, int depth)
        {
            // -1 = top half of the gap, 1 = bottom half, 0 = not in the gap.
            System.Func<Vector2, int> zone = mouse =>
            {
                float y = row.WorldToLocal(mouse).y;
                float half = GroupGap / 2f;
                if (y < half) return -1;
                if (y > row.layout.height - half) return 1;
                return 0;
            };

            // Trickle down: the row sees every drag event first, so a menu drag over the gap is handled here.
            row.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                // A menu, or a toggle / radial / Choice card / preset (it goes into the menu of this sub-menu).
                var dragged = DragAndDrop.GetGenericData(DragKey) as ToggleGroup;
                object draggedItem = dragged == null ? GetDraggedItem() : null;
                int z = dragged != null || draggedItem != null ? zone(evt.mousePosition) : 0;
                if (z == 0)
                    return;
                evt.StopPropagation();
                bool allowed = draggedItem != null || CanPlaceGroupBeside(dragged, target);
                DragAndDrop.visualMode = allowed ? DragAndDropVisualMode.Move : DragAndDropVisualMode.Rejected;
                if (allowed)
                    ShowDropLine(row, z > 0, GroupGap / 4f);
                else
                    HideDropLine(row);
            }, TrickleDown.TrickleDown);
            row.RegisterCallback<DragLeaveEvent>(evt => HideDropLine(row));
            row.RegisterCallback<DragExitedEvent>(evt => HideDropLine(row));
            row.RegisterCallback<DragPerformEvent>(evt =>
            {
                var dragged = DragAndDrop.GetGenericData(DragKey) as ToggleGroup;
                object draggedItem = dragged == null ? GetDraggedItem() : null;
                int z = dragged != null || draggedItem != null ? zone(evt.mousePosition) : 0;
                if (z == 0)
                    return;
                HideDropLine(row);
                evt.StopPropagation();
                if (draggedItem != null)
                {
                    AcceptDragAsMove();
                    RunAfterDrop(() => MoveItemBesideGroup(draggedItem, target, z > 0));
                    return;
                }
                if (!CanPlaceGroupBeside(dragged, target))
                    return;
                AcceptDragAsMove();
                RunAfterDrop(() => MoveGroupBeside(dragged, target, z > 0));
            }, TrickleDown.TrickleDown);
        }

        // The dragged group goes next to the target, into the target's parent.
        private bool CanPlaceGroupBeside(ToggleGroup dragged, ToggleGroup target)
        {
            if (dragged == null || target == null || dragged == target)
                return false;
            return CanPlaceGroupInMenu(dragged, target.parentGroupId);
        }

        // True when the dragged group may stand in the menu ("" = root): its own menu, or one the Parent popup offers.
        private bool CanPlaceGroupInMenu(ToggleGroup dragged, string menuId)
        {
            if (dragged == null)
                return false;
            string parent = menuId ?? "";
            return parent == (dragged.parentGroupId ?? "") || GetParentChoices(dragged).Contains(parent);
        }

        // The dragged toggle, radial, Choice card or preset goes before or after a sub-menu, into the menu of that sub-menu.
        private void MoveItemBesideGroup(object dragged, ToggleGroup target, bool after)
        {
            if (dragged == null || target == null || !IsKnownItem(dragged))
                return;
            string menuId = target.parentGroupId ?? "";

            // The menu of the sub-menu may be full: a "-->" sub-menu is offered (null = the user cancelled).
            string resolvedGroup = ResolveItemTarget(ItemGroupId(dragged), menuId);
            if (resolvedGroup == null)
                return;

            Undo.RecordObject(projectData, dragged is PresetConfiguration ? "Toggle Tweak: Move Preset" : "Toggle Tweak: Move Toggle");
            SetItemPlace(dragged, resolvedGroup);
            PlaceInSharedOrder(ItemId(dragged), resolvedGroup, resolvedGroup == menuId ? target.Id : null, after);
            MarkDirty();
            RebuildList();
        }

        // The dragged group goes before or after a toggle or preset, into the menu of that item.
        private void MoveGroupBesideItem(ToggleGroup dragged, object target, bool after)
        {
            if (dragged == null || target == null || !IsKnownItem(target))
                return;
            string menuId = ItemGroupId(target) ?? "";
            if (!CanPlaceGroupInMenu(dragged, menuId))
                return;

            // The menu of the item may be full: a "-->" sub-menu is offered (null = the user cancelled).
            string resolvedParent = ResolveGroupTarget(dragged, menuId);
            if (resolvedParent == null)
                return;

            Undo.RecordObject(projectData, "Toggle Tweak: Move Menu");
            dragged.parentGroupId = resolvedParent;
            PlaceInSharedOrder(dragged.Id, resolvedParent, resolvedParent == menuId ? ItemId(target) : null, after);
            // Apply puts the sub-menu control in the new place.
            MarkGroupNeedsApply(dragged);
            MarkDirty();
            RebuildList();
        }

        // The ID of the group and of every group inside it (any depth).
        private HashSet<string> GetSubtreeGroupIds(ToggleGroup group)
        {
            var ids = new HashSet<string>();
            if (group == null)
                return ids;
            var queue = new Queue<ToggleGroup>();
            queue.Enqueue(group);
            while (queue.Count > 0)
            {
                ToggleGroup current = queue.Dequeue();
                if (current == null || !ids.Add(current.Id))
                    continue;
                foreach (ToggleGroup child in projectData.groups)
                    if (child != null && child.parentGroupId == current.Id)
                        queue.Enqueue(child);
            }
            return ids;
        }

        private void MoveGroupBeside(ToggleGroup dragged, ToggleGroup target, bool after)
        {
            if (!CanPlaceGroupBeside(dragged, target))
                return;

            // The parent of the target may be full: a "-->" sub-menu is offered (null = the user cancelled).
            string resolvedParent = ResolveGroupTarget(dragged, target.parentGroupId ?? "");
            if (resolvedParent == null)
                return;

            Undo.RecordObject(projectData, "Toggle Tweak: Move Menu");
            projectData.groups.Remove(dragged);
            int index = projectData.groups.IndexOf(target) + (after ? 1 : 0);
            projectData.groups.Insert(index, dragged);
            dragged.parentGroupId = resolvedParent;
            PlaceInSharedOrder(dragged.Id, resolvedParent, resolvedParent == (target.parentGroupId ?? "") ? target.Id : null, after);
            // Apply puts the sub-menu controls in the new order.
            MarkGroupNeedsApply(dragged);
            MarkDirty();
            RebuildList();
        }

        // True when the dragged group may go into the target ("" = root menu): same rules as the Parent
        // popup (no cycle, not too deep), and not its current parent.
        private bool CanDropGroup(ToggleGroup group, string targetId)
        {
            targetId = targetId ?? "";
            if (group == null || targetId == group.Id || targetId == (group.parentGroupId ?? ""))
                return false;
            return GetParentChoices(group).Contains(targetId);
        }

        private void MoveGroupToParent(ToggleGroup group, string parentId)
        {
            if (!CanDropGroup(group, parentId))
                return;

            // The new parent may be full: a "-->" sub-menu is offered (null = the user cancelled).
            string resolvedParent = ResolveGroupTarget(group, parentId ?? "");
            if (resolvedParent == null)
                return;

            Undo.RecordObject(projectData, "Toggle Tweak: Move Menu");
            group.parentGroupId = resolvedParent;
            PlaceInSharedOrder(group.Id, resolvedParent, null, true);
            // The sub-menu control moves to the new parent on the next apply.
            MarkGroupNeedsApply(group);
            MarkDirty();
            RebuildList();
        }

        // Makes a group box (or the Ungrouped box) accept a dragged toggle. groupId "" = ungrouped.
        private void MakeDropTarget(VisualElement box, string groupId)
        {
            Color highlight = ToggleTweakStyle.DropHighlight;

            // The box may carry its own fill (the main menu bar shade): put that back, not "no color".
            StyleColor saved = default;
            bool highlighted = false;
            System.Action restore = () =>
            {
                if (!highlighted)
                    return;
                highlighted = false;
                box.style.backgroundColor = saved;
            };

            box.RegisterCallback<DragEnterEvent>(evt =>
            {
                var draggedGroup = DragAndDrop.GetGenericData(DragKey) as ToggleGroup;
                if (IsDraggingToggle() || IsDraggingPreset() || (draggedGroup != null && CanDropGroup(draggedGroup, groupId)))
                {
                    if (!highlighted)
                        saved = box.style.backgroundColor;
                    highlighted = true;
                    box.style.backgroundColor = highlight;
                }
            });

            box.RegisterCallback<DragLeaveEvent>(evt => restore());
            box.RegisterCallback<DragExitedEvent>(evt => restore());

            box.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                var draggedGroup = DragAndDrop.GetGenericData(DragKey) as ToggleGroup;
                if (draggedGroup != null)
                {
                    DragAndDrop.visualMode = CanDropGroup(draggedGroup, groupId)
                        ? DragAndDropVisualMode.Move
                        : DragAndDropVisualMode.Rejected;
                    evt.StopPropagation();
                    return;
                }
                if (!IsDraggingToggle() && !IsDraggingPreset())
                    return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                evt.StopPropagation();
            });

            box.RegisterCallback<DragPerformEvent>(evt =>
            {
                restore();
                var draggedGroup = DragAndDrop.GetGenericData(DragKey) as ToggleGroup;
                if (draggedGroup != null)
                {
                    evt.StopPropagation();
                    if (!CanDropGroup(draggedGroup, groupId))
                        return;
                    AcceptDragAsMove();
                    RunAfterDrop(() => MoveGroupToParent(draggedGroup, groupId));
                    return;
                }

                var draggedPreset = DragAndDrop.GetGenericData(DragKey) as PresetConfiguration;
                if (draggedPreset != null)
                {
                    AcceptDragAsMove();
                    evt.StopPropagation();
                    RunAfterDrop(() => MovePresetToGroup(draggedPreset, groupId));
                    return;
                }

                var dragged = DragAndDrop.GetGenericData(DragKey) as ToggleConfiguration;
                if (dragged == null)
                    return;

                AcceptDragAsMove();
                evt.StopPropagation();

                // The list is rebuilt after the event is finished.
                RunAfterDrop(() => MoveToggleToGroup(dragged, groupId));
            });
        }

        private void MoveToggleToGroup(ToggleConfiguration toggle, string groupId)
        {
            groupId = groupId ?? "";
            if ((toggle.groupId ?? "") == groupId)
                return;

            // The group may be full: a "-->" sub-menu is offered (null = the user cancelled).
            string resolvedGroup = ResolveItemTarget(toggle.groupId, groupId);
            if (resolvedGroup == null)
                return;

            Undo.RecordObject(projectData, "Toggle Tweak: Move Toggle Menu");
            SetItemPlace(toggle, resolvedGroup);
            PlaceInSharedOrder(toggle.Id, resolvedGroup, null, true);
            MarkDirty();
            RebuildListAfterClick();
        }
    }
}

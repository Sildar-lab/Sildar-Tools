using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Full group menus. A VRChat menu has 8 slots. When an item (a toggle or a group) goes into a group menu
    // that is full, a message offers to create a sub-menu named "-->": the last item of the full menu moves
    // into it, and the new item goes there too. When the group already has a "-->" sub-menu, the item goes
    // into it without a message (the same check is made again for "-->").
    public partial class ToggleTweakWindow
    {
        public const string OverflowGroupName = "-->";

        private int GroupSlotsUsed(ToggleGroup group)
        {
            int subMenus = projectData.groups.Count(g => g != null && g != group && g.parentGroupId == group.Id);
            int toggles = projectData.toggles.Where(t => t != null && t.groupId == group.Id).Sum(GameObjectToggleBuilder.MenuSlotsOf) +
                          projectData.presets.Count(p => p != null && (p.groupId ?? "") == group.Id);
            return subMenus + toggles + GameObjectToggleBuilder.CountForeignControls(projectData, group);
        }

        private ToggleGroup FindOverflowChild(ToggleGroup group)
        {
            return projectData.groups.FirstOrDefault(g => g != null && g.parentGroupId == group.Id && g.groupName == OverflowGroupName);
        }

        private int GroupDepth(ToggleGroup group)
        {
            List<ToggleGroup> chain = GameObjectToggleBuilder.GetGroupChain(projectData, group, out _);
            return chain != null ? chain.Count : GameObjectToggleBuilder.MaxGroupDepth;
        }

        // Levels of groups inside this group (0 = no sub-groups).
        private int SubtreeHeight(ToggleGroup group)
        {
            int height = 0;
            foreach (ToggleGroup child in projectData.groups.Where(g => g != null && g.parentGroupId == group.Id))
                height = System.Math.Max(height, 1 + SubtreeHeight(child));
            return height;
        }

        // Finds the group where one more item can go. "group" null (root menu) is returned unchanged: the root menu
        // gets "More" pages on Apply. "movingGroup" is the group that is being moved, if any (it cannot go into itself).
        // Returns false when the user cancels, or when no sub-menu can be made.
        private bool ResolveRoomIn(ToggleGroup group, ToggleGroup movingGroup, out ToggleGroup result)
        {
            result = group;
            int max = VRCExpressionsMenu.MAX_CONTROLS;
            for (int guard = 0; result != null && guard < 16; guard++)
            {
                if (GroupSlotsUsed(result) < max)
                    return CheckGroupTarget(result, movingGroup);

                ToggleGroup next = FindOverflowChild(result);
                if (next != null)
                {
                    result = next;
                    continue;
                }

                ToggleGroup full = result;
                // The item that is shown last in the menu (the shared order), not the last toggle in the data list.
                // An item (toggle or preset) goes first as before; a sub-menu only when the menu has no item.
                List<object> pieces = MenuPieces(full.Id);
                object lastPiece = pieces.LastOrDefault(p => p is ToggleConfiguration || p is PresetConfiguration)
                    ?? pieces.LastOrDefault(p => p != movingGroup);
                ToggleConfiguration lastToggle = lastPiece as ToggleConfiguration;
                PresetConfiguration lastPreset = lastPiece as PresetConfiguration;
                ToggleGroup lastGroup = lastPiece as ToggleGroup;
                string lastName = lastToggle != null ? lastToggle.toggleName
                    : lastPreset != null ? lastPreset.presetName
                    : lastGroup != null ? lastGroup.groupName : null;

                if (GroupDepth(full) + 1 > GameObjectToggleBuilder.MaxGroupDepth ||
                    (lastToggle == null && lastPreset == null && lastGroup != null &&
                     GroupDepth(full) + 2 + SubtreeHeight(lastGroup) > GameObjectToggleBuilder.MaxGroupDepth))
                {
                    EditorUtility.DisplayDialog(
                        ToggleTweakUi.DialogTitle,
                        "The menu '" + full.groupName + "' is full (" + max + " / " + max + ") and cannot nest deeper (" +
                        GameObjectToggleBuilder.MaxGroupDepth + " levels). Use another menu.",
                        "OK");
                    return false;
                }

                if (lastName == null)
                {
                    EditorUtility.DisplayDialog(
                        ToggleTweakUi.DialogTitle,
                        "The menu '" + full.groupName + "' is full (" + max + " / " + max + ") and its controls were made " +
                        "outside Toggle Tweak. Use another menu.",
                        "OK");
                    return false;
                }

                bool create = EditorUtility.DisplayDialog(
                    ToggleTweakUi.DialogTitle,
                    "The menu '" + full.groupName + "' is full (" + max + " / " + max + ").\n\n" +
                    "Create sub-menu \"" + OverflowGroupName + "\" in '" +
                    full.groupName + "'? The last item ('" + lastName + "') and the new item go into it.",
                    "Create sub-menu \"" + OverflowGroupName + "\"",
                    "Cancel");
                if (!create)
                    return false;

                result = CreateOverflowGroup(full, lastToggle, lastGroup, lastPreset);
                return CheckGroupTarget(result, movingGroup);
            }
            return result == null || CheckGroupTarget(result, movingGroup);
        }

        // A moved group cannot go into itself or into one of its own sub-groups.
        private bool CheckGroupTarget(ToggleGroup target, ToggleGroup movingGroup)
        {
            if (movingGroup == null || target == null)
                return true;
            if (GameObjectToggleBuilder.CanBeParent(projectData, movingGroup, target))
                return true;
            EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                "The menu '" + movingGroup.groupName + "' cannot go into '" + target.groupName + "'. A menu cannot go into itself or into a menu inside it.", "OK");
            return false;
        }

        // Makes the "-->" sub-menu in a full group and moves the last item of the group into it.
        private ToggleGroup CreateOverflowGroup(ToggleGroup full, ToggleConfiguration lastToggle, ToggleGroup lastGroup,
            PresetConfiguration lastPreset = null)
        {
            Undo.RecordObject(projectData, "Toggle Tweak: Create Sub-menu " + OverflowGroupName);
            var overflow = new ToggleGroup { groupName = OverflowGroupName, parentGroupId = full.Id };
            overflow.EnsureId();
            projectData.groups.Add(overflow);

            if (lastToggle != null)
            {
                lastToggle.groupId = overflow.Id;
                lastToggle.applied = false;
            }
            else if (lastPreset != null)
            {
                lastPreset.groupId = overflow.Id;
                lastPreset.applied = false;
            }
            else if (lastGroup != null)
            {
                lastGroup.parentGroupId = overflow.Id;
                MarkGroupNeedsApply(lastGroup);
            }

            // The other toggles of the full group are sorted again on the next Apply.
            MarkGroupNeedsApply(full);

            MarkDirty();
            return overflow;
        }

        // The group ID where a toggle or preset that moves from "currentGroupId" into "groupId" ends up,
        // or null when the user cancels.
        private string ResolveItemTarget(string currentGroupId, string groupId)
        {
            groupId = groupId ?? "";
            if (groupId.Length == 0 || (currentGroupId ?? "") == groupId)
                return groupId;
            ToggleGroup group = GameObjectToggleBuilder.FindGroup(projectData, groupId);
            if (group == null)
                return groupId;
            ToggleGroup result;
            if (!ResolveRoomIn(group, null, out result))
                return null;
            return result != null ? result.Id : groupId;
        }

        // The parent ID where a group that moves into "parentId" ends up, or null when the user cancels.
        private string ResolveGroupTarget(ToggleGroup moving, string parentId)
        {
            parentId = parentId ?? "";
            if (parentId.Length == 0 || (moving.parentGroupId ?? "") == parentId)
                return parentId;
            ToggleGroup parent = GameObjectToggleBuilder.FindGroup(projectData, parentId);
            if (parent == null)
                return parentId;
            ToggleGroup result;
            if (!ResolveRoomIn(parent, moving, out result))
                return null;
            return result != null ? result.Id : parentId;
        }

    }
}

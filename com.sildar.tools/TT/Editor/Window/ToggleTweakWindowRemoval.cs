using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Window code for removing applied content from the avatar.
    public partial class ToggleTweakWindow
    {

        // The same closing lines for the confirmation of every red "-" button.
        private static string KeepFilesNote()
        {
            return "The files stay in the project. Use Clean up (Settings) to clean leftovers.";
        }

        // The red "-" button of a toggle (Remove): takes it off the avatar (if it is there) and removes it from the list.
        // No file is moved or deleted: the clips and menu files stay in the project.
        private void DeleteToggle(ToggleConfiguration toggle)
        {
            bool hasContent = GameObjectToggleBuilder.HasAppliedContent(toggle);
            if (hasContent && avatarRoot == null)
            {
                RequireAvatar(AvatarSelectMessage);
                return;
            }

            string details = ToggleRemoveDetails(toggle, hasContent);
            if (details == null)
                return;

            int presetUses = projectData.presets.Count(p => p != null && p.rows != null &&
                                                            p.rows.Any(r => r != null && r.targetToggleId == toggle.Id));
            string text = "Remove '" + toggle.toggleName + "' " + (hasContent ? "from the avatar and from the list?" : "from the list?") +
                          " " + KeepFilesNote() + "\n\n" + details;
            if (presetUses > 0)
                text += "\n\n" + CountText(presetUses, "preset uses", "presets use") + " this toggle. Their row will show a missing toggle.";
            text += "\n\nYou can undo this with Edit > Undo.";

            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Remove", "Cancel"))
                return;

            string message = "";
            if (hasContent && !GameObjectToggleBuilder.Remove(projectData, toggle, avatarRoot, out message, true, true))
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The toggle was not removed.\n\n" + message, "OK");
                ActionLog.Add("Remove Toggle", "Not removed: " + toggle.toggleName, ActionLevel.Error);
                return;
            }

            Undo.RecordObject(projectData, "Toggle Tweak: Remove Toggle");
            projectData.RememberBitWidth(toggle);
            projectData.toggles.Remove(toggle);
            MarkDirty();
            RebuildList();
            ActionLog.Add("Remove Toggle", "Removed '" + toggle.toggleName + "'.", ActionLevel.Ok);
        }

        // What the remove dialog of a toggle lists (the removal plan). Null = cannot remove (a dialog was shown).
        private string ToggleRemoveDetails(ToggleConfiguration toggle, bool hasContent)
        {
            if (!hasContent)
                return "Nothing of this toggle is on the avatar.";

            RemovalPlan plan = GameObjectToggleBuilder.BuildRemovalPlan(projectData, toggle, avatarRoot, true, true);
            if (!plan.HasErrors)
                return plan.ToText();
            EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot remove '" + toggle.toggleName + "'.\n\n" + plan.ToText(), "OK");
            return null;
        }

        // The red "-" button of a menu (Remove): takes the menu, the menus inside it, and all their toggles and presets
        // off the avatar and removes them from the list. No file is moved or deleted.
        private void DeleteMenu(ToggleGroup group)
        {
            HashSet<string> subtree = GetSubtreeGroupIds(group);
            List<ToggleGroup> groups = projectData.groups.Where(g => g != null && subtree.Contains(g.Id)).ToList();
            List<ToggleConfiguration> toggles = projectData.toggles.Where(t => t != null && subtree.Contains(t.groupId ?? "")).ToList();
            List<PresetConfiguration> presets = projectData.presets.Where(p => p != null && subtree.Contains(p.groupId ?? "")).ToList();
            List<ToggleConfiguration> toggleOnAvatar = toggles.Where(GameObjectToggleBuilder.HasAppliedContent).ToList();
            List<PresetConfiguration> presetOnAvatar = presets.Where(HasPresetOnAvatar).ToList();

            // A menu with a menu file also has a control in its parent menu: that control is removed with the avatar.
            if ((toggleOnAvatar.Count > 0 || presetOnAvatar.Count > 0 || groups.Any(g => g.subMenu != null)) && avatarRoot == null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Select the avatar in the Settings tab first. Its menu file must lose the control that opens this menu.", "OK");
                return;
            }

            if (!CanRemoveMenuItems(group, toggleOnAvatar))
                return;

            string text = "Remove the menu '" + group.groupName + "' and everything inside it from the avatar and from the list? " + KeepFilesNote() + "\n\n" +
                          "Menus (" + groups.Count + "): " + LimitedList(groups.Select(g => g.groupName), ", ") + "\n" +
                          "Toggles (" + toggles.Count + "): " + LimitedList(toggles.Select(t => t.toggleName), ", ") + "\n" +
                          "Presets (" + presets.Count + "): " + LimitedList(presets.Select(p => p.presetName), ", ") + "\n\n";
            if (toggleOnAvatar.Count + presetOnAvatar.Count > 0)
                text += "Their content on the avatar (FX layers, parameters, menu controls) is removed.\n\n";
            text += "You can undo this with Edit > Undo.";

            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Remove", "Cancel"))
                return;

            var parts = new MenuParts
            {
                groups = groups, toggles = toggles, presets = presets,
                togglesOnAvatar = toggleOnAvatar, presetsOnAvatar = presetOnAvatar
            };
            var failures = new List<string>();
            bool removed = RemoveMenuParts(projectData, avatarRoot, parts, failures);
            if (removed)
                MarkDirty();
            RebuildList();
            if (!removed)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "The menu was not removed. Nothing was changed: what was already removed from the avatar was put back.\n\n" +
                    "Some items could not be removed from the avatar:\n\n" + string.Join("\n\n", failures.ToArray()), "OK");
                ActionLog.Add("Remove Menu", "Not removed: " + group.groupName, ActionLevel.Error);
                return;
            }
            Debug.Log("Toggle Tweak: removed the menu '" + group.groupName + "' (menus: " + groups.Count + ", toggles: " + toggles.Count + ", presets: " + presets.Count + "). No file was moved.");
            ActionLog.Add("Remove Menu", "Removed '" + group.groupName + "' (menus: " + groups.Count + ", toggles: " + toggles.Count + ", presets: " + presets.Count + ").", ActionLevel.Ok);
        }

        // What Remove menu takes away: everything in the menu's subtree, and the parts of it that are on the avatar.
        internal class MenuParts
        {
            public List<ToggleGroup> groups;
            public List<ToggleConfiguration> toggles;
            public List<PresetConfiguration> presets;
            public List<ToggleConfiguration> togglesOnAvatar;
            public List<PresetConfiguration> presetsOnAvatar;
        }

        // Removes the parts from the avatar and then from the list, as one Undo step (the builder's own groups are merged in).
        // False when a part could not be removed from the avatar (each reason in failures): then the parts already removed
        // are undone, so the avatar still matches the list (review wave 2, TT 9).
        internal static bool RemoveMenuParts(ToggleTweakProjectData project, GameObject avatar, MenuParts parts, List<string> failures)
        {
            int undoGroup = UndoGroup.Begin("Toggle Tweak: Remove Menu");
            bool reverted = false;
            try
            {
                RemoveMenuPartsFromAvatar(project, avatar, parts, failures);
                if (failures.Count > 0)
                {
                    Undo.CollapseUndoOperations(undoGroup);
                    Undo.RevertAllDownToGroup(undoGroup);
                    reverted = true;
                    AssetDatabase.SaveAssets();
                    return false;
                }

                Undo.RecordObject(project, "Toggle Tweak: Remove Menu");
                foreach (ToggleConfiguration member in parts.toggles)
                {
                    project.RememberBitWidth(member);
                    project.toggles.Remove(member);
                }
                foreach (PresetConfiguration preset in parts.presets)
                    project.presets.Remove(preset);
                foreach (ToggleGroup member in parts.groups)
                    project.groups.Remove(member);
                EditorUtility.SetDirty(project);
                return true;
            }
            finally
            {
                if (!reverted)
                {
                    Undo.SetCurrentGroupName("Toggle Tweak: Remove Menu");
                    Undo.CollapseUndoOperations(undoGroup);
                }
            }
        }

        // False (after a dialog) when a toggle of the menu cannot be removed from the avatar. Nothing is changed here.
        private bool CanRemoveMenuItems(ToggleGroup group, List<ToggleConfiguration> toggleOnAvatar)
        {
            foreach (ToggleConfiguration member in toggleOnAvatar)
            {
                RemovalPlan plan = GameObjectToggleBuilder.BuildRemovalPlan(projectData, member, avatarRoot, true, true);
                if (plan.HasErrors)
                {
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                        "Cannot remove '" + group.groupName + "'. Nothing was changed.\n\n" + member.toggleName + ":\n" + plan.ToText(), "OK");
                    return false;
                }
            }
            return true;
        }

        // Presets first (their buttons must be gone first), then the toggles, then the menus themselves. Each part that
        // could not be removed adds its reason to failures.
        private static void RemoveMenuPartsFromAvatar(ToggleTweakProjectData project, GameObject avatar, MenuParts parts, List<string> failures)
        {
            foreach (PresetConfiguration preset in parts.presetsOnAvatar)
            {
                string presetMessage;
                if (!GameObjectToggleBuilder.RemovePreset(project, preset, avatar, out presetMessage, true))
                    failures.Add("Preset '" + preset.presetName + "': " + presetMessage);
            }
            foreach (ToggleConfiguration member in parts.togglesOnAvatar)
            {
                string message;
                if (!GameObjectToggleBuilder.Remove(project, member, avatar, out message, true, true))
                    failures.Add(member.toggleName + ": " + message);
            }
            string menuMessage;
            if (avatar != null && !GameObjectToggleBuilder.RemoveGroupMenus(project, parts.groups, avatar, out menuMessage, true))
                failures.Add(menuMessage);
        }
    }
}

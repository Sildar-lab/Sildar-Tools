using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // Avatar and Avatar Data asset of the window: Detect avatar (DetectAvatar), SetAvatar, SetProject, the pick of the Component Tweak
    // window (FollowAvatar), the avatar folder under Assets/Sildar/TT (MoveProjectFolder) and the menu field of a group (BuildGroupMenuField).
    public partial class ToggleTweakWindow : EditorWindow, IAvatarWindow
    {
        GameObject IAvatarWindow.ShownAvatar { get { return avatarRoot; } }

        // True while the window follows another one: drawing an older data file then does not upgrade it (RebuildContent).
        [NonSerialized] private bool following;

        // OnEnable: follows the other window from now on; a window that shows nothing takes its avatar.
        private void JoinAvatarPick()
        {
            AvatarPick.Changed += FollowAvatar;
            if (avatarRoot == null && projectData == null)
                FollowAvatar(null, AvatarPick.Shown(this));
        }

        private void LeaveAvatarPick()
        {
            AvatarPick.Changed -= FollowAvatar;
        }

        // Another window picked an avatar or changed the Setup section (AvatarPick): this one only looks. It shows the avatar's own data
        // or none, never gives data to an avatar (that stays for a pick by hand) and writes no file.
        private void FollowAvatar(object sender, GameObject avatar)
        {
            if (ReferenceEquals(sender, this))
                return;
            // Toggle Tweak can do nothing with an avatar without a Descriptor: the window keeps its own.
            if (avatar != null && AvatarDescriptorUtility.GetDescriptor(avatar) != null && (avatar != avatarRoot || projectData == null))
            {
                List<ToggleTweakProjectData> own = ToggleAssetManager.FindDataFor<ToggleTweakProjectData>(avatar);
                ToggleTweakProjectData next = projectData != null && own.Contains(projectData) ? projectData
                    : own.Count > 0 ? own[0] : null;
                if (avatar != avatarRoot || next != projectData)
                {
                    TogglePreview.Stop();
                    avatarRoot = avatar;
                    projectData = next;
                    avatarField?.SetValueWithoutNotify(avatar);
                    dataField?.SetValueWithoutNotify(next);
                    if (next != null)
                        next.EnsureIds();
                    // A window that opens has nothing drawn yet: CreateGUI does it.
                    if (content != null)
                    {
                        OpenSettingIfNeeded();
                        UpdateStatus();
                        UpdateActionBarAvatar();
                        following = true;
                        try { RebuildContent(); }
                        finally { following = false; }
                        ImportTargetChanged();
                    }
                }
            }
            setupBox?.Refresh();
        }

        private void DetectAvatar()
        {
            AvatarDescriptorUtility.DetectAvatar(SetAvatar, text => { if (statusLabel != null) { statusLabel.text = text; statusLabel.style.display = DisplayStyle.Flex; } },
                "No avatar found. Select the avatar or one of its children in the Hierarchy.");
        }

        // A pick by hand (Avatar field, Detect avatar): the other window follows.
        // A picked child counts as its avatar, like in Component Tweak; an object without a Descriptor above it stays (the status line says so).
        private void SetAvatar(GameObject avatar)
        {
            GameObject root = AvatarDescriptorUtility.FindAvatarRoot(avatar);
            ShowAvatar(root != null ? root : avatar);
            AvatarPick.Pick(this, avatarRoot);
        }

        private void ShowAvatar(GameObject avatar)
        {
            TogglePreview.Stop();
            // Another avatar (or no data yet): use THAT avatar's own data, or none. The data of one avatar is never pointed
            // at another one (dcain, Nov 9: Detect kept the test avatar's data for Seer).
            bool dataChanged = false;
            // In Play mode the scene objects have temporary ids (the avatar is a copy): the data is never switched and its
            // avatar id never rewritten then, or the data points at an object that is gone after Play (dcain, 2026-11-10).
            // isPlaying too: while Unity leaves Play mode isPlayingOrWillChangePlaymode is already false, but the Play copy of
            // the avatar (with another id) still exists.
            bool playing = EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode;
            // The avatar's own data comes first; the current data moves only when it may (no avatar, or its avatar is
            // deleted from an open scene), never when its avatar is in a scene that is not loaded now (audit CT-SET-1).
            if (!playing && avatar != null && (projectData == null || projectData.avatarGlobalId != AvatarReference.ToId(avatar)))
            {
                List<ToggleTweakProjectData> own = ToggleAssetManager.FindDataFor<ToggleTweakProjectData>(avatar);
                // The open data already names this avatar (in another id form): keep it, even when the avatar has more data assets.
                ToggleTweakProjectData next = projectData != null && own.Contains(projectData) ? projectData
                    : own.Count > 0 ? own[0]
                    : projectData != null && ToggleAssetManager.DataMayMoveTo(projectData.avatarGlobalId, avatar) ? projectData : null;
                dataChanged = next != projectData;
                projectData = next;
                dataField?.SetValueWithoutNotify(next);
                if (next != null && next.EnsureIds())
                    EditorUtility.SetDirty(next);
            }

            ToggleAssetManager.RepairRoot(projectData);
            avatarRoot = avatar;
            avatarField?.SetValueWithoutNotify(avatar);

            // Data without an avatar, or whose avatar is gone: it becomes this avatar's data.
            if (!playing && projectData != null && avatar != null && projectData.avatarGlobalId != AvatarReference.ToId(avatar))
            {
                Undo.RecordObject(projectData, "Toggle Tweak: Assign Toggle Tweak Avatar");
                projectData.avatarGlobalId = AvatarReference.ToId(avatar);
                EditorUtility.SetDirty(projectData);
                MarkDirty();
            }

            UpdateStatus();
            // Same data, other avatar: only the list is rebuilt, so the action bar name is set here.
            UpdateActionBarAvatar();
            // No Avatar Data: the tabs (Parameters) depend on the avatar, so the whole window is built again.
            if (dataChanged || projectData == null)
                RebuildContent();
            else
                RebuildList();
            ImportTargetChanged();
        }

        private void SetProject(ToggleTweakProjectData data)
        {
            // A backup copy in a Trash folder has the same name as the real data: picking it by mistake loads old data.
            string dataPath = data != null ? AssetDatabase.GetAssetPath(data) : "";
            if (dataPath.Contains("/Trash/") && !EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "'" + dataPath + "' is a backup copy in a Trash folder, not the data you work with.\n\nUse it anyway?",
                    "Use backup", "Cancel"))
            {
                dataField?.SetValueWithoutNotify(projectData);
                return;
            }

            TogglePreview.Stop(); // a running Scene preview is reset before the avatar is changed
            projectData = data;
            dataField?.SetValueWithoutNotify(data);

            if (data != null)
            {
                ToggleAssetManager.RepairRoot(data);
                if (data.EnsureIds())
                    EditorUtility.SetDirty(data);

                GameObject resolved = AvatarReference.FromId(data.avatarGlobalId);
                // The data names an avatar that is not found (scene closed, avatar deleted): no avatar, never the previous one,
                // so this data is not applied to another avatar by mistake. Data without an avatar keeps the current one.
                if (resolved != null || !string.IsNullOrEmpty(data.avatarGlobalId))
                {
                    avatarRoot = resolved;
                    avatarField?.SetValueWithoutNotify(resolved);
                }
            }

            OpenSettingIfNeeded();
            RebuildContent();
            UpdateStatus();
            ImportTargetChanged();
            // A cleared field is an empty pick: the other window keeps its avatar.
            if (data != null)
                AvatarPick.Pick(this, avatarRoot);
        }

        // The folder "<parent>/<avatar name>" of a project (Create new data asset and Move Project Folder use the same rule).
        // When it is already used, a dialog offers a numbered name. Returns the folder, or null when cancelled.
        // anyExisting: also an existing folder without a project counts as used (a folder cannot be merged by a move).
        private static string ResolveAvatarProjectFolder(string parent, string folderName, bool anyExisting)
        {
            string folder = ToggleAssetManager.AvatarFolderIn(parent, folderName);
            bool hasProject = ToggleAssetManager.FolderHasProject(folder);
            if (!hasProject && !(anyExisting && AssetDatabase.IsValidFolder(folder)))
                return folder;

            string numbered = AssetDatabase.GenerateUniqueAssetPath(folder);
            bool use = EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                "The folder '" + folder + "' already exists" + (hasProject ? " and holds a Toggle Tweak project" : "") +
                ". It is not changed.\n\nUse the new name '" + numbered + "' instead?",
                "Use new name", "Cancel");
            return use ? numbered : null;
        }

        // Menu file field of a group. Drag another menu here to use it
        // (a menu outside the project folder is copied first, if you want).
        private VisualElement BuildGroupMenuField(ToggleGroup group)
        {
            var holder = new VisualElement();
            ToggleTweakUi.Row(holder);
            // Shares the free width of line 1 of the menu bar evenly with the icon field.
            ToggleTweakUi.Flex(holder, 1, 1);
            holder.style.flexBasis = 0;
            holder.style.minWidth = 40;
            holder.style.marginLeft = 6;

            var field = new ObjectField { objectType = typeof(VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu), allowSceneObjects = false, value = group.subMenu };
            field.tooltip = group.subMenu == null
                ? "Empty: Apply makes a new menu file. Drag one here to use it instead."
                : "Its own controls are kept; Apply adds the Toggle Tweak ones.";
            field.style.width = StyleKeyword.Auto;
            ToggleTweakUi.Flex(field, 1, 1);
            field.style.flexBasis = 0;
            RelaxMinWidth(field);
            field.style.minWidth = 40;
            field.style.height = 18;
            field.RegisterValueChangedCallback(evt =>
            {
                var menu = evt.newValue as VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu;
                if (menu == group.subMenu)
                    return;
                // Rebuild later, after the event.
                string groupId = group.Id;
                rootVisualElement.schedule.Execute(() =>
                {
                    // The group may be gone by now (Undo, delete): look it up again.
                    ToggleGroup current = GameObjectToggleBuilder.FindGroup(projectData, groupId);
                    if (current != null)
                        SetGroupMenu(current, menu);
                });
            });
            holder.Add(field);
            return holder;
        }

        private void SetGroupMenu(ToggleGroup group, VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu menu)
        {
            if (menu == null && group.subMenu == null)
                return;

            string problem = GameObjectToggleBuilder.CheckGroupMenu(projectData, avatarRoot, group, menu);
            if (problem != null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot use this menu file.\n\n" + problem, "OK");
                RebuildList();
                return;
            }

            if (!ToggleAssetManager.IsInProjectFolder(projectData, menu))
            {
                int choice = EditorUtility.DisplayDialogComplex(ToggleTweakUi.DialogTitle,
                    "'" + menu.name + "' is outside the Toggle Tweak folder, so other avatars may use it.\n\n" +
                    "Make a copy in '" + projectData.assetRoot + "/Menus' and use the copy (recommended)?",
                    "Use a copy", "Cancel", "Use the original");
                if (choice == 1)
                {
                    RebuildList();
                    return;
                }
                if (choice == 0)
                    menu = ToggleAssetManager.CopyMenuIntoProject(projectData, menu);
            }

            GameObjectToggleBuilder.ReplaceGroupMenu(projectData, avatarRoot, group, menu);
            // Apply adds the group's controls to the new menu.
            MarkGroupNeedsApply(group);
            MarkDirty();
            RebuildList();
            UpdateValidation();
        }

        // Moves an older project folder (outside Assets/Sildar/TT) to "Assets/Sildar/TT/<avatar name>". Links are kept.
        private void MoveProjectFolder()
        {
            if (projectData == null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Select or create Toggle Tweak data in the Settings tab first.", "OK");
                return;
            }

            string folderName = ToggleAssetManager.AvatarFolderName(avatarRoot);
            if (folderName == null)
            {
                RequireAvatar(AvatarSetMessage);
                return;
            }

            string parent = ToggleAssetManager.EnsureFolder(ToggleAssetManager.TtRoot);
            string destination = ToggleAssetManager.AvatarFolderIn(parent, folderName);
            if (destination != (projectData.assetRoot ?? "").TrimEnd('/'))
            {
                destination = ResolveAvatarProjectFolder(parent, folderName, true);
                if (destination == null)
                    return;
            }
            string message = "Move the project folder?\n\nFrom: " + projectData.assetRoot + "\nTo:   " + destination +
                             "\n\nEverything in the folder moves. " +
                             "Links are kept, so the avatar keeps working.";
            bool hasLegacy = AssetDatabase.IsValidFolder(ToggleAssetManager.LegacyTrash);
            bool moveLegacy = false;
            if (hasLegacy)
            {
                int choice = EditorUtility.DisplayDialogComplex(ToggleTweakUi.DialogTitle,
                    message + "\n\nThe old trash folder '" + ToggleAssetManager.LegacyTrash + "' can move into the new 'Trash' folder too.",
                    "Move (with old trash)", "Cancel", "Move (keep old trash)");
                if (choice == 1)
                    return;
                moveLegacy = choice == 0;
            }
            else if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, message, "Move", "Cancel"))
            {
                return;
            }

            string error = ToggleAssetManager.MoveProjectFolder(projectData, destination, moveLegacy);
            if (error != null)
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot move the project folder.\n\n" + error, "OK");
            else
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The project folder was moved. It is now:\n" + projectData.assetRoot, "OK");

            RebuildContent();
        }
    }
}

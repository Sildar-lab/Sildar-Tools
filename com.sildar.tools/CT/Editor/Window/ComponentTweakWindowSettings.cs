using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ComponentTweak.Editor
{
    // Settings tab: the avatar and the data asset, the Bounds of the skinned meshes, then the recent actions and the Clean
    // history (FillLog).
    public partial class ComponentTweakWindow
    {
        private VisualElement BuildSettingsTab()
        {
            // No title row. Detect Avatar sits next to the Avatar field in Setup; Anchor Override is in the Skinned Mesh Renderer card header.
            var area = MakeTabArea();

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.style.flexGrow = 1;
            scroll.style.flexShrink = 1;
            // Detect Avatar sits next to the Avatar field in Setup (BuildAvatarAndDataBox).
            scroll.Add(BuildAvatarAndDataBox());
            // Bounds of every Skinned Mesh Renderer (ComponentTweakWindowBounds.cs), when there is an avatar.
            if (avatarRoot != null)
                scroll.Add(BuildBoundsBox());
            // The log only with a data asset (without one, this tab is the start page).
            if (projectData != null)
                FillLog(scroll);
            area.Add(scroll);
            return area;
        }

        // The "Setup" section: the avatar and the data asset (a section like the Toggle Tweak Settings tab).
        private VisualElement BuildAvatarAndDataBox()
        {
            VisualElement box = ToggleTweakUi.MakeSettingsSection("Setup", "The avatar and the data asset Component Tweak keeps its settings in.");

            if (settingsAvatarField == null)
            {
            var avatarField = settingsAvatarField = new ObjectField("Avatar") { objectType = typeof(GameObject), allowSceneObjects = true };
            avatarField.tooltip = "The avatar root (the object with the VRC Avatar Descriptor).";
            avatarField.RegisterValueChangedCallback(evt =>
            {
                GameObject chosen = evt.newValue as GameObject;
                if (chosen != null && !AvatarDescriptorUtility.IsSceneObject(chosen))
                {
                    // A prefab file: Anchor Override and Bounds would change the file itself (audit SET-1).
                    avatarField.SetValueWithoutNotify(evt.previousValue);
                    EditorUtility.DisplayDialog(DialogTitle, "Choose an avatar in the scene (not a prefab asset).", "OK");
                    return;
                }
                GameObject root = AvatarDescriptorUtility.FindAvatarRoot(chosen);
                if (chosen != null && root == null)
                {
                    // A clean avatar without a Descriptor: offer to add an empty one, or to use it as it is.
                    avatarField.SetValueWithoutNotify(evt.previousValue);
                    OfferAvatarWithoutDescriptor(chosen);
                    return;
                }
                SetAvatar(root);
            });
            }
            settingsAvatarField.SetValueWithoutNotify(avatarRoot);
            // Detect Avatar right of the field it fills (same place as in Toggle Tweak).
            var avatarRow = new VisualElement();
            ToggleTweakUi.Row(avatarRow);
            ToggleTweakUi.Flex(settingsAvatarField, 1, 1);
            settingsAvatarField.style.minWidth = 0;
            avatarRow.Add(settingsAvatarField);
            avatarRow.Add(ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Detect Avatar", "Use the selected avatar, or the only one in the scene.", DetectAvatar), "scan-search", "Detect Avatar"));
            box.Add(avatarRow);

            if (settingsDataField == null)
            {
                settingsDataField = new ObjectField("Data Asset") { objectType = typeof(ComponentTweakProjectData), allowSceneObjects = false };
                settingsDataField.tooltip = "Where Component Tweak keeps its settings for this avatar.";
                settingsDataField.RegisterValueChangedCallback(evt => SetProjectData(evt.newValue as ComponentTweakProjectData));
            }
            settingsDataField.SetValueWithoutNotify(projectData);
            box.Add(settingsDataField);

            var dataButtons = new VisualElement();
            dataButtons.style.flexDirection = FlexDirection.Row;
            Button create = ToggleTweakUi.MakeSmallButton("Create New Data Asset",
                "Creates the data asset for the avatar above in '" + ToggleAssetManager.CtRoot + "'. Set the avatar first.", CreateDataAsset);
            create.style.flexGrow = 1;
            dataButtons.Add(create);
            // Only for older data assets that live somewhere else: one move into the fixed place.
            if (projectData != null && !IsInCtFolder(projectData))
            {
                Button move = ToggleTweakUi.MakeSmallButton("Move asset",
                    "Move this data asset (" + AssetDatabase.GetAssetPath(projectData) + ") to '" + ToggleAssetManager.CtRoot + "'. Links are kept.", MoveDataAsset);
                move.style.flexGrow = 1;
                dataButtons.Add(move);
            }
            box.Add(dataButtons);

            return box;
        }

        // The object is not an avatar yet (no VRC Avatar Descriptor on it or above it). Its top object is the avatar root.
        private void OfferAvatarWithoutDescriptor(GameObject chosen)
        {
            GameObject root = chosen.transform.root.gameObject;
            if (EditorUtility.IsPersistent(root))
            {
                EditorUtility.DisplayDialog(DialogTitle, "Choose an avatar in the scene (not a prefab asset).", "OK");
                return;
            }
            int choice = EditorUtility.DisplayDialogComplex(DialogTitle,
                "'" + root.name + "' has no VRC Avatar Descriptor.\n\nAdd an empty one (Ctrl+Z undoes it), or use the avatar as it is. " +
                "In the Copy tab you can then copy a Descriptor from another avatar.",
                "Add empty Descriptor", "Cancel", "Use without one");
            if (choice == 1)
                return;
            if (choice == 0)
                AddEmptyDescriptor(root);
            SetAvatar(root);
        }

        // A scene object that looks like an avatar without a Descriptor (a model with an Animator or a skinned mesh): Detect Avatar only
        // offers the empty Descriptor for those, not for a camera or a light that happens to be selected.
        internal static bool LooksLikeAvatar(GameObject root)
        {
            return root != null && (root.GetComponent<Animator>() != null || root.GetComponentInChildren<SkinnedMeshRenderer>(true) != null);
        }

        internal void AddEmptyDescriptor(GameObject avatar)
        {
            VRCAvatarDescriptor added = CopyDescriptor.AddEmpty(avatar);
            if (added != null)
                ActionLog.Add("Add Descriptor", "Empty VRC Avatar Descriptor on " + avatar.name, ActionLevel.Ok);
        }

        // The active avatars of the open scenes.
        private static List<GameObject> ActiveSceneAvatars()
        {
            var active = new List<GameObject>();
            foreach (VRCAvatarDescriptor d in AvatarDescriptorUtility.SceneAvatars())
                if (d.gameObject.activeInHierarchy)
                    active.Add(d.gameObject);
            return active;
        }

        // With 2 or more avatars: the only one that has a Toggle Tweak data asset. None, or 2+ of them have: null (Detect then
        // says "several avatars"). One avatar alone is left to the shared Detect.
        internal static GameObject PickAvatarWithToggleTweakData(List<GameObject> avatars)
        {
            if (avatars == null || avatars.Count < 2)
                return null;
            GameObject found = null;
            foreach (GameObject a in avatars)
            {
                if (ToggleAssetManager.FindDataFor<Sildar.ToggleTweak.ToggleTweakProjectData>(a).Count == 0)
                    continue;
                if (found != null)
                    return null;
                found = a;
            }
            return found;
        }

        private void DetectAvatar()
        {
            // Something is selected that is not an avatar: offer the empty Descriptor (the shared Detect would only say "no avatar").
            GameObject selected = Selection.activeGameObject;
            if (selected != null && AvatarDescriptorUtility.FindAvatarRoot(selected) == null && selected.scene.IsValid()
                && LooksLikeAvatar(selected.transform.root.gameObject))
            {
                OfferAvatarWithoutDescriptor(selected);
                return;
            }
            // Nothing useful selected and several avatars active: the one with Toggle Tweak data (audit C7).
            if (AvatarDescriptorUtility.FindAvatarRoot(selected) == null)
            {
                GameObject withData = PickAvatarWithToggleTweakData(ActiveSceneAvatars());
                if (withData != null)
                {
                    SetAvatar(withData);
                    return;
                }
            }
            // No status line any more: Detect's "no avatar" / "several avatars" text shows as a window notification.
            AvatarDescriptorUtility.DetectAvatar(SetAvatar, text => ShowNotification(new GUIContent(text), 4.0),
                "No avatar found in the open scenes.");
        }

        private void SetAvatar(GameObject avatar)
        {
            // Another avatar (or no data yet): use THAT avatar's own data, or none. The data of one avatar is never pointed
            // at another one (dcain, Nov 9: Detect kept the test avatar's data for Seer).
            // In Play mode the scene objects have temporary ids: never switch the data or rewrite its avatar id then.
            // isPlaying too: while Unity leaves Play mode isPlayingOrWillChangePlaymode is already false, but the Play copy of
            // the avatar (with another id) still exists.
            bool playing = EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode;
            // The avatar's own data comes first; the current data moves only when it may (no avatar, or its avatar is
            // deleted from an open scene), never when its avatar is in a scene that is not loaded now.
            if (!playing && avatar != null && (projectData == null || projectData.avatarGlobalId != AvatarReference.ToId(avatar)))
            {
                List<ComponentTweakProjectData> own = ToggleAssetManager.FindDataFor<ComponentTweakProjectData>(avatar);
                if (projectData != null && own.Contains(projectData))
                {
                    // The open data already names this avatar (in another id form): keep it.
                }
                else if (own.Count > 0)
                    projectData = own[0];
                else if (projectData != null && !ToggleAssetManager.DataMayMoveTo(projectData.avatarGlobalId, avatar))
                    projectData = null;
            }
            avatarRoot = avatar;
            // Data without an avatar, or whose avatar is gone: it becomes this avatar's data.
            if (!playing && projectData != null && avatar != null && projectData.avatarGlobalId != AvatarReference.ToId(avatar))
            {
                Undo.RecordObject(projectData, "Component Tweak: Assign Avatar");
                projectData.avatarGlobalId = AvatarReference.ToId(avatar);
                EditorUtility.SetDirty(projectData);
            }
            ActionLog.Add("Avatar", avatar != null ? avatar.name : "(none)", ActionLevel.Ok);
            RebuildContent();
        }

        private void SetProjectData(ComponentTweakProjectData data)
        {
            GameObject previous = avatarRoot;
            projectData = data;
            if (data != null)
            {
                GameObject fromData = AvatarReference.FromId(data.avatarGlobalId);
                // The data names an avatar that is not found: no avatar, never the previous one (so data and avatar don't get mixed).
                // Data without an avatar keeps the current one.
                avatarRoot = fromData != null || !string.IsNullOrEmpty(data.avatarGlobalId) ? fromData : previous;
            }
            ActionLog.Add("Data asset", data != null ? data.name : "(none)", ActionLevel.Ok);
            RebuildContent();
        }

        private void CreateDataAsset()
        {
            if (avatarRoot == null)
            {
                EditorUtility.DisplayDialog(DialogTitle, "Choose the avatar first (or click Detect Avatar).", "OK");
                return;
            }

            // Ask first; when the avatar already has data, offer that instead.
            List<ComponentTweakProjectData> existing = ToggleAssetManager.FindDataFor<ComponentTweakProjectData>(avatarRoot);
            if (existing.Count > 0)
            {
                int choice = EditorUtility.DisplayDialogComplex(DialogTitle,
                    avatarRoot.name + " already has Component Tweak data:\n" + AssetDatabase.GetAssetPath(existing[0]) +
                    (existing.Count > 1 ? "\n(and " + (existing.Count - 1) + " more)" : "") + "\n\nUse it, or make another one?",
                    "Use existing", "Cancel", "Create new");
                if (choice == 1)
                    return;
                if (choice == 0)
                {
                    SetProjectData(existing[0]);
                    return;
                }
            }
            else if (!EditorUtility.DisplayDialog(DialogTitle,
                         "Create Component Tweak data for " + avatarRoot.name + " in:\n" + ToggleAssetManager.CtRoot, "Create", "Cancel"))
                return;

            // The place is fixed: "Assets/Sildar/CT/CT<avatar>.asset" (a used name gets a number). No file dialog.
            string folder = ToggleAssetManager.EnsureFolder(ToggleAssetManager.CtRoot);
            string avatarName = ToggleAssetManager.AvatarFolderName(avatarRoot);
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + (avatarName == null ? "ComponentTweakProject.asset" : "CT" + avatarName + ".asset"));

            var data = CreateInstance<ComponentTweakProjectData>();
            data.avatarGlobalId = AvatarReference.ToId(avatarRoot);
            AssetDatabase.CreateAsset(data, path);
            AssetDatabase.SaveAssets();

            projectData = data;
            ActionLog.Add("Create data asset", path, ActionLevel.Ok);
            RebuildContent();
        }

        private static bool IsInCtFolder(ComponentTweakProjectData data)
        {
            return AssetDatabase.GetAssetPath(data).StartsWith(ToggleAssetManager.CtRoot + "/", System.StringComparison.Ordinal);
        }

        // Moves an older data asset into "Assets/Sildar/CT" (same file name; a used name gets a number). Links are kept.
        private void MoveDataAsset()
        {
            if (projectData == null)
                return;
            string from = AssetDatabase.GetAssetPath(projectData);
            string folder = ToggleAssetManager.EnsureFolder(ToggleAssetManager.CtRoot);
            string to = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + System.IO.Path.GetFileName(from));
            if (!EditorUtility.DisplayDialog(DialogTitle, "Move the data asset?\n\nFrom: " + from + "\nTo:   " + to + "\n\nLinks are kept.", "Move", "Cancel"))
                return;
            string error = AssetDatabase.MoveAsset(from, to);
            if (!string.IsNullOrEmpty(error))
                EditorUtility.DisplayDialog(DialogTitle, "Move data asset failed: " + error, "OK");
            else
                ActionLog.Add("Move data asset", to, ActionLevel.Ok);
            RebuildContent();
        }
    }
}

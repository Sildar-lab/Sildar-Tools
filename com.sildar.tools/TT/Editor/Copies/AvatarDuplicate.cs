using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;

namespace Sildar.ToggleTweak.Editor
{
    // "Duplicate avatar": a second avatar in the scene with its own Toggle Tweak and Component Tweak files, so a change on one never
    // reaches the other. Unity's own Duplicate makes the avatar (prefab links stay, so add-on updates reach both). On the copy only the
    // Avatar Descriptor's links, the upload ID and the SDK's Per-Platform Overrides are written: no add-on component is changed.
    internal static class AvatarDuplicate
    {
        internal sealed class Result
        {
            // Why nothing was made; null when it worked.
            public string error;
            public GameObject avatar;
            public AvatarDuplicateFiles.Made files;
            public readonly List<ScriptableObject> otherData = new List<ScriptableObject>();
            // The empty add-on menus both avatars use now.
            public readonly List<VRCExpressionsMenu> sharedMenus = new List<VRCExpressionsMenu>();
            // The original has no Avatar Data and uses the files in this Toggle Tweak folder: its cards belong to that avatar. Else null.
            public string cardsStayIn;
        }

        // What the window shows after a run. Serializable: it stays in the window after a script reload.
        [Serializable]
        internal sealed class Report
        {
            // Null once the avatar is gone (Ctrl+Z, a delete, its scene closed).
            public GameObject avatar;
            public string name = "", folder = "";
            // One text per link from the new avatar or its files into another avatar; there should be none.
            public string[] links = new string[0];
            // "add-on -> menu", for the menus both avatars use.
            public string[] addOnMenus = new string[0];
            // Why the new avatar has no cards; empty when none were left behind.
            public string noCards = "";
        }

        // What the name window shows before the run.
        internal sealed class Preview
        {
            // Why this avatar can not be duplicated; null when it can.
            public string problem;
            // The files the new avatar gets, what both avatars use, and what to know first (null: nothing).
            public string own = "", shared = "", warning;
        }

        // ------------------------------------------------------------------ may it run

        // Why this avatar can not be duplicated, or null. Changes nothing.
        public static string AvatarProblem(GameObject original)
        {
            return AvatarProblem(original, out _);
        }

        // `plan`: what would be copied; null when the avatar itself is refused.
        private static string AvatarProblem(GameObject original, out AvatarDuplicateFiles.Plan plan)
        {
            plan = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "Leave Play mode first.";
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(original);
            if (descriptor == null)
                return "Select an avatar with a VRC Avatar Descriptor first.";
            if (!AvatarDescriptorUtility.IsSceneObject(original) || PrefabStageUtility.GetPrefabStage(original) != null)
                return "This is a prefab file. Put the avatar in a scene first.";
            ToggleTweakProjectData project = DataOf(original);
            if (project != null)
            {
                // A folder that was renamed is found again by Run.
                bool found = !string.IsNullOrEmpty(project.assetRoot) && AssetDatabase.IsValidFolder(project.assetRoot.TrimEnd('/'));
                if (!found && !ToggleAssetManager.RepairRoot(project, false))
                    return "The folder of the Toggle Tweak data '" + project.assetRoot + "' was not found. Choose it in the Settings tab first.";
            }
            // The shared menus would lie in that avatar's own folder, where its Clean up and Move reach them.
            if (ToggleAssetManager.FolderHasProject(AvatarDuplicateFiles.SharedFolder))
                return "The folder '" + AvatarDuplicateFiles.SharedFolder + "' belongs to an avatar, but it is needed for menus that several avatars use. " +
                       "Rename that folder in the Project window first.";
            if (project == null && string.Equals(ToggleAssetManager.AvatarFolderName(original), AvatarDuplicateFiles.SharedFolderName, StringComparison.OrdinalIgnoreCase))
                return "'" + original.name + "' is the folder for menus that several avatars use. Rename the avatar first.";
            plan = AvatarDuplicateFiles.Read(descriptor, project);
            return BlockingText(plan);
        }

        // What a run would do with this avatar. Changes nothing.
        public static Preview Look(GameObject original)
        {
            var preview = new Preview { problem = AvatarProblem(original, out AvatarDuplicateFiles.Plan plan) };
            if (plan == null)
                return preview;
            var own = new List<string>();
            if (plan.project != null)
                own.Add(CountText.Of(plan.project.toggles.Count(t => t != null) + plan.project.presets.Count(p => p != null), "card"));
            if (plan.fx != null)
                own.Add("FX");
            if (plan.original.expressionParameters != null)
                own.Add("parameters");
            AddCount(own, plan, typeof(VRCExpressionsMenu), "menu");
            AddCount(own, plan, typeof(AnimationClip), "clip");
            own.AddRange(SetupParts.All.Where(p => p.Find(original) != null).Select(p => p.Name + " data"));
            preview.own = own.Count > 0 ? string.Join(", ", own) : "none";
            preview.shared = string.Join(", ", new[] { "materials", "textures" }.Concat(plan.sharedMenus.Select(m => "menu '" + m.name + "'")));
            preview.warning = plan.project != null ? WaitingText(plan) : NoCardsText(AvatarDuplicateFiles.ToolFolderOf(plan.fx));
            return preview;
        }

        private static void AddCount(List<string> own, AvatarDuplicateFiles.Plan plan, Type type, string noun)
        {
            int count = plan.files.Keys.Count(path => AssetDatabase.GetMainAssetTypeAtPath(path) == type);
            if (count > 0)
                own.Add(CountText.Of(count, noun));
        }

        // Cards placed in a menu that becomes shared (or in a menu below it): it is still empty, so they wait for Apply, and Apply
        // refuses a card in a shared menu (GameObjectToggleBuilder.ResolveGroupChain). Null: there are none.
        private static string WaitingText(AvatarDuplicateFiles.Plan plan)
        {
            if (plan.sharedMenus.Count == 0)
                return null;
            string[] cards = plan.project.toggles.Where(t => t != null && InSharedMenu(plan, t.groupId)).Select(t => t.toggleName)
                .Concat(plan.project.presets.Where(p => p != null && InSharedMenu(plan, p.groupId)).Select(p => p.presetName))
                .Select(n => "'" + n + "'").ToArray();
            if (cards.Length == 0)
                return null;
            return "Not applied yet, in a menu both avatars will use: " + string.Join(", ", cards.Take(5)) + (cards.Length > 5 ? " and " + (cards.Length - 5) + " more" : "") +
                   ". After Duplicate, Apply refuses them on both avatars. Put them in another menu first.";
        }

        // An avatar without Avatar Data. `cardsStayIn`: the Toggle Tweak folder whose files it uses, or null.
        private static string NoCardsText(string cardsStayIn)
        {
            return "This avatar has no cards of its own, so the new avatar starts without cards." +
                   (cardsStayIn != null ? " The cards belong to the avatar of '" + cardsStayIn + "'." : "");
        }

        private static bool InSharedMenu(AvatarDuplicateFiles.Plan plan, string groupId)
        {
            ToggleGroup group = string.IsNullOrEmpty(groupId) ? null : GameObjectToggleBuilder.FindGroup(plan.project, groupId);
            List<ToggleGroup> chain = group != null ? GameObjectToggleBuilder.GetGroupChain(plan.project, group, out _) : null;
            return chain != null && chain.Any(g => g.subMenu != null && plan.sharedMenus.Contains(g.subMenu));
        }

        // Why the new avatar can not have this name, or null. Cheap: the name window asks it at every key.
        public static string NameProblem(GameObject original, string newName)
        {
            string name = (newName ?? "").Trim();
            if (name.Length == 0)
                return "Give the new avatar a name.";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith(".", StringComparison.Ordinal))
                return "This name can not be a folder name. Leave out \\ / : * ? \" < > | and a dot at the end.";
            if (name[0] == '.' || name.EndsWith("~", StringComparison.Ordinal) || string.Equals(name, "cvs", StringComparison.OrdinalIgnoreCase))
                return "Unity ignores a folder with this name. Leave out a dot at the start and a ~ at the end, and do not use 'cvs'.";
            if (string.Equals(name, AvatarDuplicateFiles.SharedFolderName, StringComparison.OrdinalIgnoreCase))
                return "'" + name + "' is the folder for menus that several avatars use. Choose another name.";
            string folder = FolderFor(name);
            if (AssetDatabase.IsValidFolder(folder) || File.Exists(folder) || Directory.Exists(folder))
                return "The folder '" + folder + "' exists already. Choose another name.";
            if (AvatarDescriptorUtility.SceneAvatars().Any(a => string.Equals(a.name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
                return "An avatar with this name is in the scene already. Choose another name.";
            return null;
        }

        private static string BlockingText(AvatarDuplicateFiles.Plan plan)
        {
            if (plan.blockingAddOns.Count == 0)
                return null;
            string[] lines = plan.blockingAddOns
                .Select(b => "'" + b.Key.gameObject.name + "' (" + b.Key.GetType().Name + ") points at the menu '" + b.Value.name + "'").Distinct().ToArray();
            return "An add-on uses a menu that has its own buttons:\n" + string.Join("\n", lines) +
                   "\nOn the new avatar it would still use the menu of '" + plan.original.name + "'. Let it point at an empty menu, or at no menu, first.";
        }

        private static ToggleTweakProjectData DataOf(GameObject avatar)
        {
            return ToggleAssetManager.FindDataFor<ToggleTweakProjectData>(avatar).FirstOrDefault();
        }

        private static string FolderFor(string name)
        {
            return ToggleAssetManager.AvatarFolderIn(ToggleAssetManager.TtRoot, name);
        }

        // ------------------------------------------------------------------ run

        // Makes the new avatar beside the original. All or nothing: after an error the avatar and every new file are gone again.
        // The scene is not saved.
        public static Result Run(GameObject original, string newName)
        {
            var result = new Result { error = AvatarProblem(original) ?? NameProblem(original, newName) };
            if (result.error != null)
                return result;

            string name = newName.Trim();
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(original);
            ToggleTweakProjectData project = DataOf(original);
            ToggleAssetManager.RepairRoot(project);
            AvatarDuplicateFiles.Plan plan = AvatarDuplicateFiles.Read(descriptor, project);
            int undoGroup = UndoGroup.Begin("Duplicate avatar");
            try
            {
                result.avatar = DuplicateObject(original);
                Place(result.avatar, original, name);
                result.files = AvatarDuplicateFiles.Copy(plan, FolderFor(name), result.avatar);
                PointDescriptor(AvatarDescriptorUtility.GetDescriptor(result.avatar), result.files);
                ClearUpload(result.avatar);
                foreach (SetupPart part in SetupParts.All)
                {
                    ScriptableObject data = part.CopyData(original, result.avatar);
                    if (data != null)
                        result.otherData.Add(data);
                }
                if (project == null)
                    result.cardsStayIn = AvatarDuplicateFiles.ToolFolderOf(plan.fx);
                // Last: it changes where a file of the original is.
                AvatarDuplicateFiles.MoveSharedMenus(plan);
                result.sharedMenus.AddRange(plan.sharedMenus);
                Undo.CollapseUndoOperations(undoGroup);
                return result;
            }
            catch (Exception exception)
            {
                foreach (ScriptableObject data in result.otherData)
                    AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(data));
                if (result.files != null)
                    AssetDatabase.DeleteAsset(result.files.folder);
                if (result.avatar != null)
                {
                    foreach (Component component in result.avatar.GetComponentsInChildren<Component>(true))
                        if (component != null)
                            Undo.ClearUndo(component);
                    foreach (Transform t in result.avatar.GetComponentsInChildren<Transform>(true))
                        Undo.ClearUndo(t.gameObject);
                    Object.DestroyImmediate(result.avatar);
                }
                return new Result { error = UndoGroup.FailedReverted("Duplicating the avatar", exception) };
            }
        }

        // ------------------------------------------------------------------ report

        // What a run that worked made. Changes nothing.
        public static Report Describe(Result result)
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(result.avatar);
            return new Report
            {
                avatar = result.avatar,
                name = result.avatar.name,
                folder = result.files.folder,
                links = LinksElsewhere(result).ToArray(),
                addOnMenus = result.sharedMenus.SelectMany(m => AvatarDuplicateFiles.AddOnsOn(descriptor, m).Select(a => a.gameObject.name + " -> " + m.name)).Distinct().ToArray(),
                noCards = result.cardsStayIn != null ? "It has no cards: they stay with the avatar of '" + result.cardsStayIn + "'." : ""
            };
        }

        // The links from the new avatar's objects and files to an object of another avatar, or to a file in another avatar's Toggle
        // Tweak folder. What is shared on purpose does not count: add-on menus, materials, textures, meshes.
        private static List<string> LinksElsewhere(Result result)
        {
            string[] roots = AssetDatabase.FindAssets("t:ToggleTweakProjectData").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<ToggleTweakProjectData>).Where(p => p != null && !string.IsNullOrEmpty(p.assetRoot))
                .Select(p => p.assetRoot.TrimEnd('/') + "/").Distinct().ToArray();
            var links = new List<string>();

            foreach (Component component in result.avatar.GetComponentsInChildren<Component>(true))
            {
                if (component == null)
                    continue;
                var found = new HashSet<string>();
                AvatarDuplicateFiles.WalkLinks(component, (property, target) =>
                {
                    found.Add(ElsewhereText(target, result, roots));
                    return null;
                }, text =>
                {
                    // VRCFury also names a file by its GUID in a text.
                    foreach (Match guid in Regex.Matches(text, "[0-9a-f]{32}"))
                        found.Add(ElsewhereText(AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid.Value)), result, roots));
                    return text;
                });
                links.AddRange(found.Where(t => t != null).Select(t => "'" + component.gameObject.name + "' (" + component.GetType().Name + ") -> " + t));
            }

            IEnumerable<string> files = AssetDatabase.FindAssets("", new[] { result.files.folder }).Select(AssetDatabase.GUIDToAssetPath)
                .Concat(result.otherData.Select(AssetDatabase.GetAssetPath)).Distinct();
            foreach (string path in files.Where(p => !AssetDatabase.IsValidFolder(p) && !(AssetImporter.GetAtPath(p) is TextureImporter)))
            {
                var found = new HashSet<string>();
                foreach (Object part in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (part != null)
                        AvatarDuplicateFiles.WalkLinks(part, (property, target) =>
                        {
                            found.Add(ElsewhereText(target, result, roots));
                            return null;
                        }, null);
                links.AddRange(found.Where(t => t != null).Select(t => "'" + Path.GetFileName(path) + "' -> " + t));
            }
            return links;
        }

        // Names a link target that belongs to another avatar; null for every other target.
        private static string ElsewhereText(Object target, Result result, string[] roots)
        {
            if (target == null || target is Material || target is Texture || target is Sprite || target is Mesh || result.sharedMenus.Contains(target as VRCExpressionsMenu))
                return null;
            if (!EditorUtility.IsPersistent(target))
            {
                Transform place = target is GameObject ? ((GameObject)target).transform : target is Component ? ((Component)target).transform : null;
                if (place == null || place.IsChildOf(result.avatar.transform))
                    return null;
                VRCAvatarDescriptor owner = place.GetComponentInParent<VRCAvatarDescriptor>(true);
                return owner != null ? "'" + target.name + "' on '" + owner.gameObject.name + "'" : null;
            }
            string path = AssetDatabase.GetAssetPath(target);
            if (path.StartsWith(result.files.folder + "/", StringComparison.Ordinal) || path.StartsWith(AvatarDuplicateFiles.SharedFolder + "/", StringComparison.Ordinal))
                return null;
            return path.StartsWith(ToggleAssetManager.TtRoot + "/", StringComparison.Ordinal) || roots.Any(r => path.StartsWith(r, StringComparison.Ordinal))
                ? "'" + path + "'" : null;
        }

        // ------------------------------------------------------------------ steps

        // Unity's own Duplicate (Ctrl+D), not Instantiate: that drops every prefab link. The user's selection is put back.
        private static GameObject DuplicateObject(GameObject original)
        {
            Object[] selection = Selection.objects;
            GameObject copy;
            try
            {
                Selection.activeGameObject = original;
                Unsupported.DuplicateGameObjectsUsingPasteboard();
                copy = Selection.activeGameObject;
            }
            finally
            {
                Selection.objects = selection;
            }
            if (copy == null || copy == original)
                throw new InvalidOperationException("Unity did not duplicate '" + original.name + "'.");
            return copy;
        }

        private static void Place(GameObject copy, GameObject original, string name)
        {
            if (copy.transform.parent == null && copy.scene != original.scene)
                SceneManager.MoveGameObjectToScene(copy, original.scene);
            copy.name = name;
            copy.transform.SetSiblingIndex(original.transform.GetSiblingIndex() + 1);
            copy.transform.position = original.transform.position + Vector3.right;
            PrefabUtility.RecordPrefabInstancePropertyModifications(copy);
            PrefabUtility.RecordPrefabInstancePropertyModifications(copy.transform);
        }

        private static void PointDescriptor(VRCAvatarDescriptor descriptor, AvatarDuplicateFiles.Made files)
        {
            Undo.RecordObject(descriptor, "Duplicate avatar");
            foreach (VRCAvatarDescriptor.CustomAnimLayer[] layers in new[] { descriptor.baseAnimationLayers, descriptor.specialAnimationLayers })
                for (int i = 0; layers != null && i < layers.Length; i++)
                {
                    if (layers[i].type == VRCAvatarDescriptor.AnimLayerType.FX && files.fx != null)
                        layers[i].animatorController = files.fx;
                    else if (!layers[i].isDefault && files.otherLayers.TryGetValue(layers[i].type, out RuntimeAnimatorController other))
                        layers[i].animatorController = other;
                }
            if (files.parameters != null)
                descriptor.expressionParameters = files.parameters;
            if (files.menu != null)
                descriptor.expressionsMenu = files.menu;
            EditorUtility.SetDirty(descriptor);
            PrefabUtility.RecordPrefabInstancePropertyModifications(descriptor);
        }

        // The new avatar is not uploaded yet: with the original's ID its upload would replace the original, and with the original's
        // Per-Platform Overrides it would name the original's Quest version. Both are SDK components, found by name.
        private static void ClearUpload(GameObject avatar)
        {
            foreach (Component component in avatar.GetComponents<Component>())
            {
                string type = component != null ? component.GetType().Name : "";
                if (type == "VRCPerPlatformOverrides")
                    Undo.DestroyObjectImmediate(component);
                else if (type == "PipelineManager")
                    using (var serialized = new SerializedObject(component))
                    {
                        SerializedProperty id = serialized.FindProperty("blueprintId");
                        if (id == null)
                            throw new InvalidOperationException("The upload ID of the new avatar could not be cleared.");
                        id.stringValue = "";
                        serialized.ApplyModifiedProperties();
                    }
            }
        }
    }
}

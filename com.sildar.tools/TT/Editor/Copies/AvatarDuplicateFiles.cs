using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;

namespace Sildar.ToggleTweak.Editor
{
    // "Duplicate avatar", the files: every file Toggle Tweak may write for the avatar (Avatar Data, FX, Expression Parameters, menus,
    // the clips and icons in a Toggle Tweak folder) is copied to the new avatar's folder, and the links between them go to the copies. Materials,
    // textures, the creator's own clips and an empty menu an add-on fills at build stay shared. The original files are only read
    // (unsaved changes in them are saved first).
    internal static class AvatarDuplicateFiles
    {
        // What a duplicate copies. Read only.
        internal sealed class Plan
        {
            public VRCAvatarDescriptor original;
            public ToggleTweakProjectData project;
            public AnimatorController fx;
            // Source files, with their place in the new folder ("Menus/Body.asset"). '<name>' is the new avatar's name.
            public readonly Dictionary<string, string> files = new Dictionary<string, string>();
            // Empty menus an add-on on the avatar points at: every version uses the same file.
            public readonly List<VRCExpressionsMenu> sharedMenus = new List<VRCExpressionsMenu>();
            // Add-ons that point at a menu that has to be copied: (component, menu). The add-on would keep the original's menu.
            public readonly List<KeyValuePair<MonoBehaviour, VRCExpressionsMenu>> blockingAddOns = new List<KeyValuePair<MonoBehaviour, VRCExpressionsMenu>>();
        }

        internal sealed class Made
        {
            public string folder;
            public ToggleTweakProjectData project;
            public AnimatorController fx;
            public VRCExpressionParameters parameters;
            public VRCExpressionsMenu menu;
            // Other playable layers (also Sitting, TPose, IKPose) whose controller was copied -> copy.
            public readonly Dictionary<VRCAvatarDescriptor.AnimLayerType, RuntimeAnimatorController> otherLayers =
                new Dictionary<VRCAvatarDescriptor.AnimLayerType, RuntimeAnimatorController>();
            public int files;
        }

        private const string NamePlace = "<name>";
        internal const string SharedFolderName = "Shared";
        internal const string SharedFolder = ToggleAssetManager.TtRoot + "/" + SharedFolderName;

        // ------------------------------------------------------------------ what to copy

        public static Plan Read(VRCAvatarDescriptor original, ToggleTweakProjectData project)
        {
            var plan = new Plan { original = original, project = project, fx = AvatarDescriptorUtility.GetFxController(original, false) };
            string root = project != null ? (project.assetRoot ?? "").TrimEnd('/') : "";

            // The three avatar files and the Avatar Data first: they get their own names.
            if (project != null)
                Add(plan, project, "Configurations/" + ToggleAssetManager.ProjectFilePrefix + NamePlace);
            if (plan.fx != null)
                Add(plan, plan.fx, "Duplicates/TT_" + NamePlace + "_FX");
            if (original.expressionParameters != null)
                Add(plan, original.expressionParameters, "Duplicates/TT_" + NamePlace + "_Parameters");

            // Menus: from the main menu and from the menus the data names (not the creator's menu an import was read from).
            var menus = new List<VRCExpressionsMenu>();
            CollectMenus(original.expressionsMenu, menus);
            foreach (VRCExpressionsMenu menu in DataMenus(project))
                CollectMenus(menu, menus);
            foreach (VRCExpressionsMenu menu in menus)
            {
                List<MonoBehaviour> addOns = AddOnsOn(original, menu);
                if (addOns.Count > 0 && (menu.controls == null || menu.controls.Count == 0) && menu != original.expressionsMenu)
                {
                    plan.sharedMenus.Add(menu);
                    continue;
                }
                foreach (MonoBehaviour addOn in addOns)
                    plan.blockingAddOns.Add(new KeyValuePair<MonoBehaviour, VRCExpressionsMenu>(addOn, menu));
                Add(plan, menu, menu == original.expressionsMenu ? "Duplicates/TT_" + NamePlace + "_Menu" : null);
            }

            // Another playable layer only when it is a TT_ copy: Toggle Tweak never writes to any other one (FxLayerRemove).
            foreach (VRCAvatarDescriptor.CustomAnimLayer layer in OwnOtherLayers(original, plan.fx))
                Add(plan, layer.animatorController, "Duplicates/TT_" + NamePlace + "_" + layer.type);

            // What these files use from a Toggle Tweak folder (clips, limited clips, icons).
            foreach (Object used in UsedObjects(plan))
                if (OwnRoot(AssetDatabase.GetAssetPath(used), root) != null && !(used is Material) && !(used is Mesh) && !plan.sharedMenus.Contains(used as VRCExpressionsMenu))
                    Add(plan, used, null);
            if (root.Length > 0)
                AddIcons(plan, root);
            return plan;
        }

        private static IEnumerable<VRCAvatarDescriptor.CustomAnimLayer> OwnOtherLayers(VRCAvatarDescriptor avatar, AnimatorController fx)
        {
            var none = new VRCAvatarDescriptor.CustomAnimLayer[0];
            return (avatar.baseAnimationLayers ?? none).Concat(avatar.specialAnimationLayers ?? none)
                .Where(l => !l.isDefault && l.animatorController != null && l.animatorController != fx && AvatarCopies.IsTtCopy(l.animatorController));
        }

        // The Toggle Tweak folder this file is in, or null: the avatar's own one, or another avatar's in "Assets/Sildar/TT". An avatar made with
        // Ctrl+D has no Avatar Data and still uses the clips of the avatar it came from: Toggle Tweak writes those, so they can not be shared.
        private static string OwnRoot(string path, string root)
        {
            const string all = ToggleAssetManager.TtRoot + "/";
            string found = root.Length > 0 && path.StartsWith(root + "/", StringComparison.Ordinal) ? root : null;
            int end = found == null && path.StartsWith(all, StringComparison.Ordinal) ? path.IndexOf('/', all.Length) : -1;
            if (end > 0)
                found = path.Substring(0, end);
            return found == null || path.StartsWith(found + "/Trash/", StringComparison.Ordinal) ? null : found;
        }

        // `place`: path in the new folder without extension; null = the same place as in its Toggle Tweak folder, or Menus for a file from outside.
        private static void Add(Plan plan, Object asset, string place)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path) || plan.files.ContainsKey(path))
                return;
            string extension = Path.GetExtension(path);
            if (place == null)
            {
                string root = OwnRoot(path, plan.project != null ? (plan.project.assetRoot ?? "").TrimEnd('/') : "");
                place = root != null ? path.Substring(root.Length + 1) : "Menus/" + Path.GetFileName(path);
                place = place.Substring(0, place.Length - extension.Length);
            }
            string free = place + extension;
            for (int i = 1; plan.files.Values.Contains(free, StringComparer.OrdinalIgnoreCase); i++)
                free = place + " " + i + extension;
            plan.files[path] = free;
        }

        private static void CollectMenus(VRCExpressionsMenu menu, List<VRCExpressionsMenu> found)
        {
            if (menu == null || found.Contains(menu))
                return;
            found.Add(menu);
            if (menu.controls != null)
                foreach (VRCExpressionsMenu.Control control in menu.controls)
                    if (control != null && control.type == VRCExpressionsMenu.Control.ControlType.SubMenu)
                        CollectMenus(control.subMenu, found);
        }

        private static IEnumerable<VRCExpressionsMenu> DataMenus(ToggleTweakProjectData project)
        {
            var menus = new List<VRCExpressionsMenu>();
            if (project != null)
                WalkLinks(project, (property, target) =>
                {
                    if (target is VRCExpressionsMenu && !property.propertyPath.EndsWith(".importedFromMenu", StringComparison.Ordinal))
                        menus.Add((VRCExpressionsMenu)target);
                    return null;
                }, null);
            return menus;
        }

        // The components on the avatar (Modular Avatar, VRCFury, others) that point at the menu file. The Avatar Descriptor is not an add-on.
        internal static List<MonoBehaviour> AddOnsOn(VRCAvatarDescriptor avatar, VRCExpressionsMenu menu)
        {
            string path = AssetDatabase.GetAssetPath(menu);
            // A file with several menus: its GUID names no single one, so only object links count there.
            string guid = AssetDatabase.IsMainAsset(menu) ? AssetDatabase.AssetPathToGUID(path) : null;
            return avatar.GetComponentsInChildren<MonoBehaviour>(true)
                .Where(c => c != null && !(c is VRCAvatarDescriptor) && GameObjectToggleBuilder.PointsAt(c, menu, guid)).ToList();
        }

        // Every object the planned files reach: through the controller's graph (also parts stored in other files), the menus and the data.
        private static HashSet<Object> UsedObjects(Plan plan)
        {
            var seen = new HashSet<Object>();
            var queue = new Queue<Object>();
            foreach (string path in plan.files.Keys)
                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (o != null && seen.Add(o))
                        queue.Enqueue(o);
            while (queue.Count > 0)
            {
                Object next = queue.Dequeue();
                // A clip with a shape limit names the clip it was made from only in its importer's note.
                AnimationClip unlimited = ShapeLimit.OriginalOf(next as AnimationClip);
                if (unlimited != null && seen.Add(unlimited))
                    queue.Enqueue(unlimited);
                WalkLinks(next, (property, target) =>
                {
                    if (seen.Add(target) && (ControllerGraphCopy.IsGraphObject(target) || target is AnimationClip))
                        queue.Enqueue(target);
                    return null;
                }, null);
            }
            return seen;
        }

        // The icon recipes and the pictures they made. The pictures the cards show are found through their links.
        private static void AddIcons(Plan plan, string root)
        {
            IconRecipes recipes = IconRecipes.Load(root, false);
            if (recipes == null)
                return;
            Add(plan, recipes, null);
            WalkLinks(recipes, (property, target) =>
            {
                if (OwnRoot(AssetDatabase.GetAssetPath(target), root) != null && !(target is Material))
                    Add(plan, target, null);
                return null;
            }, null);
        }

        // The Toggle Tweak folder ("Assets/Sildar/TT/<avatar>") the asset is in, or null.
        internal static string ToolFolderOf(Object asset)
        {
            return asset != null ? OwnRoot(AssetDatabase.GetAssetPath(asset), "") : null;
        }

        // ------------------------------------------------------------------ shared menus

        // An empty menu that an add-on fills at build and several avatars use: no card may go in it, it would be on all of them.
        internal static bool IsShared(VRCExpressionsMenu menu)
        {
            return menu != null && AssetDatabase.GetAssetPath(menu).StartsWith(SharedFolder + "/", StringComparison.Ordinal);
        }

        // Moves the plan's shared menus out of an avatar's Toggle Tweak folder into the shared folder (the GUID stays, so every link
        // lives on). There no avatar's rename, remove or Clean up reaches them. A menu elsewhere (the creator's) or inside another
        // file stays where it is. When one can not be moved, the ones moved before go back, a shared folder made here goes, and it throws.
        internal static void MoveSharedMenus(Plan plan)
        {
            string root = plan.project != null ? (plan.project.assetRoot ?? "").TrimEnd('/') : "";
            bool hadFolder = AssetDatabase.IsValidFolder(SharedFolder);
            var moved = new List<KeyValuePair<string, string>>();
            foreach (VRCExpressionsMenu menu in plan.sharedMenus)
            {
                string from = AssetDatabase.GetAssetPath(menu);
                if (IsShared(menu) || !AssetDatabase.IsMainAsset(menu) || OwnRoot(from, root) == null)
                    continue;
                string to = AssetDatabase.GenerateUniqueAssetPath(ToggleAssetManager.EnsureFolder(SharedFolder) + "/" + Path.GetFileName(from));
                string error = AssetDatabase.MoveAsset(from, to);
                if (string.IsNullOrEmpty(error))
                {
                    moved.Add(new KeyValuePair<string, string>(from, to));
                    continue;
                }
                foreach (KeyValuePair<string, string> back in moved)
                    AssetDatabase.MoveAsset(back.Value, back.Key);
                if (!hadFolder && AssetDatabase.FindAssets("", new[] { SharedFolder }).Length == 0)
                    AssetDatabase.DeleteAsset(SharedFolder);
                throw new InvalidOperationException("The menu '" + menu.name + "' could not be moved: " + error);
            }
        }

        // ------------------------------------------------------------------ copy

        // Copies the plan's files into `folder` (it must not exist yet) for `avatar`, the new avatar in the scene. All or nothing: when it
        // throws, the folder is gone again.
        public static Made Copy(Plan plan, string folder, GameObject avatar)
        {
            if (AssetDatabase.IsValidFolder(folder))
                throw new InvalidOperationException("The folder '" + folder + "' exists already.");
            string name = ToggleAssetManager.AvatarFolderName(avatar);
            if (name == null)
                throw new InvalidOperationException("The avatar has no name that can be used for a folder.");

            var paths = plan.files.ToDictionary(f => f.Key, f => folder + "/" + f.Value.Replace(NamePlace, name));
            string twice = paths.Values.GroupBy(p => p, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).FirstOrDefault();
            if (twice != null)
                throw new InvalidOperationException("Two files would get the name '" + twice + "'. Choose another name for the new avatar.");
            try
            {
                foreach (string source in paths.Keys)
                    foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(source))
                        if (o != null && EditorUtility.IsDirty(o))
                            AssetDatabase.SaveAssetIfDirty(o);
                ToggleAssetManager.EnsureFolder(folder);
                foreach (string parent in paths.Values.Select(p => p.Substring(0, p.LastIndexOf('/'))).Distinct())
                    ToggleAssetManager.EnsureFolder(parent);
                CopyFiles(paths);
                Dictionary<string, string> guids = paths.ToDictionary(p => AssetDatabase.AssetPathToGUID(p.Key), p => AssetDatabase.AssetPathToGUID(p.Value));
                CopyNotes(paths, guids); // imports files again: before any object of the copies is used

                var made = new Made { folder = folder, files = paths.Count };
                Dictionary<Object, Object> copies = MapObjects(paths, plan.sharedMenus);
                made.fx = CopyOf(copies, plan.fx);
                if (made.fx != null)
                    ControllerGraphCopy.MakeOwn(made.fx, plan.fx);
                foreach (VRCAvatarDescriptor.CustomAnimLayer layer in OwnOtherLayers(plan.original, plan.fx))
                {
                    RuntimeAnimatorController other = CopyOf(copies, layer.animatorController);
                    if (other is AnimatorController)
                        ControllerGraphCopy.MakeOwn((AnimatorController)other, layer.animatorController as AnimatorController);
                    made.otherLayers[layer.type] = other;
                }
                made.parameters = CopyOf(copies, plan.original.expressionParameters);
                made.menu = CopyOf(copies, plan.original.expressionsMenu);
                made.project = CopyOf(copies, plan.project);

                foreach (string path in paths.Values)
                    if (!(AssetImporter.GetAtPath(path) is TextureImporter))
                        Relink(path, copies, guids);

                if (made.project != null)
                {
                    made.project.assetRoot = folder;
                    made.project.avatarGlobalId = AvatarReference.ToId(avatar);
                    EditorUtility.SetDirty(made.project);
                }
                else
                    made.project = ToggleAssetManager.CreateProjectData(folder, avatar);
                foreach (string path in paths.Values)
                    AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(path));
                AssetDatabase.SaveAssetIfDirty(made.project);
                return made;
            }
            catch
            {
                AssetDatabase.DeleteAsset(folder);
                throw;
            }
        }

        // One by one, not in an asset batch: Unity loads a file copied in a batch only after a refresh of the whole project.
        private static void CopyFiles(Dictionary<string, string> paths)
        {
            foreach (KeyValuePair<string, string> file in paths)
                if (!AssetDatabase.CopyAsset(file.Key, file.Value) || AssetDatabase.LoadMainAssetAtPath(file.Value) == null)
                    throw new InvalidOperationException("Could not copy " + file.Key + ".");
        }

        // CopyAsset leaves the importer's note (userData) out. A menu's note names the creator's menu it came from (Import Menu reads it) and
        // stays as it is; the note of a clip with a shape limit names the clip it was made from, which may be a copied one.
        private static void CopyNotes(Dictionary<string, string> paths, Dictionary<string, string> guids)
        {
            foreach (KeyValuePair<string, string> file in paths)
            {
                AssetImporter source = AssetImporter.GetAtPath(file.Key), copy = AssetImporter.GetAtPath(file.Value);
                if (source == null || copy == null || string.IsNullOrEmpty(source.userData))
                    continue;
                copy.userData = source.userData.StartsWith(ShapeLimit.UserDataPrefix, StringComparison.Ordinal) ? NewGuids(source.userData, guids) : source.userData;
                copy.SaveAndReimport();
            }
        }

        // Each object of a source file -> the object with the same local id in the copied file (CopyAsset keeps the local ids). A shared menu
        // stored inside a copied file goes the other way: the links to its copy go back to the one menu the add-on points at.
        private static Dictionary<Object, Object> MapObjects(Dictionary<string, string> paths, ICollection<VRCExpressionsMenu> shared)
        {
            var copies = new Dictionary<Object, Object>();
            foreach (KeyValuePair<string, string> file in paths)
            {
                var twins = new Dictionary<long, Object>();
                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(file.Value))
                    if (o != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out string _, out long id))
                        twins[id] = o;
                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(file.Key))
                {
                    if (o == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out string _, out long id))
                        continue;
                    if (!twins.TryGetValue(id, out Object twin))
                        throw new InvalidOperationException("'" + o.name + "' is missing in the copy of " + file.Key + ".");
                    if (shared.Contains(o as VRCExpressionsMenu))
                        copies[twin] = o;
                    else
                        copies[o] = twin;
                }
            }
            return copies;
        }

        private static T CopyOf<T>(Dictionary<Object, Object> copies, T source) where T : Object
        {
            return source != null && copies.TryGetValue(source, out Object copy) ? copy as T : null;
        }

        private static void Relink(string path, Dictionary<Object, Object> copies, Dictionary<string, string> guids)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o != null)
                    WalkLinks(o, (property, target) => copies.TryGetValue(target, out Object copy) ? copy : null, text => NewGuids(text, guids));
        }

        // A text that names a copied file by its GUID (a card's saved signature) names the copy.
        private static string NewGuids(string text, Dictionary<string, string> guids)
        {
            if (text.Length < 32)
                return text;
            foreach (KeyValuePair<string, string> guid in guids)
                if (text.Contains(guid.Key))
                    text = text.Replace(guid.Key, guid.Value);
            return text;
        }

        // Every object link of `o`: `link` returns the object to put there, or null to leave it. `text` (optional) does the same for texts.
        internal static void WalkLinks(Object o, Func<SerializedProperty, Object, Object> link, Func<string, string> text)
        {
            using (var serialized = new SerializedObject(o))
            {
                // Links between [SerializeReference] objects can form a loop: each object is entered once.
                var entered = new HashSet<long>();
                SerializedProperty property = serialized.GetIterator();
                bool changed = false;
                bool enter = true;
                while (property.Next(enter))
                {
                    enter = property.propertyType != SerializedPropertyType.String &&
                            (property.propertyType != SerializedPropertyType.ManagedReference || entered.Add(property.managedReferenceId));
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue != null)
                    {
                        Object other = link(property, property.objectReferenceValue);
                        if (other == null || other == property.objectReferenceValue)
                            continue;
                        property.objectReferenceValue = other;
                        changed = true;
                    }
                    else if (text != null && property.propertyType == SerializedPropertyType.String && !string.IsNullOrEmpty(property.stringValue))
                    {
                        string next = text(property.stringValue);
                        if (next == property.stringValue)
                            continue;
                        property.stringValue = next;
                        changed = true;
                    }
                }
                if (changed)
                    serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // "Make TT copies": TT_ copies of the avatar's FX, Expression Parameters and main menu. The originals are never changed.
    // The FX copy is a full copy in the same layer order; only the kinds the user leaves out are removed from it.
    // The base layer (layer 0), VRChat layers and gesture layers are always kept. The main menu copy starts empty (Import fills it).
    internal static class AvatarCopies
    {
        internal const string CopyPrefix = "TT_";
        private const string SourceTag = "tt-source:";

        // What the avatar's files hold, by kind. Read only.
        internal class Summary
        {
            public AnimatorController fx;
            public VRCExpressionParameters parameters;
            public VRCExpressionsMenu menu;
            public bool copyFx, copyParameters, copyMenu;
            public readonly Dictionary<AvatarPartKind, List<string>> layers = new Dictionary<AvatarPartKind, List<string>>();
            public readonly Dictionary<AvatarPartKind, List<VRCExpressionParameters.Parameter>> expressionParameters =
                new Dictionary<AvatarPartKind, List<VRCExpressionParameters.Parameter>>();

            public bool NothingToCopy => !copyFx && !copyParameters && !copyMenu;

            public List<string> Layers(AvatarPartKind kind) =>
                layers.TryGetValue(kind, out List<string> list) ? list : new List<string>();

            public List<VRCExpressionParameters.Parameter> Parameters(AvatarPartKind kind) =>
                expressionParameters.TryGetValue(kind, out List<VRCExpressionParameters.Parameter> list) ? list : new List<VRCExpressionParameters.Parameter>();

            public int Bits(AvatarPartKind kind) =>
                Parameters(kind).Where(p => p.networkSynced).Sum(p => p.GetBitWidthByType());
        }

        internal class Made
        {
            public AnimatorController fx;
            public VRCExpressionParameters parameters;
            public VRCExpressionsMenu menu;
            public readonly List<string> removedLayers = new List<string>();
            public int removedParameters;
            // What could not be copied. Not empty: fx, parameters and menu are null and no copy of this call is left in the folder.
            public readonly List<string> failed = new List<string>();

            public bool Failed => failed.Count > 0;
        }

        // PrefabSourceDescriptor of the avatar (Core) with TT's copy test.
        public static VRCAvatarDescriptor PrefabSourceDescriptor(GameObject avatar)
        {
            return AvatarDescriptorUtility.PrefabSourceDescriptor(avatar, IsTtCopy);
        }

        public static bool IsTtCopy(Object asset)
        {
            string path = asset != null ? AssetDatabase.GetAssetPath(asset) : "";
            return !string.IsNullOrEmpty(path) && Path.GetFileName(path).StartsWith(CopyPrefix, System.StringComparison.Ordinal);
        }

        // The menu Import Menu reads for "Avatar menu": a TT_ menu copy -> the menu it was copied from (its userData; for older
        // copies the one menu asset named like the copy without "TT_"), any other menu -> itself. Never null for a non-null menu.
        public static VRCExpressionsMenu ImportSource(VRCExpressionsMenu menu)
        {
            if (menu == null || !IsTtCopy(menu))
                return menu;
            string path = AssetDatabase.GetAssetPath(menu);
            AssetImporter importer = AssetImporter.GetAtPath(path);
            string data = importer != null ? importer.userData : "";
            if (!string.IsNullOrEmpty(data) && data.StartsWith(SourceTag, System.StringComparison.Ordinal))
            {
                // 'tt-source:<guid>/<local id>': the menu inside its file (NDMF / Modular Avatar output keeps many menus in one file).
                // Older copies hold only '<guid>': the first menu of that file.
                string rest = data.Substring(SourceTag.Length);
                long localId = 0;
                int slash = rest.IndexOf('/');
                if (slash > 0)
                {
                    long.TryParse(rest.Substring(slash + 1), out localId);
                    rest = rest.Substring(0, slash);
                }
                string sourcePath = AssetDatabase.GUIDToAssetPath(rest);
                VRCExpressionsMenu source = null;
                if (localId != 0 && !string.IsNullOrEmpty(sourcePath))
                {
                    foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(sourcePath))
                    {
                        string guid;
                        long id;
                        if (o is VRCExpressionsMenu && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out guid, out id) && id == localId)
                        {
                            source = (VRCExpressionsMenu)o;
                            break;
                        }
                    }
                }
                if (source == null)
                    source = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(sourcePath);
                if (source != null)
                    return source;
            }
            string name = Path.GetFileNameWithoutExtension(path);
            while (name.StartsWith(CopyPrefix, System.StringComparison.Ordinal))
                name = name.Substring(CopyPrefix.Length);
            VRCExpressionsMenu found = null;
            foreach (string guid in AssetDatabase.FindAssets("t:VRCExpressionsMenu " + name))
            {
                string candidate = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(candidate) != name || candidate == path)
                    continue;
                if (found != null)
                    return menu;
                found = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(candidate);
            }
            return found != null ? found : menu;
        }

        // Cheap check (no layer walk): one of the three files is not a TT_ copy yet.
        public static bool NeedsCopies(VRCAvatarDescriptor descriptor)
        {
            if (descriptor == null)
                return false;
            AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
            return (fx != null && !IsTtCopy(fx)) ||
                   (descriptor.expressionParameters != null && !IsTtCopy(descriptor.expressionParameters)) ||
                   (descriptor.expressionsMenu != null && !IsTtCopy(descriptor.expressionsMenu));
        }

        public static Summary Read(VRCAvatarDescriptor descriptor)
        {
            var s = new Summary();
            if (descriptor == null)
                return s;
            s.fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
            s.parameters = descriptor.expressionParameters;
            s.menu = descriptor.expressionsMenu;
            s.copyFx = s.fx != null && !IsTtCopy(s.fx);
            s.copyParameters = s.parameters != null && !IsTtCopy(s.parameters);
            s.copyMenu = s.menu != null && !IsTtCopy(s.menu);

            HashSet<string> menuParameters = AvatarPartKinds.MenuParameters(s.menu);
            if (s.fx != null)
                for (int i = 0; i < s.fx.layers.Length; i++)
                    Add(s.layers, AvatarPartKinds.LayerKind(s.fx, i, menuParameters), s.fx.layers[i].name);

            if (s.parameters != null && s.parameters.parameters != null)
                foreach (VRCExpressionParameters.Parameter p in s.parameters.parameters)
                    if (p != null && !string.IsNullOrEmpty(p.name))
                        Add(s.expressionParameters, AvatarPartKinds.ParameterKind(p.name), p);
            return s;
        }

        private static void Add<T>(Dictionary<AvatarPartKind, List<T>> map, AvatarPartKind kind, T value)
        {
            if (!map.TryGetValue(kind, out List<T> list))
                map[kind] = list = new List<T>();
            list.Add(value);
        }

        // Makes the copies the summary asks for in `folder`. Nothing is put on the descriptor here.
        // All or nothing: when one file can not be copied, the copies this call already made are deleted again and
        // `Made.failed` names the file, so the caller switches no file.
        public static Made Make(Summary s, string folder, bool keepFaceTracking, bool keepCreatorLayers)
        {
            var made = new Made();
            var newPaths = new List<string>();
            var droppedIndexes = new List<int>();
            if (!AssetDatabase.IsValidFolder(folder))
                return Fail(newPaths, "the folder '" + folder + "' (it does not exist)");

            HashSet<string> menuParameters = AvatarPartKinds.MenuParameters(s.menu);
            System.Func<AvatarPartKind, bool> dropLayer = kind =>
                (kind == AvatarPartKind.FaceTracking && !keepFaceTracking) ||
                ((kind == AvatarPartKind.CreatorToggle || kind == AvatarPartKind.Other) && !keepCreatorLayers);

            if (s.copyFx)
            {
                AnimatorController copy = Copy(s.fx, folder, newPaths);
                if (copy == null)
                    return Fail(newPaths, "FX controller '" + s.fx.name + "'");
                string path = AssetDatabase.GetAssetPath(copy);
                // The copy owns its whole graph: a take-over later edits blend trees, and the creator's original files stay as they were.
                int sharedCloned = ControllerGraphCopy.MakeOwn(copy, s.fx);
                if (sharedCloned > 0)
                    Debug.Log("Toggle Tweak: the FX copy now owns " + sharedCloned + " layer objects that were stored in other files, so the original files are never edited.");
                // Kinds are read on the original (same layers, same order) so removing layers does not change them.
                var kinds = new List<AvatarPartKind>();
                for (int i = 0; i < s.fx.layers.Length; i++)
                    kinds.Add(AvatarPartKinds.LayerKind(s.fx, i, menuParameters));
                for (int i = copy.layers.Length - 1; i >= 1; i--)
                {
                    if (i >= kinds.Count || !dropLayer(kinds[i]))
                        continue;
                    made.removedLayers.Add(copy.layers[i].name);
                    droppedIndexes.Add(i);
                    GameObjectToggleBuilder.RemoveLayerKeepSync(copy, i);
                }
                if (made.removedLayers.Count > 0)
                {
                    RemoveOrphans(copy, path);
                    // Animator parameters that only the removed kinds used.
                    HashSet<string> used = CleanScanner.CollectReferencedParameters(copy);
                    copy.parameters = copy.parameters.Where(p => used.Contains(p.name) || !DropParameter(p.name, keepFaceTracking, keepCreatorLayers)).ToArray();
                }
                EditorUtility.SetDirty(copy);
                Undo.ClearUndo(copy);
                made.fx = copy;
            }

            if (s.copyParameters)
            {
                VRCExpressionParameters copy = Copy(s.parameters, folder, newPaths);
                if (copy == null)
                    return Fail(newPaths, "Expression Parameters '" + s.parameters.name + "'");
                AnimatorController fx = made.fx != null ? made.fx : s.fx;
                HashSet<string> used = fx != null ? CleanScanner.CollectReferencedParameters(fx) : new HashSet<string>();
                VRCExpressionParameters.Parameter[] all = copy.parameters ?? new VRCExpressionParameters.Parameter[0];
                copy.parameters = all.Where(p => p != null &&
                    (!DropParameter(p.name, keepFaceTracking, keepCreatorLayers) ||
                     // A creator parameter a kept layer still reads stays (only face tracking is dropped by name).
                     (used.Contains(p.name) && !(AvatarPartKinds.IsFaceTrackingParameter(p.name) && !keepFaceTracking)))).ToArray();
                made.removedParameters = all.Length - copy.parameters.Length;
                EditorUtility.SetDirty(copy);
                Undo.ClearUndo(copy);
                made.parameters = copy;
            }

            if (s.copyMenu)
            {
                string path = CopyPath(folder, AssetDatabase.GetAssetPath(s.menu));
                var menu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                menu.controls = new List<VRCExpressionsMenu.Control>();
                try
                {
                    AssetDatabase.CreateAsset(menu, path);
                }
                catch (UnityException e)
                {
                    Debug.LogWarning("Toggle Tweak: could not make '" + path + "': " + e.Message);
                }
                newPaths.Add(path);
                // The copy remembers its source menu: Import Menu's "Avatar menu" button reads it (ImportSource).
                AssetImporter menuImporter = AssetImporter.GetAtPath(path);
                string sourceGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(s.menu));
                string ignoredGuid;
                long sourceLocalId;
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s.menu, out ignoredGuid, out sourceLocalId))
                    sourceLocalId = 0;
                if (menuImporter != null && !string.IsNullOrEmpty(sourceGuid))
                {
                    menuImporter.userData = SourceTag + sourceGuid + (sourceLocalId != 0 ? "/" + sourceLocalId : "");
                    menuImporter.SaveAndReimport();
                }
                made.menu = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(path);
                if (made.menu == null)
                {
                    if (!EditorUtility.IsPersistent(menu))
                        Object.DestroyImmediate(menu);
                    return Fail(newPaths, "Expressions Menu '" + s.menu.name + "'");
                }
            }

            // Every file is made: now the layer controls of the avatar's other controllers follow the dropped FX layers. Only here,
            // so a failed Make changes nothing.
            if (droppedIndexes.Count > 0 && s.fx != null)
            {
                var newIndexOf = new int[s.fx.layers.Length];
                int shift = 0;
                for (int i = 0; i < newIndexOf.Length; i++)
                {
                    bool dropped = droppedIndexes.Contains(i);
                    newIndexOf[i] = dropped ? -1 : i - shift;
                    if (dropped)
                        shift++;
                }
                foreach (string note in FxLayerRemove.RemapForDroppedLayers(s.fx, newIndexOf, "Toggle Tweak copies"))
                    Debug.LogWarning("Toggle Tweak: " + note);
            }

            AssetDatabase.SaveAssets();
            return made;
        }

        // Copies a file into `folder` as 'TT_<name>'. Null when Unity can not copy it (the file is not in the project, the
        // disk refuses, ...). A copy that was written is noted in `newPaths` even when it can not be loaded.
        private static T Copy<T>(T source, string folder, List<string> newPaths) where T : Object
        {
            string sourcePath = AssetDatabase.GetAssetPath(source);
            if (string.IsNullOrEmpty(sourcePath))
                return null;
            string path = CopyPath(folder, sourcePath);
            if (!AssetDatabase.CopyAsset(sourcePath, path))
                return null;
            newPaths.Add(path);
            return FindInCopy(source, path);
        }

        // The object of the copied file that is the source. A file can hold several objects of one type (a VRCFury / NDMF
        // build output holds 9 controllers): LoadAssetAtPath returns the first of them, not the one the avatar used, and the
        // avatar ended up with an empty controller. A main asset is the main object of the copy (Unity renames it to the new file
        // name). A sub-asset keeps its name in the copy: the object of that type and name, and null (the copy fails, nothing is
        // switched) when there is none, never another object of the file.
        internal static T FindInCopy<T>(T source, string copyPath) where T : Object
        {
            if (AssetDatabase.IsMainAsset(source))
                return AssetDatabase.LoadMainAssetAtPath(copyPath) as T;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(copyPath))
            {
                T t = o as T;
                if (t != null && t.name == source.name)
                    return t;
            }
            return null;
        }

        // One file failed: the copies of this call (new files, never the user's) are deleted, so no half set stays in the folder.
        private static Made Fail(List<string> newPaths, string what)
        {
            foreach (string path in newPaths)
                AssetDatabase.DeleteAsset(path);
            var made = new Made();
            made.failed.Add(what);
            return made;
        }

        // The text of the failure dialog and the Warning log line of "Make TT copies".
        internal static string FailedText(Made made, string folder)
        {
            return "Could not copy " + string.Join(", ", made.failed.ToArray()) + " to " + folder +
                   ". No TT_ copy was made and the avatar still uses its old files.";
        }

        // True when a parameter of this name goes with a kind the user left out. Built-in, gesture and Toggle Tweak parameters stay.
        private static bool DropParameter(string name, bool keepFaceTracking, bool keepCreatorLayers)
        {
            switch (AvatarPartKinds.ParameterKind(name))
            {
                case AvatarPartKind.FaceTracking: return !keepFaceTracking;
                case AvatarPartKind.Other: return !keepCreatorLayers;
                default: return false;
            }
        }

        // The objects of the removed layers (blend trees, states, behaviours) that nothing uses any more.
        private static void RemoveOrphans(AnimatorController copy, string path)
        {
            foreach (Object orphan in ControllerCleaner.Find(copy).unused)
            {
                if (orphan == null || AssetDatabase.GetAssetPath(orphan) != path || AssetDatabase.IsMainAsset(orphan))
                    continue;
                AssetDatabase.RemoveObjectFromAsset(orphan);
                Object.DestroyImmediate(orphan, true);
            }
        }

        // '<folder>/TT_<name><extension>'. A TT_ prefix that is already there is not repeated.
        internal static string CopyPath(string folder, string sourcePath)
        {
            string name = Path.GetFileNameWithoutExtension(sourcePath);
            while (name.StartsWith(CopyPrefix, System.StringComparison.Ordinal))
                name = name.Substring(CopyPrefix.Length);
            if (name.Length == 0)
                name = "Copy";
            return AssetDatabase.GenerateUniqueAssetPath(folder + "/" + CopyPrefix + name + Path.GetExtension(sourcePath));
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Clean up window cleaning (Clean): Scan lists unused Toggle Tweak files, leftovers, parameters and FX layers as
    // CleanItems; Execute removes the ticked ones (files moved to the Trash folder). Parts: CleanScannerFiles/Fx.cs.

    internal enum CleanCategory
    {
        ToggleTweakFiles,
        Leftovers,
        ExpressionParameters,
        FxParameters,
        FxLayers,
        UnusedControllerObjects
    }

    internal enum CleanAction
    {
        MoveToTrash,
        RemoveLeftover,
        RemoveExpressionParameter,
        RemoveFxParameter,
        RemoveFxLayer,
        RemoveUnusedControllerObjects
    }

    // One thing the Trash tab can remove. Nothing changes until you click "Clean selected".
    internal class CleanItem
    {
        public CleanCategory category;
        public CleanAction action;
        public string label = "";
        public string detail = "";
        // MoveToTrash: the file or folder.
        public string path = "";
        // Parameter or layer name.
        public string name = "";
        public long bytes;
        public bool include = true;
        // RemoveLeftover: what Toggle Tweak made for a toggle that is no longer in the Toggles tab.
        public string layerName = "";
        public string parameterName = "";
        public bool isSlider;
        // The layer of a Reaction card (states Idle and Live). parameterName is then its menu switch, empty without one.
        public bool isLive;
        public AnimationClip onClip;
        public AnimationClip offClip;
        // False when nothing links a file to the current avatar, or when another avatar that shares the files still uses
        // the leftover or parameter (the Clean up window shows it in "Other or unknown").
        public bool thisAvatar = true;
        // Only reported: the Clean up window shows it without a check box and Execute never touches it.
        public bool reportOnly;
    }

    internal class CleanScan
    {
        public readonly List<CleanItem> items = new List<CleanItem>();
        public readonly List<string> notes = new List<string>();
        public string fxPath = "";
        public string parametersPath = "";
    }

    // Finds things that nothing uses. It only reports. CleanScanner.Execute changes the project.
    //   Files are MOVED to <project folder>/Trash (they keep their GUIDs, so you can move them back).
    //   Parameters and layers are removed from their asset (Undo works for these).
    internal static partial class CleanScanner
    {
        // Trash of the project being scanned (set by Scan and Execute). The old trash folder of earlier
        // versions is always skipped too.
        private static string currentTrash = ToggleAssetManager.LegacyTrash;

        // The one Undo step of a Clean (Execute).
        internal const string UndoName = "Toggle Tweak: Clean";

        public static string CategoryTitle(CleanCategory category)
        {
            switch (category)
            {
                case CleanCategory.ToggleTweakFiles: return "Toggle Tweak files that nothing uses";
                case CleanCategory.Leftovers: return "Toggle Tweak leftovers on the avatar (not in the Menus tab)";
                case CleanCategory.ExpressionParameters: return "Expression Parameters that no menu or animator uses";
                case CleanCategory.FxParameters: return "FX parameters that nothing reads";
                case CleanCategory.FxLayers: return "Empty FX layers";
                default: return "FX controller objects that no layer uses";
            }
        }

        public static string CategoryHelp(CleanCategory category)
        {
            switch (category)
            {
                case CleanCategory.ToggleTweakFiles:
                    return "Clips, menus and icons in the Toggle Tweak folder that no toggle, controller, menu, prefab or scene uses. " +
                           "An icon the Icon Maker made takes its recipe with it.";
                case CleanCategory.Leftovers:
                    return "FX layers that Toggle Tweak made for toggles that are no longer in the Menus tab. Cleaning removes the " +
                           "layer, its parameter and menu control (like removing the card), and moves its clips to the Trash folder.";
                case CleanCategory.ExpressionParameters:
                    return "Parameters made by Toggle Tweak are marked 'made by Toggle Tweak'. For the others, be careful: OSC tools, " +
                           "face tracking or other tools can still use them. Each one uses sync budget.";
                case CleanCategory.FxParameters:
                    return "Parameters of the FX controller that no transition, blend tree or behaviour uses, and that are not Expression Parameters.";
                case CleanCategory.FxLayers:
                    return "Layers without any state (the first layer is never listed).";
                default:
                    return "Old blend trees, states and transitions inside the FX controller file that no layer uses (for example from deleted layers). " +
                           "They do not change the avatar, but Unity may still count them. Clean saves a copy of the controller in the Trash folder, then removes only these objects. " +
                           "Clip files are not touched. Ctrl+Z does not undo it: move the copy back. 'Unused DBT leaf' lines are only reported.";
            }
        }

        // ------------------------------------------------------------------ scan

        public static CleanScan Scan(ToggleTweakProjectData project, GameObject avatar)
        {
            var scan = new CleanScan();
            currentTrash = ToggleAssetManager.TrashFolder(project);
            try
            {
                EditorUtility.DisplayProgressBar("Toggle Tweak", "Looking for files that nothing uses...", 0.1f);
                if (project != null)
                {
                    ScanToggleTweakFiles(project, avatar, scan);
                    ScanIconFiles(project, scan);
                }

                EditorUtility.DisplayProgressBar("Toggle Tweak", "Checking parameters and layers...", 0.5f);
                VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
                if (descriptor != null)
                    ScanAvatar(project, descriptor, scan);
                else
                    scan.notes.Add("No avatar is selected, so parameters and layers were not checked.");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            // Nothing is checked at first: you check only what you want to clean.
            foreach (CleanItem item in scan.items)
                item.include = false;
            return scan;
        }

        // Paths of the clips the cards of every Avatar Data in the project point to (not backups in Trash / backup folders),
        // plus the open data (its unsaved changes count).
        private static HashSet<string> ClipsUsedByAnyData(ToggleTweakProjectData open)
        {
            var datas = new List<ToggleTweakProjectData>();
            if (open != null)
                datas.Add(open);
            foreach (string guid in AssetDatabase.FindAssets("t:ToggleTweakProjectData"))
            {
                string dataPath = AssetDatabase.GUIDToAssetPath(guid);
                if (InTrash(dataPath) || IsBackupFolderPath(dataPath))
                    continue;
                var data = AssetDatabase.LoadAssetAtPath<ToggleTweakProjectData>(dataPath);
                if (data != null && !datas.Contains(data))
                    datas.Add(data);
            }
            var paths = new HashSet<string>();
            foreach (ToggleTweakProjectData data in datas)
                if (data.toggles != null)
                    foreach (ToggleConfiguration toggle in data.toggles)
                        if (toggle != null)
                            foreach (AnimationClip clip in GameObjectToggleBuilder.ClipsOf(toggle))
                                if (clip != null)
                                    paths.Add(AssetDatabase.GetAssetPath(clip));
            return paths;
        }

        private static bool InTrash(string path)
        {
            foreach (string trash in new[] { currentTrash, ToggleAssetManager.LegacyTrash })
                if (path == trash || path.StartsWith(trash + "/", StringComparison.Ordinal))
                    return true;
            return false;
        }

        private static bool IsBackupFolderName(string name)
        {
            return name.IndexOf("trash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("backup", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // True when a folder of the path (not the file name) is named like a trash or backup folder.
        internal static bool IsBackupFolderPath(string path)
        {
            string[] parts = path.Split('/');
            for (int i = 0; i < parts.Length - 1; i++)
                if (IsBackupFolderName(parts[i]))
                    return true;
            return false;
        }

        // Folders below the asset root that never hold candidates: "Test delete later...", trash and backup folders.
        private static bool IsSkippedFolderPath(string path, string root)
        {
            string below = path.StartsWith(root + "/", StringComparison.Ordinal) ? path.Substring(root.Length + 1) : path;
            string[] parts = below.Split('/');
            for (int i = 0; i < parts.Length - 1; i++)
                if (parts[i].StartsWith("Test delete later", StringComparison.OrdinalIgnoreCase) || IsBackupFolderName(parts[i]))
                    return true;
            return false;
        }

        private static string NormalizeName(string text)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (text ?? "").Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c))
                    sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '_')
                    sb.Append('_');
            }
            return sb.ToString().Trim('_');
        }

        private static long FileSize(string assetPath)
        {
            try
            {
                if (Directory.Exists(assetPath))
                    return new DirectoryInfo(assetPath).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
                if (File.Exists(assetPath))
                    return new FileInfo(assetPath).Length;
            }
            catch (Exception)
            {
                // Size is only information.
            }
            return 0;
        }

        // ------------------------------------------------------------------ clean

        public class Result
        {
            public int moved;
            public int removed;
            public int objectsRemoved;
            public string backup = "";
            public string trashFolder = "";
            public readonly List<string> errors = new List<string>();
        }

        public static Result Execute(ToggleTweakProjectData project, List<CleanItem> items, GameObject avatar)
        {
            var result = new Result();
            List<CleanItem> selected = items.Where(i => i.include && !i.reportOnly).ToList();
            if (selected.Count == 0)
                return result;

            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            VRCExpressionParameters parameters = descriptor != null ? descriptor.expressionParameters : null;
            AnimatorController fx = GetFx(descriptor);
            AnimatorController fxToWrite = fx; // fx itself stays for the dependency check of the trash step

            // A creator's original file is never written (review-2026-11-25 #3): the Expression Parameter, FX layer, FX parameter
            // and unused-object items skip a file that is not a TT_ copy, with one error line per file. The rows stay listed.
            if (parameters != null && !AvatarCopies.IsTtCopy(parameters) && selected.Any(i => i.action == CleanAction.RemoveExpressionParameter))
            {
                result.errors.Add("Parameters '" + AssetDatabase.GetAssetPath(parameters) + "' is the creator's original, not a TT_ copy: nothing was removed from it. Use TT copies first.");
                parameters = null;
            }
            if (fx != null && !AvatarCopies.IsTtCopy(fx) && selected.Any(i => i.action == CleanAction.RemoveFxLayer ||
                i.action == CleanAction.RemoveFxParameter || i.action == CleanAction.RemoveUnusedControllerObjects))
            {
                result.errors.Add("FX '" + AssetDatabase.GetAssetPath(fx) + "' is the creator's original, not a TT_ copy: no layer, parameter or object was removed from it. Use TT copies first.");
                fxToWrite = null;
            }

            // One Undo step for the whole Clean: every leftover below opens its own group ('Remove Toggle'), and the
            // collapse at the end joins them with the parameter and layer records. Moved files stay in the Trash folder.
            int undoGroup = UndoGroup.Begin(UndoName);
            try
            {
                // 0. Leftovers first: the same removal as 'Remove Toggle' (FX layer, parameters, menu control).
                //    Their clips are moved to the trash folder with the other files below.
                var leftoverClips = new List<string>();
                RemoveLeftoverItems(project, selected, avatar, result, leftoverClips);

                // 1. Parameters and layers (Undo works).
                RemoveExpressionParameterItems(parameters, selected, result);

                RemoveFxItems(fxToWrite, selected, result);

                // 1b. Objects inside the FX controller that no layer uses. A copy of the controller goes to the trash folder first.
                RemoveUnusedControllerObjectItems(project, fxToWrite, selected, result);

                // 2. Files and folders: moved to the trash folder, with their original path under it.
                MoveItemsToTrash(project, selected, fx, leftoverClips, result);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
            finally
            {
                Undo.SetCurrentGroupName(UndoName);
                Undo.CollapseUndoOperations(undoGroup);
            }
            return result;
        }

        // 0. Leftovers: the same removal as 'Remove Toggle' (FX layer, parameters, menu control). Their clips are collected in leftoverClips.
        private static void RemoveLeftoverItems(ToggleTweakProjectData project, List<CleanItem> selected, GameObject avatar, Result result, List<string> leftoverClips)
        {
            foreach (CleanItem item in selected.Where(i => i.action == CleanAction.RemoveLeftover))
            {
                var ghost = new ToggleConfiguration
                {
                    toggleName = item.layerName.Substring(3),
                    layerName = item.layerName,
                    parameterName = item.parameterName,
                    kind = item.isSlider ? ToggleKind.Slider : ToggleKind.Toggle,
                    onClip = item.onClip,
                    offClip = item.offClip,
                    applied = true
                };
                if (item.isLive)
                {
                    ghost.liveSetup = true;
                    ghost.live = new LiveReaction { menuSwitch = item.parameterName.Length > 0 };
                    // Remove takes only a parameter Toggle Tweak added. The value it read ("Voice", a contact) may be the
                    // creator's: it stays, and the next scan lists it when nothing reads it.
                    if (item.parameterName.Length > 0)
                        ghost.live.addedParameters.Add(item.parameterName);
                }
                ghost.EnsureId();

                if (GameObjectToggleBuilder.Remove(project, ghost, avatar, out string message, keepClips: true))
                {
                    result.removed++;
                    foreach (AnimationClip clip in new[] { item.onClip, item.offClip })
                    {
                        string clipPath = clip != null ? AssetDatabase.GetAssetPath(clip) : "";
                        if (clipPath.Length > 0 && !leftoverClips.Contains(clipPath))
                            leftoverClips.Add(clipPath);
                    }
                }
                else
                {
                    result.errors.Add(item.layerName + ": " + message);
                }
            }
        }

        // 1a. Expression parameters (Undo works).
        private static void RemoveExpressionParameterItems(VRCExpressionParameters parameters, List<CleanItem> selected, Result result)
        {
            if (parameters != null && selected.Any(i => i.action == CleanAction.RemoveExpressionParameter))
            {
                Undo.RecordObject(parameters, "Toggle Tweak Clean");
                var names = new HashSet<string>(selected.Where(i => i.action == CleanAction.RemoveExpressionParameter).Select(i => i.name));
                int before = parameters.parameters.Length;
                parameters.parameters = parameters.parameters.Where(p => p == null || !names.Contains(p.name)).ToArray();
                result.removed += before - parameters.parameters.Length;
                EditorUtility.SetDirty(parameters);
            }
        }

        // 1b. Empty FX layers and unused FX parameters (Undo works).
        private static void RemoveFxItems(AnimatorController fx, List<CleanItem> selected, Result result)
        {
            if (fx != null && selected.Any(i => i.action == CleanAction.RemoveFxParameter || i.action == CleanAction.RemoveFxLayer))
            {
                Undo.RegisterCompleteObjectUndo(fx, "Toggle Tweak Clean");

                var layerNames = new HashSet<string>(selected.Where(i => i.action == CleanAction.RemoveFxLayer).Select(i => i.name));
                for (int i = fx.layers.Length - 1; i >= 1; i--)
                {
                    AnimatorControllerLayer layer = fx.layers[i];
                    if (!layerNames.Contains(layer.name))
                        continue;
                    // Check again that it is still empty.
                    if (layer.stateMachine != null && (layer.stateMachine.states.Length > 0 || layer.stateMachine.stateMachines.Length > 0))
                        continue;
                    GameObjectToggleBuilder.RemoveLayerKeepSync(fx, i);
                    result.removed++;
                }

                var parameterNames = new HashSet<string>(selected.Where(i => i.action == CleanAction.RemoveFxParameter).Select(i => i.name));
                AnimatorControllerParameter[] current = fx.parameters;
                for (int i = current.Length - 1; i >= 0; i--)
                {
                    if (!parameterNames.Contains(current[i].name))
                        continue;
                    fx.RemoveParameter(i);
                    result.removed++;
                }
                EditorUtility.SetDirty(fx);
            }
        }

        // 1c. Objects inside the FX controller that no layer uses. A copy of the controller goes to the trash folder first.
        private static void RemoveUnusedControllerObjectItems(ToggleTweakProjectData project, AnimatorController fx, List<CleanItem> selected, Result result)
        {
            if (fx != null && selected.Any(i => i.action == CleanAction.RemoveUnusedControllerObjects))
            {
                if (ControllerCleaner.Remove(project, fx, out int objectsRemoved, out string controllerBackup, out string controllerError))
                {
                    result.objectsRemoved += objectsRemoved;
                    result.backup = controllerBackup;
                }
                else
                {
                    result.errors.Add("FX controller: " + controllerError);
                }
            }
        }

        // 2. Files and folders: moved to the trash folder, with their original path under it.
        private static void MoveItemsToTrash(ToggleTweakProjectData project, List<CleanItem> selected, AnimatorController fx, List<string> leftoverClips, Result result)
        {
            List<CleanItem> moves = selected.Where(i => i.action == CleanAction.MoveToTrash && !string.IsNullOrEmpty(i.path)).ToList();

            // Clips of removed leftovers: only files in the Toggle Tweak folder that no controller uses any more: not this
            // FX, and not another controller in Assets/ (an avatar copy's TT_ FX shares the original's clips).
            string toolRoot = project != null && !string.IsNullOrEmpty(project.assetRoot) ? project.assetRoot.TrimEnd('/') + "/" : null;
            var fxDependencies = fx != null ? new HashSet<string>(AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(fx), true)) : new HashSet<string>();
            if (leftoverClips.Count > 0)
                fxDependencies.UnionWith(ClipsUsedByControllers(project));
            // A clip a card of any Avatar Data still uses stays (audit TAB-5: an imported card shared the leftover's clip).
            HashSet<string> cardClips = leftoverClips.Count > 0 ? ClipsUsedByAnyData(project) : new HashSet<string>();
            foreach (string clipPath in leftoverClips)
            {
                if (toolRoot == null || !clipPath.StartsWith(toolRoot, StringComparison.Ordinal) || fxDependencies.Contains(clipPath) ||
                    cardClips.Contains(clipPath) || moves.Any(m => m.path == clipPath))
                    continue;
                moves.Add(new CleanItem { action = CleanAction.MoveToTrash, path = clipPath });
            }
            if (moves.Count > 0)
            {
                result.trashFolder = ToggleAssetManager.TrashFolder(project) + "/" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
                var moved = new List<string>();
                foreach (CleanItem item in moves)
                {
                    string relative = item.path.Substring("Assets/".Length);
                    string destination = result.trashFolder + "/" + relative;
                    string parent = Path.GetDirectoryName(destination).Replace('\\', '/');
                    ToggleAssetManager.EnsureFolder(parent);

                    string error = AssetDatabase.MoveAsset(item.path, destination);
                    if (string.IsNullOrEmpty(error))
                    {
                        result.moved++;
                        moved.Add(destination);
                    }
                    else
                        result.errors.Add(item.path + ": " + error);
                }
                ReleaseIcons(project, moved);
            }
        }

        // Everything the animator and override controllers in Assets/ use directly, except the ones in the trash folder.
        // Direct references are enough for clips: a controller holds its clips (blend trees and sub-state machines are
        // inside the same file) and an override controller its override clips plus its base controller, whose own references
        // are followed here too (also when that base sits in the trash folder: the override still plays its clips).
        // The recursive chain (clip -> material -> texture) cost ~5 s per Clean in a project with many avatars.
        private static HashSet<string> ClipsUsedByControllers(ToggleTweakProjectData project)
        {
            string trash = ToggleAssetManager.TrashFolder(project).TrimEnd('/') + "/";
            var used = new HashSet<string>();
            var guids = AssetDatabase.FindAssets("t:AnimatorController", new[] { "Assets" })
                .Concat(AssetDatabase.FindAssets("t:AnimatorOverrideController", new[] { "Assets" }));
            foreach (string path in guids.Select(AssetDatabase.GUIDToAssetPath).Distinct())
            {
                if (path.StartsWith(trash, StringComparison.Ordinal))
                    continue;
                AddDirectReferences(path, used, new HashSet<string>());
            }
            return used;
        }

        // The direct references of a controller; for a controller it points to (an override's base, maybe itself an
        // override) its direct references too. `seen` stops a loop.
        private static void AddDirectReferences(string path, HashSet<string> used, HashSet<string> seen)
        {
            if (!seen.Add(path))
                return;
            foreach (string dependency in AssetDatabase.GetDependencies(path, false))
            {
                used.Add(dependency);
                if (dependency != path && AssetDatabase.GetMainAssetTypeAtPath(dependency) is Type type &&
                    typeof(RuntimeAnimatorController).IsAssignableFrom(type))
                    AddDirectReferences(dependency, used, seen);
            }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024L)
                return (bytes / (1024f * 1024f)).ToString("0.0") + " MB";
            if (bytes >= 1024L)
                return (bytes / 1024f).ToString("0") + " KB";
            return bytes + " B";
        }
    }
}

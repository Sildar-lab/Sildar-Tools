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
    // Clean scan of the Toggle Tweak files (clips, menus and menu pages) under the asset root.
    internal static partial class CleanScanner
    {
        // Clips and menus under the asset root that are not reachable from anything that is used.
        // Used = a scene, prefab, animator controller, override controller or menu in Assets/ depends on it, or ANY Toggle Tweak
        // data asset of the project (not only the data of the current avatar) points to it.
        // Files in the Trash folder, in backup folders and in "Test delete later" folders are never candidates.
        private static void ScanToggleTweakFiles(ToggleTweakProjectData project, GameObject avatar, CleanScan scan)
        {
            string root = string.IsNullOrEmpty(project.assetRoot) ? "" : project.assetRoot.TrimEnd('/');
            if (root.Length == 0 || !AssetDatabase.IsValidFolder(root))
            {
                scan.notes.Add("The Toggle Tweak folder was not found, so its files were not checked.");
                return;
            }

            HashSet<string> candidates = FindFileCandidates(root);
            if (candidates.Count == 0)
                return;

            HashSet<string> referrers = FindReferrers();
            List<ToggleTweakProjectData> dataAssets = CollectDataAssets(project, referrers);

            // Candidate -> candidates that it references (menus reference other menus).
            var links = new Dictionary<string, List<string>>();
            HashSet<string> used = FindUsedByReferrers(referrers, candidates, links);

            // The data assets as they are in memory (also unsaved changes): clips, menus and menu pages.
            foreach (ToggleTweakProjectData data in dataAssets)
                AddDataReferences(data, candidates, used);

            AddOpenSceneReferences(candidates, used);
            SpreadUsed(used, links);

            // Which unused files can be linked to the current avatar?
            var unused = candidates.Where(p => !used.Contains(p)).OrderBy(p => p).ToList();
            var ofAvatar = FindFilesOfAvatar(project, avatar, root, unused);
            SpreadAvatarLinks(ofAvatar, used, links);

            // Only ONE data asset uses this asset root: every candidate below it belongs to this avatar.
            // (Data assets in trash and backup folders are not in dataAssets.) Several data assets on the same root: name heuristic only.
            int sameRoot = dataAssets.Count(d => d != null && !string.IsNullOrEmpty(d.assetRoot) &&
                                                 string.Equals(d.assetRoot.TrimEnd('/'), root, StringComparison.OrdinalIgnoreCase));
            bool onlyOwner = sameRoot <= 1;

            AddUnusedFileItems(scan, unused, ofAvatar, onlyOwner, root);
        }

        // Clips and menus under the asset root (not in trash, skipped folders or .fbx files).
        private static HashSet<string> FindFileCandidates(string root)
        {
            var candidates = new HashSet<string>();
            foreach (string filter in new[] { "t:AnimationClip", "t:VRCExpressionsMenu" })
            {
                foreach (string guid in AssetDatabase.FindAssets(filter, new[] { root }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!InTrash(path) && !IsSkippedFolderPath(path, root) && !path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                        candidates.Add(path);
                }
            }
            return candidates;
        }

        // Referrers: assets that can use a clip or a menu.
        private static HashSet<string> FindReferrers()
        {
            var referrers = new HashSet<string>();
            foreach (string filter in new[] { "t:Scene", "t:Prefab", "t:AnimatorController", "t:AnimatorOverrideController", "t:VRCExpressionsMenu" })
                foreach (string guid in AssetDatabase.FindAssets(filter))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!InTrash(path) && path.StartsWith("Assets/", StringComparison.Ordinal))
                        referrers.Add(path);
                }
            return referrers;
        }

        // Every Toggle Tweak data asset in the project counts, not only the one of the current avatar.
        // Backups of data assets (trash and backup folders) do not. Their paths are added to the referrers.
        private static List<ToggleTweakProjectData> CollectDataAssets(ToggleTweakProjectData project, HashSet<string> referrers)
        {
            var dataAssets = new List<ToggleTweakProjectData>();
            foreach (string guid in AssetDatabase.FindAssets("t:ToggleTweakProjectData"))
            {
                string dataPath = AssetDatabase.GUIDToAssetPath(guid);
                if (InTrash(dataPath) || IsBackupFolderPath(dataPath))
                    continue;
                var data = AssetDatabase.LoadAssetAtPath<ToggleTweakProjectData>(dataPath);
                if (data == null)
                    continue;
                dataAssets.Add(data);
                referrers.Add(dataPath);
            }
            if (!dataAssets.Contains(project))
                dataAssets.Add(project);
            string projectPath = AssetDatabase.GetAssetPath(project);
            if (!string.IsNullOrEmpty(projectPath))
                referrers.Add(projectPath);
            return dataAssets;
        }

        // Candidates that a non-candidate referrer depends on are used; a candidate referrer's candidate deps go to links.
        private static HashSet<string> FindUsedByReferrers(HashSet<string> referrers, HashSet<string> candidates,
                                                           Dictionary<string, List<string>> links)
        {
            var used = new HashSet<string>();
            foreach (string referrer in referrers)
            {
                string[] deps = AssetDatabase.GetDependencies(referrer, false);
                bool referrerIsCandidate = candidates.Contains(referrer);
                foreach (string dep in deps)
                {
                    if (dep == referrer || !candidates.Contains(dep))
                        continue;
                    if (referrerIsCandidate)
                    {
                        if (!links.TryGetValue(referrer, out List<string> list))
                            links[referrer] = list = new List<string>();
                        list.Add(dep);
                    }
                    else
                    {
                        used.Add(dep);
                    }
                }
            }
            return used;
        }

        // Unsaved changes in open scenes: the avatars there count as used too.
        private static void AddOpenSceneReferences(HashSet<string> candidates, HashSet<string> used)
        {
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                var scene = EditorSceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                    continue;
                foreach (GameObject rootObject in scene.GetRootGameObjects())
                    foreach (VRCAvatarDescriptor d in rootObject.GetComponentsInChildren<VRCAvatarDescriptor>(true))
                        foreach (UnityEngine.Object dep in EditorUtility.CollectDependencies(new UnityEngine.Object[] { d }))
                        {
                            string path = dep != null ? AssetDatabase.GetAssetPath(dep) : null;
                            if (!string.IsNullOrEmpty(path) && candidates.Contains(path))
                                used.Add(path);
                        }
            }
        }

        // The files of `files` (in the Trash folder) that an avatar, a prefab, a scene or an Avatar Data still uses: Ctrl+Z after a
        // removal brings the menu button or card back, but its menu page or clip stays in the Trash folder. Read only.
        internal static List<string> UsedTrashFiles(ToggleTweakProjectData project, List<string> files)
        {
            currentTrash = ToggleAssetManager.TrashFolder(project);
            var candidates = new HashSet<string>(files);
            var used = new HashSet<string>();
            if (candidates.Count == 0)
                return new List<string>();
            // Not saved yet (an Undo just now): the open avatars and the Avatar Data as they are in memory.
            AddOpenSceneReferences(candidates, used);
            var saved = new HashSet<string>();
            foreach (ToggleTweakProjectData data in CollectDataAssets(project, saved).Where(d => d != null))
                used.UnionWith(EditorUtility.CollectDependencies(new UnityEngine.Object[] { data })
                    .Where(dep => dep != null).Select(dep => AssetDatabase.GetAssetPath(dep)).Where(candidates.Contains));
            // As saved: avatars in scenes and prefabs that are not open.
            foreach (string filter in new[] { "t:Scene", "t:Prefab" })
                foreach (string guid in AssetDatabase.FindAssets(filter, new[] { "Assets" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!InTrash(path))
                        saved.Add(path);
                }
            // One call for all of them is the fastest way; the first one after Unity opens can still take many seconds.
            EditorUtility.DisplayProgressBar("Toggle Tweak", "Checking if files in the Trash folder are still used...", 0.5f);
            try
            {
                used.UnionWith(AssetDatabase.GetDependencies(saved.ToArray(), true).Where(candidates.Contains));
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            return files.Where(used.Contains).ToList();
        }

        // A candidate that a used candidate references is used too.
        private static void SpreadUsed(HashSet<string> used, Dictionary<string, List<string>> links)
        {
            var queue = new Queue<string>(used);
            while (queue.Count > 0)
            {
                string current = queue.Dequeue();
                if (!links.TryGetValue(current, out List<string> next))
                    continue;
                foreach (string dep in next)
                    if (used.Add(dep))
                        queue.Enqueue(dep);
            }
        }

        // An unused candidate that a file of the avatar references belongs to the avatar too ("linked from ...").
        private static void SpreadAvatarLinks(Dictionary<string, string> ofAvatar, HashSet<string> used,
                                              Dictionary<string, List<string>> links)
        {
            var linkQueue = new Queue<string>(ofAvatar.Keys);
            while (linkQueue.Count > 0)
            {
                string current = linkQueue.Dequeue();
                if (!links.TryGetValue(current, out List<string> next))
                    continue;
                foreach (string dep in next)
                    if (!used.Contains(dep) && !ofAvatar.ContainsKey(dep))
                    {
                        ofAvatar[dep] = "linked from " + Path.GetFileName(current);
                        linkQueue.Enqueue(dep);
                    }
            }
        }

        // One Move to Trash item per unused file; it counts for this avatar when linked to it or the root has one owner.
        // The detail names the kind and the folder under the Toggle Tweak folder (the name is already in the row; the full path is in the tooltip).
        private static void AddUnusedFileItems(CleanScan scan, List<string> unused, Dictionary<string, string> ofAvatar, bool onlyOwner, string root)
        {
            foreach (string path in unused)
            {
                bool isMenu = AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(VRCExpressionsMenu);
                string reason;
                bool mine = ofAvatar.TryGetValue(path, out reason);
                if (!mine && onlyOwner)
                {
                    mine = true;
                    reason = "in this avatar's folder";
                }
                scan.items.Add(new CleanItem
                {
                    category = CleanCategory.ToggleTweakFiles,
                    action = CleanAction.MoveToTrash,
                    label = Path.GetFileName(path),
                    detail = (isMenu ? "Menu" : "Clip") + " - " + ShortFolder(path, root) + (mine ? "  (" + reason + ")" : ""),
                    path = path,
                    bytes = FileSize(path),
                    thisAvatar = mine,
                    include = true
                });
            }
        }

        // The file's folder under the Toggle Tweak folder ("Airy_Guide/Animations"), "top of the Toggle Tweak folder" for a file
        // right in it, the whole folder for a file outside it.
        internal static string ShortFolder(string path, string root)
        {
            string folder = (Path.GetDirectoryName(path) ?? "").Replace('\\', '/');
            if (string.IsNullOrEmpty(root))
                return folder;
            if (string.Equals(folder, root, StringComparison.OrdinalIgnoreCase))
                return "top of the Toggle Tweak folder";
            if (folder.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                return folder.Substring(root.Length + 1);
            return folder;
        }

        // Clips, menus and menu pages that a data asset points to (the objects in memory, so unsaved changes count).
        private static void AddDataReferences(ToggleTweakProjectData data, HashSet<string> candidates, HashSet<string> used)
        {
            Action<UnityEngine.Object> add = asset =>
            {
                if (asset == null)
                    return;
                string path = AssetDatabase.GetAssetPath(asset);
                if (!string.IsNullOrEmpty(path) && candidates.Contains(path))
                    used.Add(path);
            };

            if (data.toggles != null)
                foreach (ToggleConfiguration toggle in data.toggles)
                {
                    if (toggle == null)
                        continue;
                    foreach (AnimationClip clip in GameObjectToggleBuilder.ClipsOf(toggle))
                        add(clip);
                    add(toggle.choiceMenu);
                    add(toggle.importedFromMenu);
                    if (toggle.choiceMenuPages != null)
                        foreach (VRCExpressionsMenu page in toggle.choiceMenuPages)
                            add(page);
                }
            if (data.groups != null)
                foreach (ToggleGroup group in data.groups)
                {
                    if (group == null)
                        continue;
                    add(group.subMenu);
                    add(group.importedFromMenu);
                    if (group.overflowPages != null)
                        foreach (VRCExpressionsMenu page in group.overflowPages)
                            add(page);
                }
            if (data.rootOverflowPages != null)
                foreach (VRCExpressionsMenu page in data.rootOverflowPages)
                    add(page);
        }

        // Unused files that can be linked to the current avatar: path -> reason. A file is linked when it is in a folder named like
        // the avatar (or the asset root is that folder), or when its name starts with the name of a toggle, preset or menu of this avatar.
        // Everything else is "Other or unknown".
        private static Dictionary<string, string> FindFilesOfAvatar(ToggleTweakProjectData project, GameObject avatar, string root, List<string> files)
        {
            var result = new Dictionary<string, string>();
            string folderName = ToggleAssetManager.AvatarFolderName(avatar);

            var names = new List<KeyValuePair<string, string>>();
            if (project.toggles != null)
                foreach (ToggleConfiguration t in project.toggles)
                    if (t != null && NormalizeName(t.toggleName).Length >= 3)
                        names.Add(new KeyValuePair<string, string>(NormalizeName(t.toggleName), "name matches the toggle '" + t.toggleName + "'"));
            if (project.presets != null)
                foreach (PresetConfiguration p in project.presets)
                    if (p != null && NormalizeName(p.presetName).Length >= 3)
                        names.Add(new KeyValuePair<string, string>(NormalizeName(p.presetName), "name matches the preset '" + p.presetName + "'"));
            if (project.groups != null)
                foreach (ToggleGroup g in project.groups)
                    if (g != null && NormalizeName(g.groupName).Length >= 3)
                        names.Add(new KeyValuePair<string, string>(NormalizeName(g.groupName), "name matches the menu '" + g.groupName + "'"));

            bool rootIsAvatarFolder = !string.IsNullOrEmpty(folderName) && string.Equals(Path.GetFileName(root), folderName, StringComparison.OrdinalIgnoreCase);
            foreach (string path in files)
            {
                if (rootIsAvatarFolder)
                {
                    result[path] = "in the folder of this avatar";
                    continue;
                }

                string[] parts = (path.StartsWith(root + "/", StringComparison.Ordinal) ? path.Substring(root.Length + 1) : path).Split('/');
                bool inAvatarFolder = false;
                if (!string.IsNullOrEmpty(folderName))
                    for (int i = 0; i < parts.Length - 1 && !inAvatarFolder; i++)
                        inAvatarFolder = string.Equals(parts[i], folderName, StringComparison.OrdinalIgnoreCase);
                if (inAvatarFolder)
                {
                    result[path] = "in the folder '" + folderName + "'";
                    continue;
                }

                string baseName = NormalizeName(Path.GetFileNameWithoutExtension(path));
                if (baseName.StartsWith("choice_", StringComparison.Ordinal))
                    baseName = baseName.Substring(7);
                foreach (KeyValuePair<string, string> name in names)
                    if (baseName == name.Key || baseName.StartsWith(name.Key + "_", StringComparison.Ordinal))
                    {
                        result[path] = name.Value;
                        break;
                    }
            }
            return result;
        }
    }
}

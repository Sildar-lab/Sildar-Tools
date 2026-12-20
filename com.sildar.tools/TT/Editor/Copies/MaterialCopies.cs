using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // TT_ copies of the avatar's materials for every action that writes shader mark tags (ADR 2026-11-26). The creator's .mat file
    // is never changed: the copy is made (or found again), every renderer slot of the avatar that holds the creator material is
    // pointed at the copy, and the mark goes on the copy. The copy remembers its source in the importer's userData ("tt-source:<guid>").
    internal static class MaterialCopies
    {
        private const string SourceTag = "tt-source:";

        // Creator material -> the avatar's TT_ copy, for each of `materials`; a material that is already a TT_ copy maps to itself.
        // Slots of every renderer of the avatar (inactive ones too) that hold a source are switched (Undo.RecordObject).
        // `newPaths` gets the files this call made. A material that can not be copied (no file, the disk refuses): the files of this
        // call are deleted, nothing is switched, the result is null and `failed` names the material.
        public static Dictionary<Material, Material> UseCopies(GameObject avatar, IEnumerable<Material> materials, string folder,
            List<string> newPaths, out string failed)
        {
            failed = null;
            var map = new Dictionary<Material, Material>();
            var made = new List<string>();
            foreach (Material source in materials.Where(m => m != null).Distinct())
            {
                if (AvatarCopies.IsTtCopy(source))
                {
                    map[source] = source;
                    continue;
                }
                Material copy = FindCopy(avatar, source, folder) ?? MakeCopy(source, folder, made);
                if (copy == null)
                {
                    DeleteCopies(made);
                    failed = "'" + source.name + "'";
                    return null;
                }
                map[source] = copy;
            }

            foreach (KeyValuePair<Material, Material> pair in map)
                if (pair.Key != pair.Value)
                    SwitchSlots(avatar, pair.Key, pair.Value);
            newPaths.AddRange(made);
            return map;
        }

        // Check fixes: the fixable materials of every issue are replaced by their copies (the lists are remapped in place), so the
        // mark writers (ShaderAdapters.Fix / UnlockMarkLock) only ever see TT_ copies. False: nothing was switched, `failed` names why.
        public static bool UseCopiesForIssues(GameObject avatar, IEnumerable<AnimatedMarkIssue> issues, string folder,
            List<string> newPaths, out string failed)
        {
            List<AnimatedMarkIssue> list = issues.Where(i => i != null).ToList();
            Dictionary<Material, Material> map = UseCopies(avatar, list.SelectMany(i => i.fixable), folder, newPaths, out failed);
            if (map == null)
                return false;
            foreach (AnimatedMarkIssue issue in list)
            {
                List<Material> mapped = issue.fixable.Where(m => m != null).Select(m => map[m]).Distinct().ToList();
                issue.fixable.Clear();
                issue.fixable.AddRange(mapped);
            }
            return true;
        }

        // Deletes the copy files a call made (a revert; never a file that was already there).
        public static void DeleteCopies(IEnumerable<string> paths)
        {
            foreach (string path in paths)
                if (!string.IsNullOrEmpty(path))
                    AssetDatabase.DeleteAsset(path);
        }

        // The places that put a creator material back on a slot while they are on: swap rows of this avatar's TT cards, and the
        // clips of its TT_ FX copy (object reference curves on m_Materials). Read only; one text per place.
        public static List<string> SwapBackUsers(ToggleTweakProjectData project, GameObject avatar, IEnumerable<Material> sources)
        {
            var result = new List<string>();
            var set = new HashSet<Material>(sources.Where(m => m != null));
            if (set.Count == 0)
                return result;

            if (project != null)
                foreach (ToggleConfiguration toggle in project.toggles.Where(t => t != null && t.actions != null))
                    foreach (ToggleAction action in toggle.actions)
                    {
                        if (action == null || action.actionType != ToggleActionType.MaterialSwap)
                            continue;
                        Material hit = set.Contains(action.onMaterial) ? action.onMaterial : set.Contains(action.offMaterial) ? action.offMaterial : null;
                        if (hit != null)
                            result.Add("card '" + toggle.toggleName + "' (swap row on " + action.targetPath + ": " + hit.name + ")");
                    }

            var descriptor = avatar != null ? AvatarDescriptorUtility.GetDescriptor(avatar) : null;
            var fx = descriptor != null ? AvatarDescriptorUtility.GetFxController(descriptor, false) : null;
            if (fx != null && AvatarCopies.IsTtCopy(fx))
                foreach (AnimationClip clip in fx.animationClips.Where(c => c != null).Distinct())
                    foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                    {
                        if (binding.propertyName == null || !binding.propertyName.StartsWith("m_Materials.Array.data[", System.StringComparison.Ordinal))
                            continue;
                        ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
                        Material hit = keys.Select(k => k.value as Material).FirstOrDefault(m => m != null && set.Contains(m));
                        if (hit != null)
                        {
                            result.Add("clip '" + clip.name + "' (" + hit.name + " on " + binding.path + ")");
                            break;
                        }
                    }
            return result;
        }

        // One ActionLog Warning line when something puts a creator material back on a slot. Nothing is changed.
        public static void WarnSwapBack(ToggleTweakProjectData project, GameObject avatar, IEnumerable<Material> sources)
        {
            List<string> users = SwapBackUsers(project, avatar, sources);
            if (users.Count > 0)
                ActionLog.Add("TT_ material copies", "These put the unmarked creator material back while they are on: " +
                                                     string.Join("; ", users.ToArray()) + ".", ActionLevel.Warning);
        }

        // The avatar's copy of `source`: a TT_ material one of its slots already uses, else one in the folder, both found by the
        // source GUID kept in the copy's importer.
        private static Material FindCopy(GameObject avatar, Material source, string folder)
        {
            string guid = SourceKey(source);
            if (string.IsNullOrEmpty(guid))
                return null;
            if (avatar != null)
                foreach (Renderer renderer in avatar.GetComponentsInChildren<Renderer>(true))
                    foreach (Material m in renderer.sharedMaterials)
                        if (m != null && AvatarCopies.IsTtCopy(m) && SourceOf(m) == guid)
                            return m;
            if (AssetDatabase.IsValidFolder(folder))
                foreach (string found in AssetDatabase.FindAssets("t:Material", new[] { folder }))
                {
                    var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(found));
                    if (m != null && AvatarCopies.IsTtCopy(m) && SourceOf(m) == guid)
                        return m;
                }
            return null;
        }

        // "<guid>:<local id>": a material inside a model file shares the file's GUID with its siblings, the local id tells them apart.
        private static string SourceKey(Material source)
        {
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long localId) || string.IsNullOrEmpty(guid))
                return null;
            return guid + ":" + localId;
        }

        private static string SourceOf(Material copy)
        {
            AssetImporter importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(copy));
            string data = importer != null ? importer.userData : "";
            return !string.IsNullOrEmpty(data) && data.StartsWith(SourceTag, System.StringComparison.Ordinal) ? data.Substring(SourceTag.Length) : "";
        }

        // Null when the material is not a file in the project or the disk refuses.
        private static Material MakeCopy(Material source, string folder, List<string> made)
        {
            string sourcePath = AssetDatabase.GetAssetPath(source);
            if (string.IsNullOrEmpty(sourcePath) || !AssetDatabase.IsValidFolder(folder))
                return null;
            string path = AvatarCopies.CopyPath(folder, sourcePath);
            if (AssetDatabase.IsMainAsset(source) && sourcePath.EndsWith(".mat", System.StringComparison.OrdinalIgnoreCase))
            {
                if (!AssetDatabase.CopyAsset(sourcePath, path))
                    return null;
            }
            else
            {
                // A material inside a model or another asset file: CopyAsset would copy the whole file, so only this material is written.
                path = System.IO.Path.ChangeExtension(path, ".mat");
                path = AssetDatabase.GenerateUniqueAssetPath(path);
                try { AssetDatabase.CreateAsset(new Material(source), path); }
                catch (System.Exception) { return null; }
            }
            made.Add(path);
            AssetImporter importer = AssetImporter.GetAtPath(path);
            if (importer != null)
            {
                importer.userData = SourceTag + SourceKey(source);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        private static void SwitchSlots(GameObject avatar, Material source, Material copy)
        {
            if (avatar == null)
                return;
            foreach (Renderer renderer in avatar.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i] == source)
                    {
                        if (!changed)
                            Undo.RecordObject(renderer, "Toggle Tweak: Use TT_ material copy");
                        slots[i] = copy;
                        changed = true;
                    }
                if (!changed)
                    continue;
                renderer.sharedMaterials = slots;
                EditorUtility.SetDirty(renderer);
                if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }
    }
}

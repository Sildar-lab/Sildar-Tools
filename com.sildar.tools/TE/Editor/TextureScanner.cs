#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Read-only logic of the Texture Extractor: scan materials and find problem slots. No dialogs, no window state.
    internal static class TextureScanner
    {
        // Textures inside these folders are not processed. They are listed in a separate section.
        // Unity paths always use "/", even on Windows. The list is a setting ("Folders to skip", Extract tab): EditorPrefs,
        // so it stays on this computer. No saved value = the default; a saved empty list stays empty.
        internal const string PrefSkipFolders = "TextureExtractor.SkipFolders";
        internal const string DefaultSkipFolder = "Assets/_PoiyomiShaders";
        private static List<string> _ignored;

        internal static IReadOnlyList<string> IgnoredFolders
        {
            get
            {
                if (_ignored != null) return _ignored;
                _ignored = new List<string>();
                if (!EditorPrefs.HasKey(PrefSkipFolders)) _ignored.Add(DefaultSkipFolder);
                else
                    foreach (string part in EditorPrefs.GetString(PrefSkipFolders, "").Split('|'))
                        if (part.Length > 0 && !_ignored.Contains(part)) _ignored.Add(part);
                return _ignored;
            }
        }

        // Saves a new list (saved to EditorPrefs); blanks and repeats are dropped. null = back to the default.
        internal static void SetIgnoredFolders(IEnumerable<string> folders)
        {
            if (folders == null)
            {
                EditorPrefs.DeleteKey(PrefSkipFolders);
                _ignored = null;
                return;
            }
            var list = new List<string>();
            foreach (string f in folders)
                if (!string.IsNullOrWhiteSpace(f) && !list.Contains(f.Trim())) list.Add(f.Trim());
            _ignored = list;
            EditorPrefs.SetString(PrefSkipFolders, string.Join("|", list));
        }

        // Material Cleaner scan: fills data with the unused texture slots of every material. Locked materials are counted, not scanned.
        internal static void FindUnused(IEnumerable<MaterialEntry> materials, Dictionary<Material, List<SlotInfo>> data, out int lockedSkipped)
        {
            FindUnused(materials, data, out lockedSkipped, out _);
        }

        // brokenSkipped: materials whose shader is missing or broken (pink). Their shader lists no properties, so every saved
        // texture would look unused and Remove unused would wipe them (audit CLN-1): they are skipped.
        // lockedSkipped here counts locked and other "Hidden/" shaders together (older callers and tests).
        internal static void FindUnused(IEnumerable<MaterialEntry> materials, Dictionary<Material, List<SlotInfo>> data,
            out int lockedSkipped, out int brokenSkipped)
        {
            int hiddenSkipped;
            FindUnused(materials, data, out lockedSkipped, out brokenSkipped, out hiddenSkipped);
            lockedSkipped += hiddenSkipped;
        }

        // hiddenSkipped: materials on another generated "Hidden/" shader (not a locked one). They are skipped like locked
        // ones, but cannot be unlocked, so the Cleaner note words them apart.
        internal static void FindUnused(IEnumerable<MaterialEntry> materials, Dictionary<Material, List<SlotInfo>> data,
            out int lockedSkipped, out int brokenSkipped, out int hiddenSkipped)
        {
            lockedSkipped = 0;
            brokenSkipped = 0;
            hiddenSkipped = 0;
            foreach (MaterialEntry entry in materials)
            {
                Material m = entry.Material;
                if (m == null) continue;
                if (IsBrokenShader(m.shader)) { brokenSkipped++; continue; }
                // Locked (Poiyomi / Thry) or another generated "Hidden/" shader: its properties are not the original ones, so
                // the saved slots would look unused (audit CLN-2). Skipped.
                if (ShaderLock.IsLocked(m)) { lockedSkipped++; continue; }
                if (m.shader.name.StartsWith("Hidden/", StringComparison.Ordinal)) { hiddenSkipped++; continue; }

                List<SlotInfo> unused = FindUnusedSlots(m);
                if (unused.Count > 0) data[m] = unused;
            }
        }

        // Missing References scan: fills data with the slots whose texture is gone.
        internal static void FindMissing(IEnumerable<MaterialEntry> materials, Dictionary<Material, List<SlotInfo>> data)
        {
            foreach (MaterialEntry entry in materials)
            {
                Material m = entry.Material;
                if (m == null) continue;

                var found = new List<SlotInfo>();
                using var so = new SerializedObject(m);
                SerializedProperty texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
                if (texEnvs == null) continue;

                for (int i = 0; i < texEnvs.arraySize; i++)
                {
                    SerializedProperty element = texEnvs.GetArrayElementAtIndex(i);
                    SerializedProperty tex = element.FindPropertyRelative("second.m_Texture");

                    // Reference is null but the stored ID is not 0 = the target is missing.
                    if (tex.objectReferenceValue == null && tex.objectReferenceInstanceIDValue != 0)
                    {
                        // The file is still there and only failed to load (import error, being imported): never listed, so
                        // Clear missing cannot drop a texture that comes back (audit MISS-1).
                        if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(tex.objectReferenceInstanceIDValue, out string guid, out long _))
                        {
                            string file = AssetDatabase.GUIDToAssetPath(guid);
                            if (!string.IsNullOrEmpty(file) && File.Exists(file)) continue;
                        }
                        string name = element.FindPropertyRelative("first").stringValue;
                        found.Add(new SlotInfo { Property = name, Description = name + "  (Missing)" });
                    }
                }

                if (found.Count > 0) data[m] = found;
            }
        }

        // Standalone .mat files in the folder and its subfolders (materials inside model files are not included).
        internal static List<Material> FindMaterialsInFolder(string folderPath)
        {
            var result = new List<Material>();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folderPath }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;

                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material != null) result.Add(material);
            }
            return result;
        }

        // Every material asset used by the renderers of an avatar (scene object or prefab asset), inactive children included.
        // Runtime copies (instances without an asset file) are skipped.
        internal static List<Material> FindMaterialsOnAvatar(GameObject avatar)
        {
            var result = new List<Material>(FindRenderersOnAvatar(avatar).Keys);
            result.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase)); // same order as TT's ColorRadialBuilder.FindMaterials
            return result;
        }

        // Each material asset of an avatar's renderers (as FindMaterialsOnAvatar) with the renderers that use it, in
        // hierarchy order, each renderer once (Sync groups).
        internal static Dictionary<Material, List<Renderer>> FindRenderersOnAvatar(GameObject avatar)
        {
            var result = new Dictionary<Material, List<Renderer>>();
            if (avatar == null) return result;
            foreach (Renderer renderer in avatar.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(material))) continue;
                    List<Renderer> list;
                    if (!result.TryGetValue(material, out list)) result[material] = list = new List<Renderer>();
                    if (!list.Contains(renderer)) list.Add(renderer);
                }
            }
            return result;
        }

        internal static void ScanMaterial(MaterialEntry entry)
        {
            // Keep the selection state of slots that still exist after a rescan.
            var previousSelection = new HashSet<string>();
            foreach (TextureEntry old in entry.Textures)
            {
                if (old.Selected) previousSelection.Add(old.PropertyName);
            }

            entry.Textures.Clear();
            entry.SkippedCount = 0;
            entry.UnusedSlots = 0;
            entry.Ignored.Clear();
            entry.Error = null;
            entry.TargetFolder = null;

            Material material = entry.Material;
            if (material == null)
            {
                entry.Error = "The material no longer exists.";
                return;
            }
            entry.UnusedSlots = CountUnusedSlots(material);

            // Path retrieval: the material must be saved in the project.
            string materialPath = AssetDatabase.GetAssetPath(material);
            if (string.IsNullOrEmpty(materialPath) ||
                !materialPath.StartsWith("Assets/", StringComparison.Ordinal))
            {
                entry.Error = "This material is not a saved asset inside the Assets folder.";
                return;
            }

            entry.MaterialPath = materialPath;

            // Target folder = same directory as the material + a folder named after the material.
            string directory = TextureTransfer.FolderOf(materialPath);
            entry.TargetFolder = directory + "/" + SanitizeFolderName(material.name);

            if (material.shader == null)
            {
                entry.Error = "The material has no shader.";
                return;
            }

            Shader shader = material.shader;
            int propertyCount = ShaderUtil.GetPropertyCount(shader);

            for (int i = 0; i < propertyCount; i++)
            {
                if (ShaderUtil.GetPropertyType(shader, i) != ShaderUtil.ShaderPropertyType.TexEnv) continue;

                string propertyName = ShaderUtil.GetPropertyName(shader, i);
                Texture texture = material.GetTexture(propertyName);
                if (texture == null) continue; // Empty slot.

                string texturePath = AssetDatabase.GetAssetPath(texture);

                bool isProjectAsset = !string.IsNullOrEmpty(texturePath) &&
                    (texturePath.StartsWith("Assets/", StringComparison.Ordinal) ||
                     texturePath.StartsWith("Packages/", StringComparison.Ordinal));

                // Textures from the Poiyomi folder are not processed. They go to the separate list.
                if (isProjectAsset && IsIgnoredPath(texturePath))
                {
                    entry.Ignored.Add(new TextureEntry
                    {
                        PropertyName = propertyName,
                        Texture = texture,
                        Selected = false
                    });
                    continue;
                }

                // A texture embedded in a model file is not the main asset of that file.
                // Moving it would move the whole model, so it is skipped.
                bool isMainAsset = isProjectAsset &&
                    AssetDatabase.LoadMainAssetAtPath(texturePath) == texture;

                if (!isProjectAsset || !isMainAsset)
                {
                    entry.SkippedCount++;
                    continue;
                }

                entry.Textures.Add(new TextureEntry
                {
                    PropertyName = propertyName,
                    Texture = texture,
                    Selected = previousSelection.Contains(propertyName)
                });
            }
        }

        // Returns the texture paths that are used by two or more materials in the list.
        internal static HashSet<string> FindSharedPaths(IEnumerable<MaterialEntry> materials)
        {
            var usage = new Dictionary<string, int>();

            foreach (MaterialEntry entry in materials)
            {
                if (entry.Material == null) continue;

                // Count each file once per material, even if several slots use it.
                var seen = new HashSet<string>();
                foreach (TextureEntry t in entry.Textures)
                {
                    string path = AssetDatabase.GetAssetPath(t.Texture);
                    if (string.IsNullOrEmpty(path) || !seen.Add(path)) continue;

                    usage.TryGetValue(path, out int count);
                    usage[path] = count + 1;
                }
            }

            var shared = new HashSet<string>();
            foreach (var pair in usage)
            {
                if (pair.Value > 1) shared.Add(pair.Key);
            }
            return shared;
        }

        // True when the shader is missing (Unity shows its pink error shader), not supported or has no properties.
        internal static bool IsBrokenShader(Shader shader)
        {
            return shader == null || shader.name == "Hidden/InternalErrorShader" || !shader.isSupported
                   || ShaderUtil.GetPropertyCount(shader) == 0;
        }

        // The Cleaner's unused slots of one material, with the Cleaner's own skips (broken shader, locked, generated "Hidden/").
        internal static int CountUnusedSlots(Material m)
        {
            if (m == null || m.shader == null || IsBrokenShader(m.shader) || ShaderLock.IsLocked(m) || m.shader.name.StartsWith("Hidden/", StringComparison.Ordinal)) return 0;
            return FindUnusedSlots(m).Count;
        }

        internal static List<SlotInfo> FindUnusedSlots(Material m)
        {
            var result = new List<SlotInfo>();

            // Texture properties that the shader really has.
            var valid = new HashSet<string>();
            int count = ShaderUtil.GetPropertyCount(m.shader);
            for (int i = 0; i < count; i++)
            {
                if (ShaderUtil.GetPropertyType(m.shader, i) == ShaderUtil.ShaderPropertyType.TexEnv)
                    valid.Add(ShaderUtil.GetPropertyName(m.shader, i));
            }

            // Texture properties saved inside the material file.
            using var so = new SerializedObject(m);
            SerializedProperty texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
            if (texEnvs == null) return result;

            for (int i = 0; i < texEnvs.arraySize; i++)
            {
                SerializedProperty element = texEnvs.GetArrayElementAtIndex(i);
                string name = element.FindPropertyRelative("first").stringValue;
                if (valid.Contains(name)) continue;

                UnityEngine.Object tex = element.FindPropertyRelative("second.m_Texture").objectReferenceValue;
                if (tex == null) continue; // Empty entry, nothing to remove from the build.

                result.Add(new SlotInfo { Property = name, Description = name + "  (" + tex.name + ")" });
            }
            return result;
        }

// Groups the slots by texture name, so each name is shown once.
        // Only the display is grouped. Copy and Move still work on every slot.
        internal static List<List<TextureEntry>> GroupByName(List<TextureEntry> entries)
        {
            var groups = new List<List<TextureEntry>>();
            var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (TextureEntry t in entries)
            {
                if (t.Texture == null) continue; // Destroyed after a reimport. Press Rescan to refresh.

                string key = t.Texture.name;
                if (!index.TryGetValue(key, out int i))
                {
                    i = groups.Count;
                    index[key] = i;
                    groups.Add(new List<TextureEntry>());
                }
                groups[i].Add(t);
            }
            return groups;
        }

        // Locked Poiyomi materials use a generated shader without the original properties.
        internal static bool IsLocked(Material m)
        {
            return m != null && m.shader != null &&
                   m.shader.name.StartsWith("Hidden/Locked", StringComparison.OrdinalIgnoreCase);
        }

        // True if the path is inside the ignored folder.
internal static bool IsIgnoredPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;

            foreach (string folder in IgnoredFolders)
            {
                if (path.Equals(folder, StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // Removes characters that are not allowed in folder names.
        internal static string SanitizeFolderName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            // Windows drops a trailing dot or space from a folder name (audit EX-7).
            name = name.Trim().TrimEnd('.', ' ');
            return name.Length > 0 ? name : "material";
        }
    }
}
#endif

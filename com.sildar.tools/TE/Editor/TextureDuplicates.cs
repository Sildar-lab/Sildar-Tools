#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Read-only logic: find texture files with identical bytes (different names / GUIDs) among the slots of the material list.
    internal static class TextureDuplicates
    {
        // A file under a folder with this name is the preferred keeper.

        // progress(text, 0..1) returns true to cancel. A cancelled scan returns null.
        // Slots come from the saved material properties, not from MaterialEntry.Textures, so locked Poiyomi and stale slots are covered.
        internal static DuplicateScanResult FindDuplicateGroups(IEnumerable<MaterialEntry> materials, Func<string, float, bool> progress = null)
        {
            var result = new DuplicateScanResult();
            Dictionary<string, List<DuplicateSlot>> slotsByPath = CollectSlotsByPath(materials, result);
            Dictionary<long, List<string>> bySize = GroupBySize(slotsByPath.Keys);
            Dictionary<string, List<string>> byHash = GroupByHash(bySize, progress);
            if (byHash == null) return null;
            AddGroupsBySettings(byHash, slotsByPath, result);

            result.Groups.Sort((a, b) => string.Compare(a.Keeper, b.Keeper, StringComparison.Ordinal));
            result.Mismatches.Sort((a, b) => string.Compare(a.Files[0], b.Files[0], StringComparison.Ordinal));
            return result;
        }

        // path -> slots using it. Counts the locked materials into result.LockedMaterials.
        static Dictionary<string, List<DuplicateSlot>> CollectSlotsByPath(IEnumerable<MaterialEntry> materials, DuplicateScanResult result)
        {
            var slotsByPath = new Dictionary<string, List<DuplicateSlot>>(StringComparer.Ordinal);
            var seenMaterials = new HashSet<Material>();
            foreach (MaterialEntry entry in materials)
            {
                if (entry == null || entry.Material == null || !seenMaterials.Add(entry.Material)) continue;
                if (ShaderLock.IsLocked(entry.Material)) result.LockedMaterials++;

                // Read the saved slots of the material file (like RemoveUnused), so stale and locked-Poiyomi slots count too.
                using (var so = new SerializedObject(entry.Material))
                {
                SerializedProperty texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
                if (texEnvs == null) continue;
                for (int i = 0; i < texEnvs.arraySize; i++)
                {
                    SerializedProperty element = texEnvs.GetArrayElementAtIndex(i);
                    var tex = element.FindPropertyRelative("second.m_Texture").objectReferenceValue as Texture;
                    if (tex == null) continue;
                    string path = AssetDatabase.GetAssetPath(tex);
                    // Plain texture files under Assets only (no packages, no textures inside model files, no ignored folders).
                    if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                    if (TextureScanner.IsIgnoredPath(path) || !File.Exists(path)) continue;
                    if (AssetDatabase.LoadMainAssetAtPath(path) != tex) continue;

                    if (!slotsByPath.TryGetValue(path, out List<DuplicateSlot> list))
                    {
                        list = new List<DuplicateSlot>();
                        slotsByPath[path] = list;
                    }
                    list.Add(new DuplicateSlot { Material = entry.Material, Property = element.FindPropertyRelative("first").stringValue, Path = path });
                }
                }
            }
            return slotsByPath;
        }

        // Same size first: a file with a unique size is never hashed. Unreadable files are left out.
        static Dictionary<long, List<string>> GroupBySize(IEnumerable<string> paths)
        {
            var bySize = new Dictionary<long, List<string>>();
            foreach (string path in paths)
            {
                long size;
                try { size = new FileInfo(path).Length; }
                catch (IOException) { continue; }
                if (!bySize.TryGetValue(size, out List<string> files))
                {
                    files = new List<string>();
                    bySize[size] = files;
                }
                files.Add(path);
            }
            return bySize;
        }

        // "size:hash" -> files, for the sizes shared by 2 or more files. Returns null when progress cancels.
        static Dictionary<string, List<string>> GroupByHash(Dictionary<long, List<string>> bySize, Func<string, float, bool> progress)
        {
            int toHash = 0;
            foreach (var pair in bySize) if (pair.Value.Count > 1) toHash += pair.Value.Count;

            var byHash = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            int done = 0;
            foreach (var pair in bySize)
            {
                if (pair.Value.Count < 2) continue;
                foreach (string path in pair.Value)
                {
                    if (progress != null && progress("Reading " + Path.GetFileName(path), toHash == 0 ? 1f : (float)done / toHash)) return null;
                    done++;
                    string hash = HashFile(path);
                    if (hash == null) continue; // Unreadable file: left out.
                    string key = pair.Key + ":" + hash;
                    if (!byHash.TryGetValue(key, out List<string> same))
                    {
                        same = new List<string>();
                        byHash[key] = same;
                    }
                    same.Add(path);
                }
            }
            return byHash;
        }

        // Identical files with the same import settings make a group; identical files with different settings a mismatch.
        static void AddGroupsBySettings(Dictionary<string, List<string>> byHash, Dictionary<string, List<DuplicateSlot>> slotsByPath,
            DuplicateScanResult result)
        {
            foreach (var pair in byHash)
            {
                List<string> files = pair.Value;
                if (files.Count < 2) continue;

                // Split the identical files by import settings.
                var bySettings = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (string path in files)
                {
                    string sig = ImportSignature(path);
                    if (sig == null) continue; // Not a TextureImporter texture (cubemap, .asset): never mergeable.
                    if (!bySettings.TryGetValue(sig, out List<string> part))
                    {
                        part = new List<string>();
                        bySettings[sig] = part;
                    }
                    part.Add(path);
                }

                foreach (var part in bySettings)
                {
                    if (part.Value.Count < 2) continue;
                    result.Groups.Add(MakeGroup(part.Value, slotsByPath, false));
                }
                if (bySettings.Count > 1) result.Mismatches.Add(MakeGroup(files, slotsByPath, true));
            }
        }

        // Keeper rule: a file under a "shared textures" folder, else the file used by the most slots, else the shortest path.
        internal static string ChooseKeeper(IList<string> files, IDictionary<string, int> slotCount)
        {
            string best = null;
            foreach (string path in files)
            {
                if (best == null || IsBetterKeeper(path, best, slotCount)) best = path;
            }
            return best;
        }

        static bool IsBetterKeeper(string a, string b, IDictionary<string, int> slotCount)
        {
            bool sa = InSharedFolder(a), sb = InSharedFolder(b);
            if (sa != sb) return sa;
            slotCount.TryGetValue(a, out int ca);
            slotCount.TryGetValue(b, out int cb);
            if (ca != cb) return ca > cb;
            if (a.Length != b.Length) return a.Length < b.Length;
            return string.CompareOrdinal(a, b) < 0;
        }

        static bool InSharedFolder(string path)
        {
            return path.IndexOf("/" + TextureTransfer.SharedFolderName + "/", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static DuplicateGroup MakeGroup(List<string> files, Dictionary<string, List<DuplicateSlot>> slotsByPath, bool mismatch)
        {
            var group = new DuplicateGroup { ImportMismatch = mismatch };
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string path in files)
            {
                group.Files.Add(path);
                group.Slots.AddRange(slotsByPath[path]);
                counts[path] = slotsByPath[path].Count;
            }
            group.Files.Sort(string.CompareOrdinal);
            group.Keeper = ChooseKeeper(group.Files, counts);
            return group;
        }

        // All import settings of the texture (type, sRGB, compression, size, mipmaps, wrap, filter, alpha, platform overrides...).
        // Equal signature = safe to merge. null = not a TextureImporter texture.
        internal static string ImportSignature(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return null;
            // Fields that do not change the imported texture are left out, so two real copies are not "different" (audit DUP-2).
            return IgnoredImportFields.Replace(EditorJsonUtility.ToJson(importer), "");
        }

        private static readonly System.Text.RegularExpressions.Regex IgnoredImportFields = new System.Text.RegularExpressions.Regex(
            "\"m_(UserData|AssetBundleName|AssetBundleVariant|Name)\":\"(?:[^\"\\\\]|\\\\.)*\",?");

        // path -> (size, last write, hash): a file is read again only when it changed (audit DUP-4). Editor session only.
        private static readonly Dictionary<string, KeyValuePair<long, KeyValuePair<DateTime, string>>> HashCache =
            new Dictionary<string, KeyValuePair<long, KeyValuePair<DateTime, string>>>(StringComparer.Ordinal);

        // SHA-256 of a file, null when it cannot be read. useCache = false reads the file again (the merge re-checks bytes).
        // The one file hash of TE (Scan and Merge, TE-10).
        internal static string HashFile(string path, bool useCache = true)
        {
            try
            {
                var info = new FileInfo(path);
                if (useCache && HashCache.TryGetValue(path, out var cached) && cached.Key == info.Length && cached.Value.Key == info.LastWriteTimeUtc)
                    return cached.Value.Value;
                string hash;
                using (var stream = File.OpenRead(path))
                using (var sha = SHA256.Create())
                    hash = BitConverter.ToString(sha.ComputeHash(stream));
                HashCache[path] = new KeyValuePair<long, KeyValuePair<DateTime, string>>(info.Length,
                    new KeyValuePair<DateTime, string>(info.LastWriteTimeUtc, hash));
                return hash;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }
}
#endif

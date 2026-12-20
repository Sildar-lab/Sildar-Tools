#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // "Merge" (identical textures): points the slots of a duplicate group to one keeper file. Never deletes or moves a file.
    internal static partial class TextureTransfer
    {
        // Re-points every slot of the group that uses a non-keeper file to the keeper. One Undo group; each changed material saved.
        // Checked again at merge time (the group may be old): the keeper must exist and every other file must still have the
        // same bytes and import settings as the keeper; a slot that no longer holds that file is left alone.
        internal static MergeResult MergeDuplicates(DuplicateGroup group, string keeper)
        {
            var result = new MergeResult();
            if (group == null || string.IsNullOrEmpty(keeper))
            {
                result.Report = "Nothing merged: no group or keeper.";
                return result;
            }
            if (group.ImportMismatch)
            {
                result.Report = "Nothing merged: these files have different import settings.";
                return result;
            }
            if (!group.Files.Contains(keeper) || !File.Exists(keeper))
            {
                result.Report = "Nothing merged: the keeper file is not in the group or no longer exists.";
                return result;
            }
            var keeperTexture = AssetDatabase.LoadMainAssetAtPath(keeper) as Texture;
            if (keeperTexture == null)
            {
                result.Report = "Nothing merged: the keeper is not a texture.";
                return result;
            }

            var report = new StringBuilder();
            HashSet<string> mergeable = CollectMergeable(group, keeper, report);

            // Slots still pointing to each non-keeper file after the merge (skipped ones).
            var remaining = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string path in group.Files) if (path != keeper) remaining[path] = 0;

            Dictionary<Material, List<DuplicateSlot>> byMaterial = GroupSlotsByMaterial(group, keeper);

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Texture Extractor: use one file for all");

            foreach (var pair in byMaterial)
                RepointMaterial(pair.Key, pair.Value, keeperTexture, keeper, mergeable, remaining, report, result);

            Undo.CollapseUndoOperations(undoGroup);
            foreach (DuplicateSlot s in group.Slots)
                if (s.Material != null) AssetDatabase.SaveAssetIfDirty(s.Material); // only the changed materials (TE-7)

            foreach (var pair in remaining)
            {
                if (pair.Value == 0 && mergeable.Contains(pair.Key)) result.NoLongerUsed.Add(pair.Key);
            }
            result.NoLongerUsed.Sort(string.CompareOrdinal);

            if (result.NoLongerUsed.Count > 0)
            {
                report.AppendLine("No longer used by the materials in the list (other materials, prefabs or avatars may still use them; nothing was deleted):");
                foreach (string path in result.NoLongerUsed) report.AppendLine("  " + path);
            }
            if (report.Length == 0) report.AppendLine("Nothing to change: every slot already uses the keeper.");
            result.Report = report.ToString();
            return result;
        }

        // Files that may still be merged (same bytes as the keeper, same import settings, now). The others get a "Skipped" line.
        static HashSet<string> CollectMergeable(DuplicateGroup group, string keeper, StringBuilder report)
        {
            var mergeable = new HashSet<string>();
            string keeperHash = TextureDuplicates.HashFile(keeper, false);
            string keeperSettings = TextureDuplicates.ImportSignature(keeper);
            foreach (string path in group.Files)
            {
                if (path == keeper) continue;
                if (!File.Exists(path) || keeperHash == null || TextureDuplicates.HashFile(path, false) != keeperHash ||
                    keeperSettings == null || TextureDuplicates.ImportSignature(path) != keeperSettings)
                {
                    report.AppendLine("Skipped " + path + ": the file changed since the scan.");
                    continue;
                }
                mergeable.Add(path);
            }
            return mergeable;
        }

        // Slots by material, so each material is saved once.
        static Dictionary<Material, List<DuplicateSlot>> GroupSlotsByMaterial(DuplicateGroup group, string keeper)
        {
            var byMaterial = new Dictionary<Material, List<DuplicateSlot>>();
            foreach (DuplicateSlot slot in group.Slots)
            {
                if (slot.Path == keeper || slot.Material == null) continue;
                if (!byMaterial.TryGetValue(slot.Material, out List<DuplicateSlot> list))
                {
                    list = new List<DuplicateSlot>();
                    byMaterial[slot.Material] = list;
                }
                list.Add(slot);
            }
            return byMaterial;
        }

        // Re-points the slots of one material to the keeper (inside the caller's Undo group). A slot that is skipped
        // (read-only material, file changed, slot no longer holds the file) is counted in remaining.
        static void RepointMaterial(Material m, List<DuplicateSlot> slots, Texture keeperTexture, string keeper,
            HashSet<string> mergeable, Dictionary<string, int> remaining, StringBuilder report, MergeResult result)
        {
            if (!IsEditableMaterial(m))
            {
                report.AppendLine("Skipped " + m.name + ": read-only material (inside a model, a package or locked).");
                result.SkippedMaterials++;
                foreach (DuplicateSlot slot in slots) Bump(remaining, slot.Path);
                return;
            }

            Undo.RecordObject(m, "Texture Extractor: use one file for all");
            using var so = new SerializedObject(m); // disposed per material (audit DUP-3)
            SerializedProperty texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
            int changed = 0;
            if (texEnvs != null)
            {
                foreach (DuplicateSlot slot in slots)
                {
                    bool done = false;
                    if (mergeable.Contains(slot.Path))
                    {
                        for (int i = 0; i < texEnvs.arraySize && !done; i++)
                        {
                            SerializedProperty element = texEnvs.GetArrayElementAtIndex(i);
                            if (element.FindPropertyRelative("first").stringValue != slot.Property) continue;
                            SerializedProperty tex = element.FindPropertyRelative("second.m_Texture");
                            // Only if the slot still holds the expected file.
                            if (tex.objectReferenceValue == null || AssetDatabase.GetAssetPath(tex.objectReferenceValue) != slot.Path) continue;
                            tex.objectReferenceValue = keeperTexture;
                            done = true;
                        }
                    }
                    if (done)
                    {
                        changed++;
                        report.AppendLine("Pointed " + slot.Property + " of " + m.name + " to " + keeper);
                    }
                    else Bump(remaining, slot.Path);
                }
            }

            if (changed > 0)
            {
                so.ApplyModifiedProperties(); // Records Undo.
                EditorUtility.SetDirty(m);
                result.SlotsChanged += changed;
                result.MaterialsChanged++;
            }
        }

        // A material the tool may edit: its own .mat file under Assets/ (not inside a model or package), open for edit.
        internal static bool IsEditableMaterial(Material m)
        {
            if (m == null) return false;
            string path = AssetDatabase.GetAssetPath(m);
            return !string.IsNullOrEmpty(path) &&
                   path.StartsWith("Assets/", StringComparison.Ordinal) &&
                   path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) &&
                   AssetDatabase.IsMainAsset(m) &&
                   AssetDatabase.IsOpenForEdit(path);
        }

        static void Bump(Dictionary<string, int> counts, string key)
        {
            counts.TryGetValue(key, out int n);
            counts[key] = n + 1;
        }
    }
}
#endif

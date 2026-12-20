#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Write logic of the Texture Extractor: copy / move textures and clean material slots. No dialogs, no window state:
    // the window asks the user first and shows the result.
    // Process() is a short list of steps; they live in the nested class ProcessRun (PrepareTargetFolders, TransferAll,
    // TransferMaterial, TransferTexture, QueueReassign, AssignAfterBatch) and share the run state as fields.
    // Copy and Move of files cannot be undone with Ctrl+Z; only the slot reassign and the slot clean-up are recorded for Undo.
    internal static partial class TextureTransfer
    {
        // Copy or move the selected textures of the materials into the folder next to each material.
        // progress (optional): called once per material with its name and the part done (0..1); the window shows a bar (TE-15).
        internal static TransferResult Process(List<MaterialEntry> materials, TransferMode mode, bool reassignAfterCopy, bool copyShared,
            Action<string, float> progress = null)
        {
            int undoGroup = BeginUndo(mode == TransferMode.Move ? "Texture Extractor: move textures" : "Texture Extractor: copy textures");
            var run = new ProcessRun
            {
                materials = materials, mode = mode, reassignAfterCopy = reassignAfterCopy, copyShared = copyShared, progress = progress,
            };
            // Find shared textures before anything moves (paths change during a move).
            run.sharedPaths = TextureScanner.FindSharedPaths(materials);

            run.PrepareTargetFolders();

            // Phase A: every file copy / move in one asset batch (one import at the end instead of one per file).
            AssetDatabase.StartAssetEditing();
            try
            {
                run.TransferAll();
            }
            finally
            {
                AssetDatabase.StopAssetEditing(); // always, or Unity stays in asset editing (no imports) after an error
            }
            // Copied and moved files are written by CopyAsset / MoveAsset; this imports them, so they can be loaded below
            // (and updates the Project window). Changed materials are saved one by one (TE-7).
            AssetDatabase.Refresh();

            // Phase B: the new files can be loaded now and put into the slots.
            run.AssignAfterBatch();

            Undo.CollapseUndoOperations(undoGroup); // every slot reassign of this run is one Ctrl+Z (TE-18)

            return run.Result();
        }

        // The state and the steps of one Process run. Its fields have the names of the old locals of Process().
        private class ProcessRun
        {
            public List<MaterialEntry> materials;
            public TransferMode mode;
            public bool reassignAfterCopy;
            public bool copyShared;
            public Action<string, float> progress;
            public HashSet<string> sharedPaths;

            int success = 0, skipped = 0, failed = 0;
            StringBuilder report = new StringBuilder();
            // Files moved in this run. A shared file stays in the folder of the first material that moved it.
            HashSet<string> movedInRun = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Old path -> new path of the files moved in this run (the asset database may answer the old path inside the batch).
            Dictionary<string, string> movedTo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // Target names taken in this run: inside the batch the asset database does not know the new files yet.
            HashSet<string> reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // <folder>|<source> -> the copy made in this run, so a second material with that folder reuses it.
            Dictionary<string, string> copiedInRun = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // Slot reassigns, done after the batch (a new copy cannot be loaded inside it).
            List<KeyValuePair<MaterialEntry, Dictionary<string, string>>> pending = new List<KeyValuePair<MaterialEntry, Dictionary<string, string>>>();

            // The material being processed (set by TransferAll before each TransferMaterial).
            private MaterialEntry entry;
            private List<TextureEntry> selected;
            private HashSet<string> before;
            private Dictionary<string, string> handled;
            private Dictionary<string, string> reassignMap;
            private Dictionary<TextureEntry, string> sourceOf;
            private Dictionary<string, bool> folderOk = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            private Dictionary<string, HashSet<string>> beforeByFolder = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

            // Before the batch: make every target folder (a folder made inside a batch is not valid yet) and read what is
            // in it (an identical file from an earlier Copy is reused, audit EX-1).
            public void PrepareTargetFolders()
            {
                foreach (MaterialEntry entry in materials)
                {
                    if (SelectedOf(entry).Count == 0 || !string.IsNullOrEmpty(entry.Error) || entry.Material == null
                        || !entry.MaterialPath.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)
                        || folderOk.ContainsKey(entry.TargetFolder)) continue;
                    bool ok = EnsureFolderExists(entry.TargetFolder);
                    folderOk[entry.TargetFolder] = ok;
                    var before = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (ok)
                        foreach (string guid in AssetDatabase.FindAssets("", new[] { entry.TargetFolder }))
                            before.Add(AssetDatabase.GUIDToAssetPath(guid));
                    beforeByFolder[entry.TargetFolder] = before;
                }
            }

            // Phase A: every material, inside the asset batch.
            public void TransferAll()
            {
                int index = 0;
                foreach (MaterialEntry current in materials)
                {
                    entry = current;
                    progress?.Invoke(entry.Material != null ? entry.Material.name : "", materials.Count == 0 ? 1f : (float)index++ / materials.Count);
                    TransferMaterial();
                }
            }

            // One material: the guards, then its textures, then the queued reassign.
            private void TransferMaterial()
            {
                selected = SelectedOf(entry);
                if (selected.Count == 0) return;

                if (!string.IsNullOrEmpty(entry.Error) || entry.Material == null)
                {
                    failed += selected.Count;
                    report.AppendLine("Failed (" + entry.Error + "): " + entry.MaterialPath);
                    return;
                }

                // A material inside a model file (FBX): its slots cannot be saved and its folder would be next to the model
                // (audit EX-4). Same rule as the Output folder.
                if (!entry.MaterialPath.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                {
                    skipped += selected.Count;
                    report.AppendLine("Skipped (not a .mat file, for example inside a model; extract the material first): " + entry.MaterialPath);
                    return;
                }

                // The material subfolder was made before the batch.
                if (!folderOk[entry.TargetFolder])
                {
                    failed += selected.Count;
                    report.AppendLine("Failed (cannot create folder): " + entry.TargetFolder);
                    return;
                }

                report.AppendLine("--- " + entry.Material.name + " -> " + entry.TargetFolder);
                before = beforeByFolder[entry.TargetFolder];

                // Original path -> final path, for files already handled in this material.
                handled = new Dictionary<string, string>();
                // Original path -> new copy, for slots that must point to the copy.
                reassignMap = new Dictionary<string, string>();
                // Each slot's source path as read in this run (the reassign after the batch must not read it again).
                sourceOf = new Dictionary<TextureEntry, string>();
                foreach (TextureEntry t in selected)
                    TransferTexture(t);

                QueueReassign();
            }

            // One texture slot: skip rules, then copy or move.
            private void TransferTexture(TextureEntry t)
            {
                // Read the current path now. It can change if another material moved this texture.
                string source = AssetDatabase.GetAssetPath(t.Texture);
                if (!string.IsNullOrEmpty(source) && movedTo.TryGetValue(source, out string movedPath)) source = movedPath;

                if (string.IsNullOrEmpty(source))
                {
                    failed++;
                    report.AppendLine("Failed (texture has no asset path): " + t.PropertyName);
                    return;
                }

                sourceOf[t] = source;
                if (handled.ContainsKey(source)) return; // Same file, already handled.

                // Moved earlier in this run (shared texture): leave it in the first material's folder.
                if (movedInRun.Contains(source))
                {
                    skipped++;
                    handled[source] = source;
                    report.AppendLine("Skipped (shared, already moved for an earlier material): " + source);
                    return;
                }

                // Already in the target folder: nothing to do.
                string sourceFolder = FolderOf(source);
                if (string.Equals(sourceFolder, entry.TargetFolder, StringComparison.OrdinalIgnoreCase))
                {
                    skipped++;
                    handled[source] = source;
                    report.AppendLine("Skipped (already in folder): " + source);
                    return;
                }

                // Copy mode always copies. Move mode copies shared textures if the option is on.
                bool isShared = sharedPaths.Contains(source);
                bool doCopy = mode == TransferMode.Copy || (copyShared && isShared);

                bool needsAssign = mode == TransferMode.Move || reassignAfterCopy;
                string runKey = entry.TargetFolder + "|" + source;
                string identical = null;
                if (doCopy && !copiedInRun.TryGetValue(runKey, out identical))
                    identical = FindIdentical(source, entry.TargetFolder, before);
                if (identical != null)
                {
                    skipped++;
                    handled[source] = identical;
                    report.AppendLine("Skipped (already there, identical): " + identical);
                    if (needsAssign) reassignMap[source] = identical;
                    return;
                }

                // Duplicate names: never overwrite. A number is added if the name is taken (on disk or in this run).
                string target = UniquePath(entry.TargetFolder + "/" + Path.GetFileName(source), reserved);

                if (doCopy)
                {
                    // CopyAsset creates a new asset with a new GUID and its own .meta file.
                    if (AssetDatabase.CopyAsset(source, target))
                    {
                        success++;
                        handled[source] = target;
                        copiedInRun[runKey] = target;
                        report.AppendLine((isShared && mode == TransferMode.Move ? "Copied (shared): " : "Copied: ")
                                          + source + " -> " + target);

                        // A copy has a new GUID, so the slot must be assigned to it.
                        if (needsAssign) reassignMap[source] = target;
                    }
                    else
                    {
                        failed++;
                        report.AppendLine("Failed to copy: " + source);
                    }
                }
                else
                {
                    if (!source.StartsWith("Assets/", StringComparison.Ordinal))
                    {
                        failed++;
                        report.AppendLine("Failed (cannot move files from Packages): " + source);
                        return;
                    }

                    // MoveAsset moves the .meta file too, so the GUID and all references stay valid.
                    string error = AssetDatabase.MoveAsset(source, target);
                    if (string.IsNullOrEmpty(error))
                    {
                        success++;
                        handled[source] = target;
                        movedInRun.Add(target);
                        movedTo[source] = target;
                        report.AppendLine("Moved: " + source + " -> " + target);
                    }
                    else
                    {
                        failed++;
                        report.AppendLine("Failed: " + source + " (" + error + ")");
                    }
                }
            }

            // The slot reassigns of this material, done after the batch.
            private void QueueReassign()
            {
                if (reassignMap.Count > 0)
                {
                    // Slot property -> new file, set after the batch.
                    var slots = new Dictionary<string, string>();
                    foreach (TextureEntry t in selected)
                        if (sourceOf.TryGetValue(t, out string s) && reassignMap.TryGetValue(s, out string newPath)) slots[t.PropertyName] = newPath;
                    pending.Add(new KeyValuePair<MaterialEntry, Dictionary<string, string>>(entry, slots));
                }
            }

            // Phase B: put the new files into the slots.
            public void AssignAfterBatch()
            {
                foreach (KeyValuePair<MaterialEntry, Dictionary<string, string>> p in pending)
                {
                    if (IsEditableMaterial(p.Key.Material)) ReassignSlots(p.Key.Material, p.Value);
                    else report.AppendLine("Not assigned (read-only material, the copies stay unused): " + p.Key.MaterialPath); // TE-5
                }
            }

            public TransferResult Result()
            {
                return new TransferResult { Success = success, Skipped = skipped, Failed = failed, Report = report.ToString() };
            }
        }

        // Starts a named Undo group for one action and returns its id (TE-18: one Ctrl+Z per action, as Sync and Merge do).
        internal static int BeginUndo(string name)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(name);
            return Undo.GetCurrentGroup();
        }

        // Material Cleaner: removes the listed unused slots from the materials. Returns the report text.
        internal static string RemoveUnused(Dictionary<Material, List<SlotInfo>> data)
        {
            int undoGroup = BeginUndo("Texture Extractor: remove unused references");
            var report = new StringBuilder();
            foreach (var pair in data)
            {
                Material m = pair.Key;
                if (m == null) continue;
                // Inside a model or package, or locked by version control: the change could not be saved (TE-5).
                if (!IsEditableMaterial(m))
                {
                    report.AppendLine("Skipped (read-only material): " + m.name);
                    continue;
                }

                // The listed names can be stale (a shader change after the scan): only a slot that is a leftover now is removed (review #16).
                var stillUnused = new HashSet<string>();
                foreach (SlotInfo now in TextureScanner.FindUnusedSlots(m)) stillUnused.Add(now.Property);
                var names = new HashSet<string>();
                foreach (SlotInfo info in pair.Value)
                {
                    if (stillUnused.Contains(info.Property)) names.Add(info.Property);
                    else report.AppendLine("Skipped (used now): " + info.Property + " in " + m.name);
                }

                using var so = new SerializedObject(m); // disposed per material (audit DUP-3)
                SerializedProperty texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");

                // Go backwards so deleting an element does not shift the next index.
                for (int i = texEnvs.arraySize - 1; i >= 0; i--)
                {
                    string name = texEnvs.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue;
                    if (!names.Contains(name)) continue;
                    texEnvs.DeleteArrayElementAtIndex(i);
                    report.AppendLine("Removed " + name + " from " + m.name);
                }

                so.ApplyModifiedProperties(); // Records Undo.
                EditorUtility.SetDirty(m);
                AssetDatabase.SaveAssetIfDirty(m); // only this material, not other unsaved work (TE-7)
            }

            Undo.CollapseUndoOperations(undoGroup); // all materials: one Ctrl+Z (TE-18)
            return report.ToString();
        }

        // Missing References: sets the listed slots to "no texture". Returns the report text.
        internal static string ClearMissing(Dictionary<Material, List<SlotInfo>> data)
        {
            int undoGroup = BeginUndo("Texture Extractor: clear missing references");
            var report = new StringBuilder();
            foreach (var pair in data)
            {
                Material m = pair.Key;
                if (m == null) continue;
                if (!IsEditableMaterial(m))
                {
                    report.AppendLine("Skipped (read-only material): " + m.name); // TE-5
                    continue;
                }

                var names = new HashSet<string>();
                foreach (SlotInfo info in pair.Value) names.Add(info.Property);

                using var so = new SerializedObject(m); // disposed per material (audit DUP-3)
                SerializedProperty texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");

                for (int i = 0; i < texEnvs.arraySize; i++)
                {
                    SerializedProperty element = texEnvs.GetArrayElementAtIndex(i);
                    string name = element.FindPropertyRelative("first").stringValue;
                    if (!names.Contains(name)) continue;

                    // Still missing now? A texture that loads again (or was set after the scan) is never cleared (review #16).
                    SerializedProperty texture = element.FindPropertyRelative("second.m_Texture");
                    if (texture.objectReferenceValue != null || texture.objectReferenceInstanceIDValue == 0)
                    {
                        report.AppendLine("Skipped (not missing now): " + name + " in " + m.name);
                        continue;
                    }

                    texture.objectReferenceValue = null;
                    report.AppendLine("Cleared " + name + " in " + m.name);
                }

                so.ApplyModifiedProperties(); // Records Undo.
                EditorUtility.SetDirty(m);
                AssetDatabase.SaveAssetIfDirty(m); // TE-7
            }

            Undo.CollapseUndoOperations(undoGroup); // all materials: one Ctrl+Z (TE-18)
            return report.ToString();
        }

        // The selected textures of a card, in list order.
        private static List<TextureEntry> SelectedOf(MaterialEntry entry)
        {
            var selected = new List<TextureEntry>();
            foreach (TextureEntry t in entry.Textures)
                if (t.Selected) selected.Add(t);
            return selected;
        }

        // slots: slot property -> path of the new texture. Runs after the asset batch, when the new files can be loaded.
        private static void ReassignSlots(Material material, Dictionary<string, string> slots)
        {
            Undo.RecordObject(material, "Texture Extractor: reassign textures");

            foreach (KeyValuePair<string, string> slot in slots)
            {
                var newTexture = AssetDatabase.LoadAssetAtPath<Texture>(slot.Value);
                if (newTexture != null) material.SetTexture(slot.Key, newTexture);
            }

            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        // Creates every missing folder in the path, one level at a time.
        private static bool EnsureFolderExists(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return true;

            string[] parts = folderPath.Split('/');
            string current = parts[0]; // "Assets"

            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    string guid = AssetDatabase.CreateFolder(current, parts[i]);
                    if (string.IsNullOrEmpty(guid)) return false;
                }
                current = next;
            }

            return AssetDatabase.IsValidFolder(folderPath);
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Copy / move materials and their textures into one folder chosen by the user (no dialogs, no window state).
    // Layout: <dest>/<Material>.mat, <dest>/<Material>/<textures>, <dest>/shared textures/<textures used by 2+ materials>.
    internal static partial class TextureTransfer
    {
        internal const string SharedFolderName = "shared textures";

        // Move: the .mat files and the selected textures move (GUIDs stay, so every reference stays valid).
        // Copy: the .mat files and textures are copied; the copied materials use the copied textures; originals stay untouched.
        // parts: materials, textures or both. TexturesOnly + Copy: the original materials point to the copies only when assignCopies is set.
        // Running again: what existed in the folder BEFORE this run is "already there" (a Copy of a same-named material is skipped,
        // an identical texture file is reused), so only new things are handled.
        internal static TransferResult ProcessToFolder(List<MaterialEntry> materials, TransferMode mode, string destination,
            TransferParts parts = TransferParts.Both, bool assignCopies = false, Action<string, float> progress = null)
        {
            if (string.IsNullOrEmpty(destination)) destination = "";
            destination = destination.Replace('\\', '/').TrimEnd('/');
            // Assets itself is not a destination: every texture would count as "already there" (audit EX-2).
            if (!destination.StartsWith("Assets/", StringComparison.Ordinal) || !AssetDatabase.IsValidFolder(destination))
                return new TransferResult { Failed = 1, Report = "Failed (the destination is not a folder inside Assets): " + destination + Environment.NewLine };

            int undoGroup = BeginUndo(mode == TransferMode.Move ? "Texture Extractor: move to folder" : "Texture Extractor: copy to folder");
            var run = new FolderRun
            {
                mode = mode,
                destination = destination,
                doMaterials = parts != TransferParts.TexturesOnly,
                doTextures = parts != TransferParts.MaterialsOnly,
                assignCopies = assignCopies,
                // Computed before anything moves (paths change during a move). A moved shared file is added again under its new path.
                shared = TextureScanner.FindSharedPaths(materials),
            };
            // Everything that is in the folder before this run starts. Two same-named materials in ONE run are not "already there".
            foreach (string guid in AssetDatabase.FindAssets("", new[] { destination }))
                run.preExisting.Add(AssetDatabase.GUIDToAssetPath(guid));

            // Plan pass, before the batch: what happens to each material file, its final path, and the texture folders it
            // needs. The folders are made now: a folder made inside a batch is not valid yet.
            var plans = new List<MaterialPlan>();
            var doneMaterials = new HashSet<Material>();
            var neededFolders = new List<string>();
            foreach (MaterialEntry entry in materials)
            {
                var plan = new MaterialPlan { entry = entry };
                if (entry.Material == null || !string.IsNullOrEmpty(entry.Error))
                    plan.Note(-1, "Failed (" + entry.Error + "): " + entry.MaterialPath, true);
                else if (!doneMaterials.Add(entry.Material)) continue;
                else
                {
                    plan.matPath = AssetDatabase.GetAssetPath(entry.Material);
                    if (!plan.matPath.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                        plan.Note(1, "Skipped (not a .mat file, for example inside a model): " + plan.matPath, true);
                    else if (mode == TransferMode.Move && !plan.matPath.StartsWith("Assets/", StringComparison.Ordinal))
                        plan.Note(1, "Skipped (cannot move files from Packages): " + plan.matPath, true);
                    else
                    {
                        PlanMaterial(run, plan);
                        if (!plan.stop) AddTextureFolders(run, plan, neededFolders);
                    }
                }
                plans.Add(plan);
            }
            foreach (string folder in neededFolders) run.folderOk[folder] = EnsureFolderExists(folder);

            // The material files are moved / copied before the batch, one by one: CopyAsset of a material with unsaved
            // changes fails inside a batch. Their report lines are kept per material, so the report keeps its order.
            foreach (MaterialPlan plan in plans) MaterialStep(run, plan);

            // Phase A: every texture copy / move in one asset batch (one import at the end instead of one per file).
            AssetDatabase.StartAssetEditing();
            try
            {
                int index = 0;
                foreach (MaterialPlan plan in plans)
                {
                    MaterialEntry entry = plan.entry;
                    progress?.Invoke(entry.Material != null ? entry.Material.name : "", (float)index++ / plans.Count); // TE-15
                    run.report.Append(plan.log);
                    if (plan.ok) TextureStep(run, entry, plan.workPath);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing(); // always, or Unity stays in asset editing (no imports) after an error
            }
            AssetDatabase.Refresh(); // imports the new files, so they can be loaded below

            // Phase B: the copied materials and textures can be loaded now.
            AssignCopies(run);

            Undo.CollapseUndoOperations(undoGroup); // every slot assign of this run is one Ctrl+Z (TE-18)
            return new TransferResult { Success = run.success, Skipped = run.skipped, Failed = run.failed, Report = run.report.ToString() };
        }

        // The state of one ProcessToFolder run, shared by its material step and texture step (TE-12: the method was one 220-line loop).
        private sealed class FolderRun
        {
            public TransferMode mode;
            public string destination;
            public bool doMaterials, doTextures, assignCopies;
            public HashSet<string> shared;
            public readonly HashSet<string> preExisting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Copy mode: original texture path -> its copy, so a shared texture is copied once.
            public readonly Dictionary<string, string> copies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly StringBuilder report = new StringBuilder();
            public int success, skipped, failed;
            // Target names taken in this run: inside the batch the asset database does not know the new files yet.
            public readonly HashSet<string> reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Texture folders made before the batch: folder -> made (or already there).
            public readonly Dictionary<string, bool> folderOk = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            // Old path -> new path of the textures moved in this run (the asset database may answer the old path inside the batch).
            public readonly Dictionary<string, string> movedTo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // Copy: slot assigns, done after the batch (a new copy cannot be loaded inside it).
            public readonly List<PendingAssign> assigns = new List<PendingAssign>();
        }

        // What the plan pass decided for one material (MaterialStep carries it out before the batch).
        private sealed class MaterialPlan
        {
            public MaterialEntry entry;
            public string matPath, workPath;
            public string target;   // where the material file is moved / copied to; null = it stays where it is
            public string note;     // report line written when the plan runs
            public int noteKind;    // -1 failed, 1 skipped
            public bool stop;       // nothing more to do for this material
            public string log = ""; // MaterialStep's report lines, added to the report before this material's textures
            public bool ok;         // MaterialStep result: go on with the textures

            public void Note(int kind, string line, bool stopHere)
            {
                noteKind = kind;
                note = line;
                stop = stopHere;
            }
        }

        // Copy: the slots of one material to point to the copies after the batch.
        private sealed class PendingAssign
        {
            public Material material;   // the original (Textures only), or null: load workPath (the copied material)
            public string workPath;
            public readonly List<KeyValuePair<string, string>> slots = new List<KeyValuePair<string, string>>(); // property -> copy path
        }

        // Plan pass for the material itself: moved or copied into the destination, or left where it is (Textures only).
        // workPath = the material file the texture step works with. Loads only files from before the run.
        private static void PlanMaterial(FolderRun run, MaterialPlan plan)
        {
            string matPath = plan.matPath;
            plan.workPath = matPath;
            if (!run.doMaterials) return; // Textures only: the material stays where it is.

            if (run.mode == TransferMode.Move)
            {
                if (string.Equals(FolderOf(matPath), run.destination, StringComparison.OrdinalIgnoreCase))
                {
                    plan.Note(1, "Skipped (material already in the destination): " + matPath, false);
                    return;
                }
                plan.target = UniquePath(run.destination + "/" + Path.GetFileName(matPath), run.reserved);
                plan.workPath = plan.target;
                return;
            }

            string wanted = run.destination + "/" + Path.GetFileName(matPath);
            if (run.preExisting.Contains(wanted))
            {
                // A copy made with "Materials only" still uses the original textures: copy them now (audit EX-3).
                if (!run.doTextures || !CopyStillUsesOriginals(plan.entry, AssetDatabase.LoadAssetAtPath<Material>(wanted), run.destination))
                {
                    // Its textures were handled when it was copied, or it is another material with this name.
                    plan.Note(1, "Skipped (already in the output folder): " + wanted, true);
                    return;
                }
                plan.Note(1, "Material already in the output folder, its textures are copied now: " + wanted, false);
                plan.workPath = wanted;
                return;
            }

            plan.target = UniquePath(wanted, run.reserved);
            plan.workPath = plan.target;
        }

        // Plan pass: the texture folders this material will move or copy into (its own folder, "shared textures"). A texture
        // already inside the output folder, or one Move skips (Packages), needs none.
        private static void AddTextureFolders(FolderRun run, MaterialPlan plan, List<string> folders)
        {
            if (!run.doTextures) return;
            string ownFolder = run.destination + "/" + TextureScanner.SanitizeFolderName(Path.GetFileNameWithoutExtension(plan.workPath));
            string sharedFolder = run.destination + "/" + SharedFolderName;
            foreach (TextureEntry t in plan.entry.Textures)
            {
                if (!t.Selected || t.Texture == null) continue;
                string source = AssetDatabase.GetAssetPath(t.Texture);
                if (string.IsNullOrEmpty(source) || source.StartsWith(run.destination + "/", StringComparison.OrdinalIgnoreCase)) continue;
                if (run.mode == TransferMode.Move && !source.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                string folder = run.shared.Contains(source) ? sharedFolder : ownFolder;
                if (!folders.Contains(folder)) folders.Add(folder);
            }
        }

        // A texture folder made before the batch (or one that was already there).
        private static bool FolderReady(FolderRun run, string folder)
        {
            return run.folderOk.TryGetValue(folder, out bool ok) ? ok : AssetDatabase.IsValidFolder(folder);
        }

        // 1. The material file, as planned, before the batch: plan.ok = go on with its textures (false: failed, or already
        // there with nothing left to do). Its report lines wait in plan.log.
        private static void MaterialStep(FolderRun run, MaterialPlan plan)
        {
            var log = new StringBuilder();
            plan.ok = MaterialFile(run, plan, log);
            plan.log = log.ToString();
        }

        private static bool MaterialFile(FolderRun run, MaterialPlan plan, StringBuilder log)
        {
            if (plan.note != null)
            {
                if (plan.noteKind < 0) run.failed++;
                else run.skipped++;
                log.AppendLine(plan.note);
            }
            if (plan.stop) return false;
            if (plan.target == null) return true;

            if (run.mode == TransferMode.Move)
            {
                string error = AssetDatabase.MoveAsset(plan.matPath, plan.target);
                if (!string.IsNullOrEmpty(error))
                {
                    run.failed++;
                    log.AppendLine("Failed: " + plan.matPath + " (" + error + ")");
                    return false;
                }
                run.success++;
                log.AppendLine("Moved material: " + plan.matPath + " -> " + plan.target);
                return true;
            }

            if (!AssetDatabase.CopyAsset(plan.matPath, plan.target))
            {
                run.failed++;
                log.AppendLine("Failed to copy: " + plan.matPath);
                return false;
            }
            run.success++;
            log.AppendLine("Copied material: " + plan.matPath + " -> " + plan.target);
            return true;
        }

        // 2. Its textures. The folder is named after the final file name of the material.
        private static void TextureStep(FolderRun run, MaterialEntry entry, string workPath)
        {
            if (!run.doTextures) return;
            string ownFolder = run.destination + "/" + TextureScanner.SanitizeFolderName(Path.GetFileNameWithoutExtension(workPath));
            string sharedFolder = run.destination + "/" + SharedFolderName;
            // Copy + Both: the copied material gets the new textures. Copy + TexturesOnly: the original, only with assignCopies.
            // The copied material is new in this batch: it is loaded after the batch (AssignCopies).
            bool assign = run.mode == TransferMode.Copy && (run.doMaterials || run.assignCopies);
            PendingAssign pending = assign
                ? new PendingAssign { material = run.doMaterials ? null : entry.Material, workPath = workPath }
                : null;
            var seen = new HashSet<Texture>();

            foreach (TextureEntry t in entry.Textures)
            {
                if (!t.Selected || t.Texture == null) continue;
                // The same texture in a second slot of this material: the file is handled once (first slot). Move needs
                // nothing more (the GUID stays). Copy still has to point this slot to the copy, when there is one.
                if (!seen.Add(t.Texture)
                    && (run.mode != TransferMode.Copy || !run.copies.ContainsKey(AssetDatabase.GetAssetPath(t.Texture)))) continue;

                string source = AssetDatabase.GetAssetPath(t.Texture); // Current path: an earlier material may have moved it.
                if (!string.IsNullOrEmpty(source) && run.movedTo.TryGetValue(source, out string movedPath)) source = movedPath;
                if (string.IsNullOrEmpty(source))
                {
                    run.failed++;
                    run.report.AppendLine("Failed (texture has no asset path): " + t.PropertyName);
                    continue;
                }

                bool isShared = run.shared.Contains(source);
                string folder = isShared ? sharedFolder : ownFolder;
                // Anything already inside the output folder is "already there" (also when it is in another subfolder than this run
                // would choose, for example after the list changed between two runs): it is never moved or copied again.
                bool alreadyInFolder = string.Equals(FolderOf(source), folder, StringComparison.OrdinalIgnoreCase)
                    || source.StartsWith(run.destination + "/", StringComparison.OrdinalIgnoreCase);

                if (run.mode == TransferMode.Move)
                {
                    MoveTexture(run, source, folder, isShared, alreadyInFolder);
                    continue;
                }

                string copyPath = CopyTexture(run, source, folder, isShared, alreadyInFolder);
                // The copied material points to the copied texture (set after the batch). The original material is not touched.
                if (copyPath != null && pending != null) pending.slots.Add(new KeyValuePair<string, string>(t.PropertyName, copyPath));
            }

            if (pending != null && pending.slots.Count > 0) run.assigns.Add(pending);
        }

        // Phase B, after the batch: the slots of each copied (or, Textures only + assign, original) material point to the copies.
        private static void AssignCopies(FolderRun run)
        {
            foreach (PendingAssign pending in run.assigns)
            {
                Material work = pending.material != null ? pending.material : AssetDatabase.LoadAssetAtPath<Material>(pending.workPath);
                if (work == null) continue;
                if (!IsEditableMaterial(work))
                {
                    // read-only (locked by version control): the copies are made, not assigned (TE-5)
                    run.report.AppendLine("Not assigned (read-only material): " + AssetDatabase.GetAssetPath(work));
                    continue;
                }
                Undo.RecordObject(work, "Texture Extractor: assign copied textures");
                foreach (KeyValuePair<string, string> slot in pending.slots)
                {
                    var copied = AssetDatabase.LoadAssetAtPath<Texture>(slot.Value);
                    if (copied != null) work.SetTexture(slot.Key, copied);
                }
                EditorUtility.SetDirty(work);
                AssetDatabase.SaveAssetIfDirty(work); // only this material (TE-7)
            }
        }

        // Move: the file goes into its folder (the GUID stays, so every reference stays valid).
        private static void MoveTexture(FolderRun run, string source, string folder, bool isShared, bool alreadyInFolder)
        {
            if (!source.StartsWith("Assets/", StringComparison.Ordinal))
            {
                run.skipped++;
                run.report.AppendLine("Skipped (cannot move files from Packages): " + source);
                return;
            }
            if (alreadyInFolder)
            {
                run.skipped++;
                run.report.AppendLine("Skipped (already in " + folder + "): " + source);
                return;
            }
            if (!FolderReady(run, folder))
            {
                run.failed++;
                run.report.AppendLine("Failed (cannot create folder): " + folder);
                return;
            }

            string target = UniquePath(folder + "/" + Path.GetFileName(source), run.reserved);
            string error = AssetDatabase.MoveAsset(source, target);
            if (!string.IsNullOrEmpty(error))
            {
                run.failed++;
                run.report.AppendLine("Failed: " + source + " (" + error + ")");
                return;
            }
            run.success++;
            run.movedTo[source] = target;
            if (isShared) { run.shared.Remove(source); run.shared.Add(target); }
            run.report.AppendLine((isShared ? "Moved (shared): " : "Moved: ") + source + " -> " + target);
        }

        // Copy: the path of the copy to use (made now, made earlier in this run, already there or an identical file from an
        // earlier run), or null when it failed.
        private static string CopyTexture(FolderRun run, string source, string folder, bool isShared, bool alreadyInFolder)
        {
            if (run.copies.TryGetValue(source, out string copyPath)) return copyPath;

            if (alreadyInFolder)
            {
                copyPath = source; // Already where the copy would go: use it.
                run.skipped++;
                run.report.AppendLine("Skipped (already in " + folder + "): " + source);
            }
            else
            {
                if (!FolderReady(run, folder))
                {
                    run.failed++;
                    run.report.AppendLine("Failed (cannot create folder): " + folder);
                    return null;
                }
                string identical = FindIdentical(source, folder, run.preExisting);
                if (identical != null)
                {
                    copyPath = identical; // Copied in an earlier run (maybe as "Name 1.png"): reuse it.
                    run.skipped++;
                    run.report.AppendLine("Skipped (already there, identical): " + identical);
                }
                else
                {
                    copyPath = UniquePath(folder + "/" + Path.GetFileName(source), run.reserved);
                    if (!AssetDatabase.CopyAsset(source, copyPath))
                    {
                        run.failed++;
                        run.report.AppendLine("Failed to copy: " + source);
                        return null;
                    }
                    run.success++;
                    run.report.AppendLine((isShared ? "Copied (shared): " : "Copied: ") + source + " -> " + copyPath);
                }
            }
            run.copies[source] = copyPath;
            return copyPath;
        }

        // True when 'existing' (a same-named material already in the output folder) is a copy of this material whose selected
        // slots still use the original textures (copied with "Materials only"). A slot that holds a third texture means it is
        // another material with the same name: false.
        private static bool CopyStillUsesOriginals(MaterialEntry entry, Material existing, string destination)
        {
            if (existing == null || existing.shader != entry.Material.shader) return false;
            bool any = false;
            foreach (TextureEntry t in entry.Textures)
            {
                if (!t.Selected || t.Texture == null || !existing.HasProperty(t.PropertyName)) continue;
                Texture there = existing.GetTexture(t.PropertyName);
                if (there == t.Texture)
                {
                    if (!AssetDatabase.GetAssetPath(t.Texture).StartsWith(destination + "/", StringComparison.OrdinalIgnoreCase)) any = true;
                }
                else if (there == null || !AssetDatabase.GetAssetPath(there).StartsWith(destination + "/", StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return any;
        }

        // An identical file (same bytes) from before this run in the folder: <name>.<ext> or <name> N.<ext>. Null if none.
        private static string FindIdentical(string source, string folder, HashSet<string> preExisting)
        {
            string name = Path.GetFileNameWithoutExtension(source);
            string ext = Path.GetExtension(source);
            foreach (string path in preExisting)
            {
                if (!string.Equals(FolderOf(path), folder, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(Path.GetExtension(path), ext, StringComparison.OrdinalIgnoreCase)) continue;
                string other = Path.GetFileNameWithoutExtension(path);
                bool sameName = string.Equals(other, name, StringComparison.OrdinalIgnoreCase);
                bool numbered = other.Length > name.Length + 1 && other.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)
                                && int.TryParse(other.Substring(name.Length + 1), out _);
                if ((sameName || numbered) && SameFile(source, path) && SameImport(source, path)) return path;
            }
            return null;
        }

        // True when both textures import the same way for the material: texture type, sRGB, alpha source and alpha transparency.
        // Same bytes with another import (a mask kept linear, a normal map) are not the same texture to a material (review #16).
        // A path without a TextureImporter (not a texture) compares equal, so the bytes decide.
        private static bool SameImport(string a, string b)
        {
            var ia = AssetImporter.GetAtPath(a) as TextureImporter;
            var ib = AssetImporter.GetAtPath(b) as TextureImporter;
            if (ia == null || ib == null) return ia == ib;
            return ia.textureType == ib.textureType && ia.sRGBTexture == ib.sRGBTexture
                   && ia.alphaSource == ib.alphaSource && ia.alphaIsTransparency == ib.alphaIsTransparency;
        }

        // True when both files exist and have the same bytes (a reused copy from an earlier run).
        private static bool SameFile(string a, string b)
        {
            try
            {
                var fa = new FileInfo(a);
                var fb = new FileInfo(b);
                if (!fa.Exists || !fb.Exists || fa.Length != fb.Length) return false;
                byte[] x = File.ReadAllBytes(a);
                byte[] y = File.ReadAllBytes(b);
                for (int i = 0; i < x.Length; i++)
                    if (x[i] != y[i]) return false;
                return true;
            }
            catch (Exception) { return false; } // locked or no access (audit EX-8): not the same, the run goes on
        }

        // The folder of an asset path, with forward slashes (one helper for TextureTransfer and TextureScanner, TE-10).
        internal static string FolderOf(string assetPath)
        {
            return Path.GetDirectoryName(assetPath).Replace('\\', '/');
        }

        // Never overwrite: a number is added when the name is taken on disk or by this run ("Body.png" -> "Body 1.png",
        // "Body 1.png" -> "Body 2.png", as Unity names them). The result is reserved for this run. Works inside an asset
        // batch, where the asset database does not know the new files yet (next-picks P5).
        private static string UniquePath(string path, HashSet<string> reserved)
        {
            string result = path;
            if (PathTaken(result, reserved))
            {
                string folder = FolderOf(path);
                string name = Path.GetFileNameWithoutExtension(path);
                string ext = Path.GetExtension(path);
                int n = 1;
                int space = name.LastIndexOf(' ');
                if (space > 0 && int.TryParse(name.Substring(space + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int last))
                {
                    n = last + 1;
                    name = name.Substring(0, space);
                }
                do result = folder + "/" + name + " " + n++ + ext;
                while (PathTaken(result, reserved));
            }
            reserved.Add(result);
            return result;
        }

        private static bool PathTaken(string path, HashSet<string> reserved)
        {
            return reserved.Contains(path) || File.Exists(path) || Directory.Exists(path);
        }
    }
}
#endif

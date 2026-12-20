#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    /// <summary>
    /// Texture Extractor: copy or move material textures into a subfolder
    /// next to each material. Tabs: Materials, Extract, Cleaner, Sync, Mask, Log.
    /// Menu: Tools > Sildar > Texture Extractor
    /// </summary>
    public partial class TextureExtractorWindow : EditorWindow
    {
        private const string Title = "Texture Extractor";
        private const string LogPrefix = "[Texture Extractor] ";

        // EditorPrefs keys (settings are saved between Unity sessions).
        private const string PrefMode = "TextureExtractor.Mode";
        private const string PrefReassign = "TextureExtractor.Reassign";
        private const string PrefCopyShared = "TextureExtractor.CopyShared";
        private const string PrefPreviewSize = "TextureExtractor.PreviewSize";
        private const string PrefDestFolder = "TextureExtractor.DestFolder";
        private const string PrefParts = "TextureExtractor.Parts";
        private const string PrefMaskFolder = "TextureExtractor.MaskFolder";

        // ----- Tab state -----
        // The tabs in display order (names, icons, tooltips and help are in TextureExtractorWindowShell.cs, same order). The open
        // tab is kept with the list through a compile (TextureExtractorWindowSession.cs).
        private static readonly string[] TabNames = { "Extract", "Cleaner", "Sync", "Mask", "Log" };
        internal int _tab;

        // ----- Shared state -----
        internal readonly List<MaterialEntry> _materials = new List<MaterialEntry>();

        // Last picked items. They keep the names visible in the two object fields.
        private Material _lastPickedMaterial;
        private DefaultAsset _lastPickedFolder;
        private GameObject _lastPickedAvatar;

        // ----- Texture Extractor settings -----
        private TransferMode _mode = TransferMode.Copy;
        private bool _reassignAfterCopy;
        private bool _copyShared = true;
        private int _previewSize = 48;
        // Output folder ("" = off: textures go next to each material). Set = all materials and textures go there.
        private string _destFolder = "";
        // What the output folder gets: materials and textures, only materials, or only textures.
        private TransferParts _parts = TransferParts.Both;

        // ----- Issue tabs -----
        private readonly IssueState _cleaner = new IssueState();
        private readonly IssueState _missing = new IssueState();

        [MenuItem("Tools/Sildar/Texture Extractor")]
        private static void Open()
        {
            var window = GetWindow<TextureExtractorWindow>(Title);
            window.minSize = new Vector2(640f, 680f);
            window.Show();
        }

        private void OnEnable()
        {
            // The tab title is set here, not only in Open(): a window restored from the layout or opened another way
            // (GetWindow(type) without a title) would show the class name "TextureExtractorWindow".
            titleContent = new GUIContent(Title);
            // A new window opens on Extract with an empty list; after a compile or Play mode the kept list and tab come back (TE-8).
            _tab = ExtractTab;
            LoadSession();
            // After a compile Unity brings back some From mesh fields (the mesh, its triangles, "not dirty") but not the islands or
            // the ticked submeshes (HashSets): read the mesh again so nothing is drawn from half-restored state.
            _maskMeshDirty = true;
            if (_maskMeshSubs.Count == 0) _maskMeshResetSubs = true;
            _mode = (TransferMode)Mathf.Clamp(EditorPrefs.GetInt(PrefMode, 0), 0, 1);
            _reassignAfterCopy = EditorPrefs.GetBool(PrefReassign, false);
            _copyShared = EditorPrefs.GetBool(PrefCopyShared, true);
            _previewSize = Mathf.Clamp(EditorPrefs.GetInt(PrefPreviewSize, 48), 24, 96);
            _destFolder = EditorPrefs.GetString(PrefDestFolder, "");
            // The folder may be gone since last time. A folder made in Explorer is kept (ProcessAll imports it); Assets itself never.
            if (_destFolder == "Assets" || (!AssetDatabase.IsValidFolder(_destFolder)
                && !(_destFolder.StartsWith("Assets/", StringComparison.Ordinal) && System.IO.Directory.Exists(_destFolder)))) _destFolder = "";
            _parts = (TransferParts)Mathf.Clamp(EditorPrefs.GetInt(PrefParts, 0), 0, 2);
            _maskFolder = EditorPrefs.GetString(PrefMaskFolder, "");
            if (!AssetDatabase.IsValidFolder(_maskFolder) && !System.IO.Directory.Exists(_maskFolder)) _maskFolder = ""; // gone since last time (a folder made in Explorer is kept: ResolveFolder imports it)
            _messageColor = ToggleTweakStyle.LightGrey;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            ClearMaskThumbs();
            StopMaskPreviewJob();
            DropMaskPreview(); // not ClearMaskMeshPreview: the window is going away, nothing may be scheduled
            ClearMaskMeshSelection();
            SavePrefs();
            SaveSession(); // kept for the next OnEnable (compile, Play mode); OnDestroy erases it when the window closes
        }

        // Ctrl+Z / Ctrl+Y can change material slots (Clean, Clear, reassign): rescan what was already scanned.
        private void OnUndoRedo()
        {
            // The Identical scan is kept when nothing it read changed (P3): the signature is taken before anything below touches the list.
            bool keepDups = _dups != null && ListSignature(_materials) == _dupsSignature;
            _materials.RemoveAll(e => e == null || e.Material == null);
            // A renderer of the From mesh card was deleted (or its avatar): read the list again before anything below uses it,
            // else every Ctrl+Z in the editor threw here and stopped the other Undo listeners.
            if (_maskMeshRenderers.Exists(r => r == null)) RefreshMaskMesh();
            if (_maskMeshSelection != null) _maskMeshSelection.AfterUndo(); // Ctrl+Z of a vertex pick
            _message = ""; // a result line (Sync Apply, Remove unused, ...) is no longer true after Ctrl+Z / Ctrl+Y
            if (_cleaner.Scanned) ScanCleaner();
            if (_missing.Scanned) ScanMissing();
            RescanAll(keepDups); // drops the identical-textures list unless the signature matched (no hashing on every Ctrl+Z, TE-13)
        }

        // Identifies what the Identical scan read: the list (count, material ids), each material's current texture ids and each
        // renderer with its slot materials. Undo can swap any of them; GetDirtyCount sees none of it. 0 for an empty list.
        internal static long ListSignature(List<MaterialEntry> materials)
        {
            unchecked
            {
                long h = 1469598103934665603L;
                h = (h ^ materials.Count) * 1099511628211L;
                foreach (MaterialEntry entry in materials)
                {
                    Material m = entry != null ? entry.Material : null;
                    h = (h ^ (m != null ? m.GetInstanceID() : 0)) * 1099511628211L;
                    if (m != null)
                    {
                        foreach (string prop in m.GetTexturePropertyNames())
                        {
                            Texture t = m.GetTexture(prop);
                            h = (h ^ (t != null ? t.GetInstanceID() : 0)) * 1099511628211L;
                        }
                    }
                    if (entry == null || entry.Renderers == null) continue;
                    h = (h ^ entry.Renderers.Count) * 1099511628211L;
                    foreach (Renderer r in entry.Renderers)
                    {
                        h = (h ^ (r != null ? r.GetInstanceID() : 0)) * 1099511628211L;
                        if (r == null) continue;
                        foreach (Material s in r.sharedMaterials)
                            h = (h ^ (s != null ? s.GetInstanceID() : 0)) * 1099511628211L;
                    }
                }
                return h;
            }
        }

        internal void SavePrefs()
        {
            EditorPrefs.SetInt(PrefMode, (int)_mode);
            EditorPrefs.SetBool(PrefReassign, _reassignAfterCopy);
            EditorPrefs.SetBool(PrefCopyShared, _copyShared);
            EditorPrefs.SetInt(PrefPreviewSize, _previewSize);
            EditorPrefs.SetString(PrefDestFolder, _destFolder ?? "");
            EditorPrefs.SetInt(PrefParts, (int)_parts);
            EditorPrefs.SetString(PrefMaskFolder, _maskFolder ?? "");
        }

        // ------------------------------------------------------------------
        // Material Cleaner tab
        // ------------------------------------------------------------------

        private void ScanCleaner()
        {
            _cleaner.Data.Clear();
            _cleaner.Note = null;
            int lockedSkipped, brokenSkipped, hiddenSkipped;
            TextureScanner.FindUnused(_materials, _cleaner.Data, out lockedSkipped, out brokenSkipped, out hiddenSkipped);

            if (lockedSkipped > 0) _cleaner.Note = CountText.Of(lockedSkipped, "locked material") + " skipped. Unlock them to scan.";
            if (hiddenSkipped > 0)
                _cleaner.Note = (_cleaner.Note != null ? _cleaner.Note + " " : "") + CountText.Of(hiddenSkipped, "material") +
                                " on a generated \"Hidden/\" shader skipped: its slots are not the original ones.";
            if (brokenSkipped > 0)
                _cleaner.Note = (_cleaner.Note != null ? _cleaner.Note + " " : "") + CountText.Of(brokenSkipped, "material") +
                                " with a missing, broken or unsupported shader (pink) skipped. Fix the shader first.";
            _cleaner.Scanned = true;
        }


        private void CleanUnused()
        {
            // The list can be older than the materials (a shader change since Scan): read them again, so a slot that is
            // used now is never removed and the dialog shows today's numbers.
            ScanCleaner();
            Refresh();
            if (_cleaner.Total() == 0)
            {
                SetMessage("Nothing to remove: the materials changed since the scan and no unused reference is left.", ToggleTweakStyle.LightGrey);
                return;
            }

            if (!EditorUtility.DisplayDialog(Title,
                RemoveUnusedQuestion(_cleaner.Total(), _cleaner.Data.Count), "Remove", "Cancel"))
                return;

            int readOnly = ReadOnlySlots(_cleaner);
            int total = _cleaner.Total() - readOnly;
            string report = TextureTransfer.RemoveUnused(_cleaner.Data);
            Debug.Log(LogPrefix + "Cleaner finished.\n" + report);
            string skippedText = readOnly > 0 ? " " + readOnly + " in read-only materials skipped." : "";
            ActionLog.Add("Remove unused references", total + " removed." + skippedText, readOnly > 0 ? ActionLevel.Warning : ActionLevel.Ok);
            SetMessage(CountText.Of(total, "unused reference") + " removed." + skippedText + " See the Log tab.", readOnly > 0 ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText);
            ScanCleaner();
            RescanAll();
        }

        // ------------------------------------------------------------------
        // Missing References tab
        // ------------------------------------------------------------------

        private void ScanMissing()
        {
            _missing.Data.Clear();
            _missing.Note = null;
            TextureScanner.FindMissing(_materials, _missing.Data);
            _missing.Scanned = true;
        }

        internal static string RemoveUnusedQuestion(int references, int materials)
        {
            return "Remove " + CountText.Of(references, "unused texture reference") + " from " + CountText.Of(materials, "material") +
                "?\n\nThe shader does not use them, so the look does not change. " + UndoGroup.Sentence;
        }

        internal static string ClearMissingQuestion(int references, int materials)
        {
            return "Clear " + CountText.Of(references, "missing reference") + " in " + CountText.Of(materials, "material") + "?\n\n" + UndoGroup.Sentence;
        }

        private void ClearMissing()
        {
            // Same as Remove unused: read the materials again, so a slot that has a texture now is never cleared.
            ScanMissing();
            Refresh();
            if (_missing.Total() == 0)
            {
                SetMessage("Nothing to clear: the materials changed since the scan and no missing reference is left.", ToggleTweakStyle.LightGrey);
                return;
            }

            if (!EditorUtility.DisplayDialog(Title,
                ClearMissingQuestion(_missing.Total(), _missing.Data.Count), "Clear", "Cancel"))
                return;

            int readOnly = ReadOnlySlots(_missing);
            int total = _missing.Total() - readOnly;
            string report = TextureTransfer.ClearMissing(_missing.Data);
            Debug.Log(LogPrefix + "Missing references cleared.\n" + report);
            string skippedText = readOnly > 0 ? " " + readOnly + " in read-only materials skipped." : "";
            ActionLog.Add("Clear missing references", total + " cleared." + skippedText, readOnly > 0 ? ActionLevel.Warning : ActionLevel.Ok);
            SetMessage(CountText.Of(total, "missing reference") + " cleared." + skippedText + " See the Log tab.", readOnly > 0 ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText);
            ScanMissing();
            RescanAll();
        }

        // Slots of an issue list whose material cannot be changed (inside a model or package, locked): skipped (TE-5).
        private static int ReadOnlySlots(IssueState state)
        {
            int n = 0;
            foreach (var pair in state.Data)
                if (pair.Key != null && !TextureTransfer.IsEditableMaterial(pair.Key)) n += pair.Value.Count;
            return n;
        }

        // ------------------------------------------------------------------
        // Read: add and scan materials
        // ------------------------------------------------------------------
        internal void AddMaterial(Material material)
        {
            if (material == null) return;

            foreach (MaterialEntry existing in _materials)
            {
                if (existing.Material == material) return; // Ignore duplicates.
            }

            var entry = new MaterialEntry { Material = material };
            TextureScanner.ScanMaterial(entry);
            _materials.Add(entry);
            _dups = null; // The identical-textures result no longer matches the list.
        }

        private void AddFolder(string folderPath)
        {
            int added = 0;

            foreach (Material material in TextureScanner.FindMaterialsInFolder(folderPath))
            {
                int before = _materials.Count;
                AddMaterial(material);
                if (_materials.Count > before) added++;
            }

            if (added == 0)
            {
                EditorUtility.DisplayDialog(Title,
                    "No new .mat files found in:\n" + folderPath, "OK");
            }
            else
            {
                Debug.Log(LogPrefix + "Added " + CountText.Of(added, "material") + " from " + folderPath);
            }
        }

        private void AddAvatar(GameObject avatar)
        {
            int added = AddAvatarMaterials(avatar);
            if (added == 0)
            {
                EditorUtility.DisplayDialog(Title,
                    "No new materials found on: " + avatar.name, "OK");
            }
            else
            {
                Debug.Log(LogPrefix + "Added " + CountText.Of(added, "material") + " from avatar " + avatar.name);
            }
        }

        // Adds the avatar's materials (no dialog; also used by the tests) and returns how many were new.
        internal int AddAvatarMaterials(GameObject avatar)
        {
            int added = 0;
            Dictionary<Material, List<Renderer>> renderers = TextureScanner.FindRenderersOnAvatar(avatar);
            foreach (Material material in TextureScanner.FindMaterialsOnAvatar(avatar))
            {
                int before = _materials.Count;
                AddMaterial(material);
                if (_materials.Count > before) added++;
                // Also a material already in the list (from a folder or another avatar) gets this avatar's renderers (Sync groups).
                MaterialEntry entry = _materials.Find(x => x.Material == material);
                List<Renderer> list;
                if (entry != null && renderers.TryGetValue(material, out list))
                    foreach (Renderer r in list) if (!entry.Renderers.Contains(r)) entry.Renderers.Add(r);
            }
            return added;
        }

        // The header Rescan: the Cleaner / Missing results are read again too, and the last result line goes (audit SH-3, SH-4).
        // Not shown on the Cleaner tab: its Scan reads the materials itself.
        private void RescanButton()
        {
            _message = "";
            if (_cleaner.Scanned) ScanCleaner();
            if (_missing.Scanned) ScanMissing();
            RescanAll();
        }

        // Slots may have changed (Copy / Move, Clean, Sync, Ctrl+Z, Rescan): the identical-textures list is dropped, so
        // "Merge" never works from an old list (audit DUP-1).
        private void RescanAll(bool keepDups = false)
        {
            if (!keepDups) _dups = null;
            foreach (MaterialEntry entry in _materials) TextureScanner.ScanMaterial(entry);
            Refresh();
        }


        // ------------------------------------------------------------------
        // Write: copy or move
        // ------------------------------------------------------------------
        private void ProcessAll()
        {
            bool toFolder = !string.IsNullOrEmpty(_destFolder);
            if (!CheckTransferInputs(toFolder)) return;

            if (toFolder)
            {
                ProcessToOutputFolder();
                return;
            }

            ProcessInPlace();
        }

        // The checks before a Copy / Move: the output folder still there, the cards read again, something to work on.
        private bool CheckTransferInputs(bool toFolder)
        {
            // A folder made outside Unity (Explorer) is on the disk before the AssetDatabase knows it: import it first.
            if (toFolder && !AssetDatabase.IsValidFolder(_destFolder) && System.IO.Directory.Exists(_destFolder))
                AssetDatabase.Refresh();
            if (toFolder && !AssetDatabase.IsValidFolder(_destFolder))
            {
                SetMessage("The output folder does not exist any more. Pick it again.", ToggleTweakStyle.WarningText);
                return false;
            }
            // The cards can be older than the materials (a slot changed in the Inspector since): read them again, so a copy
            // is never made of a texture the slot no longer holds (audit EX-5). The ticks stay (kept per slot).
            RescanAll();
            bool needsTextures = !toFolder || _parts == TransferParts.TexturesOnly;
            if (_materials.Count == 0 || (needsTextures && GetTotalSelectedCount() == 0))
            {
                SetMessage(_materials.Count == 0 ? "No materials in the list." : "No textures selected.", ToggleTweakStyle.WarningText);
                return false;
            }
            return true;
        }

        // Copy / Move into an output folder (the folder mode of ProcessAll).
        private void ProcessToOutputFolder()
        {
            bool move = _mode == TransferMode.Move;
            string what = _parts == TransferParts.MaterialsOnly ? " into:\n"
                : _parts == TransferParts.TexturesOnly ? ", selected textures only, into:\n"
                : " and their selected textures into:\n";
            string body = (move ? "Move " : "Copy ") + CountText.Of(_materials.Count, "material") + what + _destFolder + "\n\n";
            if (_parts != TransferParts.MaterialsOnly)
                body += "Each material gets a subfolder for its textures. Textures used by two or more materials go into \"" +
                        TextureTransfer.SharedFolderName + "\".\n";
            if (_parts == TransferParts.TexturesOnly)
                body += "The materials stay where they are." + (!move && _reassignAfterCopy ? " Their slots are assigned to the copies.\n" : "\n");
            body += "A file name that is already in the output folder counts as already there and is skipped.\n";
            int lockedCount = 0;
            foreach (var e in _materials)
                if (e != null && e.Material != null && ShaderLock.IsLocked(e.Material)) lockedCount++;
            if (lockedCount > 0 && _parts != TransferParts.MaterialsOnly)
                body += CountText.Of(lockedCount, "locked Poiyomi material") + ": unlock them first or textures may be left behind.\n";
            body += move ? "This cannot be undone with Ctrl+Z. Continue?" : "The originals stay where they are. Continue?";
            bool confirmedFolder = EditorUtility.DisplayDialog(Title, body, move ? "Move" : "Copy", "Cancel");
            if (!confirmedFolder) return;

            TransferResult folderResult;
            try
            {
                folderResult = TextureTransfer.ProcessToFolder(_materials, _mode, _destFolder, _parts, _reassignAfterCopy, ShowProgress);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            Debug.Log(LogPrefix + "Finished (output folder).\n" + folderResult.Report);
            string folderSummary = folderResult.Success + " done, " + folderResult.Skipped + " skipped, " + folderResult.Failed + " failed.";
            ActionLog.Add(move ? "Move to folder" : "Copy to folder", folderSummary + " -> " + _destFolder,
                folderResult.Failed > 0 ? ActionLevel.Warning : ActionLevel.Ok);
            SetMessage(folderSummary + WhereToLook(folderResult.Failed), folderResult.Failed > 0 ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText);
            RescanAll();
        }

        // Copy / Move next to each material (the in-place mode of ProcessAll).
        private void ProcessInPlace()
        {
            if (_mode == TransferMode.Move)
            {
                bool confirmed = EditorUtility.DisplayDialog(Title,
                    "Move the selected textures into a subfolder next to each material?\n\n" +
                    "This cannot be undone with Ctrl+Z. Continue?", "Move", "Cancel");
                if (!confirmed) return;
            }
            else if (_reassignAfterCopy)
            {
                bool confirmed = EditorUtility.DisplayDialog(Title,
                    "Copy the selected textures and assign the copies to the material slots?\n\n" +
                    "This changes the materials. Ctrl+Z undoes the slot change; the copied files stay.", "Copy and assign", "Cancel");
                if (!confirmed) return;
            }

            TransferResult result;
            try
            {
                result = TextureTransfer.Process(_materials, _mode, _reassignAfterCopy, _copyShared, ShowProgress);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            Debug.Log(LogPrefix + "Finished.\n" + result.Report);

            string summary = result.Success + " done, " + result.Skipped + " skipped, " + result.Failed + " failed.";
            ActionLog.Add(_mode == TransferMode.Move ? "Move textures" : "Copy textures", summary,
                result.Failed > 0 ? ActionLevel.Warning : ActionLevel.Ok);
            SetMessage(summary + WhereToLook(result.Failed), result.Failed > 0 ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText);

            // Paths changed, so read every material again.
            RescanAll();
        }

        // The end of a Copy / Move message. The Log tab keeps only the counts; which file failed and why is in the Console
        // report ("Finished"), so a failure points there, in the message line only (no extra dialog).
        internal static string WhereToLook(int failed)
        {
            return failed > 0 ? " See the Console for what failed." : " See the Log tab.";
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------
        // The Copy / Move progress bar (TE-15): one step per material. Not cancellable: a half-done move would be harder to
        // undo than a finished one.
        private void ShowProgress(string material, float done)
        {
            EditorUtility.DisplayProgressBar(Title, (_mode == TransferMode.Move ? "Moving: " : "Copying: ") + material, done);
        }

        private int GetTotalSelectedCount()
        {
            // Counts each texture name once per material, the same as the rows in the list.
            int count = 0;
            foreach (MaterialEntry entry in _materials)
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (TextureEntry t in entry.Textures)
                {
                    if (t.Selected && t.Texture != null) names.Add(t.Texture.name);
                }
                count += names.Count;
            }
            return count;
        }

        private void SetAllSelected(bool value)
        {
            foreach (MaterialEntry entry in _materials) SetSelected(entry, value);
        }

        private static void SetSelected(MaterialEntry entry, bool value)
        {
            foreach (TextureEntry t in entry.Textures) t.Selected = value;
        }
    }
}
#endif
#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // "Find identical textures" section of the Material Cleaner tab (UI Toolkit): one card per group of files with the
    // same bytes, a keeper dropdown, "Merge" per group and "Merge all". The tool never deletes a file.
    public partial class TextureExtractorWindow
    {
        internal DuplicateScanResult _dups;
        internal long _dupsSignature; // ListSignature when _dups was filled; Ctrl+Z keeps _dups only if it still matches
        private VisualElement _dupHost;
        private Button _dupMergeAll;
        private Label _dupTitle;

        // The whole section: section bar with the group count and Merge all (its tooltip says what it finds), and the results area.
        private VisualElement MakeDuplicatesSection()
        {
            VisualElement section = TeUi.MakeSection("Identical textures",
                "Texture files with the same bytes. Files with different import settings are never merged; no file is deleted.", out _dupTitle);
            section.name = "te-dups-section";
            _dupMergeAll = ToggleTweakUi.MakeSmallButton("Merge all", "Point every group's slots to its keeper file. " + UndoGroup.Sentence,
                MergeAllClicked, 4f);
            ToggleTweakStyle.StyleColorBold(_dupMergeAll, ToggleTweakStyle.Red, Color.white);
            AddSectionButtons(section, _dupMergeAll);
            _dupHost = new VisualElement { name = "te-dups" };
            section.Add(_dupHost);
            return section;
        }

        private void BuildDuplicates()
        {
            if (_dupHost == null) return;
            if (_dupMergeAll != null) _dupMergeAll.SetEnabled(_dups != null && _dups.Groups.Count > 0);
            if (_dupTitle != null) _dupTitle.text = TitleWithCount("Identical textures", _dups != null, _dups != null ? _dups.Groups.Count : 0);
            _dupHost.Clear();
            if (_materials.Count == 0)
            {
                return; // No materials: nothing to show.
            }
            if (_dups == null)
            {
                _dupHost.Add(TeUi.MakeEmptyState(NotScannedText));
                return;
            }

            if (_dups.LockedMaterials > 0)
                _dupHost.Add(new HelpBox(CountText.Of(_dups.LockedMaterials, "locked Poiyomi material") + " in the list. Their saved texture slots are included and will be changed too. Check them after merging.",
                    HelpBoxMessageType.Warning));

            if (_dups.Groups.Count == 0)
                _dupHost.Add(TeUi.MakeEmptyState(NoIdenticalText));

            foreach (DuplicateGroup group in _dups.Groups)
                _dupHost.Add(MakeDuplicateCard(group));

            if (_dups.Mismatches.Count > 0)
            {
                // A sub-heading (not a section bar): it belongs to the Identical textures section.
                Label t2 = ToggleTweakUi.MakeLabel("Same file, different import settings (not merged): " + _dups.Mismatches.Count, ToggleTweakStyle.WarningText, FontStyle.Bold, true, null, null, null, null, null, 6f);
                t2.tooltip = "Same bytes, different import settings. Merging could change the look, so they are left.";
                _dupHost.Add(t2);
                foreach (DuplicateGroup group in _dups.Mismatches)
                    _dupHost.Add(MakeMismatchCard(group));
            }
        }

        private VisualElement MakeDuplicateCard(DuplicateGroup group)
        {
            var card = new VisualElement { name = "te-dup-card" };
            ToggleTweakStyle.StyleBox(card);
            ToggleTweakUi.StyleCardBoxSpacing(card);

            VisualElement header = ToggleTweakUi.MakeCardHeader(ToggleTweakUi.CardHeaderBg);
            Label name = ToggleTweakUi.MakeLabel(group.Files.Count + " identical files, " + CountText.Of(group.Slots.Count, "slot"),
                null, FontStyle.Bold, false, 1f, 0f, null, 4f);
            ToggleTweakUi.Flex(name, 0, 1);
            // "Merge" follows the group's name (ADR 2026-11-23: row buttons sit next to their content).
            Button use = ToggleTweakUi.MakeSmallButton("Merge", "Point this group's slots to its keeper file. " + UndoGroup.Sentence,
                () => MergeGroups(new List<DuplicateGroup> { group }), 4f);
            header.Add(ToggleTweakUi.MakeRowMiddle(name, use));
            card.Add(header);

            // Keeper dropdown: the shown text is the file name and its slot count; the tooltip is the full path.
            var choices = new List<string>(group.Files);
            var keeperField = new PopupField<string>("Keep", choices, Mathf.Max(0, choices.IndexOf(group.Keeper)),
                path => Path.GetFileName(path) + "  (" + group.SlotCount(path) + " slots)",
                path => Path.GetFileName(path) + "  (" + group.SlotCount(path) + " slots)");
            keeperField.tooltip = "The file all slots of this group will use. " + (string.IsNullOrEmpty(group.Keeper) ? "" : "Now: " + group.Keeper);
            TeUi.Margin(keeperField, top: 2);
            keeperField.RegisterValueChangedCallback(e =>
            {
                group.Keeper = e.newValue;
                keeperField.tooltip = "The file all slots of this group will use. Now: " + e.newValue;
                rootVisualElement.schedule.Execute(BuildDuplicates); // dots follow the new keeper (deferred: this dropdown is rebuilt)
            });
            card.Add(keeperField);

            foreach (string path in group.Files)
            {
                bool keeper = path == group.Keeper;
                var row = new VisualElement { name = "te-dup-row" };
                ToggleTweakUi.Row(row);
                TeUi.Margin(row, top: 2);
                row.Add(ToggleTweakUi.MakeDotSlot(ToggleTweakUi.MakeStatusDot(keeper ? ToggleTweakStyle.Green : ToggleTweakStyle.LightGrey,
                    keeper ? "Keeper: the other files in this group are replaced by this one." : "Slots using this file will be pointed to the keeper.")));
                Label text = ToggleTweakUi.MakeLabel(path, ToggleTweakStyle.LightGrey, null, true, 1f, 0f, 10f);
                ToggleTweakUi.Flex(text, 1, 1);
                text.tooltip = path;
                row.Add(text);
                int n = group.SlotCount(path);
                row.Add(ToggleTweakUi.MakeLabel(CountText.Of(n, "slot"), ToggleTweakStyle.LightGrey, null, false, 0f, null, 10f, 4f));
                card.Add(row);
            }
            return card;
        }

        private VisualElement MakeMismatchCard(DuplicateGroup group)
        {
            var card = new VisualElement { name = "te-dup-mismatch-card" };
            ToggleTweakStyle.StyleBox(card);
            ToggleTweakUi.StyleCardBoxSpacing(card);
            foreach (string path in group.Files)
            {
                var row = new VisualElement();
                ToggleTweakUi.Row(row);
                TeUi.Margin(row, top: 2);
                row.Add(ToggleTweakUi.MakeDotSlot(ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Orange, "Same bytes as the other files here, but other import settings.")));
                Label text = ToggleTweakUi.MakeLabel(path, ToggleTweakStyle.LightGrey, null, true, 1f, 0f, 10f);
                ToggleTweakUi.Flex(text, 1, 1);
                text.tooltip = path;
                row.Add(text);
                card.Add(row);
            }
            return card;
        }

        // Runs the scan with a progress bar and Cancel. Returns false when cancelled.
        private bool ScanDuplicates()
        {
            DuplicateScanResult result;
            try
            {
                result = TextureDuplicates.FindDuplicateGroups(_materials,
                    (text, progress) => EditorUtility.DisplayCancelableProgressBar(Title, text, progress));
            }
            finally { EditorUtility.ClearProgressBar(); }
            if (result == null) return false;
            _dups = result;
            _dupsSignature = ListSignature(_materials);
            return true;
        }

        private void MergeAllClicked()
        {
            if (_dups == null || _dups.Groups.Count == 0) return;
            MergeGroups(new List<DuplicateGroup>(_dups.Groups));
        }

        // "Full paths in the Unity Console. A.png, B.png, +3 more": the pointer first, so the Log's length limit never cuts it.
        internal static string UnusedFilesLine(List<string> paths)
        {
            const int shownMax = 5;
            var names = new List<string>();
            for (int i = 0; i < paths.Count && i < shownMax; i++) names.Add(System.IO.Path.GetFileName(paths[i]));
            string more = paths.Count > shownMax ? ", +" + (paths.Count - shownMax) + " more" : "";
            return CountText.Of(paths.Count, "file") + ", full paths in the Unity Console: " + string.Join(", ", names.ToArray()) + more;
        }

        internal static string MergeQuestion(int slots, int materials, int groups, int lockedMaterials)
        {
            string body = "Point " + CountText.Of(slots, "texture slot") + " in " + CountText.Of(materials, "material") + " to the keeper file of " +
                CountText.Of(groups, "group") + "?\n\nThe materials are changed, also when other avatars share them. " + UndoGroup.Sentence + " No texture file is deleted or moved.";
            if (lockedMaterials > 0)
                body += "\n\n" + CountText.Of(lockedMaterials, "locked Poiyomi material") + (lockedMaterials == 1 ? " is" : " are") + " in the list. Their saved slots are changed too: check them after.";
            return body;
        }

        // Confirm (counts and warnings), merge the groups as one Undo step, then rescan.
        private void MergeGroups(List<DuplicateGroup> groups)
        {
            int slots = 0;
            var materials = new HashSet<Material>();
            foreach (DuplicateGroup g in groups)
            {
                foreach (DuplicateSlot s in g.Slots)
                {
                    if (s.Path == g.Keeper || s.Material == null) continue;
                    slots++;
                    materials.Add(s.Material);
                }
            }

            string body = MergeQuestion(slots, materials.Count, groups.Count, _dups != null ? _dups.LockedMaterials : 0);
            if (!EditorUtility.DisplayDialog(Title, body, groups.Count == 1 ? "Merge" : "Merge all", "Cancel")) return;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            int changed = 0, skipped = 0;
            var report = new System.Text.StringBuilder();
            var unused = new List<string>();
            foreach (DuplicateGroup g in groups)
            {
                MergeResult r = TextureTransfer.MergeDuplicates(g, g.Keeper);
                changed += r.SlotsChanged;
                skipped += r.SkippedMaterials;
                report.AppendLine(r.Report);
                unused.AddRange(r.NoLongerUsed);
            }
            Undo.SetCurrentGroupName("Texture Extractor: use one file for all");
            Undo.CollapseUndoOperations(undoGroup);

            Debug.Log(LogPrefix + "Identical textures merged.\n" + report);
            string text = CountText.Of(changed, "slot") + " pointed to the keeper file" + (skipped > 0 ? ", " + CountText.Of(skipped, "read-only material") + " skipped" : "") +
                (unused.Count > 0 ? ". " + CountText.Of(unused.Count, "file") + (unused.Count == 1 ? " is" : " are") + " no longer used by the list (not deleted, see the Log tab)" : "") + ".";
            ActionLog.Add("Merge identical textures", text, skipped > 0 ? ActionLevel.Warning : ActionLevel.Ok);
            if (unused.Count > 0)
            {
                // The Log keeps one short line per entry, so it gets the file names and the Unity Console the full paths (TE-9).
                Debug.Log(LogPrefix + "Files no longer used by the list (not deleted):\n" + string.Join("\n", unused.ToArray()));
                ActionLog.Add("Files no longer used by the list", UnusedFilesLine(unused), ActionLevel.Ok);
            }
            SetMessage(text, skipped > 0 ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText);

            // Rescan: merged groups disappear, other tabs follow the new slots.
            if (_cleaner.Scanned) ScanCleaner();
            if (_missing.Scanned) ScanMissing();
            RescanAll(); // first: it drops the old list
            if (!ScanDuplicates()) _dups = null; // cancelled: do not keep a stale result
            Refresh();
        }
    }
}
#endif

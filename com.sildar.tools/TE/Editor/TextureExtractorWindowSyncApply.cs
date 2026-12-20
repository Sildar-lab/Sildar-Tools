#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The bottom of the Sync tab (UI Toolkit): the Preview section (title with the change count, folds, folded at first), the summary line and the preview of every change grouped by material. The green
    // Apply button sits in the bottom bar, its result in the bar message. The plan is built again after every tick; Apply runs
    // MaterialSync.Apply (one Undo step).
    public partial class TextureExtractorWindow
    {
        private const int PreviewRowLimit = 200;   // a preview of thousands of rows would freeze the window

        private SyncPlan _syncPlan;
        private readonly List<Material> _syncOtherShader = new List<Material>(); // ticked targets left out of the plan (TE-3)
        // The fold of the Preview section is kept in the session data with the other Sync folds (_syncOpen); folded at first.
        private const string SyncPreviewFoldKey = "#preview";
        internal bool _syncPreviewOpen
        {
            get { return _syncOpen.Contains(SyncPreviewFoldKey); }
            set { if (value) _syncOpen.Add(SyncPreviewFoldKey); else _syncOpen.Remove(SyncPreviewFoldKey); }
        }
        private Label _syncPreviewTitle;
        private Label _syncSummary;
        private Label _syncSkips; // the skipped part of the summary line, orange, the reasons in its tooltip
        private Button _syncApply;
        private VisualElement _syncPreviewHost;
        internal int _syncPlanBuilds; // how many plans were built (SyncGroupTests: one per tab build, one per box click)

        private VisualElement MakeSyncFooter()
        {
            // The Preview section: the title carries the change count, the fold arrow is on its header row.
            Label title;
            VisualElement footer = TeUi.MakeSection("Preview", "Every value that will change, grouped by material.", out title);
            footer.name = "te-sync-footer";
            TeUi.Margin(footer, top: 4);
            VisualElement bar = footer[0];
            ToggleTweakUi.Row(bar);
            bar.Remove(title);
            Button fold = TeUi.MakeFoldButton(!_syncPreviewOpen, () => { _syncPreviewOpen = !_syncPreviewOpen; RebuildSyncTab(); });
            bar.Add(fold);
            bar.Add(title);
            _syncPreviewTitle = title;

            // The summary line: the plan's numbers in grey, the skipped part in orange with the reasons as its tooltip.
            var summaryRow = new VisualElement { name = "te-sync-summary" };
            ToggleTweakUi.Row(summaryRow);
            summaryRow.style.flexWrap = Wrap.Wrap;
            _syncSummary = ToggleTweakUi.MakeLabel("", null, null, true, 1f, 0f);
            _syncSkips = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.WarningText, null, true, 1f, 0f, null, 4f);
            summaryRow.Add(_syncSummary);
            summaryRow.Add(_syncSkips);
            footer.Add(summaryRow);
            // The main action sits in the bottom bar of the window.
            _syncApply = ToggleTweakUi.MakeSmallButton("Apply", "Copy the checked values to the checked targets. One Ctrl+Z undoes all of it.", ApplySync, 6f);
            ToggleTweakUi.StyleApplyButton(_syncApply);
            _barSlot.Add(_syncApply);

            _syncPreviewHost = new VisualElement { name = "te-sync-preview" };
            footer.Add(_syncPreviewHost);
            // No plan here: MakeSyncTab builds it once, after the footer (UpdateSyncSectionCounts).
            return footer;
        }

        // Builds the plan for the ticked targets and sections again, and updates the summary, Apply and the preview.
        private void UpdateSyncPlan()
        {
            // The plan is built here only, once per change; the section counts read it (TE-14).
            _syncPlanBuilds++;
            List<Material> ticked = _sync.CheckedTargets(SyncAllMaterials());
            _syncOtherShader.Clear();
            List<Material> targets = SyncTargets(_sync.Source, ticked, _syncOtherShader);
            _syncPlan = ticked.Count == 0 ? null : MaterialSync.BuildPlan(_sync.Source, targets, SyncChosenProperties());
            if (_syncSummary == null) return;
            if (_syncPreviewTitle != null) _syncPreviewTitle.text = SyncPreviewTitle(_syncPlan);

            _syncSkips.text = "";
            _syncSkips.tooltip = "";
            _syncSkips.style.display = DisplayStyle.None;
            if (_syncPlan == null)
            {
                _syncSummary.text = "Check the target materials to see what would change.";
                _syncSummary.style.color = ToggleTweakStyle.LightGrey;
            }
            else
            {
                string all = SyncSummary(_syncPlan, _syncOtherShader.Count);
                string skips = _syncPlan.SourceLocked ? "" : SyncSkipText(_syncPlan, _syncOtherShader.Count);
                // Split the line: the numbers stay grey, the skipped part is orange (the same words as SyncSummary).
                int at = skips.Length > 0 ? all.IndexOf(skips, System.StringComparison.Ordinal) : -1;
                _syncSummary.text = at >= 0 ? (all.Substring(0, at) + all.Substring(at + skips.Length)).Trim() : all;
                _syncSummary.style.color = _syncPlan.SourceLocked ? ToggleTweakStyle.WarningText : _syncPlan.HasWarnings ? TeStyle.NoteText : (Color)ToggleTweakStyle.LightGrey;
                if (at >= 0)
                {
                    _syncSkips.text = skips;
                    _syncSkips.tooltip = SkipDetails(_syncPlan, _syncOtherShader);
                    _syncSkips.style.display = DisplayStyle.Flex;
                }
            }
            _syncApply.SetEnabled(_syncPlan != null && !_syncPlan.SourceLocked && _syncPlan.Changes.Count > 0);
            BuildSyncPreview();
        }

        // The title of the Preview section: "Preview" alone, or with the count ("Preview: 12 changes in 3 materials").
        internal static string SyncPreviewTitle(SyncPlan plan)
        {
            if (plan == null || plan.Changes.Count == 0) return "Preview";
            int n = plan.Changes.Count, m = plan.MaterialsChanged;
            return "Preview: " + CountText.Of(n, "change") + " in " + CountText.Of(m, "material");
        }

        // The reasons for the skips, for the tooltip of the summary (first lines only).
        private static string SkipDetails(SyncPlan plan, List<Material> otherShader)
        {
            var lines = new List<string>();
            foreach (Material m in otherShader) lines.Add(m.name + ": another shader than the source, skipped");
            foreach (Material m in plan.SkippedLocked) lines.Add(m.name + ": locked (optimized), skipped");
            foreach (Material m in plan.SkippedReadOnly) lines.Add(m.name + ": read-only (inside a package), skipped");
            foreach (Material m in plan.SkippedNoLilToon) lines.Add(m.name + ": lilToon Multi needs lilToon to set its keywords, skipped");
            lines.AddRange(plan.SkippedMissing.Take(8));
            if (plan.SkippedMissing.Count > 8) lines.Add("... and " + (plan.SkippedMissing.Count - 8) + " more missing properties");
            foreach (string name in plan.NotCopied.Take(8)) lines.Add(name + ": keyword drawer not understood, not copied");
            return string.Join("\n", lines.ToArray());
        }

        // The plan's skip text with the targets the window left out: "Skipped: 1 other shader, 1 locked." ("" when nothing was skipped).
        internal static string SyncSkipText(SyncPlan plan, int otherShader)
        {
            const string head = "Skipped: ";
            string skips = plan.SkipText();
            if (otherShader <= 0) return skips;
            string mine = otherShader + " other shader";
            return skips.StartsWith(head, System.StringComparison.Ordinal) ? head + mine + ", " + skips.Substring(head.Length) : head + mine + ".";
        }

        // The plan's summary line with the same count in its skips.
        internal static string SyncSummary(SyncPlan plan, int otherShader)
        {
            string text = plan.Summary();
            if (otherShader <= 0 || plan.SourceLocked) return text;
            string skips = plan.SkipText();
            string all = SyncSkipText(plan, otherShader);
            return skips.Length > 0 && text.Contains(skips) ? text.Replace(skips, all) : text + " " + all;
        }

        private void BuildSyncPreview()
        {
            if (_syncPreviewHost == null) return;
            ScrollView oldPreview = _syncPreviewHost.Q<ScrollView>("te-sync-preview-scroll");
            Vector2 keep = oldPreview != null ? oldPreview.scrollOffset : Vector2.zero; // every tick draws the preview again: stay where it was
            _syncPreviewHost.Clear();
            if (!_syncPreviewOpen || _syncPlan == null || _syncPlan.Changes.Count == 0) return;

            var scroll = new ScrollView { name = "te-sync-preview-scroll" };
            scroll.style.maxHeight = 260; // the preview is the thing to read before Apply: it gets more room than the lists above
            TeUi.Margin(scroll, top: 2);
            int shown = 0;
            foreach (IGrouping<Material, SyncChange> group in _syncPlan.Changes.GroupBy(c => c.Target))
            {
                if (shown >= PreviewRowLimit) break;
                var head = new VisualElement();
                ToggleTweakUi.Row(head);
                TeUi.Margin(head, top: 3);
                head.Add(ToggleTweakUi.MakeLabel(group.Key.name, null, FontStyle.Bold, false, 1f, 0f));
                head.Add(ToggleTweakUi.MakeLabel(group.Count() + " values", ToggleTweakStyle.LightGrey, null, false, 0f, null, null, 6f));
                scroll.Add(head);
                foreach (SyncChange change in group)
                {
                    if (shown >= PreviewRowLimit) break;
                    shown++;
                    var line = new VisualElement();
                    ToggleTweakUi.Row(line);
                    TeUi.Margin(line, left: 12);
                    string label = string.IsNullOrEmpty(change.Property.Label) ? change.Property.Name : change.Property.Label;
                    if (!string.IsNullOrEmpty(change.Property.SubSection)) label = change.Property.SubSection + " > " + label; // which group the value is in
                    var name = ToggleTweakUi.MakeLabel(label, ToggleTweakStyle.LightGrey, null, false, 1f, 0f, 10f);
                    ToggleTweakUi.Flex(name, 1, 1);
                    ToggleTweakUi.Ellipsis(name, true);
                    name.tooltip = change.Property.Name + " (" + (string.IsNullOrEmpty(change.Property.SubSection) ? "General" : change.Property.SubSection) + ")";
                    line.Add(name);
                    var values = ToggleTweakUi.MakeLabel(change.OldText + " -> " + change.NewText, null, null, false, 1f, 0f, 10f, 6f);
                    ToggleTweakUi.Flex(values, 0, 1);
                    ToggleTweakUi.Ellipsis(values, true);
                    values.tooltip = change.OldText + " -> " + change.NewText;
                    line.Add(values);
                    scroll.Add(line);
                }
            }
            if (_syncPlan.Changes.Count > shown)
                scroll.Add(ToggleTweakUi.MakeLabel("... and " + (_syncPlan.Changes.Count - shown) + " more values (not listed).", TeStyle.Grey, null, true, null, null, 10f, 12f, null, 3f));
            _syncPreviewHost.Add(scroll);
            RestoreScroll(scroll, keep);
        }

        private void ApplySync()
        {
            UpdateSyncPlan(); // read the source again: it may have been edited since the preview was built
            SyncPlan plan = _syncPlan;
            if (plan == null || plan.SourceLocked || plan.Changes.Count == 0) return;
            // One question with the preview's own numbers before materials are rewritten (TE-17, STYLE.md: ask before changing data).
            if (!UnityEditor.EditorUtility.DisplayDialog(Title, "Copy from " + _sync.Source.name + "?\n\n" + plan.Summary() + "\n\nCtrl+Z undoes it.", "Apply", "Cancel"))
                return;

            int written = MaterialSync.Apply(plan);
            int materials = plan.MaterialsChanged;
            bool textures = plan.Changes.Any(c => c.Property.Group == SyncGroup.Texture);
            string text = "Copied " + written + (written == 1 ? " value" : " values") + " from " + _sync.Source.name + " to " + materials +
                          (materials == 1 ? " material." : " materials.");
            bool skips = plan.HasSkips || _syncOtherShader.Count > 0;
            if (skips) text += " " + SyncSkipText(plan, _syncOtherShader.Count);
            string keywordWarning = plan.KeywordWarningText();
            if (keywordWarning.Length > 0) { text += " " + keywordWarning; skips = true; }
            ActionLog.Add("Sync", text, skips ? ActionLevel.Warning : ActionLevel.Ok);
            Debug.Log(LogPrefix + "Sync: " + text);

            SetMessage(text + " Ctrl+Z undoes it.", skips ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText);
            _syncDiff = null; // the values changed: the dots compare again
            if (textures) RescanAll(); // texture slots changed: the other tabs read the materials again (rebuilds this tab)
            else UpdateSyncSectionCounts();  // the values now match: the counts and the plan are built again
        }
    }
}
#endif

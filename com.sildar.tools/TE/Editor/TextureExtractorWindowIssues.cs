#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The Material Cleaner tab (UI Toolkit): unused references, missing references (full-review TE-22: was its own tab) and
    // identical textures. Each section has a short text, then one card per material with its problem slots.
    public partial class TextureExtractorWindow
    {
        private Action _issueRebuild;
        private VisualElement _issueBody;
        private VisualElement _missingBody;
        private Button _scanButton;
        private Button _fixButton;
        private Button _clearMissingButton;
        private Label _unusedTitle;
        private Label _missingTitle;

        // The empty-state texts of the three Cleaner sections (one wording, one shape).
        internal const string NotScannedText = "Nothing found yet. Press Scan.";
        internal const string NothingFoundText = "Nothing found.";
        internal const string NoIdenticalText = "No identical files.";

        // Section title with a found-count badge: "Unused references (3)"; no number before the first scan.
        internal static string TitleWithCount(string title, bool scanned, int count)
        {
            return scanned ? title + " (" + count + ")" : title;
        }

        // Three sections of one shape in one scroll area: a section bar with the found count and its own buttons (its
        // tooltip says what it finds), then the cards. Unused references (Scan / Remove unused in the bottom bar), missing
        // references (Clear missing) and identical textures (Merge all). One Scan fills all three.
        private VisualElement MakeCleanerTab(VisualElement top)
        {
            var tab = new VisualElement { name = "te-issues" };
            tab.style.flexGrow = 1;
            tab.style.flexShrink = 1;

            var scroll = new ScrollView { name = "te-cleaner-scroll" };
            scroll.style.flexGrow = 1;
            scroll.style.flexShrink = 1;
            scroll.style.minHeight = 120;
            tab.Add(scroll);

            // Section 1: unused references.
            _scanButton = ToggleTweakUi.MakeSmallButton("Scan", "Read all materials again and look for unused, missing and identical textures.", ScanCleanerClicked, 4f);
            _fixButton = TeUi.MakeRedTrashButton("Remove unused", "Remove the listed references from the materials. The look does not change.", CleanUnused, 4f);
            _barSlot.Add(_scanButton);
            _barSlot.Add(_fixButton);
            VisualElement unused = TeUi.MakeSection("Unused references",
                "Texture references the shader does not use (left over after a shader change). Locked Poiyomi materials are skipped.", out _unusedTitle);
            _issueBody = new VisualElement { name = "te-issue-body" };
            unused.Add(_issueBody);
            scroll.Add(unused);

            // Section 2: missing references.
            VisualElement missing = TeUi.MakeSection("Missing references", "Texture slots whose texture is gone.", out _missingTitle);
            missing.name = "te-missing-section";
            _clearMissingButton = ToggleTweakUi.MakeSmallButton("Clear missing", "Set the listed slots to \"no texture\".", ClearMissing, 4f);
            ToggleTweakStyle.StyleColorBold(_clearMissingButton, ToggleTweakStyle.Red, Color.white);
            AddSectionButtons(missing, _clearMissingButton);
            _missingBody = new VisualElement { name = "te-missing-body" };
            missing.Add(_missingBody);
            scroll.Add(missing);

            // Section 3: identical textures.
            scroll.Add(MakeDuplicatesSection());

            _issueRebuild = () =>
            {
                BuildIssues(_cleaner, _issueBody, _fixButton, ToggleTweakStyle.Yellow, "The shader does not use this slot.", _unusedTitle, "Unused references");
                BuildIssues(_missing, _missingBody, _clearMissingButton, ToggleTweakStyle.Red, "The texture is deleted or cannot be loaded.", _missingTitle, "Missing references");
                BuildDuplicates();
            };
            _issueRebuild();
            return tab;
        }

        private void BuildIssues(IssueState state, VisualElement body, Button fix, Color slotColor, string dotMeaning, Label title, string baseTitle)
        {
            if (body == null) return;
            if (title != null) title.text = TitleWithCount(baseTitle, state.Scanned, state.Total());
            _scanButton.SetEnabled(_materials.Count > 0);
            fix.SetEnabled(state.Total() > 0);
            UpdateBar();
            body.Clear();

            if (_materials.Count == 0)
            {
                return; // No materials: nothing to show.
            }

            if (!string.IsNullOrEmpty(state.Note))
                body.Add(new HelpBox(state.Note, HelpBoxMessageType.Warning));

            if (!state.Scanned)
            {
                body.Add(TeUi.MakeEmptyState(NotScannedText));
                return;
            }

            if (state.Total() == 0)
            {
                body.Add(TeUi.MakeEmptyState(NothingFoundText));
                return;
            }

            foreach (var pair in state.Data)
                body.Add(MakeIssueCard(pair.Key, pair.Value, slotColor, dotMeaning));
        }

        private static VisualElement MakeIssueCard(Material material, List<SlotInfo> slots, Color slotColor, string dotMeaning)
        {
            var card = new VisualElement { name = "te-issue-card" };
            ToggleTweakStyle.StyleBox(card);
            ToggleTweakUi.StyleCardBoxSpacing(card);

            VisualElement header = ToggleTweakUi.MakeCardHeader(ToggleTweakUi.CardHeaderBg);
            string title = material != null ? material.name : "(missing material)";
            var name = ToggleTweakUi.MakeLabel(title, null, FontStyle.Bold, false, 1f, 0f, null, 4f);
            ToggleTweakUi.Flex(name, 0, 1);
            ToggleTweakUi.Ellipsis(name, true);
            name.tooltip = title;
            // The ping follows the name (ADR 2026-11-23); only the count stays at the right edge.
            VisualElement ping = material != null ? TeUi.MakePingButton(() => material, "Show this material in the Project window.") : null;
            header.Add(TypeIcons.Slot(TypeIcons.ForKind("material")));
            header.Add(ToggleTweakUi.MakeRowMiddle(name, ping));

            Label count = ToggleTweakUi.MakeLabel(slots.Count + (slots.Count == 1 ? " slot" : " slots"), ToggleTweakStyle.LightGrey, null, false, 0f, null, null, 4f);
            header.Add(ToggleTweakUi.MakeRowEnd(count));
            card.Add(header);

            foreach (SlotInfo slot in slots)
            {
                var row = new VisualElement { name = "te-issue-row" };
                ToggleTweakUi.Row(row);
                TeUi.Margin(row, top: 2);
                row.Add(ToggleTweakUi.MakeDotSlot(ToggleTweakUi.MakeStatusDot(slotColor, slot.Property + ": " + dotMeaning)));
                row.Add(TypeIcons.Slot(TypeIcons.ForKind("texture")));
                var text = ToggleTweakUi.MakeLabel(slot.Description, ToggleTweakStyle.LightGrey, null, true, 1f, 0f, 10f);
                ToggleTweakUi.Flex(text, 1, 1);
                text.tooltip = slot.Description;
                row.Add(text);
                card.Add(row);
            }
            return card;
        }

        // One Scan for all three lists: unused references, missing references and identical textures. A cancelled identical scan empties that section ("Press Scan").
        // It reads the materials first (the Cleaner tab has no header Rescan), so a texture or shader changed outside the window is seen.
        private void ScanCleanerClicked()
        {
            foreach (MaterialEntry entry in _materials) TextureScanner.ScanMaterial(entry);
            ScanCleaner();
            ScanMissing();
            bool dupsDone = ScanDuplicates();
            if (!dupsDone) _dups = null; // cancelled: no old group count next to the new ones
            bool skipped = !string.IsNullOrEmpty(_cleaner.Note);
            string found = _cleaner.Total() + " unused and " + CountText.Of(_missing.Total(), "missing reference") + " found" +
                (dupsDone ? ", " + CountText.Of(_dups.Groups.Count, "group") + " of identical files." : ". Identical textures cancelled.");
            ActionLog.Add("Scan unused, missing and identical textures", found + (skipped ? " " + _cleaner.Note : ""), skipped ? ActionLevel.Warning : ActionLevel.Ok);
            // The counts are in the bar state; the message adds only the note / cancel (the Log keeps the full line).
            SetMessage(CleanerScanMessage(dupsDone), ToggleTweakStyle.LightGrey); // the skipped note stays in its box (audit E6)
            Refresh();
        }
    }
}
#endif

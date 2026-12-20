#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The Texture Scan tab (UI Toolkit): material cards with their textures; the Copy / Move action box is in
    // TextureExtractorWindowActions.cs.
    // The tab frame (toolbar, scroll area, action box) is built once; Refresh only rebuilds the cards.
    public partial class TextureExtractorWindow
    {
        private VisualElement _extractHost;
        private ScrollView _cardsScroll;
        private Button _applyButton;
        private Button _copyModeButton;
        private Button _moveModeButton;
        private Toggle _reassignToggle;   // Copy mode only.
        private Toggle _copySharedToggle; // Move mode only.
        private HelpBox _modeHelp;
        private HelpBox _extractLockedBox; // Above the cards: the count of locked materials (audit E3).
        private Label _messageLabel; // In the action bar (Shell).
        private VisualElement _extractSelectAllRow, _extractSizeRow; // Hidden while the list is empty: nothing to select or resize (P9).
        private Toggle _extractSelectAll;                                   // The group box over every slot of every material.
        private readonly Dictionary<MaterialEntry, Toggle> _cardBoxes = new Dictionary<MaterialEntry, Toggle>(); // Each card's group box.
        private string _message = "";
        private Color _messageColor; // Set in OnEnable: a theme color cannot be read in a field initializer (Unity forbids the skin there).

        // The whole tab. "top" is the first row of the tab area (the page buttons go there).
        private VisualElement MakeExtractTab(VisualElement top)
        {
            var tab = new VisualElement { name = "te-extract" };
            tab.style.flexGrow = 1;
            tab.style.flexShrink = 1;
            _extractHost = tab;

            // Select all: the group box of the list ([x] / [ ] / [-]); a click on [ ] or [-] selects every slot, on [x] clears them.
            ToggleTweakUi.PickRow selectAll = ToggleTweakUi.MakePickRow(0, false);
            selectAll.Root.name = "te-extract-select-all";
            selectAll.Name.text = "Select all";
            selectAll.Box.tooltip = "Select or clear every texture of every material.";
            ToggleTweakUi.OnGroupBox(selectAll.Box, on => { SetAllSelected(on); BuildCards(); });
            _extractSelectAll = selectAll.Box;
            tab.Add(selectAll.Root);
            _extractSelectAllRow = selectAll.Root;

            // Icon size.
            var sizeRow = new VisualElement();
            ToggleTweakUi.Row(sizeRow);
            sizeRow.style.marginTop = 4;
            var slider = new SliderInt("Icon size", 24, 96) { value = _previewSize };
            slider.tooltip = "Size of the texture icons. Smaller icons show more rows.";
            ToggleTweakUi.Flex(slider, 1, 1);
            ToggleTweakUi.RelaxMinWidth(slider);
            slider.RegisterValueChangedCallback(evt =>
            {
                _previewSize = evt.newValue; // Saved with the other settings when the window closes.
                // Texture icons only: the fold / ping / "x" button icons keep their own size.
                _cardsScroll.Query<Image>().ForEach(img => { if (img.name != TeUi.ButtonIconImageName) ToggleTweakUi.Size(img, _previewSize, _previewSize); });
            });
            sizeRow.Add(slider);
            tab.Add(sizeRow);
            _extractSizeRow = sizeRow;

            // One note for every locked card (audit E3: a box on each of 15 cards hid the slots); BuildCards fills it.
            _extractLockedBox = new HelpBox("", HelpBoxMessageType.Warning) { name = "te-extract-locked" };
            _extractLockedBox.style.marginTop = 4;
            tab.Add(_extractLockedBox);

            _cardsScroll = new ScrollView { name = "te-cards" };
            _cardsScroll.style.flexGrow = 1;
            _cardsScroll.style.flexShrink = 1;
            _cardsScroll.style.minHeight = 120;
            _cardsScroll.style.marginTop = 4;
            tab.Add(_cardsScroll);

            tab.Add(MakeActionBox());
            BuildCards();
            UpdateActionUi();
            return tab;
        }

        // ------------------------------------------------------------------
        // Cards
        // ------------------------------------------------------------------
        private void BuildCards()
        {
            if (_cardsScroll == null) return;
            _cardsScroll.Clear();
            _cardBoxes.Clear();
            UpdateExtractLockedBox();
            DisplayStyle listControls = _materials.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (_extractSelectAllRow != null) _extractSelectAllRow.style.display = listControls;
            if (_extractSizeRow != null) _extractSizeRow.style.display = listControls;

            if (_materials.Count == 0)
            {
                UpdateSelectionUi(); // No materials: nothing to show.
                return;
            }

            // Exactly one card per list entry, in list order, nothing else in the scroll: RebuildCard replaces a card by index.
            // Computed once per build: textures used by two or more materials in the list.
            HashSet<string> shared = TextureScanner.FindSharedPaths(_materials);
            foreach (MaterialEntry entry in _materials)
                _cardsScroll.Add(MakeMaterialCard(entry, shared));
            UpdateSelectionUi();
        }

        // Rebuilds only this material's card (fold, its group box): the other cards are not built again (TE-16).
        private void RebuildCard(MaterialEntry entry)
        {
            int index = _materials.IndexOf(entry);
            if (_cardsScroll == null || index < 0 || index >= _cardsScroll.childCount)
            {
                BuildCards();
                return;
            }
            _cardsScroll.RemoveAt(index);
            _cardsScroll.Insert(index, MakeMaterialCard(entry, TextureScanner.FindSharedPaths(_materials)));
            UpdateSelectionUi();
        }

        private VisualElement MakeMaterialCard(MaterialEntry entry, HashSet<string> shared)
        {
            var card = new VisualElement { name = "te-card" };
            ToggleTweakStyle.StyleBox(card);
            ToggleTweakUi.StyleCardBoxSpacing(card);

            bool hasError = !string.IsNullOrEmpty(entry.Error);
            bool locked = !hasError && ShaderLock.IsLocked(entry.Material);

            // Header: fold, group box, name, ping | status dot, count, remove (the buttons follow the name; status and remove stay right).
            VisualElement header = ToggleTweakUi.MakeCardHeader(ToggleTweakUi.CardHeaderBg);
            string title = entry.Material != null ? entry.Material.name : "(missing material)";
            Button fold = TeUi.MakeFoldButton(!entry.Foldout, () => { entry.Foldout = !entry.Foldout; RebuildCard(entry); });
            var name = ToggleTweakUi.MakeLabel(title, null, FontStyle.Bold, false, 1f, 0f);
            ToggleTweakUi.Flex(name, 0, 1);
            name.style.minWidth = 0;
            ToggleTweakUi.Ellipsis(name, true);
            name.tooltip = string.IsNullOrEmpty(entry.MaterialPath) ? title : entry.MaterialPath;
            VisualElement middle = ToggleTweakUi.MakeRowMiddle(fold, name);
            header.Add(middle);

            Color dotColor = hasError ? ToggleTweakStyle.Red : locked ? ToggleTweakStyle.Orange : entry.Textures.Count == 0 ? TeStyle.Grey : ToggleTweakStyle.Green;
            string dotTip = hasError ? entry.Error
                : locked ? "This material looks locked (optimized). Some texture slots may be missing."
                : entry.Textures.Count == 0 ? "No texture assets found in this material."
                : "Ready: " + CountText.Of(entry.Textures.Count, "texture slot") + " found.";
            Label count = ToggleTweakUi.MakeLabel(CountText.Of(entry.Textures.Count, "slot"), ToggleTweakStyle.LightGrey, null, false, 0f, null, null, 4f);
            Toggle cardBox = ToggleTweakUi.MakePickBox(false);
            cardBox.name = "te-card-box";
            cardBox.tooltip = "Select or clear every texture of this material.";
            ToggleTweakUi.OnGroupBox(cardBox, on => { SetSelected(entry, on); RebuildCard(entry); });
            _cardBoxes[entry] = cardBox;
            middle.Insert(1, cardBox); // After the fold button, before the name.
            Button remove = TeUi.MakeSmallRemoveButton("Remove this material from the list. The file is not touched.", () => RemoveMaterialFromList(entry));
            VisualElement ping = entry.Material != null
                ? TeUi.MakePingButton(() => entry.Material, "Show this material in the Project window.")
                : null;
            if (ping != null) { ping.style.marginLeft = 4; middle.Add(ping); }
            header.Add(ToggleTweakUi.MakeRowEnd(ToggleTweakUi.MakeDotSlot(ToggleTweakUi.MakeStatusDot(dotColor, dotTip)), count, remove));
            card.Add(header);

            SetCardBox(entry);
            if (hasError)
            {
                var error = new HelpBox(entry.Error, HelpBoxMessageType.Error);
                error.style.marginTop = 2;
                card.Add(error);
                return card;
            }

            string targetText = string.IsNullOrEmpty(_destFolder)
                ? entry.TargetFolder
                : _destFolder + "/" + (entry.Material != null ? TextureScanner.SanitizeFolderName(entry.Material.name) : "") + "  (output folder)";
            card.Add(ToggleTweakUi.MakeLabel("Target: " + targetText, TeStyle.Grey, null, true, null, null, 10f, null, null, 2f));
            if (entry.UnusedSlots > 0)
            {
                Label unusedNote = ToggleTweakUi.MakeLabel(CountText.Of(entry.UnusedSlots, "unused slot") + ": clean them in Cleaner first, or the copy keeps them.", ToggleTweakStyle.WarningText, null, true, null, null, 10f, null, null, 2f);
                unusedNote.name = "te-card-unused-note";
                unusedNote.tooltip = "Slots the shader does not use still point at the creator's files. Clean them in the Cleaner tab first, or the copy is not self-contained.";
                card.Add(unusedNote);
            }
            if (!entry.Foldout) return card;

            if (entry.Textures.Count == 0)
                card.Add(ToggleTweakUi.MakeLabel("No texture assets found.", TeStyle.Grey, null, false, null, null, 10f, null, null, 2f));

            foreach (List<TextureEntry> group in TextureScanner.GroupByName(entry.Textures))
                card.Add(MakeTextureRow(group, true, shared));

            // Ignored textures (Poiyomi folder): separate, read-only section.
            if (entry.Ignored.Count > 0)
            {
                var ignoredHead = new VisualElement();
                ToggleTweakUi.Row(ignoredHead);
                ignoredHead.style.marginTop = 4;
                Button ignoredFold = TeUi.MakeFoldButton(!entry.IgnoredFoldout, () => { entry.IgnoredFoldout = !entry.IgnoredFoldout; RebuildCard(entry); });
                ignoredHead.Add(ignoredFold);
                var ignoredLabel = ToggleTweakUi.MakeLabel("Ignored (" + string.Join(", ", TextureScanner.IgnoredFolders) + "): " + entry.Ignored.Count,
                    ToggleTweakStyle.LightGrey, null, true, 1f, 0f, null, 4f);
                ignoredLabel.tooltip = "Textures in these folders are never copied or moved.";
                ignoredHead.Add(ignoredLabel);
                card.Add(ignoredHead);

                if (entry.IgnoredFoldout)
                {
                    var box = new VisualElement();
                    ToggleTweakStyle.StyleBox(box);
                    foreach (List<TextureEntry> ignoredGroup in TextureScanner.GroupByName(entry.Ignored))
                        box.Add(MakeTextureRow(ignoredGroup, false, shared));
                    card.Add(box);
                }
            }

            if (entry.SkippedCount > 0)
            {
                card.Add(ToggleTweakUi.MakeLabel(CountText.Of(entry.SkippedCount, "slot") + " skipped (built-in, package, or embedded textures).",
                    TeStyle.Grey, null, true, null, null, 10f, null, null, 2f));
            }

            return card;
        }

        // The note above the cards: how many cards are locked (their dot is orange); hidden when none is.
        private void UpdateExtractLockedBox()
        {
            if (_extractLockedBox == null) return;
            int locked = 0;
            foreach (MaterialEntry entry in _materials)
                if (string.IsNullOrEmpty(entry.Error) && ShaderLock.IsLocked(entry.Material)) locked++;
            _extractLockedBox.text = ExtractLockedText(locked);
            _extractLockedBox.style.display = locked > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        internal static string ExtractLockedText(int locked)
        {
            if (locked <= 0) return "";
            return locked == 1
                ? "1 locked material (orange dot): some slots may be missing. Unlock it in Poiyomi, then press Rescan."
                : locked + " locked materials (orange dot): some slots may be missing. Unlock them in Poiyomi, then press Rescan.";
        }

        // The group box of a card over its texture slots (not rows: a row in [-] makes the card [-]). Greyed with no slots or an error.
        private void SetCardBox(MaterialEntry entry)
        {
            if (!_cardBoxes.TryGetValue(entry, out Toggle box)) return;
            int on = 0;
            foreach (TextureEntry t in entry.Textures) if (t.Selected) on++;
            bool hasError = !string.IsNullOrEmpty(entry.Error);
            ToggleTweakUi.SetGroupBox(box, on, hasError ? 0 : entry.Textures.Count);
        }

        // The Select all box over every slot of every material that has no error.
        private void SetSelectAllBox()
        {
            if (_extractSelectAll == null) return;
            int on = 0, total = 0;
            foreach (MaterialEntry entry in _materials)
            {
                if (!string.IsNullOrEmpty(entry.Error)) continue;
                total += entry.Textures.Count;
                foreach (TextureEntry t in entry.Textures) if (t.Selected) on++;
            }
            ToggleTweakUi.SetGroupBox(_extractSelectAll, on, total);
        }

        // One row = one texture name. Collects the slots and files behind it.
        private VisualElement MakeTextureRow(List<TextureEntry> group, bool selectable, HashSet<string> shared)
        {
            TextureEntry first = group[0];
            var properties = new List<string>();
            var paths = new List<string>();
            int selectedCount = 0;
            bool isShared = false;
            foreach (TextureEntry t in group)
            {
                properties.Add(t.PropertyName);
                string p = AssetDatabase.GetAssetPath(t.Texture);
                if (!paths.Contains(p)) paths.Add(p);
                if (shared.Contains(p)) isShared = true;
                if (t.Selected) selectedCount++;
            }
            string propertyText = string.Join(", ", properties);
            string pathText = string.Join("  |  ", paths);

            // Pick list (STYLE.md): the check box (hidden but kept for ignored textures, so the previews line up), the preview, the text.
            ToggleTweakUi.PickRow pick = TeUi.MakePickRowWithPreview(_previewSize);
            VisualElement row = pick.Root;
            row.name = "te-texture-row";
            row.style.marginTop = 3;

            if (selectable)
            {
                // One checkbox for the whole group. A dash means only some slots are selected.
                Toggle toggle = pick.Box;
                toggle.tooltip = "Include this texture in Copy / Move.";
                toggle.showMixedValue = selectedCount > 0 && selectedCount < group.Count;
                toggle.SetValueWithoutNotify(selectedCount == group.Count);
                toggle.RegisterValueChangedCallback(evt =>
                {
                    foreach (TextureEntry t in group) t.Selected = evt.newValue;
                    toggle.showMixedValue = false;
                    UpdateSelectionUi();
                });
            }
            else
            {
                pick.Box.style.visibility = Visibility.Hidden; // No checkbox for ignored textures. Keeps the icons aligned.
            }

            Image preview = pick.Preview;
            preview.tooltip = first.Texture != null ? first.Texture.name : "";
            LoadPreview(preview, first.Texture);

            VisualElement text = pick.Text;
            string heading = group.Count > 1 ? propertyText + "  (" + group.Count + " slots)" : propertyText;
            text.Add(ToggleTweakUi.MakeLabel(heading, null, FontStyle.Bold, true, 1f, 0f));
            text.Add(ToggleTweakUi.MakeLabel("Name: " + (first.Texture != null ? first.Texture.name : "(missing texture)"), ToggleTweakStyle.LightGrey, null, false, 1f, 0f, 10f));
            Label path = ToggleTweakUi.MakeLabel("Path: " + pathText, TeStyle.Grey, null, false, 1f, 0f, 10f);
            path.tooltip = pathText;
            ToggleTweakUi.Ellipsis(path, true);
            text.Add(path);

            // Pick list (STYLE.md): box, dot, then the preview and the name. Every row keeps the dot slot, so the previews line up.
            VisualElement dotSlot = new VisualElement { name = "te-texture-dot" };
            dotSlot.style.width = ToggleTweakUi.DotSlotWidth;
            dotSlot.style.flexShrink = 0;
            dotSlot.style.marginRight = ToggleTweakUi.PickBoxGap;
            if (isShared)
                dotSlot.Add(ToggleTweakUi.MakeDotSlot(ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Yellow,
                    "Shared: used by two or more materials in the list.")));
            row.Insert(row.IndexOf(preview), dotSlot);
            row.Add(TeUi.MakePingButton(() => first.Texture, "Show this texture in the Project window."));
            return row;
        }

        // Unity builds previews in the background: show the small icon now, swap in the preview when it is ready.
        private static void LoadPreview(Image image, Texture texture)
        {
            if (texture == null) return;
            Texture preview = AssetPreview.GetAssetPreview(texture);
            if (preview != null)
            {
                image.image = preview;
                return;
            }
            image.image = AssetPreview.GetMiniThumbnail(texture);

            int tries = 0;
            bool done = false;
            image.schedule.Execute(() =>
            {
                if (texture == null) { done = true; return; }
                Texture ready = AssetPreview.GetAssetPreview(texture);
                if (ready != null) { image.image = ready; done = true; }
                else if (++tries >= 40 || (!AssetPreview.IsLoadingAssetPreview(texture.GetInstanceID()) && tries > 1)) done = true;
            }).Every(200).Until(() => done);
        }

        private void UpdateSelectionUi()
        {
            foreach (MaterialEntry entry in _materials) SetCardBox(entry); // A row click lands here: card boxes and Select all follow, no card rebuild.
            SetSelectAllBox();
            int selected = GetTotalSelectedCount();
            UpdateBar();
            // With an output folder the materials move too, so a list without selected textures is still enough.
            bool toFolder = !string.IsNullOrEmpty(_destFolder);
            if (_applyButton != null)
            {
                bool needsTextures = !toFolder || _parts == TransferParts.TexturesOnly;
                _applyButton.SetEnabled(needsTextures ? selected > 0 : _materials.Count > 0);
            }
        }

        private void SetMessage(string text, Color color)
        {
            _message = text;
            _messageColor = color;
            UpdateBar();
        }
    }
}
#endif

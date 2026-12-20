#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The Mask tab, Levels part (UI Toolkit): black / mid / white point, output range and invert on the ticked channels of a texture,
    // a before / after preview and Bake / Replace this file at the bottom of the card (Replace this file only for a baked file). Logic: Mask/MaskLevels.cs.
    public partial class TextureExtractorWindow
    {
        private Texture2D _levelsSource;
        private readonly MaskLevelsSettings _levels = new MaskLevelsSettings();
        private bool _levelsShowAdjusted = true;
        private MaskPixels _levelsSmall;                                   // the base texture, small, for the preview
        private readonly Image[] _levelsImages = new Image[4];
        private readonly Texture2D[] _levelsTextures = new Texture2D[4];
        private Button _levelsBakeButton, _levelsBakeAgainButton;
        private Label _levelsNote;

        private void ClearLevelsTextures()
        {
            for (int i = 0; i < 4; i++)
            {
                if (_levelsTextures[i] != null) UnityEngine.Object.DestroyImmediate(_levelsTextures[i]);
                _levelsTextures[i] = null;
            }
        }

        private VisualElement MakeMaskLevelsSection()
        {
            ClearLevelsTextures();
            VisualElement section = TeUi.MakeSection("Adjust Texture", "Change the black point, midpoint, white point and output range of a mask. Bake saves a new file.");
            section.name = "te-mask-levels";

            var sourceField = new ObjectField("Mask") { name = "te-mask-levels-source", objectType = typeof(Texture2D), allowSceneObjects = false, value = _levelsSource };
            sourceField.tooltip = "The mask to adjust (a Bake file is adjusted from its original).";
            sourceField.RegisterValueChangedCallback(evt =>
            {
                _levelsSource = evt.newValue as Texture2D;
                MaskRecipe recipe = MaskLevels.ReadRecipe(_levelsSource);
                if (recipe != null) _levels.CopyFrom(recipe.Levels);
                _message = "";
                RebuildAfterPick();
            });
            section.Add(sourceField);

            // One column per channel: its icon and tick on top, its preview (original or adjusted) below, sharing the card width.
            _levelsSmall = _levelsSource != null ? MaskChannels.Read(MaskLevels.BaseOf(_levelsSource), MaskRgbaThumb * 2) : null;
            var previewRow = MakeMaskChannelRow("te-mask-levels-preview");
            previewRow.style.marginTop = 4;
            previewRow.style.marginBottom = 4;
            for (int i = 0; i < 4; i++)
            {
                int k = i;
                var header = new VisualElement();
                ToggleTweakUi.Row(header);
                header.Add(TeUi.MakeChannelIcon(k));
                var toggle = new Toggle { name = "te-mask-levels-ch-" + MaskChannelNames[k], value = _levels.Hits(k) };
                CompactMaskToggle(toggle);
                toggle.style.marginLeft = 4;
                toggle.tooltip = "The levels change channel " + MaskChannelNames[k] + ".";
                toggle.RegisterValueChangedCallback(evt =>
                {
                    if (k == 0) _levels.R = evt.newValue; else if (k == 1) _levels.G = evt.newValue; else if (k == 2) _levels.B = evt.newValue; else _levels.A = evt.newValue;
                    RefreshLevels();
                });
                header.Add(toggle);
                VisualElement column = MakeMaskFlexColumn(header, 1f);
                _levelsImages[k] = MakeMaskRgbaThumb("te-mask-levels-thumb-" + MaskChannelNames[k], "Channel " + MaskChannelNames[k] + ", original or adjusted.");
                column.Add(_levelsImages[k]);
                previewRow.Add(column);
            }
            section.Add(previewRow);
            VisualElement importWarning = MakeMaskImportWarning();
            UpdateMaskImportWarning(importWarning, new System.Collections.Generic.List<Texture2D> { _levelsSource != null ? MaskLevels.BaseOf(_levelsSource) : null });
            section.Add(importWarning);

            section.Add(MakeLevelsSlider("black", "Black point", "Input values at or below this become black.", _levels.Black, v => _levels.Black = v));
            section.Add(MakeLevelsSlider("mid", "Midpoint", "The input value that becomes 50% grey. 0.5 changes nothing.", _levels.Mid, v => _levels.Mid = v));
            section.Add(MakeLevelsSlider("white", "White point", "Input values at or above this become white.", _levels.White, v => _levels.White = v));
            section.Add(MakeLevelsSlider("outmin", "Output min", "The darkest value in the result.", _levels.OutMin, v => _levels.OutMin = v));
            section.Add(MakeLevelsSlider("outmax", "Output max", "The brightest value in the result.", _levels.OutMax, v => _levels.OutMax = v));

            var optionRow = new VisualElement { name = "te-mask-levels-options" };
            ToggleTweakUi.Row(optionRow);
            optionRow.style.marginTop = 2;
            var invert = new Toggle("Invert") { name = "te-mask-levels-invert", value = _levels.Invert };
            CompactMaskToggle(invert);
            invert.tooltip = "Make white black and black white after the levels.";
            invert.style.marginRight = 8;
            invert.RegisterValueChangedCallback(evt => { _levels.Invert = evt.newValue; RefreshLevels(); });
            optionRow.Add(invert);
            var adjusted = new Toggle("Show adjusted") { name = "te-mask-levels-show", value = _levelsShowAdjusted };
            CompactMaskToggle(adjusted);
            adjusted.tooltip = "On: the preview shows the result. Off: the preview shows the original.";
            adjusted.style.marginRight = 8;
            adjusted.RegisterValueChangedCallback(evt => { _levelsShowAdjusted = evt.newValue; RefreshLevels(); });
            optionRow.Add(adjusted);
            optionRow.Add(TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Reset", "Put the values back to no change (the checked channels stay).", () =>
            {
                _levels.ResetValues();
                BuildShell();
            }, 4f), "rotate-ccw", "Reset"));
            section.Add(optionRow);

            _levelsNote = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 4f);
            _levelsNote.name = "te-mask-levels-note";
            section.Add(_levelsNote);
            RefreshLevels();
            AddCardFold(section, "te-mask-levels-fold", _maskLevelsFolded, () => { _maskLevelsFolded = !_maskLevelsFolded; BuildShell(); });
            return section;
        }

        private VisualElement MakeLevelsSlider(string id, string label, string tooltip, float value, Action<float> set)
        {
            var row = new VisualElement { name = "te-mask-levels-row-" + id };
            ToggleTweakUi.Row(row);
            row.style.marginTop = 2;
            Label text = ToggleTweakUi.MakeLabel(label, null, null, false, 0f, MaskLabelWidth, null, 3f);
            text.style.width = MaskLabelWidth;
            text.tooltip = tooltip;
            row.Add(text);
            var slider = new Slider(0f, 1f) { name = "te-mask-levels-" + id, value = value, showInputField = true };
            slider.tooltip = tooltip;
            ToggleTweakUi.Flex(slider, 1, 1);
            slider.RegisterValueChangedCallback(evt => { set(evt.newValue); RefreshLevels(); });
            row.Add(slider);
            return row;
        }

        // The preview thumbnails and the buttons follow the values; no rebuild, so a slider can be dragged.
        private void RefreshLevels()
        {
            ClearLevelsTextures();
            MaskPixels shown = _levelsSmall;
            if (shown != null && _levelsShowAdjusted) shown = MaskLevels.Apply(shown, _levels);
            for (int i = 0; i < 4; i++)
            {
                if (_levelsImages[i] == null) continue;
                if (shown == null) { _levelsImages[i].image = null; continue; }
                MaskPixels gray = MaskChannels.Split(shown, (MaskChannel)i, false);
                var tex = new Texture2D(gray.Width, gray.Height, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
                tex.SetPixels32(gray.Data);
                tex.Apply();
                _levelsTextures[i] = tex;
                _levelsImages[i].image = tex;
            }
            if (_levelsNote != null)
            {
                MaskRecipe recipe = MaskLevels.ReadRecipe(_levelsSource);
                bool gone = recipe != null && MaskLevels.LoadOriginal(recipe) == null;
                _levelsNote.text = _levelsSource == null ? "" : recipe == null ? "" :
                    gone ? "This file was baked, but its original is gone. Bake still works from this file; Replace this file does not." : "This file was baked: the values were loaded and the preview starts from its original.";
            }
            UpdateLevelsButtons();
        }

        private bool LevelsAnyChannel() { return _levels.R || _levels.G || _levels.B || _levels.A; }

        private void UpdateLevelsButtons()
        {
            if (_levelsBakeButton != null)
            {
                bool can = _levelsSource != null && LevelsAnyChannel();
                _levelsBakeButton.SetEnabled(can);
                _levelsBakeButton.tooltip = _levelsSource == null ? "Pick a mask to adjust first." : !LevelsAnyChannel() ? "Check at least one channel." : "Save the adjusted mask as a new file.";
            }
            if (_levelsBakeAgainButton != null)
            {
                MaskRecipe recipe = MaskLevels.ReadRecipe(_levelsSource);
                bool originalGone = recipe != null && MaskLevels.LoadOriginal(recipe) == null;
                bool can = recipe != null && !originalGone && LevelsAnyChannel();
                // Only a file made by Bake can be replaced: a plain texture does not show the button at all.
                _levelsBakeAgainButton.style.display = recipe != null ? DisplayStyle.Flex : DisplayStyle.None;
                _levelsBakeAgainButton.SetEnabled(can);
                _levelsBakeAgainButton.tooltip = recipe == null ? "Pick a file made by Bake first."
                    : originalGone ? "The original file of this bake is gone, so this file can not be replaced. Use Bake instead."
                    : !LevelsAnyChannel() ? "Check at least one channel."
                    : "Replace this file: bake it again from its original, with the values above. Asks before it replaces the file.";
            }
        }

        private void AddMaskLevelsCardButtons(VisualElement into)
        {
            _levelsBakeAgainButton = ToggleTweakUi.MakeSmallButton("Replace this file", "Bake this file again from its original and replace it.", MaskLevelsBakeAgainClicked, 4f);
            _levelsBakeAgainButton.name = "te-mask-levels-bakeagain-button";
            ToggleTweakStyle.StyleColorBold(_levelsBakeAgainButton, ToggleTweakStyle.Red, Color.white);
            _levelsBakeButton = ToggleTweakUi.MakeSmallButton("Bake", "Save the adjusted mask as a new file.", MaskLevelsBakeClicked, 4f);
            _levelsBakeButton.name = "te-mask-levels-bake-button";
            ToggleTweakUi.StyleApplyButton(_levelsBakeButton);
            into.Add(_levelsBakeAgainButton);
            into.Add(_levelsBakeButton);
        }

        private void MaskLevelsBakeClicked()
        {
            if (_levelsSource == null) return;
            string problem;
            string folder = MaskChannels.ResolveFolder(_maskFolder, _levelsSource, out problem);
            if (folder == null) { SetMessage(problem, ToggleTweakStyle.WarningText); return; }
            Texture2D baseTex = MaskLevels.BaseOf(_levelsSource);
            int fw, fh;
            string warn = MaskChannels.ImportSmallerThanFile(baseTex, out fw, out fh)
                ? " The import is " + baseTex.width + "x" + baseTex.height + ", the file " + fw + "x" + fh + " (Max Size)." : "";
            string path = MaskLevels.Bake(_levelsSource, _levels, folder, baseTex.name + "_levels");
            FinishMaskSave("Mask levels", new System.Collections.Generic.List<string> { path }, folder, warn);
        }

        private void MaskLevelsBakeAgainClicked()
        {
            if (_levelsSource == null) return;
            string message;
            bool done = MaskLevels.BakeAgain(_levelsSource, _levels,
                path => EditorUtility.DisplayDialog(Title, "Replace " + path + " with the new result? This cannot be undone.", "Replace", "Cancel"), out message);
            ActionLog.Add("Mask levels", message, done ? ActionLevel.Ok : ActionLevel.Warning);
            if (done) _levelsSmall = MaskChannels.Read(MaskLevels.BaseOf(_levelsSource), MaskRgbaThumb * 2);
            SetMessage(message + (done ? " See the Log tab." : ""), done ? ToggleTweakStyle.OkText : ToggleTweakStyle.WarningText);
            if (done) RefreshLevels();
        }
    }
}
#endif

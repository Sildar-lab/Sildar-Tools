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
    // The Mask tab (UI Toolkit): Split one picture into grayscale channel files, and Pack channels of up to four textures into one
    // RGBA picture through a routing table. Every card has its buttons at its own bottom (no tab bottom bar). Logic: Mask/MaskChannels.cs. The Add section is not
    // shown here (the tab works on textures, not on the material list).
    public partial class TextureExtractorWindow
    {
        // A labelled checkbox with its text right next to it, on its left (a Toggle with a label spreads them to the two ends
        // of the row). Used by the Mask tab and the Copy / Move option.
        private static void CompactMaskToggle(Toggle toggle)
        {
            toggle.style.flexGrow = 0;
            if (toggle.labelElement != null)
            {
                toggle.labelElement.style.minWidth = 0;
                toggle.labelElement.style.width = StyleKeyword.Auto;
                toggle.labelElement.style.flexGrow = 0;
                toggle.labelElement.style.marginRight = 4;
            }
            VisualElement input = toggle.Q(className: "unity-toggle__input");
            if (input != null) input.style.flexGrow = 0;
        }

        private const int MaskTab = 3; // see TabNames (Shell)
        private static readonly string[] MaskChannelNames = { "R", "G", "B", "A" };
        private static readonly string[] MaskFromNames = { "R", "G", "B", "A", "Max", "None" };

        private Texture2D _maskSource;
        private readonly bool[] _maskSplitOn = { true, true, true, true };
        private bool _maskSplitInvert;
        private string _maskFolder = ""; // "" = next to the texture
        private string _maskPackName = "mask_packed";
        private readonly MaskRoute[] _maskRoutes =
        {
            new MaskRoute { From = MaskChannel.R }, new MaskRoute { From = MaskChannel.G },
            new MaskRoute { From = MaskChannel.B }, new MaskRoute { From = MaskChannel.A }
        };
        private readonly List<Texture2D> _maskThumbs = new List<Texture2D>();

        internal void ClearMaskThumbs()
        {
            foreach (Texture2D t in _maskThumbs)
                if (t != null) UnityEngine.Object.DestroyImmediate(t);
            _maskThumbs.Clear();
            ClearLevelsTextures();
        }

        // One label width for every labeled row of the Mask tab, so the fields of all cards start on one line.
        private const float MaskLabelWidth = 116f;

        // Sets the label of every labeled field in the tab (not the compact checkboxes) to MaskLabelWidth.
        private static void AlignMaskLabels(VisualElement tab)
        {
            tab.Query<Label>(className: "unity-base-field__label").ForEach(label =>
            {
                if (label.parent is Toggle || label.parent.ClassListContains("te-short-label")) return; // a short label stays short (the UV dropdown in the Materials row)
                label.style.minWidth = MaskLabelWidth;
                label.style.width = MaskLabelWidth;
            });
        }

        // Puts the pixels (as they are, colors and alpha) into a thumb in place, so a field change needs no rebuild; null = empty box.
        private void SetMaskThumb(Image image, MaskPixels pixels)
        {
            var old = image.image as Texture2D;
            // Clear first, destroy after: a destroyed texture equals null in Unity, so "image = null" after the destroy looks like
            // no change to the Image, it does not repaint and keeps drawing the dead texture (white).
            image.image = null;
            if (old != null && _maskThumbs.Remove(old)) UnityEngine.Object.DestroyImmediate(old);
            if (pixels == null) return;
            var tex = new Texture2D(pixels.Width, pixels.Height, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
            tex.SetPixels32(pixels.Data);
            tex.Apply();
            _maskThumbs.Add(tex);
            image.image = tex;
        }

        // The "->" between the input and output columns of the RGBA Maker.
        private static VisualElement MakeMaskArrow()
        {
            Label arrow = ToggleTweakUi.MakeLabel("→", null, FontStyle.Bold, false, 0f, null);
            arrow.style.alignSelf = Align.FlexEnd;
            arrow.style.marginBottom = MaskRgbaThumb / 2 - 12; // level with the middle of the thumbs (the row lines up the bottoms)
            arrow.style.fontSize = 18;
            arrow.style.marginRight = 6;
            arrow.style.flexShrink = 0;
            return arrow;
        }

        // Rebuilds the tab after a field change. Unity's object picker keeps sending its picks to the field that opened it, so a rebuild
        // while it is open (the field is replaced) cuts the picker off and the next picks change nothing: wait until it closes.
        private bool _maskRebuildWaiting;
        private void RebuildAfterPick()
        {
            if (_maskRebuildWaiting) return;
            _maskRebuildWaiting = true;
            rootVisualElement.schedule.Execute(WaitForPickerThenRebuild);
        }

        private void WaitForPickerThenRebuild()
        {
            if (ObjectPickerOpen()) { rootVisualElement.schedule.Execute(WaitForPickerThenRebuild).StartingIn(150); return; }
            _maskRebuildWaiting = false;
            BuildShell();
        }

        private static System.Reflection.MethodInfo _pickerOpenCheck;
        // True while Unity's object picker window (internal UnityEditor.ObjectSelector) is open.
        internal static bool ObjectPickerOpen()
        {
            if (_pickerOpenCheck == null)
            {
                Type selector = typeof(EditorWindow).Assembly.GetType("UnityEditor.ObjectSelector");
                if (selector == null) return false;
                _pickerOpenCheck = typeof(EditorWindow).GetMethod("HasOpenInstances").MakeGenericMethod(selector);
            }
            return (bool)_pickerOpenCheck.Invoke(null, null);
        }

        private VisualElement MakeMaskTab(VisualElement top)
        {
            ClearMaskThumbs();
            var tab = new VisualElement { name = "te-mask" };
            tab.style.flexGrow = 1;
            tab.style.flexShrink = 1;
            var scroll = new ScrollView { name = "te-mask-scroll" };
            scroll.style.flexGrow = 1;
            tab.Add(scroll);
            // A rebuild (a fold arrow, a changed field) must not jump to the top: put the scroll position back once the content has its size.
            RestoreScroll(scroll, new Vector2(0f, _maskScrollY));
            scroll.verticalScroller.valueChanged += value => _maskScrollY = value;

            // ----- Output folder -----
            // One compact row at the top (it serves the RGBA Maker, Levels and From mesh), not a card of its own.
            VisualElement folderRow = MakeOutputFolderRow("te-mask-folder", _maskFolder, "next to the texture", MaskLabelWidth,
                "Where the new files go.", PickMaskFolder,
                () => { _maskFolder = ""; SavePrefs(); BuildShell(); SetMessage("Output folder: next to the texture.", ToggleTweakStyle.LightGrey); },
                out _);
            folderRow.style.marginBottom = 4;
            scroll.Add(folderRow);

            VisualElement rgbaCard = MakeMaskRgbaSection(), levelsCard = MakeMaskLevelsSection(),
                meshCard = MakeMaskMeshSection();
            scroll.Add(meshCard);   // top to bottom: Mask from Mesh, Adjust Texture (Levels), RGBA Maker
            scroll.Add(levelsCard);
            scroll.Add(rgbaCard);

            // ----- Card buttons: the Mask tab is several tools, so each card has its own buttons (no tab bottom bar) -----
            // (RGBA Maker puts its Pack / Split button in its own last row, next to the mode's options.)
            if (_barSlot != null) _barSlot.Clear();
            AddMaskMeshCardButtons(AddCardActions(meshCard));
            AddMaskLevelsCardButtons(AddCardActions(levelsCard));
            AlignMaskLabels(tab);
            UpdateMaskButtons();
            UpdateLevelsButtons();
            UpdateBar();
            return tab;
        }

        private Button _maskSplitButton, _maskPackButton;
        private bool _maskPackFolded = true; // starts folded; the Pack card is folded to its title bar
        private bool _maskLevelsFolded = true; // starts folded; the Levels card is folded to its title bar
        private float _maskScrollY;         // where the Mask tab was scrolled to: kept through a rebuild (fold arrows, source changes)

        // The buttons of one card: a right-aligned row at the bottom of the card, inside its body (it folds with the card).
        private static VisualElement AddCardActions(VisualElement section)
        {
            VisualElement row = TeUi.MakeBottomBar();
            row.name = section.name + "-actions";
            VisualElement body = section.Q(section.name + "-body");
            if (body == null) Debug.LogError(LogPrefix + "Card " + section.name + " has no fold body: its buttons will not fold with it.");
            (body ?? section).Add(row);
            return row;
        }

        // Puts a fold arrow into the title bar of a card and everything below the bar into a body that is hidden when folded.
        private static void AddCardFold(VisualElement section, string foldName, bool folded, Action toggle)
        {
            VisualElement bar = section[0];
            ToggleTweakUi.Row(bar);
            Button fold = TeUi.MakeFoldButton(folded, toggle);
            fold.name = foldName;
            bar.Insert(0, fold);
            bar[1].style.flexGrow = 1;
            var body = new VisualElement { name = section.name + "-body" };
            while (section.childCount > 1) body.Add(section[1]);
            if (folded) body.style.display = DisplayStyle.None;
            section.Add(body);
        }

        private bool MaskCanPack()
        {
            foreach (MaskRoute r in _maskRoutes)
                if (r.Texture != null && r.From != MaskChannel.None) return true;
            return false;
        }

        private void UpdateMaskButtons()
        {
            if (_maskSplitButton != null)
            {
                bool any = _maskSplitOn[0] || _maskSplitOn[1] || _maskSplitOn[2] || _maskSplitOn[3];
                _maskSplitButton.SetEnabled(_maskSource != null && any);
                _maskSplitButton.tooltip = _maskSource == null ? "Pick a texture to split first." : !any ? "Check at least one channel." : "Save the checked channels of the texture as grayscale files.";
            }
            if (_maskPackButton != null)
            {
                bool can = MaskCanPack() && !string.IsNullOrWhiteSpace(_maskPackName);
                _maskPackButton.SetEnabled(can);
                _maskPackButton.tooltip = !MaskCanPack() ? "Pick a texture and a channel for at least one output channel." : string.IsNullOrWhiteSpace(_maskPackName) ? "Type a file name." : "Save the routing table as one RGBA texture.";
            }
        }

        // One Output folder row for the Extract and the Mask tab: label, the path (read-only text, so a folder made in Explorer
        // and not imported yet still shows), "..." (pick) and "Clear". name = the text field's name, the row is name + "-row".
        // labelWidth 0 = the label's own width.
        private static VisualElement MakeOutputFolderRow(string name, string value, string whenEmpty, float labelWidth,
            string about, Action pick, Action clear, out TextField field)
        {
            var row = new VisualElement { name = name + "-row" };
            ToggleTweakUi.Row(row);
            Label label = ToggleTweakUi.MakeLabel("Output folder", null, null, false, 0f, labelWidth, null, 3f);
            label.tooltip = about + " Empty: " + whenEmpty + ".";
            if (labelWidth > 0f) label.style.width = labelWidth;
            row.Add(label);
            field = new TextField { name = name, value = value ?? "", isReadOnly = true };
            field.tooltip = "The output folder. Empty: " + whenEmpty + ".";
            ToggleTweakUi.Flex(field, 1, 1);
            row.Add(field);
            row.Add(ToggleTweakUi.MakeSmallButton("...", "Pick a folder inside Assets.", pick, 4f));
            row.Add(TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Clear", "No output folder: " + whenEmpty + ".", clear, 4f), "eraser", "Clear"));
            return row;
        }

        private void PickMaskFolder()
        {
            string start = string.IsNullOrEmpty(_maskFolder) ? "Assets" : _maskFolder;
            string picked = EditorUtility.OpenFolderPanel("Output folder", start, "");
            if (string.IsNullOrEmpty(picked)) return;
            string project = System.IO.Path.GetFullPath(Application.dataPath + "/..").Replace('\\', '/');
            string folder = MaskFolderInAssets(project, picked);
            if (folder == null)
            {
                SetMessage("Pick a folder inside the Assets folder of this project.", ToggleTweakStyle.WarningText);
                return;
            }
            _maskFolder = folder;
            SavePrefs();
            BuildShell();
            SetMessage("Output folder: " + folder + ".", ToggleTweakStyle.OkText); // also replaces an old warning about the folder
        }

        // "Assets" or "Assets/..." for a picked folder inside the project's Assets folder (any case on Windows), else null.
        // A neighbour such as <project>/AssetsBackup is not inside Assets.
        internal static string MaskFolderInAssets(string project, string picked)
        {
            if (string.IsNullOrEmpty(project) || string.IsNullOrEmpty(picked)) return null;
            string assets = project.Replace('\\', '/').TrimEnd('/') + "/Assets";
            picked = picked.Replace('\\', '/').TrimEnd('/');
            if (picked.Equals(assets, StringComparison.OrdinalIgnoreCase)) return "Assets";
            if (!picked.StartsWith(assets + "/", StringComparison.OrdinalIgnoreCase)) return null;
            return "Assets" + picked.Substring(assets.Length);
        }

        private void MaskSplitClicked()
        {
            if (_maskSource == null) return;
            string problem;
            string folder = MaskChannels.ResolveFolder(_maskFolder, _maskSource, out problem);
            if (folder == null) { SetMessage(problem, ToggleTweakStyle.WarningText); return; }
            int fw, fh;
            string warn = MaskChannels.ImportSmallerThanFile(_maskSource, out fw, out fh)
                ? " The import is " + _maskSource.width + "x" + _maskSource.height + ", the file " + fw + "x" + fh + " (Max Size). Raise Max Size to " + Mathf.Max(fw, fh) + " for full-size channels." : "";
            MaskPixels pixels = MaskChannels.Read(_maskSource);
            var saved = new List<string>();
            for (int k = 0; k < 4; k++)
            {
                if (!_maskSplitOn[k]) continue;
                MaskPixels gray = MaskChannels.Split(pixels, (MaskChannel)k, _maskSplitInvert);
                saved.Add(MaskChannels.Save(gray, folder, _maskSource.name + "_" + MaskChannelNames[k], false));
            }
            FinishMaskSave("Mask split", saved, folder, warn);
        }

        private void MaskPackClicked()
        {
            string problem;
            MaskPixels packed = MaskChannels.Pack(_maskRoutes, 0, out problem);
            if (packed == null) { SetMessage(problem, ToggleTweakStyle.WarningText); return; }
            Texture2D near = null;
            foreach (MaskRoute r in _maskRoutes) if (r.Texture != null && near == null) near = r.Texture;
            string folder = MaskChannels.ResolveFolder(_maskFolder, near, out problem);
            if (folder == null) { SetMessage(problem, ToggleTweakStyle.WarningText); return; }
            string warn = "";
            foreach (MaskRoute r in _maskRoutes)
            {
                int fw, fh;
                if (r.Texture != null && MaskChannels.ImportSmallerThanFile(r.Texture, out fw, out fh)) { warn = " " + r.Texture.name + " is imported smaller than its file (Max Size). Raise Max Size to " + Mathf.Max(fw, fh) + " for full-size channels."; break; }
            }
            string path = MaskChannels.Save(packed, folder, _maskPackName.Trim(), true);
            FinishMaskSave("Mask pack", new List<string> { path }, folder, warn);
        }

        private void FinishMaskSave(string action, List<string> saved, string folder, string warn)
        {
            string text = saved.Count + (saved.Count == 1 ? " file saved in " : " files saved in ") + folder + "." + warn;
            ActionLog.Add(action, text + " " + string.Join(", ", saved.ConvertAll(System.IO.Path.GetFileName)), warn.Length > 0 ? ActionLevel.Warning : ActionLevel.Ok);
            if (saved.Count > 0)
            {
                EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(saved[0]));
            }
            SetMessage(text + " See the Log tab.", warn.Length > 0 ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText);
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The Mask tab, RGBA Maker card (UI Toolkit): one card, two modes picked at its top. Pack: "R, G, B, A -> RGBA" (one column per
    // output channel with its preview, then the packed result). Split: "RGBA -> R, G, B, A" (the texture and its preview, then one
    // column per channel). Columns share the card width. A field change updates the previews in place (no rebuild), so Unity's object
    // picker keeps working for the next pick. The mode's options and its button share the last row. Logic: Mask/MaskChannels.cs.
    public partial class TextureExtractorWindow
    {
        private const int MaskRgbaThumb = 96;
        private int _maskRgbaMode; // 0 Pack, 1 Split (kept in the session)

        private VisualElement MakeMaskRgbaSection()
        {
            VisualElement card = TeUi.MakeSection("RGBA Maker", "Pack: build one RGBA texture from channels of up to four textures. Split: save the channels of one texture as grayscale files.");
            card.name = "te-mask-rgba";
            card.Add(MakeMaskRgbaModeRow());
            _maskPackButton = null;
            _maskSplitButton = null;
            if (_maskRgbaMode == 0) AddMaskPackContent(card); else AddMaskSplitContent(card);
            AddCardFold(card, "te-mask-rgba-fold", _maskPackFolded, () => { _maskPackFolded = !_maskPackFolded; BuildShell(); });
            return card;
        }

        // Pack | Split: two buttons that work as one switch (the picked one is filled and bold).
        private VisualElement MakeMaskRgbaModeRow()
        {
            var row = new VisualElement { name = "te-mask-rgba-mode" };
            ToggleTweakUi.Row(row);
            row.style.marginBottom = 4;
            string[] names = { "Pack", "Split" };
            string[] tips = { "R, G, B, A -> RGBA: build one texture from channels of up to four textures.", "RGBA -> R, G, B, A: save the channels of one texture as grayscale files." };
            for (int i = 0; i < 2; i++)
            {
                int mode = i;
                Button button = ToggleTweakUi.MakeSmallButton(names[i], tips[i], () => { if (_maskRgbaMode == mode) return; _maskRgbaMode = mode; _message = ""; BuildShell(); }, i == 0 ? 0f : -1f);
                button.name = "te-mask-rgba-mode-" + names[i].ToLowerInvariant();
                ToggleTweakUi.Size(button, 64, StyleKeyword.Auto);
                if (i == 0) { button.style.borderTopRightRadius = 0; button.style.borderBottomRightRadius = 0; button.style.marginRight = 0; }
                else { button.style.borderTopLeftRadius = 0; button.style.borderBottomLeftRadius = 0; button.style.marginLeft = 0; }
                if (_maskRgbaMode == mode)
                {
                    button.style.backgroundColor = ToggleTweakStyle.ChipBg;
                    button.style.unityFontStyleAndWeight = FontStyle.Bold;
                }
                row.Add(button);
            }
            row.Add(ToggleTweakUi.MakeLabel(tips[_maskRgbaMode], ToggleTweakStyle.LightGrey, null, true, 1f, null, null, 8f));
            return row;
        }

        private void AddMaskPackContent(VisualElement card)
        {
            var row = MakeMaskChannelRow("te-mask-pack-row");
            var thumbs = new Image[4];
            Image output = null;
            VisualElement importWarning = MakeMaskImportWarning();
            Action refresh = () =>
            {
                string problem;
                var used = new List<Texture2D>();
                foreach (MaskRoute r in _maskRoutes) if (r.Texture != null && r.From != MaskChannel.None) used.Add(r.Texture);
                UpdateMaskImportWarning(importWarning, used);
                for (int i = 0; i < 4; i++) SetMaskThumb(thumbs[i], MaskRoutePreview(_maskRoutes[i]));
                SetMaskThumb(output, MaskCanPack() ? MaskChannels.Pack(_maskRoutes, MaskRgbaThumb * 2, out problem) : null);
                UpdateMaskButtons();
            };
            for (int i = 0; i < 4; i++)
            {
                int k = i;
                MaskRoute route = _maskRoutes[k];
                VisualElement column = MakeMaskFlexColumn(TeUi.MakeChannelIcon(k), 1f);
                column.name = "te-mask-route-" + MaskChannelNames[k];
                var field = new ObjectField { name = "te-mask-route-tex-" + MaskChannelNames[k], objectType = typeof(Texture2D), allowSceneObjects = false, value = route.Texture };
                field.tooltip = "The texture that feeds output channel " + MaskChannelNames[k] + ".";
                field.style.marginLeft = 0; field.style.marginRight = 0;
                field.style.alignSelf = Align.Stretch;
                // A narrow column ends the name with "..." instead of a hard cut ("None (Texture 2", P9).
                field.RegisterCallback<AttachToPanelEvent>(_ =>
                {
                    Label shown = field.Q<Label>(className: "unity-object-field-display__label");
                    if (shown == null) return;
                    shown.style.textOverflow = TextOverflow.Ellipsis;
                    shown.style.overflow = Overflow.Hidden;
                    shown.style.whiteSpace = WhiteSpace.NoWrap;
                });
                field.RegisterValueChangedCallback(evt => { route.Texture = evt.newValue as Texture2D; _message = ""; UpdateBar(); refresh(); });
                column.Add(field);
                var options = new VisualElement();
                ToggleTweakUi.Row(options);
                options.style.alignSelf = Align.Stretch;
                options.style.marginTop = 2;
                var from = new DropdownField(new List<string>(MaskFromNames), (int)route.From) { name = "te-mask-route-from-" + MaskChannelNames[k] };
                from.tooltip = "The channel taken from the texture (Max = largest of R, G, B).";
                ToggleTweakUi.Flex(from, 1, 1);
                from.style.minWidth = 44;
                from.style.marginLeft = 0;
                from.RegisterValueChangedCallback(evt => { route.From = (MaskChannel)from.index; refresh(); });
                options.Add(from);
                var invert = new Toggle("Invert") { name = "te-mask-route-invert-" + MaskChannelNames[k], value = route.Invert };
                CompactMaskToggle(invert);
                invert.tooltip = "Make white black and black white in this channel.";
                invert.style.marginLeft = 4;
                invert.RegisterValueChangedCallback(evt => { route.Invert = evt.newValue; refresh(); });
                options.Add(invert);
                column.Add(options);
                thumbs[k] = MakeMaskRgbaThumb("te-mask-route-thumb-" + MaskChannelNames[k], "What goes into output channel " + MaskChannelNames[k] + ".");
                column.Add(thumbs[k]);
                row.Add(column);
            }
            row.Add(MakeMaskArrow());
            VisualElement result = MakeMaskFlexColumn(TeUi.MakeRgbaIcon(), 0f);
            result.style.width = MaskRgbaThumb;
            output = MakeMaskRgbaThumb("te-mask-pack-thumb", "The packed texture (alpha shows as see-through).");
            result.Add(output);
            row.Add(result);
            card.Add(row);
            card.Add(importWarning);
            refresh();

            // Last row: the file name on the left, Pack on the right.
            VisualElement actions = MakeMaskRgbaActions();
            actions.Add(ToggleTweakUi.MakeLabel("File name", null, null, false, 0f, null, null, null, 6f));
            var nameField = new TextField { name = "te-mask-pack-name", value = _maskPackName };
            nameField.tooltip = "The name of the packed file (without .png).";
            ToggleTweakUi.Flex(nameField, 1, 1);
            nameField.style.marginLeft = 0;
            nameField.RegisterValueChangedCallback(evt => { _maskPackName = evt.newValue; UpdateMaskButtons(); });
            actions.Add(nameField);
            _maskPackButton = ToggleTweakUi.MakeSmallButton("Pack", "Save the routing table as one RGBA texture.", MaskPackClicked, 4f);
            _maskPackButton.name = "te-mask-pack-button";
            ToggleTweakUi.StyleApplyButton(_maskPackButton);
            actions.Add(_maskPackButton);
            card.Add(actions);
        }

        private void AddMaskSplitContent(VisualElement card)
        {
            var row = MakeMaskChannelRow("te-mask-split-row");
            var thumbs = new Image[4];
            Image source = null;
            VisualElement importWarning = MakeMaskImportWarning();
            Action refresh = () =>
            {
                UpdateMaskImportWarning(importWarning, new List<Texture2D> { _maskSource });
                MaskPixels small = _maskSource != null ? MaskChannels.Read(_maskSource, MaskRgbaThumb * 2) : null;
                SetMaskThumb(source, small);
                for (int i = 0; i < 4; i++) SetMaskThumb(thumbs[i], small != null ? MaskChannels.Split(small, (MaskChannel)i, false) : null);
                UpdateMaskButtons();
            };

            VisualElement sourceColumn = MakeMaskFlexColumn(TeUi.MakeRgbaIcon(), 1.5f);
            var sourceField = new ObjectField { name = "te-mask-source", objectType = typeof(Texture2D), allowSceneObjects = false, value = _maskSource };
            sourceField.tooltip = "The texture to split, for example an RGBA mask.";
            sourceField.style.marginLeft = 0; sourceField.style.marginRight = 0;
            sourceField.style.alignSelf = Align.Stretch;
            sourceField.RegisterValueChangedCallback(evt => { _maskSource = evt.newValue as Texture2D; _message = ""; UpdateBar(); refresh(); });
            sourceColumn.Add(sourceField);
            source = MakeMaskRgbaThumb("te-mask-split-thumb", "The texture (alpha shows as see-through).");
            sourceColumn.Add(source);
            row.Add(sourceColumn);
            row.Add(MakeMaskArrow());
            for (int i = 0; i < 4; i++)
            {
                int k = i;
                var header = new VisualElement();
                ToggleTweakUi.Row(header);
                header.Add(TeUi.MakeChannelIcon(k));
                var toggle = new Toggle { name = "te-mask-split-" + MaskChannelNames[k], value = _maskSplitOn[k] };
                CompactMaskToggle(toggle);
                toggle.style.marginLeft = 4;
                toggle.tooltip = "Save channel " + MaskChannelNames[k] + " as a grayscale file.";
                toggle.RegisterValueChangedCallback(evt => { _maskSplitOn[k] = evt.newValue; UpdateMaskButtons(); });
                header.Add(toggle);
                VisualElement column = MakeMaskFlexColumn(header, 1f);
                thumbs[k] = MakeMaskRgbaThumb("te-mask-split-thumb-" + MaskChannelNames[k], "Channel " + MaskChannelNames[k] + " of the texture.");
                column.Add(thumbs[k]);
                row.Add(column);
            }
            card.Add(row);
            card.Add(importWarning);
            refresh();

            // Last row: Invert on the left, Split on the right.
            VisualElement actions = MakeMaskRgbaActions();
            var invert = new Toggle("Invert") { name = "te-mask-split-invert", value = _maskSplitInvert };
            CompactMaskToggle(invert);
            invert.tooltip = "Make white black and black white in the saved files.";
            invert.RegisterValueChangedCallback(evt => _maskSplitInvert = evt.newValue);
            actions.Add(invert);
            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            actions.Add(spacer);
            _maskSplitButton = ToggleTweakUi.MakeSmallButton("Split", "Save the checked channels of the texture as grayscale files.", MaskSplitClicked, 4f);
            _maskSplitButton.name = "te-mask-split-button";
            ToggleTweakUi.StyleApplyButton(_maskSplitButton);
            actions.Add(_maskSplitButton);
            card.Add(actions);
        }

        // A column that shares the row width (grow = its share; 0 = keeps its own width), with a header (icon) on top.
        private static VisualElement MakeMaskFlexColumn(VisualElement header, float grow)
        {
            var column = new VisualElement();
            column.style.flexGrow = grow;
            column.style.flexShrink = grow > 0 ? 1 : 0;
            column.style.flexBasis = grow > 0 ? 0 : StyleKeyword.Auto;
            column.style.minWidth = grow > 0 ? MaskRgbaThumb : 0;
            column.style.marginRight = 8;
            column.style.alignItems = Align.Center; // header and preview in the middle of the column; fields are set to stretch
            header.style.marginBottom = 3;
            column.Add(header);
            return column;
        }

        private Image MakeMaskRgbaThumb(string name, string tooltip)
        {
            var image = new Image { name = name, scaleMode = ScaleMode.ScaleToFit, tooltip = tooltip };
            ToggleTweakUi.Size(image, MaskRgbaThumb, MaskRgbaThumb);
            image.style.flexShrink = 0;
            image.style.marginTop = 4;
            image.style.backgroundColor = ToggleTweakStyle.Shade;
            return image;
        }

        // A warning under the previews when a source is imported compressed or as a normal map (Split / Pack read the imported
        // texture, so its values are not the file's), with a switch that reads the PNG / JPG file instead. Hidden when nothing is wrong.
        private VisualElement MakeMaskImportWarning()
        {
            var box = new VisualElement { name = "te-mask-import-warning" };
            ToggleTweakUi.Row(box);
            box.style.marginTop = 4;
            box.style.display = DisplayStyle.None;
            return box;
        }

        private void UpdateMaskImportWarning(VisualElement box, List<Texture2D> sources)
        {
            box.Clear();
            string text = null;
            bool canRead = false;
            foreach (Texture2D t in sources)
            {
                if (t == null) continue;
                string w = MaskChannels.ImportChangesValues(t);
                if (w == null) continue;
                text = text == null ? w : text + " " + w;
                canRead |= MaskChannels.CanReadFile(t);
            }
            box.style.display = text == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (text == null) return;
            Label label = ToggleTweakUi.MakeLabel(text, ToggleTweakStyle.WarningText, null, true, 1f, null, null, 0f);
            label.name = "te-mask-import-warning-text";
            box.Add(label);
            var read = new Toggle("Read uncompressed") { name = "te-mask-read-file", value = MaskChannels.ReadFromFile && canRead };
            CompactMaskToggle(read);
            read.SetEnabled(canRead);
            read.tooltip = canRead
                ? "Read the PNG / JPG file itself instead of the imported texture. The import settings are not changed."
                : "Only PNG and JPG files can be read directly.";
            read.RegisterValueChangedCallback(evt =>
            {
                MaskChannels.ReadFromFile = evt.newValue;
                _message = "";
                BuildShell();
            });
            box.Add(read);
        }

        // The last row of the card: options on the left, the mode's button on the right.
        private static VisualElement MakeMaskRgbaActions()
        {
            var actions = new VisualElement { name = "te-mask-rgba-actions" };
            ToggleTweakUi.Row(actions);
            actions.style.marginTop = 6;
            return actions;
        }

        // The row of columns: bottoms lined up, so every thumb sits on one line; wraps in a narrow window.
        private static VisualElement MakeMaskChannelRow(string name)
        {
            var row = new VisualElement { name = name };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.FlexEnd;
            row.style.flexWrap = Wrap.Wrap;
            return row;
        }

        // What one Pack route puts into its output channel (grayscale), or null when the route is empty.
        private static MaskPixels MaskRoutePreview(MaskRoute route)
        {
            if (route.Texture == null || route.From == MaskChannel.None) return null;
            MaskPixels pixels = MaskChannels.Read(route.Texture, MaskRgbaThumb * 2);
            return pixels != null ? MaskChannels.Split(pixels, route.From, route.Invert) : null;
        }
    }
}
#endif

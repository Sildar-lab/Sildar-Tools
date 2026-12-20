using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;
using static Sildar.ToggleTweak.Editor.ToggleTweakUi;

namespace Sildar.TextureExtractor
{
    // What Texture Extractor adds to the shared window helpers (Core ToggleTweakUi / ToolWindowChrome): the pieces only this
    // tool has (sections, thumbnail pick row, channel icons, fold all, the bottom and action bars) and Margin with optional
    // sides, and thin wrappers that give Core's helpers TE's element names ("te") or TE's grey. Everything else is the Core one: TE call sites use ToggleTweakUi / ToolWindowChrome directly.
    internal static class TeUi
    {
        // A channel icon: a small rounded square in the channel's color with its letter (0 R, 1 G, 2 B, 3 A).
        internal static VisualElement MakeChannelIcon(int channel, float size = 16f)
        {
            var icon = new Label("RGBA".Substring(channel, 1)) { tooltip = "Channel " + "RGBA".Substring(channel, 1), pickingMode = PickingMode.Ignore };
            Size(icon, size, size);
            icon.style.flexShrink = 0;
            icon.style.backgroundColor = TeStyle.Channel[channel];
            icon.style.color = Color.white;
            icon.style.unityFontStyleAndWeight = FontStyle.Bold;
            icon.style.fontSize = Mathf.Round(size * 0.65f);
            icon.style.unityTextAlign = TextAnchor.MiddleCenter;
            icon.style.paddingLeft = 0; icon.style.paddingRight = 0; icon.style.paddingTop = 0; icon.style.paddingBottom = 0;
            icon.style.marginLeft = 0; icon.style.marginRight = 0; icon.style.marginTop = 0; icon.style.marginBottom = 0;
            icon.style.borderTopLeftRadius = 3; icon.style.borderTopRightRadius = 3;
            icon.style.borderBottomLeftRadius = 3; icon.style.borderBottomRightRadius = 3;
            return icon;
        }

        // The four channel icons in a row: the "RGBA" (whole picture) icon.
        internal static VisualElement MakeRgbaIcon(float size = 14f)
        {
            var row = new VisualElement { tooltip = "RGBA (all four channels)" };
            Row(row);
            row.style.flexShrink = 0;
            for (int c = 0; c < 4; c++)
            {
                VisualElement icon = MakeChannelIcon(c, size);
                if (c > 0) icon.style.marginLeft = 1;
                row.Add(icon);
            }
            return row;
        }

        // Sets only the margins that are given (the others keep their value).
        internal static void Margin(VisualElement e, float? top = null, float? right = null, float? bottom = null, float? left = null)
        {
            if (top.HasValue) e.style.marginTop = top.Value;
            if (right.HasValue) e.style.marginRight = right.Value;
            if (bottom.HasValue) e.style.marginBottom = bottom.Value;
            if (left.HasValue) e.style.marginLeft = left.Value;
        }

        // Empty state (Core's, with TE's grey).
        internal static Label MakeEmptyState(string text) => ToggleTweakUi.MakeEmptyState(text, TeStyle.Grey);

        // One section of a tab: a section bar with the title, then the content in a box. Returns the box; the title label
        // comes out for a title that changes. (Port of ToggleTweakUi.MakeSettingsSection.)
        internal static VisualElement MakeSection(string title, string tooltip, out Label titleLabel)
        {
            var box = new VisualElement();
            ToggleTweakStyle.StyleBox(box);
            StyleCardBoxSpacing(box);
            box.style.flexShrink = 0;

            var bar = new VisualElement();
            StyleSectionBar(bar, ToggleTweakStyle.Blue);
            bar.style.marginBottom = 3;
            titleLabel = new Label(title);
            titleLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            if (!string.IsNullOrEmpty(tooltip))
                bar.tooltip = tooltip;
            bar.Add(titleLabel);
            box.Add(bar);
            return box;
        }

        internal static VisualElement MakeSection(string title, string tooltip)
        {
            Label unused;
            return MakeSection(title, tooltip, out unused);
        }

        // A small bold title with a thin line above it, for a block inside a card (e.g. Mesh / Edges / Preview of the From mesh card).
        // Not a card bar: no color line, so the card stays the unit and the blocks only group its rows.
        internal static Label MakeSubTitle(string text, string tooltip = null)
        {
            Label title = MakeLabel(text, ToggleTweakStyle.LightGrey, FontStyle.Bold, false, null, null, null, null, null, 8f);
            title.style.paddingTop = 3;
            title.style.paddingBottom = 1;
            title.style.borderTopWidth = 1;
            title.style.borderTopColor = ToggleTweakStyle.BoxBorder;
            title.style.marginBottom = 2;
            if (!string.IsNullOrEmpty(tooltip))
                title.tooltip = tooltip;
            return title;
        }

        // A row that wraps (its items move under each other when the window is narrow), added to parent.
        internal static VisualElement MakeWrapRow(VisualElement parent, float marginTop = 3f)
        {
            var row = new VisualElement();
            Row(row);
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = marginTop;
            parent.Add(row);
            return row;
        }

        // A label followed by its control: one block that grows and wraps as a whole. labelWidth keeps the controls of
        // several blocks starting at the same place.
        internal static VisualElement MakeLabeledBlock(string label, VisualElement control, float minWidth, float labelWidth)
        {
            var block = new VisualElement();
            Row(block);
            block.style.flexGrow = 1;
            block.style.minWidth = minWidth;
            block.style.marginRight = 6;
            block.Add(MakeLabel(label, null, null, false, 0f, labelWidth, null, null, 4f));
            Flex(control, 1, 1);
            block.Add(control);
            return block;
        }

        // The small grey "x" button that removes one row or card (Core's, with TE's element names).
        internal static Button MakeSmallRemoveButton(string tooltip, Action onClick, float marginLeft = 4f, float marginRight = 5f)
            => ToggleTweakUi.MakeSmallRemoveButton(tooltip, onClick, marginLeft, marginRight, NamePrefix);

        // TE's snapshot baseline names its button icons "te-button-icon(-image)": Core builds them with this prefix.
        private const string NamePrefix = "te";
        internal const string ButtonIconImageName = "te-button-icon-image";

        // A built-in Unity icon on a button (Core's, with TE's element names).
        internal static void SetButtonIcon(Button button, string iconName, string prefix = null, float size = 14f, string suffix = null)
            => ToggleTweakUi.SetButtonIcon(button, iconName, prefix, size, suffix, NamePrefix);

        // A red trash icon button for a Remove action (Core's, with TE's element names).
        internal static Button MakeRedTrashButton(string word, string tooltip, Action onClick, float marginLeft = 4f)
            => ToggleTweakUi.MakeRedTrashButton(word, tooltip, onClick, marginLeft, NamePrefix);

        // A word button with a Lucide icon in front of the word (Core's, with TE's element names).
        internal static Button WithLucide(Button button, string lucideName, string word, string unityFallback = null)
            => ToggleTweakUi.WithLucide(button, lucideName, word, unityFallback, NamePrefix);

        // A Lucide icon on a button (Core's, with TE's element names); an unknown name falls back to unityFallback or keeps the text.
        internal static void SetLucideButtonIcon(Button button, string lucideName, string unityFallback = null, string prefix = null, float size = 14f, string suffix = null)
            => ToggleTweakUi.SetLucideButtonIcon(button, lucideName, unityFallback, prefix, size, suffix, NamePrefix);

        // The "show in the Hierarchy" ping button (Core's, with TE's element names).
        internal static Button MakePingButton(Func<UnityEngine.Object> getTarget, string tooltip = null) => ToggleTweakUi.MakePingButton(getTarget, tooltip, NamePrefix);

        // The icon of a fold button (Core's, with TE's element names).
        internal static void SetFoldState(Button button, bool folded) => ToggleTweakUi.SetFoldState(button, folded, NamePrefix);

        // The Collapse all / Expand all pair: two flat arrow icons (up = collapse, down = expand), the same look as Toggle Tweak's
        // and Component Tweak's pair. No tooltip (STYLE.md: what they do is obvious). Added at the end of the row; the button
        // names are namePrefix + "-collapse" / "-expand".
        internal static void MakeFoldAllButtons(VisualElement row, Action onCollapse, Action onExpand, string namePrefix)
        {
            row.Add(MakeFoldAllButton("d_scrollup", "Collapse all", onCollapse, namePrefix + "-collapse", 8f));
            row.Add(MakeFoldAllButton("d_scrolldown", "Expand all", onExpand, namePrefix + "-expand", 0f));
        }

        private static Button MakeFoldAllButton(string iconName, string fallbackText, Action onClick, string buttonName, float marginLeft)
        {
            var button = new Button(onClick) { name = buttonName, text = fallbackText };
            button.style.flexShrink = 0;
            button.style.width = 18; // flat arrows: no square, so the pair sits close together
            button.style.minWidth = 18;
            button.style.marginLeft = marginLeft;
            button.style.marginRight = 0;
            button.style.paddingLeft = 0;
            button.style.paddingRight = 0;
            SetButtonIcon(button, iconName, null, FoldIconSize); // keeps the text when the icon is missing
            button.style.backgroundColor = Color.clear;
            button.style.borderTopWidth = 0;
            button.style.borderBottomWidth = 0;
            button.style.borderLeftWidth = 0;
            button.style.borderRightWidth = 0;
            TintFoldIcon(button, false);
            button.RegisterCallback<MouseEnterEvent>(_ => TintFoldIcon(button, true));
            button.RegisterCallback<MouseLeaveEvent>(_ => TintFoldIcon(button, false));
            return button;
        }

        // Small arrow button: ">" = collapsed, "v" = open (Core's, with TE's element names).
        internal static Button MakeFoldButton(bool collapsed, Action onClick) => ToggleTweakUi.MakeFoldButton(collapsed, onClick, NamePrefix);

        // The gap between a row's thumbnail and its text.
        internal const float PickPreviewGap = 6f;

        // A pick row with a thumbnail slot: box, preview (size x size), then a text column (row.Text, several lines) in place
        // of the one-line Name (null). Level 0, no fold column. TE only: the TT copy of the pick row has no preview slot on purpose.
        internal static PickRow MakePickRowWithPreview(float previewSize)
        {
            PickRow row = MakePickRow(0, false);
            int at = row.Root.IndexOf(row.Name);
            row.Root.Remove(row.Name);
            row.Name = null;

            row.Preview = new Image { scaleMode = ScaleMode.ScaleToFit };
            Size(row.Preview, previewSize, previewSize);
            row.Preview.style.flexShrink = 0;
            row.Preview.style.marginLeft = 0;
            row.Preview.style.marginRight = PickPreviewGap;
            row.Root.Insert(at, row.Preview);

            row.Text = new VisualElement();
            Flex(row.Text, 1, 1);
            row.Text.style.minWidth = 0;
            row.Root.Insert(at + 1, row.Text);
            return row;
        }

        // The title band (Core's, with TE's grey for "by Sildar").
        internal static VisualElement MakeHeader(string toolName, string version) => ToolWindowChrome.MakeHeader(toolName, version, TeStyle.Grey);

        // The help box at the bottom of a window with a close button (Core's, with TE's element names).
        internal static HelpBox MakeClosableHelpBox(string text, string closeTooltip, string closeIcon, Action onClose)
            => ToolWindowChrome.MakeClosableHelpBox(text, closeTooltip, closeIcon, onClose, NamePrefix);

        // The bar under a tab's list: pinned at the bottom of the tab, the tab's main button(s) on the right.
        internal static VisualElement MakeBottomBar()
        {
            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            bar.style.flexShrink = 0;
            bar.style.flexWrap = Wrap.Wrap;
            bar.style.justifyContent = Justify.FlexEnd;
            bar.style.marginTop = 4;
            return bar;
        }

        // The action bar under the tab bar: "state" (what is picked, the state) on the left, the message after it. The main
        // action is not here but in the bottom bar of the tab (MakeBottomBar). TE's own shell: TT's takes an avatar.
        // Same look as the bar of Toggle Tweak / Component Tweak (ToolWindowChrome.MakeActionBar).
        internal static VisualElement MakeActionBar(out Label state)
        {
            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            bar.style.flexShrink = 0;
            bar.style.backgroundColor = ToggleTweakStyle.Shade;
            ToggleTweakUi.Pad(bar, 2, 4, 2, 6);
            bar.style.marginBottom = 2;
            bar.style.minHeight = 22;

            var label = new Label();
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            // The state never shrinks: the message next to it (Shell) gives way and ends in "..." instead.
            label.style.flexShrink = 0;
            ToggleTweakUi.Ellipsis(label, true);
            bar.Add(label);
            state = label;

            return bar;
        }

        // One tab (Core's, with TE's grey for a disabled tab).
        internal static VisualElement MakeTab(string text, string iconName, bool active, string tooltip, Action onClick, bool enabled = true)
            => ToolWindowChrome.MakeTab(text, iconName, active, tooltip, onClick, enabled, TeStyle.Grey);
    }
}

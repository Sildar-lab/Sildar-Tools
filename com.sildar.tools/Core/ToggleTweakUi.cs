using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Stateless UI builders of the Menu-tab cards (buttons, labels, card and row pieces, size helpers).
    // They use no window state, so other windows (Multi-Radial) can use the same look. ToggleTweakWindow keeps
    // one-line forwarders with the old names.
    internal static partial class ToggleTweakUi
    {
        private static System.Reflection.PropertyInfo pickerVisibleProperty;

        // True while Unity's object picker window is open. A window must not rebuild the field the picker belongs to
        // until it closes, or the pick is lost (TT and CT Settings, dcain 2026-11-10).
        internal static bool IsObjectPickerOpen()
        {
            if (pickerVisibleProperty == null)
                pickerVisibleProperty = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.ObjectSelector")
                    ?.GetProperty("isVisible", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (pickerVisibleProperty != null)
                return (bool)pickerVisibleProperty.GetValue(null, null);
            return UnityEditor.EditorGUIUtility.GetObjectPickerControlID() != 0;
        }

        // Title of every Toggle Tweak dialog (STYLE.md "Texts": title = tool name). The body's first sentence says
        // what the dialog is about. DialogTitleTests keeps every DisplayDialog call on this constant.
        internal const string DialogTitle = "Toggle Tweak";

        internal const float DeleteWidth = 26f;
        internal const float FoldWidth = 18f;
        internal const float BadgeWidth = 20f;
        internal const float ActionIndent = 6f;
        // Left indent of the list rows (target / action rows) in a toggle, radial, Choice card and preset box.
        internal const float CardRowIndent = ActionIndent + 4f;
        internal const float MiddleMinWidth = 130f;
        // The fixed slot of the status dot in a card header. Same width in every header, so the dot, icon and "-" stay at the same x from the right.
        internal const float DotSlotWidth = 22f;
        internal static Color CardHeaderBg => ToggleTweakStyle.CardHeaderBg;

        // The name of a built-in Editor icon for the open theme: the "d_" (dark skin) version in the dark theme, the
        // plain one in the light theme. Names without "d_" stay as they are.
        internal static string Icon(string name)
        {
            if (string.IsNullOrEmpty(name) || EditorGUIUtility.isProSkin || !name.StartsWith("d_"))
                return name;
            return name.Substring(2);
        }

        // Short inline style setters. Each one sets exactly the properties it names, nothing else.
        internal static void Pad(VisualElement e, StyleLength all)
        {
            Pad(e, all, all, all, all);
        }

        // CSS order: top, right, bottom, left.
        internal static void Pad(VisualElement e, StyleLength top, StyleLength right, StyleLength bottom, StyleLength left)
        {
            e.style.paddingTop = top;
            e.style.paddingRight = right;
            e.style.paddingBottom = bottom;
            e.style.paddingLeft = left;
        }

        internal static void Margin(VisualElement e, StyleLength all)
        {
            Margin(e, all, all, all, all);
        }

        // CSS order: top, right, bottom, left.
        internal static void Margin(VisualElement e, StyleLength top, StyleLength right, StyleLength bottom, StyleLength left)
        {
            e.style.marginTop = top;
            e.style.marginRight = right;
            e.style.marginBottom = bottom;
            e.style.marginLeft = left;
        }

        // A note with a colored background and line: blue = information, orange = warning.
        internal static VisualElement MakeNoteBox(string text, bool warning)
        {
            Color color = warning ? ToggleTweakStyle.Orange : ToggleTweakStyle.Blue;
            var box = new VisualElement();
            box.style.backgroundColor = new Color(color.r, color.g, color.b, 0.14f);
            box.style.borderLeftWidth = 3;
            box.style.borderLeftColor = color;
            Pad(box, 4, 6, 4, 8);
            box.style.marginTop = 3;
            box.style.marginBottom = 3;
            box.Add(MakeLabel(text, null, null, true));
            return box;
        }

        // A row with its items centered vertically.
        internal static void Row(VisualElement e)
        {
            e.style.flexDirection = FlexDirection.Row;
            e.style.alignItems = Align.Center;
        }

        internal static void Flex(VisualElement e, StyleFloat grow, StyleFloat shrink)
        {
            e.style.flexGrow = grow;
            e.style.flexShrink = shrink;
        }

        // Cuts a long text with "...". noWrap also keeps it on one line.
        internal static void Ellipsis(VisualElement e, bool noWrap = false)
        {
            e.style.overflow = Overflow.Hidden;
            e.style.textOverflow = TextOverflow.Ellipsis;
            if (noWrap)
                e.style.whiteSpace = WhiteSpace.NoWrap;
        }

        internal static void Size(VisualElement e, StyleLength width, StyleLength height)
        {
            e.style.width = width;
            e.style.height = height;
        }

        // One small button. marginLeft < 0 keeps the default margin. compactHeight >= 0 switches on the compact look
        // (font 10, padding 0/5, fixed height, marginTop/Bottom = compactMarginY, marginRight 0).
        internal static Button MakeSmallButton(string text, string tooltip, Action onClick, float marginLeft = -1f,
            float compactHeight = -1f, float compactMarginY = 0f, bool lockMinHeight = false)
        {
            var button = new Button(onClick) { text = text };
            if (!string.IsNullOrEmpty(tooltip))
                button.tooltip = tooltip;
            button.style.flexShrink = 0;
            if (compactHeight >= 0f)
            {
                button.style.fontSize = 10;
                button.style.height = compactHeight;
                if (lockMinHeight)
                    button.style.minHeight = compactHeight;
                Pad(button, 0, 5, 0, 5);
                button.style.marginTop = compactMarginY;
                button.style.marginBottom = compactMarginY;
                button.style.marginRight = 0;
            }
            if (marginLeft >= 0f)
                button.style.marginLeft = marginLeft;
            return button;
        }

        // View switch [A | B | ...]: a row of small buttons, the active one blue (SwitchOn) with bold white text (like CT's Shapes
        // Blendshapes / Transform switch). A click calls onPick with the button's index; with allowNone a click on the
        // blue button calls onPick(-1), so the switch can be all off. active = -1: no button blue. The buttons are the
        // row's children, in the order of names (callers set names, SetEnabled or other tooltips on them).
        internal static VisualElement MakeViewSwitch(string[] names, string[] tooltips, int active, Action<int> onPick,
            bool allowNone = false)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexShrink = 0;
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                bool on = index == active;
                string tip = tooltips != null && i < tooltips.Length ? tooltips[i] : null;
                Button button = MakeSmallButton(names[i], tip, () => onPick(on && allowNone ? -1 : index), i == 0 ? 0f : 2f);
                if (on)
                    ToggleTweakStyle.StyleColorBold(button, ToggleTweakStyle.SwitchOn, Color.white);
                row.Add(button);
            }
            return row;
        }

        // Empty state (STYLE.md): what to do next in a few words, one grey wrapped line, not a help box. Same look as
        // CT's and TE's MakeEmptyState. grey: null = Core's Grey (TE passes its own).
        internal static Label MakeEmptyState(string text, Color? grey = null)
        {
            return MakeLabel(text, grey ?? ToggleTweakStyle.Grey, null, true, null, null, null, 4f, null, 4f);
        }

        // A small fixed-width icon button for Collapse All / Expand All. Falls back to a text button when the built-in icon
        // is missing. No tooltip (STYLE.md: what it does is obvious). Shared by Toggle Tweak and Component Tweak.
        internal static Button MakeFoldIconButton(string iconName, string fallbackText, Action onClick, float marginLeft = -1f)
        {
            GUIContent icon = EditorGUIUtility.IconContent(Icon(iconName));
            if (icon == null || icon.image == null)
                return MakeSmallButton(fallbackText, string.Empty, onClick, marginLeft);
            Button button = MakeSmallButton(string.Empty, string.Empty, onClick, marginLeft);
            button.style.width = 18; // flat arrows: no square, so the pair sits close together
            button.style.marginRight = 0;
            if (marginLeft < 0f)
                button.style.marginLeft = 0;
            button.style.paddingLeft = 0;
            button.style.paddingRight = 0;
            var image = new Image { image = icon.image, scaleMode = ScaleMode.ScaleToFit };
            image.pickingMode = PickingMode.Ignore;
            Size(image, 16, 16);
            image.style.alignSelf = Align.Center;
            button.Add(image);
            FlatArrowLook(button);
            TintFoldIcon(button, false);
            return button;
        }

        // Apply buttons (Apply all, Apply menu, Component Tweak's Apply): muted green, bold white text and a soft green
        // outline, so they stand out a little, not much.
        internal static void StyleApplyButton(Button button)
        {
            button.style.backgroundColor = ToggleTweakStyle.ApplyButton;
            button.style.color = Color.white;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
            button.style.borderTopWidth = 1;
            button.style.borderBottomWidth = 1;
            button.style.borderLeftWidth = 1;
            button.style.borderRightWidth = 1;
            button.style.borderTopColor = ToggleTweakStyle.ApplyBorder;
            button.style.borderBottomColor = ToggleTweakStyle.ApplyBorder;
            button.style.borderLeftColor = ToggleTweakStyle.ApplyBorder;
            button.style.borderRightColor = ToggleTweakStyle.ApplyBorder;
        }

        // The small "..." button that opens a picker at its own place (material property, blend shape). onClick gets the
        // button, so the picker can drop down from its worldBound. Icon: Unity's dropdown arrow ("..." when it is missing).
        internal static Button MakePickButton(string tooltip, Action<Button> onClick, float width)
        {
            Button button = null;
            button = new Button(() => onClick(button)) { text = "..." };
            if (!string.IsNullOrEmpty(tooltip))
                button.tooltip = tooltip;
            SizeFixed(button, width);
            button.style.paddingLeft = 0;
            button.style.paddingRight = 0;
            SetButtonIcon(button, "d_icon dropdown", null, 12f);
            return button;
        }

        // One label builder. Every option is optional; null keeps the default.
        internal static Label MakeLabel(string text, Color? color = null, FontStyle? fontStyle = null, bool wrap = false,
            float? flexShrink = null, float? minWidth = null, float? fontSize = null, float? marginLeft = null,
            float? marginRight = null, float? marginTop = null, bool tooltipIsText = false)
        {
            var label = new Label(text);
            if (tooltipIsText)
                label.tooltip = text;
            if (color.HasValue)
                label.style.color = color.Value;
            if (fontStyle.HasValue)
                label.style.unityFontStyleAndWeight = fontStyle.Value;
            if (wrap)
                label.style.whiteSpace = WhiteSpace.Normal;
            if (flexShrink.HasValue)
                label.style.flexShrink = flexShrink.Value;
            if (minWidth.HasValue)
                label.style.minWidth = minWidth.Value;
            if (fontSize.HasValue)
                label.style.fontSize = fontSize.Value;
            if (marginLeft.HasValue)
                label.style.marginLeft = marginLeft.Value;
            if (marginRight.HasValue)
                label.style.marginRight = marginRight.Value;
            if (marginTop.HasValue)
                label.style.marginTop = marginTop.Value;
            return label;
        }

        // Same purple as the F badge of a Float card in the Menu tab (Window/ToggleTweakWindowBadges.cs).
        internal static readonly Color FloatBadgeColor = new Color(0.62f, 0.38f, 0.82f);

        // A small colored letter badge (the look of the kind badge of a toggle card, without the drag grip).
        internal static Label MakeBadge(string text, string tooltip, Color color, float marginLeft = 0f)
        {
            var badge = new Label(text);
            badge.tooltip = tooltip;
            Size(badge, BadgeWidth, 16f);
            badge.style.minWidth = BadgeWidth;
            badge.style.flexShrink = 0;
            badge.style.marginLeft = marginLeft;
            badge.style.marginRight = 3;
            badge.style.unityTextAlign = TextAnchor.MiddleCenter;
            badge.style.unityFontStyleAndWeight = FontStyle.Bold;
            badge.style.color = Color.white;
            badge.style.backgroundColor = color;
            ToggleTweakStyle.Round(badge, 3);
            return badge;
        }

        // A dark bar with a colored line on the left (the look of a menu bar of the Menu tab).
        internal static void StyleSectionBar(VisualElement bar, Color lineColor)
        {
            bar.style.backgroundColor = ToggleTweakStyle.MenuBarBg;
            bar.style.borderLeftWidth = 4;
            bar.style.borderLeftColor = lineColor;
            Pad(bar, 4, 4, 4, 3);
            ToggleTweakStyle.Round(bar, 3);
            StyleChecksOnBar(bar);
        }

        // Check boxes on a dark bar get a brighter border (ToggleTweakStyle.BarCheckBorder), so an unticked box is seen.
        // Runs when the bar joins a window: the boxes added after this call are styled too.
        internal static void StyleChecksOnBar(VisualElement bar)
        {
            bar.RegisterCallback<AttachToPanelEvent>(evt => bar.Query<Toggle>().ForEach(StyleCheckOnBar));
        }

        internal static void StyleCheckOnBar(Toggle toggle)
        {
            VisualElement mark = toggle.Q(className: Toggle.checkmarkUssClassName);
            if (mark == null)
                return;
            Color c = ToggleTweakStyle.BarCheckBorder;
            mark.style.borderTopColor = c;
            mark.style.borderBottomColor = c;
            mark.style.borderLeftColor = c;
            mark.style.borderRightColor = c;
        }

        internal static Label MakeSmallLabel(string text, float marginLeft)
        {
            return MakeLabel(text, null, null, false, 0f, null, null, marginLeft, 4f);
        }

        // The header line of a card. It wraps: the right part moves to a second line in a narrow window.
        internal static VisualElement MakeCardHeader(Color background)
        {
            var row = new VisualElement();
            Row(row);
            row.style.flexWrap = Wrap.Wrap;
            row.style.backgroundColor = background;
            row.style.paddingTop = 1;
            row.style.paddingBottom = 1;
            row.style.paddingRight = 2;
            ToggleTweakStyle.Round(row, 3);
            return row;
        }

        // The middle part of the header: it takes the free width and shrinks first. Null items are skipped.
        internal static VisualElement MakeRowMiddle(params VisualElement[] items)
        {
            return MakeRowMiddle(MiddleMinWidth, items);
        }

        // Same, with an own minimum width (an opened card: name field 80 + parent button 70).
        internal static VisualElement MakeRowMiddle(float minWidth, params VisualElement[] items)
        {
            var middle = new VisualElement();
            Row(middle);
            Flex(middle, 1, 1);
            // A minimum width (not a basis) makes the right part wrap before this part gets too small.
            middle.style.minWidth = minWidth;
            foreach (VisualElement item in items)
                if (item != null)
                    middle.Add(item);
            return middle;
        }

        // The right part of the header (status, icon, "-"). It never shrinks. When the window is
        // narrow it moves to a second line as one piece, at the right side.
        internal static VisualElement MakeRowEnd(params VisualElement[] items)
        {
            var end = new VisualElement();
            Row(end);
            end.style.flexShrink = 0;
            end.style.marginLeft = StyleKeyword.Auto;
            foreach (VisualElement item in items)
                if (item != null)
                    end.Add(item);
            return end;
        }

        internal static VisualElement MakeDotSlot(VisualElement dot)
        {
            var slot = new VisualElement();
            slot.style.width = DotSlotWidth;
            slot.style.minWidth = DotSlotWidth;
            slot.style.maxWidth = DotSlotWidth;
            Flex(slot, 0, 0);
            Row(slot);
            slot.style.justifyContent = Justify.Center;
            dot.style.marginLeft = 0;
            dot.style.marginRight = 0;
            slot.Add(dot);
            return slot;
        }

        // One section of a settings-style tab: a section bar with the title, then the content in a box. Returns the box; the
        // title label comes out for a title that changes (Materials count).
        internal static VisualElement MakeSettingsSection(string title, string tooltip, out Label titleLabel)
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

        internal static VisualElement MakeSettingsSection(string title, string tooltip)
        {
            Label unused;
            return MakeSettingsSection(title, tooltip, out unused);
        }

        // One outer look for the box of a toggle, radial, Choice card and preset (same margins and padding).
        internal static void StyleCardBoxSpacing(VisualElement box)
        {
            box.style.marginTop = 8;
            Pad(box, 3, 2, 3, 2);
            box.style.fontSize = 11;
        }

        // A wrapping line of small fields (the opened card).
        internal static VisualElement MakeFieldGrid()
        {
            var grid = new VisualElement();
            Row(grid);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.marginLeft = ActionIndent;
            grid.style.marginTop = 2;
            return grid;
        }

        // A label with its control. They wrap together as one piece.
        internal static VisualElement MakeLabeled(string text, VisualElement control, float marginLeft)
        {
            var pair = new VisualElement();
            Row(pair);
            pair.style.flexShrink = 0;
            pair.style.marginLeft = marginLeft;
            pair.Add(MakeSmallLabel(text, 0f));
            pair.Add(control);
            return pair;
        }

        // A check box with its text on the LEFT, right next to the box ("Text [x]", STYLE.md). The Toggle's own label is
        // used, made as narrow as its text (by default a labelled Toggle spreads text and box to the two ends of the row).
        internal static Toggle MakeLabeledCheck(string text, bool value, string tooltip = null)
        {
            var toggle = new Toggle(text) { value = value };
            if (!string.IsNullOrEmpty(tooltip))
                toggle.tooltip = tooltip;
            CompactLabeledToggle(toggle);
            return toggle;
        }

        // Makes a labelled Toggle as narrow as its text: label and box sit side by side, 4 px apart.
        internal static void CompactLabeledToggle(Toggle toggle)
        {
            toggle.style.flexGrow = 0;
            toggle.style.flexShrink = 0;
            if (toggle.labelElement != null)
            {
                toggle.labelElement.style.minWidth = 0;
                toggle.labelElement.style.width = StyleKeyword.Auto;
                toggle.labelElement.style.flexGrow = 0;
                toggle.labelElement.style.marginRight = 4;
                toggle.labelElement.style.paddingLeft = 0;
            }
            VisualElement input = toggle.Q(className: "unity-toggle__input");
            if (input != null)
                input.style.flexGrow = 0;
        }

        // The colour is the whole message (STYLE.md: green / yellow / orange / red). No tooltip: a reason the row does not show goes on the
        // row's name.
        internal static VisualElement MakeStatusDot(Color color)
        {
            var dot = new VisualElement();
            Size(dot, 10, 10);
            dot.style.minWidth = 10;
            dot.style.marginLeft = 5;
            dot.style.marginRight = 3;
            dot.style.flexShrink = 0;
            ToggleTweakStyle.Round(dot, 5);
            dot.style.backgroundColor = color;
            return dot;
        }

        private const string ButtonIconName = "tt-button-icon";
        internal const string ButtonIconImageName = "tt-button-icon-image";

        // The element names of a button icon: TT and CT use "tt-button-icon(-image)", TE passes "te" (its snapshot baseline
        // keeps its own names).
        private static string IconWrapName(string namePrefix) => namePrefix + "-button-icon";
        private static string IconImageName(string namePrefix) => namePrefix + "-button-icon-image";

        // True when the button has its own background color and it is dark (set before the icon is added).
        private static bool HasDarkBackground(Button button)
        {
            StyleColor bg = button.style.backgroundColor;
            if (bg.keyword != StyleKeyword.Undefined)
                return false;
            Color c = bg.value;
            return c.a > 0.5f && (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) < 0.45f;
        }

        // Shows a built-in Unity icon on a button instead of its text. prefix (for example "+") stays as a short bold
        // text before the icon. Calling it again replaces the icon. Keeps the text when the icon is missing.
        internal static void SetButtonIcon(Button button, string iconName, string prefix = null, float size = 14f, string suffix = null, string namePrefix = "tt")
        {
            GUIContent icon = UnityEditor.EditorGUIUtility.IconContent(Icon(iconName));
            // A button with its own dark background (the grey "+", colored buttons) needs the white icon of the dark skin
            // in the light theme too.
            if (button != null && !UnityEditor.EditorGUIUtility.isProSkin && HasDarkBackground(button))
            {
                string darkName = iconName.StartsWith("d_") ? iconName : "d_" + iconName;
                GUIContent darkIcon = UnityEditor.EditorGUIUtility.IconContent(darkName);
                if (darkIcon != null && darkIcon.image != null)
                    icon = darkIcon;
            }
            if (button == null || icon == null || icon.image == null)
                return;
            var image = new Image { name = IconImageName(namePrefix), image = icon.image, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            AddButtonIcon(button, image, prefix, size, suffix, namePrefix);
        }

        // Shows a Lucide icon (LucideIcons) on a button instead of its text; same wrapper, prefix and suffix as SetButtonIcon.
        // The colour is read at paint time: white on a dark button, the theme text colour otherwise (a theme switch needs no
        // rebuild). An unknown Lucide name falls back to the built-in Unity icon unityFallback, and with none keeps the text.
        internal static void SetLucideButtonIcon(Button button, string lucideName, string unityFallback = null, string prefix = null, float size = 14f, string suffix = null, string namePrefix = "tt")
        {
            if (button == null)
                return;
            if (!LucideIcons.Has(lucideName))
            {
                if (unityFallback != null)
                    SetButtonIcon(button, unityFallback, prefix, size, suffix, namePrefix);
                return;
            }
            // A disabled button dims its icon like its word: the colour is read at paint time, and a light timer repaints the icon
            // when the button's enabled state or background changes (a stroked icon does not follow the :disabled style).
            VisualElement icon = LucideIcons.Make(lucideName, size, () =>
            {
                Color c = HasDarkBackground(button) ? Color.white : LucideIcons.ThemeColor();
                if (!button.enabledInHierarchy)
                    c.a *= 0.4f;
                return c;
            });
            icon.name = IconImageName(namePrefix);
            bool seenEnabled = button.enabledInHierarchy;
            bool seenDark = HasDarkBackground(button);
            icon.schedule.Execute(() =>
            {
                bool enabled = button.enabledInHierarchy;
                bool dark = HasDarkBackground(button);
                if (enabled == seenEnabled && dark == seenDark)
                    return;
                seenEnabled = enabled;
                seenDark = dark;
                icon.MarkDirtyRepaint();
            }).Every(250);
            AddButtonIcon(button, icon, prefix, size, suffix, namePrefix);
        }

        // A word button with a Lucide icon in front of the word (the button keeps its click, tooltip and place). Returns the button.
        internal static Button WithLucide(Button button, string lucideName, string word, string unityFallback = null, string namePrefix = "tt")
        {
            SetLucideButtonIcon(button, lucideName, unityFallback, null, 14f, word, namePrefix);
            return button;
        }

        private static void AddButtonIcon(Button button, VisualElement image, string prefix, float size, string suffix, string namePrefix)
        {
            button.Query<VisualElement>(IconWrapName(namePrefix)).ToList().ForEach(e => e.RemoveFromHierarchy());
            button.text = string.Empty;
            // A Button is a text element and does not center its children, so the icon sits in a wrapper that fills
            // the button (absolute) and centers it. The wrapper gives the button no size: a button without a set
            // width or height gets a minimum size here.
            var wrap = new VisualElement { name = IconWrapName(namePrefix), pickingMode = PickingMode.Ignore };
            wrap.style.position = Position.Absolute;
            wrap.style.left = 0;
            wrap.style.right = 0;
            wrap.style.top = 0;
            wrap.style.bottom = 0;
            Row(wrap);
            wrap.style.justifyContent = Justify.Center;
            if (!string.IsNullOrEmpty(prefix))
            {
                var label = new Label(prefix) { pickingMode = PickingMode.Ignore };
                label.style.unityFontStyleAndWeight = FontStyle.Bold;
                label.style.paddingLeft = 0;
                label.style.paddingRight = 1;
                label.style.marginLeft = 0;
                label.style.marginRight = 0;
                wrap.Add(label);
            }
            Size(image, size, size);
            image.style.flexShrink = 0;
            wrap.Add(image);
            if (!string.IsNullOrEmpty(suffix))
            {
                // A name after the icon: the wrapper stays in the layout, so the button is as wide as its content.
                var name = new Label(suffix) { pickingMode = PickingMode.Ignore };
                name.style.paddingLeft = 2;
                name.style.paddingRight = 0;
                name.style.marginLeft = 0;
                name.style.marginRight = 0;
                wrap.Add(name);
                wrap.style.position = Position.Relative;
            }
            button.Add(wrap);
            if (button.style.width.keyword == StyleKeyword.Null && button.style.minWidth.keyword == StyleKeyword.Null)
                button.style.minWidth = size + (string.IsNullOrEmpty(prefix) ? 12f : 24f);
            if (button.style.height.keyword == StyleKeyword.Null && button.style.minHeight.keyword == StyleKeyword.Null)
                button.style.minHeight = 18f;
        }

        // A red "-" button for a row (Remove). The handler asks for confirmation before it removes anything. No tooltip: red = remove
        // (STYLE.md). whyGreyed: only for a button the caller greys out.
        internal static Button MakeRemoveButton(Action onClick, string whyGreyed = null)
        {
            var minus = new Button(onClick) { text = "-" };
            minus.tooltip = whyGreyed;
            StyleBarButton(minus, ToggleTweakStyle.Red, Color.white);
            minus.style.paddingLeft = 0;
            minus.style.paddingRight = 0;
            SetButtonIcon(minus, "d_TreeEditor.Trash");
            return minus;
        }

        // The small red "x" button (white icon) that removes one row, action or option. Same size and colors everywhere. No tooltip.
        // Default margins suit action rows (4 px left gap, 5 px on the right); a Choice option chip passes its own.
        // The 5 px right gap = card header padding (2) + default button margin (3): the "x" right edge is flush with the red "-" above.
        internal static Button MakeSmallRemoveButton(Action onClick, float marginLeft = 4f, float marginRight = 5f, string namePrefix = "tt")
        {
            var remove = new Button(onClick) { text = "x" };
            SizeFixed(remove, DeleteWidth);
            remove.style.marginLeft = marginLeft;
            remove.style.marginRight = marginRight;
            remove.style.paddingLeft = 0;
            remove.style.paddingRight = 0;
            // Red is set before the icon, so SetButtonIcon picks the white icon on the dark background.
            ToggleTweakStyle.StyleColorBold(remove, ToggleTweakStyle.Red, Color.white);
            SetButtonIcon(remove, "d_winbtn_win_close", null, 14f, null, namePrefix);
            return remove;
        }

        // A red Remove button for more than its own row, with no word: a white Lucide trash icon on solid red, the size of the small red
        // "x". What it removes (with its count, for example "Remove unused (3)") is the tooltip, or why it is greyed. The element name
        // is namePrefix + "-" + the word without its count ("tt-remove-unused"), so tests find the button by name, not by text.
        internal static Button MakeRedTrashButton(string word, Action onClick, float marginLeft = 4f, string namePrefix = "tt", string whyGreyed = null)
        {
            var button = new Button(onClick) { text = word };
            button.name = RedTrashName(word, namePrefix);
            button.tooltip = whyGreyed ?? word;
            SizeFixed(button, DeleteWidth);
            button.style.marginLeft = marginLeft;
            button.style.paddingLeft = 0;
            button.style.paddingRight = 0;
            ToggleTweakStyle.StyleColorBold(button, ToggleTweakStyle.Red, Color.white);
            SetLucideButtonIcon(button, "trash", "d_TreeEditor.Trash", null, 14f, null, namePrefix);
            return button;
        }

        internal static string RedTrashName(string word, string namePrefix = "tt")
        {
            int paren = word.IndexOf('(');
            string core = (paren > 0 ? word.Substring(0, paren) : word).Trim().ToLowerInvariant();
            var sb = new System.Text.StringBuilder(namePrefix);
            foreach (string part in core.Split(new[] { ' ', '.', '-' }, StringSplitOptions.RemoveEmptyEntries))
                sb.Append('-').Append(part);
            return sb.ToString();
        }

        // Same size and look rules for the "+" and "-" buttons of the menu bar.
        internal static void StyleBarButton(Button button, Color background, Color textColor)
        {
            button.style.flexShrink = 0;
            button.style.marginLeft = 4;
            button.style.width = DeleteWidth;
            button.style.minWidth = DeleteWidth;
            ToggleTweakStyle.StyleColorBold(button, background, textColor);
        }

        // Column that shares the free width with other flexible columns.
        internal static void SizeFlexible(VisualElement element)
        {
            Flex(element, 1, 1);
            element.style.flexBasis = 0;
            element.style.minWidth = 0;
            element.style.marginLeft = 2;
            element.style.marginRight = 2;
        }

        // Column with a fixed width that never grows or shrinks.
        internal static void SizeFixed(VisualElement element, float width)
        {
            element.style.width = width;
            element.style.minWidth = width;
            Flex(element, 0, 0);
            element.style.marginLeft = 2;
            element.style.marginRight = 2;
        }

        internal const float PingWidth = 20f;

        // A small "show in the Hierarchy" button for a row with a target. It pings the CURRENT target (read at click
        // time) and never changes the selection or any data. Greyed out when there is no target.
        // For a project asset (for example a menu file) the Project window comes to the front first. No tooltip (STYLE.md).
        internal static Button MakePingButton(Func<UnityEngine.Object> getTarget, string namePrefix = "tt")
        {
            var button = new Button();
            Size(button, PingWidth, 18);
            button.style.minWidth = PingWidth;
            button.style.maxWidth = PingWidth;
            button.style.flexShrink = 0;
            Margin(button, 0, 2, 0, 0);
            Pad(button, 0);
            // Centered in the box like the other icon buttons; ">" only when the icon is missing.
            button.text = ">";
            SetButtonIcon(button, "d_ViewToolZoom", null, 14f, null, namePrefix);
            button.clicked += () =>
            {
                UnityEngine.Object target = getTarget != null ? getTarget() : null;
                if (target == null)
                    return;
                if (UnityEditor.AssetDatabase.Contains(target))
                    UnityEditor.EditorUtility.FocusProjectWindow();
                UnityEditor.EditorGUIUtility.PingObject(target);
            };
            button.SetEnabled(getTarget != null && getTarget() != null);
            return button;
        }

        // Unity fields have built-in minimum widths (label and input). Remove them so the
        // field can shrink to the width the layout gives it.
        internal static void RelaxMinWidth(VisualElement field)
        {
            field.Query<VisualElement>().ForEach(child =>
            {
                if (child is Label) return;
                child.style.minWidth = 0;
            });
        }

        // The icon of a fold button: the same triangle as the Collapse All / Expand All pair (right = folded, down = open). No tooltip (STYLE.md: a fold
        // arrow is obvious). The text ">" / "v" is only the fallback when the icon is missing.
        internal static void SetFoldState(Button button, bool folded, string namePrefix = "tt")
        {
            button.text = folded ? ">" : "v";
            button.tooltip = string.Empty;
            SetButtonIcon(button, folded ? "d_scrollright" : "d_scrolldown", null, FoldIconSize, null, namePrefix);
            TintFoldIcon(button, false);
        }

        // The fold arrow has no grey square: a bigger arrow in a bright tint (white in the dark theme, near black in the
        // light theme), light blue while the mouse is over it. One look for every fold button (MakeFoldButton).
        internal const float FoldIconSize = 16f;
        internal static readonly Color FoldArrowHoverColor = new Color(0.45f, 0.75f, 1f);

        internal static Color FoldArrowColor()
            => UnityEditor.EditorGUIUtility.isProSkin ? Color.white : new Color(0.1f, 0.1f, 0.1f);

        internal static void TintFoldIcon(Button button, bool hover)
        {
            Image image = button.Q<Image>(ButtonIconImageName) ?? button.Q<Image>();
            if (image != null)
                image.tintColor = hover ? FoldArrowHoverColor : FoldArrowColor();
        }

        // Small arrow button: ">" = collapsed, "v" = open.
        internal static Button MakeFoldButton(bool collapsed, Action onClick, string namePrefix = "tt")
        {
            var button = new Button(onClick);
            SetFoldState(button, collapsed, namePrefix);
            button.style.width = FoldWidth;
            button.style.minWidth = FoldWidth;
            button.style.flexShrink = 0;
            button.style.paddingLeft = 0;
            button.style.paddingRight = 0;
            button.style.marginLeft = 0;
            button.style.marginRight = 2;
            FlatArrowLook(button);
            return button;
        }

        // The flat arrow look: no grey square (transparent, no border), the arrow image tinted, light blue on hover.
        // Used by every fold button (MakeFoldButton) and the Collapse All / Expand All pair.
        internal static void FlatArrowLook(Button button)
        {
            button.style.backgroundColor = Color.clear;
            button.style.borderTopWidth = 0;
            button.style.borderBottomWidth = 0;
            button.style.borderLeftWidth = 0;
            button.style.borderRightWidth = 0;
            button.RegisterCallback<MouseEnterEvent>(_ => TintFoldIcon(button, true));
            button.RegisterCallback<MouseLeaveEvent>(_ => TintFoldIcon(button, false));
        }
    
        // The ONE place that defines the colors of the Preview buttons (Radial and Bool): pressed = green with white
        // text, unpressed = the normal button look. Change the color here.
        // Dark grey-green (not the bright green button color) so the red stop square keeps a contrast of about 5:1.
        internal static readonly Color PreviewPressedColor = new Color(0.10f, 0.22f, 0.13f);
        internal static readonly Color PreviewPressedTextColor = Color.white;

        // Unpressed look: a lighter grey that stands out from the dark toggle box. Text contrast is above 4.5:1.
        internal static readonly Color PreviewUnpressedColor = new Color(0.34f, 0.34f, 0.34f);
        internal static readonly Color PreviewUnpressedHoverColor = new Color(0.40f, 0.40f, 0.40f);
        internal static readonly Color PreviewUnpressedTextColor = new Color(0.95f, 0.95f, 0.95f);
        internal static readonly Color PreviewDisabledColor = new Color(0.26f, 0.26f, 0.26f);
        internal static readonly Color PreviewDisabledTextColor = new Color(0.5f, 0.5f, 0.5f);
        internal const string PreviewHoverMark = "tt-preview-hover";

        // Icon colors: green play, red stop; dimmed when disabled.
        internal static readonly Color PreviewPlayColor = new Color(0.35f, 0.85f, 0.45f);
        internal static readonly Color PreviewStopColor = new Color(0.95f, 0.35f, 0.35f);
        internal static readonly Color PreviewDisabledPlayColor = new Color(0.30f, 0.42f, 0.33f);
        internal const string PreviewLabelName = "tt-preview-label";
        internal const string PreviewPlayName = "tt-preview-play";
        internal const string PreviewStopName = "tt-preview-stop";

        // The Preview button (TT toggles, CT Scene view drawings): 90 x 18, an icon (play when unpressed, stop when pressed) and the text "Preview".
        // The icons are drawn as elements (not font characters), so they show in every editor font.
        internal static Button MakePreviewButton(string text = "Preview")
        {
            var button = new Button();
            button.style.flexShrink = 0;
            Margin(button, 0);
            Size(button, 90f, 18f);
            button.style.minWidth = 90f;
            button.style.minHeight = 18f;
            Pad(button, 0);
            Row(button);
            button.style.justifyContent = Justify.Center;
            button.style.borderTopWidth = 0;
            button.style.borderBottomWidth = 0;
            button.style.borderLeftWidth = 0;
            button.style.borderRightWidth = 0;
            ToggleTweakStyle.Round(button, 3);

            var play = new Image { name = PreviewPlayName, scaleMode = ScaleMode.ScaleToFit };
            play.image = EditorGUIUtility.IconContent(Icon("d_PlayButton")).image;
            Size(play, 12f, 12f);
            play.style.marginRight = 4f;
            play.pickingMode = PickingMode.Ignore;
            button.Add(play);

            var stop = new VisualElement { name = PreviewStopName };
            Size(stop, 8f, 8f);
            stop.style.marginLeft = 2f;
            stop.style.marginRight = 6f;
            stop.style.display = DisplayStyle.None;
            stop.pickingMode = PickingMode.Ignore;
            button.Add(stop);

            var label = new Label(text) { name = PreviewLabelName };
            label.style.marginLeft = 0;
            label.style.marginRight = 0;
            label.style.paddingLeft = 0;
            label.style.paddingRight = 0;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.pickingMode = PickingMode.Ignore;
            button.Add(label);
            return button;
        }

        private static void SetPreviewContent(Button button, Color textColor, Color iconColor, bool pressed)
        {
            var label = button.Q<Label>(PreviewLabelName);
            var play = button.Q<Image>(PreviewPlayName);
            var stop = button.Q<VisualElement>(PreviewStopName);
            if (label != null)
                label.style.color = textColor;
            if (play != null)
            {
                play.tintColor = iconColor;
                play.style.display = pressed ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (stop != null)
            {
                stop.style.backgroundColor = iconColor;
                stop.style.display = pressed ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        internal static void StylePreviewButton(Button button, bool pressed)
        {
            if (pressed)
            {
                button.style.backgroundColor = PreviewPressedColor;
                SetPreviewContent(button, PreviewPressedTextColor, PreviewStopColor, true);
                return;
            }
            bool enabled = button.enabledSelf;
            button.style.backgroundColor = enabled ? PreviewUnpressedColor : PreviewDisabledColor;
            SetPreviewContent(button, enabled ? PreviewUnpressedTextColor : PreviewDisabledTextColor, enabled ? PreviewPlayColor : PreviewDisabledPlayColor, false);
            // Inline colors replace the hover color of the theme, so the hover is set here (once per button).
            if (!button.ClassListContains(PreviewHoverMark))
            {
                button.AddToClassList(PreviewHoverMark);
                button.RegisterCallback<MouseEnterEvent>(evt =>
                {
                    if (button.enabledSelf && button.style.backgroundColor == (StyleColor)PreviewUnpressedColor)
                        button.style.backgroundColor = PreviewUnpressedHoverColor;
                });
                button.RegisterCallback<MouseLeaveEvent>(evt =>
                {
                    if (button.style.backgroundColor == (StyleColor)PreviewUnpressedHoverColor)
                        button.style.backgroundColor = PreviewUnpressedColor;
                });
            }
        }
    }
}

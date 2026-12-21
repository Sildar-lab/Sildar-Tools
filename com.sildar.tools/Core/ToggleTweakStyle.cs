using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Colors that are used in many places of the Toggle Tweak windows.
    internal static class ToggleTweakStyle
    {
        public static readonly Color Green = new Color(0.25f, 0.8f, 0.3f);
    // A darker green for buttons with white text (contrast with white is about 5:1; the normal Green is only about 2:1).
    public static readonly Color GreenButton = new Color(0.12f, 0.5f, 0.2f);
    // Apply buttons: a muted green with a soft outline, so they stand out a little, not much.
    public static readonly Color ApplyButton = new Color(0.16f, 0.40f, 0.22f);
    public static readonly Color ApplyBorder = new Color(0.32f, 0.55f, 0.36f);
    // The '+' and '++' buttons of the menu bars and the add-action row: a cool grey, different from plain buttons.
    public static readonly Color BarButtonGrey = new Color(0.27f, 0.30f, 0.34f);
        public static readonly Color Orange = new Color(1f, 0.6f, 0.1f);
        // Background of buttons with white text: the same in both Editor themes.
        public static readonly Color DarkGrey = new Color(0.4f, 0.4f, 0.4f);
        public static readonly Color AdvancedButtonBg = new Color(0.32f, 0.32f, 0.32f); // background of every "Advanced" fold button
        public static readonly Color AdvancedButtonOpenBg = new Color(0.20f, 0.40f, 0.70f); // the same button while its card shows the advanced settings
        // Every "this one is on" switch (view switch, Copy / Move, body regions): blue, so green only means Apply or OK.
        public static readonly Color SwitchOn = AdvancedButtonOpenBg;
        // Text on a bright colored button (orange, yellow): the same in both Editor themes.
        public static readonly Color DarkText = new Color(0.1f, 0.1f, 0.1f);
        public static readonly Color Blue = new Color(0.35f, 0.60f, 0.90f);
        // Long lists alternate these two row backgrounds (FX Layers rows, Limit shapes rows), so a row reads across. They follow
        // the theme: the dark B tint on the light window made orange / green row text hard to read (about 2.7:1).
        public static Color RowStripeA => Theme.RowStripeA;
        public static Color RowStripeB => Theme.RowStripeB;

        // The colors below follow the Editor theme (dark or light). The dark values are the ones Toggle Tweak always had.
        // A window built in one theme keeps its colors until it is built again (close and open it after a theme switch).
        internal sealed class ThemeColors
        {
            public Color Grey, LightGrey, Shade, Tint, BoxTint, BoxBorder, HeaderBg, TabBarBg, TabSelected, TabHover,
                TabText, TabTextSelected, NameChip, MenuBarBg, FoldedBoxTint, FoldedBoxBorder, CardHeaderBg;
            // Fields and pickers (drop-down buttons), the "off" chip, and the grey level bands of lists.
            public Color FieldBg, FieldBorder, FieldText, FieldIdle, FieldHover, ChipOffBg, BandText;
            // Read-only text chips (the property name of a per-option Choice row) and the type icon box in front of such a row.
            public Color ReadOnlyChipBg, IconBoxBg;
            // Orange warning text on the window background ("skipped, ..."): the bright Orange is pale on the light window.
            public Color WarningText;
            // Yellow note text on the window ("Paused in Play mode", changed values): the bright Yellow vanishes on the light window.
            // ChipBg = background of small chips that hold text (the dark grey chip is a dark block on the light window).
            public Color NoteText, ChipBg;
            // Green text on the window and on boxes (result / message lines): the bright Green is pale on the light window.
            public Color OkText;
            // Dim secondary text in rows (file sizes, clean details, counts): a step lighter than Grey on the dark window.
            public Color DimText;
            // Border of a check box on a dark bar (section bars, Import group rows): the default border vanishes on the bar.
            public Color BarCheckBorder;
            // Group header bars of a pick list (Limit shapes): a near-black bar with white text in both themes, so a header never
            // reads as one of the grey / dark grey striped rows under it.
            public Color GroupHeaderBg, GroupHeaderText;
            // The two alternating row backgrounds of long lists (alpha tints over the window).
            public Color RowStripeA, RowStripeB;
            // Level band grey = LevelBase + LevelStep x level (level capped at 5); hover adds LevelHover. Strong = Clean up window.
            public float LevelBase, LevelStep, LevelHover, StrongBase, StrongStep1, StrongStep2;
        }

        // The color set of one theme (dark = true: the Pro / dark skin). Tests call it with both values.
        internal static ThemeColors ForTheme(bool dark)
        {
            if (dark)
                return new ThemeColors
                {
                    Grey = new Color(0.5f, 0.5f, 0.5f),
                    LightGrey = new Color(0.75f, 0.75f, 0.75f),
                    Shade = new Color(0f, 0f, 0f, 0.30f),
                    Tint = new Color(1f, 1f, 1f, 0.04f),
                    BoxTint = new Color(1f, 1f, 1f, 0.07f),
                    BoxBorder = new Color(1f, 1f, 1f, 0.12f),
                    HeaderBg = new Color(0.15f, 0.15f, 0.16f),
                    TabBarBg = new Color(0.15f, 0.15f, 0.16f),
                    TabSelected = new Color(0.22f, 0.22f, 0.22f),
                    TabHover = new Color(1f, 1f, 1f, 0.07f),
                    TabText = new Color(0.82f, 0.82f, 0.84f),
                    TabTextSelected = new Color(1f, 1f, 1f),
                    NameChip = new Color(1f, 1f, 1f, 0.10f),
                    MenuBarBg = new Color(0.12f, 0.12f, 0.13f),
                    FoldedBoxTint = new Color(1f, 1f, 1f, 0.14f),
                    FoldedBoxBorder = new Color(1f, 1f, 1f, 0.34f),
                    CardHeaderBg = new Color(0.20f, 0.20f, 0.21f),
                    FieldBg = new Color(0.345f, 0.345f, 0.345f),
                    FieldBorder = new Color(0.14f, 0.14f, 0.14f),
                    FieldText = new Color(0.82f, 0.82f, 0.82f),
                    FieldIdle = new Color(1f, 1f, 1f, 0f),
                    FieldHover = new Color(1f, 1f, 1f, 0.08f),
                    ChipOffBg = new Color(0.75f, 0.75f, 0.75f),
                    BandText = new Color(0.92f, 0.92f, 0.92f),
                    ReadOnlyChipBg = new Color(0.16f, 0.16f, 0.16f),
                    IconBoxBg = new Color(0.27f, 0.27f, 0.27f),
                    WarningText = Orange,
                    NoteText = Yellow,
                    ChipBg = DarkGrey,
                    OkText = Green,
                    DimText = new Color(0.62f, 0.62f, 0.62f),
                    BarCheckBorder = new Color(0.62f, 0.62f, 0.62f),
                    GroupHeaderBg = new Color(0.08f, 0.08f, 0.09f),
                    GroupHeaderText = Color.white,
                    RowStripeA = new Color(1f, 1f, 1f, 0.05f),
                    RowStripeB = new Color(0f, 0f, 0f, 0.15f),
                    LevelBase = 0.12f, LevelStep = 0.03f, LevelHover = 0.08f,
                    StrongBase = 0.10f, StrongStep1 = 0.18f, StrongStep2 = 0.27f,
                };
            // Light theme: the window background is about 0.78 grey, so text gets darker and tints are black, not white.
            return new ThemeColors
            {
                Grey = new Color(0.32f, 0.32f, 0.32f),
                LightGrey = new Color(0.22f, 0.22f, 0.22f),
                Shade = new Color(0f, 0f, 0f, 0.15f),
                Tint = new Color(0f, 0f, 0f, 0.04f),
                BoxTint = new Color(0f, 0f, 0f, 0.05f),
                BoxBorder = new Color(0f, 0f, 0f, 0.15f),
                HeaderBg = new Color(0.68f, 0.68f, 0.69f),
                TabBarBg = new Color(0.68f, 0.68f, 0.69f),
                TabSelected = new Color(0.784f, 0.784f, 0.784f),
                TabHover = new Color(0f, 0f, 0f, 0.07f),
                TabText = new Color(0.15f, 0.15f, 0.16f),
                TabTextSelected = new Color(0f, 0f, 0f),
                NameChip = new Color(0f, 0f, 0f, 0.08f),
                MenuBarBg = new Color(0.70f, 0.70f, 0.71f),
                FoldedBoxTint = new Color(0f, 0f, 0f, 0.09f),
                FoldedBoxBorder = new Color(0f, 0f, 0f, 0.30f),
                CardHeaderBg = new Color(0.74f, 0.74f, 0.75f),
                FieldBg = new Color(0.93f, 0.93f, 0.93f),
                FieldBorder = new Color(0.50f, 0.50f, 0.50f),
                FieldText = new Color(0.10f, 0.10f, 0.10f),
                FieldIdle = new Color(0f, 0f, 0f, 0f),
                FieldHover = new Color(0f, 0f, 0f, 0.08f),
                ChipOffBg = new Color(0.93f, 0.93f, 0.93f),
                BandText = new Color(0.10f, 0.10f, 0.10f),
                ReadOnlyChipBg = new Color(0.94f, 0.94f, 0.94f),
                IconBoxBg = new Color(0.86f, 0.86f, 0.86f),
                WarningText = new Color(0.45f, 0.21f, 0f),
                NoteText = new Color(0.45f, 0.28f, 0f),
                ChipBg = new Color(0.88f, 0.88f, 0.88f),
                OkText = new Color(0.04f, 0.30f, 0.09f),
                DimText = new Color(0.32f, 0.32f, 0.32f),
                BarCheckBorder = new Color(0.30f, 0.30f, 0.30f),
                GroupHeaderBg = new Color(0.18f, 0.18f, 0.19f),
                GroupHeaderText = Color.white,
                // A is the card itself, B a light black tint, so WarningText and OkText stay readable on B rows and in an
                // opened row's details box (a white A would vanish on the light window, like every white tint).
                RowStripeA = new Color(0f, 0f, 0f, 0f),
                RowStripeB = new Color(0f, 0f, 0f, 0.05f),
                LevelBase = 0.84f, LevelStep = -0.03f, LevelHover = -0.08f,
                StrongBase = 0.80f, StrongStep1 = 0.72f, StrongStep2 = 0.64f,
            };
        }

        private static ThemeColors darkColors;
        private static ThemeColors lightColors;
        private static ThemeColors Theme => EditorGUIUtility.isProSkin
            ? darkColors ?? (darkColors = ForTheme(true))
            : lightColors ?? (lightColors = ForTheme(false));

        // Secondary text and numbers, grey status dots.
        public static Color Grey => Theme.Grey;
        public static Color LightGrey => Theme.LightGrey;
        public static Color Shade => Theme.Shade;
        public static Color Tint => Theme.Tint;
        // Toggle and preset boxes: a little stronger fill and a thin soft border.
        public static Color BoxTint => Theme.BoxTint;
        public static Color BoxBorder => Theme.BoxBorder;
        // Window frame: header band, tabs bar and its tabs.
        public static Color HeaderBg => Theme.HeaderBg;
        public static Color TabBarBg => Theme.TabBarBg;
        public static Color TabSelected => Theme.TabSelected; // same as the window background below the tab bar
        public static Color TabHover => Theme.TabHover;
        public static Color TabText => Theme.TabText;
        public static Color TabTextSelected => Theme.TabTextSelected;
        // Compact cards: the chip behind the name of a folded card, and the bar of a menu.
        public static Color NameChip => Theme.NameChip;
        public static Color MenuBarBg => Theme.MenuBarBg;
        // The bar of a menu by depth: a menu (depth 0) is the darkest, each sub-menu level a step lighter (3 steps, then the same).
        public static Color MenuBarBgAt(int depth) => MenuBarBgAt(EditorGUIUtility.isProSkin, depth);

        internal static Color MenuBarBgAt(bool dark, int depth)
        {
            float step = (dark ? 0.05f : 0.02f) * Mathf.Clamp(depth, 0, 3);
            Color c = ForTheme(dark).MenuBarBg;
            return new Color(c.r + step, c.g + step, c.b + step, c.a);
        }
        // A folded card: a clearer fill and border, so the row reads as one item on the window background.
        public static Color FoldedBoxTint => Theme.FoldedBoxTint;
        public static Color FoldedBoxBorder => Theme.FoldedBoxBorder;
        // The header of a toggle or preset card (ToggleTweakUi.CardHeaderBg).
        public static Color CardHeaderBg => Theme.CardHeaderBg;
        public static Color FieldBg => Theme.FieldBg;
        public static Color FieldBorder => Theme.FieldBorder;
        public static Color FieldText => Theme.FieldText;
        public static Color FieldIdle => Theme.FieldIdle;
        public static Color FieldHover => Theme.FieldHover;
        public static Color ChipOffBg => Theme.ChipOffBg;
        public static Color ReadOnlyChipBg => Theme.ReadOnlyChipBg;
        public static Color IconBoxBg => Theme.IconBoxBg;
        public static Color WarningText => Theme.WarningText;
        public static Color NoteText => Theme.NoteText;
        public static Color OkText => Theme.OkText;
        public static Color DimText => Theme.DimText;
        public static Color ChipBg => Theme.ChipBg;
        public static Color BandText => Theme.BandText;
        public static Color BarCheckBorder => Theme.BarCheckBorder;
        public static Color GroupHeaderBg => Theme.GroupHeaderBg;
        public static Color GroupHeaderText => Theme.GroupHeaderText;
        internal static ThemeColors Colors => Theme;

public static readonly Color Transparent = new Color(0f, 0f, 0f, 0f);
public static readonly Color Yellow = new Color(0.95f, 0.75f, 0.20f);
public static readonly Color Red = new Color(0.75f, 0.25f, 0.25f);

        // Check tab level dots (also the Check summary): error, warning, info, ok. LevelWarning also frames a shared name field.
        public static readonly Color LevelError = new Color(0.9f, 0.3f, 0.3f);
        public static readonly Color LevelWarning = new Color(0.95f, 0.65f, 0.2f);
        public static readonly Color LevelInfo = new Color(0.5f, 0.7f, 0.95f);
        public static readonly Color LevelOk = new Color(0.35f, 0.75f, 0.4f);
        // A clickable text line (Check issues in the Toggles tab).
        public static readonly Color LinkText = new Color(0.45f, 0.7f, 1f);
        // Issue badge "!" and the short orange flash on the row an issue or a menu search jumps to.
        public static readonly Color IssueOrange = new Color(1f, 0.65f, 0.1f);
        public static readonly Color FlashOrange = new Color(1f, 0.65f, 0.1f, 0.35f);
        // Red text of the Materials tab (missing materials).
        public static readonly Color RedText = new Color(1f, 0.4f, 0.4f);
        // Placeholder text inside an empty name field ("(made when applied)").
        public static readonly Color HintText = new Color(1f, 1f, 1f, 0.35f);
        // Dark chip behind a read-only property name (Choice and Puppet rows).
        public static readonly Color ChipShade = new Color(0f, 0f, 0f, 0.18f);
        // Preview puppet pad: the pad fill and its thin centre cross.
        public static readonly Color PadShade = new Color(0f, 0f, 0f, 0.25f);
        public static readonly Color PadAxis = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        // Track line of the value slider.
        public static readonly Color SliderTrack = new Color(1f, 1f, 1f, 0.25f);
        // Border of the MultiPick list.
        public static readonly Color ListBorder = new Color(0.1f, 0.1f, 0.1f, 0.6f);
        // Drag and drop: the line where a dragged row lands, a group box that takes it, a field that takes a clip.
        public static readonly Color DropLine = new Color(0.35f, 0.65f, 1f);
        public static readonly Color DropHighlight = new Color(0.25f, 0.55f, 0.9f, 0.25f);
        public static readonly Color DropTint = new Color(0.25f, 0.55f, 0.9f, 0.35f);
        // Group level bars after Blue (level 0): levels 1, 2, 3.
        public static readonly Color GroupLevelOrange = new Color(0.90f, 0.65f, 0.25f);
        public static readonly Color GroupLevelGreen = new Color(0.45f, 0.80f, 0.50f);
        public static readonly Color GroupLevelViolet = new Color(0.80f, 0.50f, 0.80f);
        // Import Menu chips (G / C / P / VF) and the grey pills ("Optional", "Not picked").
        public static readonly Color ImportGroupChip = new Color(0.45f, 0.45f, 0.45f);
        public static readonly Color ImportChoiceChip = new Color(0.1f, 0.6f, 0.5f);
        public static readonly Color ImportPresetChip = new Color(0.55f, 0.35f, 0.75f);
        public static readonly Color ImportVfChip = new Color(0.75f, 0.35f, 0.2f);
        public static readonly Color PillGrey = new Color(0.6f, 0.6f, 0.6f);

        public static void StyleBox(VisualElement box)
        {
            box.style.backgroundColor = BoxTint;
            box.style.borderTopWidth = 1;
            box.style.borderBottomWidth = 1;
            box.style.borderLeftWidth = 1;
            box.style.borderRightWidth = 1;
            box.style.borderTopColor = BoxBorder;
            box.style.borderBottomColor = BoxBorder;
            box.style.borderLeftColor = BoxBorder;
            box.style.borderRightColor = BoxBorder;
            Round(box, 3);
        }

        // The look of a folded card (use after StyleBox).
        public static void StyleFoldedBox(VisualElement box)
        {
            box.style.backgroundColor = FoldedBoxTint;
            box.style.borderTopColor = FoldedBoxBorder;
            box.style.borderBottomColor = FoldedBoxBorder;
            box.style.borderLeftColor = FoldedBoxBorder;
            box.style.borderRightColor = FoldedBoxBorder;
        }

        // Button colour step shared by the red Clean button and the menu bar buttons: background, text colour, bold.
        public static void StyleColorBold(Button button, Color background, Color textColor)
        {
            button.style.backgroundColor = background;
            button.style.color = textColor;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
        }

        // Same rounded corner on all four corners.
        public static void Round(VisualElement element, float radius)
        {
            element.style.borderTopLeftRadius = radius;
            element.style.borderTopRightRadius = radius;
            element.style.borderBottomLeftRadius = radius;
            element.style.borderBottomRightRadius = radius;
        }
    }
}

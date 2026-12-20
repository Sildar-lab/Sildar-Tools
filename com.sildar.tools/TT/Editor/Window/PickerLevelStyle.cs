using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Row colors shared by the menu picker and the property picker: one grey band per hierarchy level.
    internal static class PickerLevelStyle
    {
        // 0.12 grey at level 0, +0.03 per level, capped at level 5 (0.27). extra = hover brightness.
        public static Color LevelColor(int level, float extra)
        {
            ToggleTweakStyle.ThemeColors t = ToggleTweakStyle.Colors;
            // extra is a hover step in the dark theme's direction (brighter); the light theme darkens instead.
            float g = t.LevelBase + t.LevelStep * Mathf.Min(Mathf.Max(level, 0), 5) + (extra > 0f ? t.LevelHover * (extra / 0.08f) : 0f);
            return new Color(g, g, g, 1f);
        }

        // Stronger steps for the Clean up window only: 0.10 / 0.18 / 0.27 (level 0, 1, 2 and deeper).
        public static Color StrongLevelColor(int level)
        {
            ToggleTweakStyle.ThemeColors t = ToggleTweakStyle.Colors;
            float g = level <= 0 ? t.StrongBase : (level == 1 ? t.StrongStep1 : t.StrongStep2);
            return new Color(g, g, g, 1f);
        }

        // Indent step of one picker level. Pickers have no pick boxes, so they keep this 12 px step (pick lists use ToggleTweakUi.MakePickRow).
        public const float PickerStep = 12f;

        // Left padding of a picker row at a level: 4 px + one PickerStep per level.
        public static float PickerIndent(int level)
        {
            return 4f + PickerStep * level;
        }

        // Shared look of a full-width level band: min height, indent by level (PickerIndent), right padding and the grey of the level.
        // strong = the stronger Clean up window greys; otherwise the normal picker greys.
        public static void StyleLevelBand(VisualElement element, int level, bool strong)
        {
            element.style.minHeight = 20f;
            element.style.paddingLeft = PickerIndent(level);
            element.style.paddingRight = 4f;
            element.style.backgroundColor = strong ? StrongLevelColor(level) : LevelColor(level, 0f);
        }

        // The grey "No matches" style note of a picker list.
        public static Label MakeNote(string text)
        {
            var note = new Label(text);
            note.style.color = ToggleTweakStyle.Grey;
            note.style.paddingLeft = 6f;
            note.style.marginTop = 4f;
            note.style.whiteSpace = WhiteSpace.Normal;
            return note;
        }

        // Shared look of a one-line picker row: level band, blue left bar and bold text when chosen,
        // ellipsis, hover. A disabled row is grey and cannot be clicked. onClick runs on a click
        // (the caller closes the popup and picks).
        public static void StyleRow(Label row, int level, bool on, bool enabled, System.Action onClick)
        {
            row.style.minHeight = 20f;
            row.style.paddingLeft = PickerIndent(level);
            row.style.backgroundColor = LevelColor(level, 0f);
            row.style.borderLeftWidth = 3f;
            row.style.borderLeftColor = on ? ToggleTweakStyle.Blue : ToggleTweakStyle.Transparent;
            row.style.unityFontStyleAndWeight = on ? FontStyle.Bold : FontStyle.Normal;
            row.style.unityTextAlign = TextAnchor.MiddleLeft;
            ToggleTweakUi.Ellipsis(row, true);
            if (!enabled)
            {
                row.style.color = ToggleTweakStyle.Grey;
                return;
            }
            row.RegisterCallback<MouseEnterEvent>(evt => row.style.backgroundColor = LevelColor(level, 0.08f));
            row.RegisterCallback<MouseLeaveEvent>(evt => row.style.backgroundColor = LevelColor(level, 0f));
            row.RegisterCallback<ClickEvent>(evt => onClick());
        }

        // Styles the header of a Foldout as a full-width row of the given level (the indent is padding inside the row).
        public static void StyleFold(Foldout fold, int level)
        {
            fold.style.marginLeft = 0f;
            fold.contentContainer.style.marginLeft = 0f;
            fold.contentContainer.style.paddingLeft = 0f;
            Toggle header = fold.Q<Toggle>();
            if (header == null)
                return;
            ToggleTweakUi.Margin(header, 0f);
            header.style.paddingLeft = PickerIndent(level);
            header.style.minHeight = 20f;
            header.style.backgroundColor = LevelColor(level, 0f);
            header.RegisterCallback<MouseEnterEvent>(evt => header.style.backgroundColor = LevelColor(level, 0.08f));
            header.RegisterCallback<MouseLeaveEvent>(evt => header.style.backgroundColor = LevelColor(level, 0f));
        }
    }
}

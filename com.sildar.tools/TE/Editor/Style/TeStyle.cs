using UnityEditor;
using UnityEngine;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // What Texture Extractor adds to the shared colors (Core ToggleTweakStyle): the colors only this tool uses and the two
    // theme colors whose light value is a little darker than Core's (TE texts also sit on boxes). Every other color is the
    // Core one: TE call sites use ToggleTweakStyle directly. The dark values are the same as Core's.
    internal static class TeStyle
    {
        // Poiyomi's gold: the Animated / Renamed mark badge on Sync rows (the same for both marks).
        public static readonly Color PoiyomiGold = new Color(0.85f, 0.75f, 0.2f);
        // A Sync dot whose switch is off in the source: nothing there is shown.
        public static readonly Color OffDot = new Color(0.08f, 0.08f, 0.08f);
        // The picked UV selection: violet lines on the canvas, and the same violet as a byte fill (mask overlay).
        public static readonly Color Selection = new Color(0.85f, 0.45f, 1f);
        public static readonly Color32 SelectionFill = new Color32(210, 70, 255, 255);
        // The mesh wire on the Mask mesh view: a light blue with alpha, as before (not Blue: its bytes would be 89, 153, 230).
        public static readonly Color32 Wire = new Color32(90, 170, 255, 200);
        // Channel icons R, G, B, A (white letter on these, both themes).
        public static readonly Color[] Channel =
        {
            new Color(0.78f, 0.24f, 0.24f), new Color(0.22f, 0.58f, 0.27f), new Color(0.24f, 0.44f, 0.82f), new Color(0.45f, 0.45f, 0.45f)
        };

        // Secondary text on the window and on boxes: Core's Grey, but 0.28 (not 0.32) on the light theme so it also reads on a box.
        internal static Color GreyFor(bool dark) => dark ? ToggleTweakStyle.ForTheme(true).Grey : new Color(0.28f, 0.28f, 0.28f);
        // Note text: Core's NoteText, a little darker on the light theme (0.40, 0.25, 0 against 0.45, 0.28, 0).
        internal static Color NoteTextFor(bool dark) => dark ? ToggleTweakStyle.ForTheme(true).NoteText : new Color(0.40f, 0.25f, 0f);
        public static Color Grey => GreyFor(EditorGUIUtility.isProSkin);
        public static Color NoteText => NoteTextFor(EditorGUIUtility.isProSkin);

        // Every second row of a long list (Sync rows): a faint stripe, white on dark, black on light.
        public static Color RowStripe => EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.06f) : new Color(0f, 0f, 0f, 0.06f);
    }
}

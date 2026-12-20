using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // CT's own named colours: the ones Toggle Tweak's ToggleTweakStyle has no name for (scene handles, the Body Colliders
    // edit bar, greyed Copy values). Everything else uses ToggleTweakStyle. Kept in CT, so CT needs no newer TT.
    internal static class CtStyle
    {
        // The part being edited by hand on Body Colliders: its bar in the window and its shape in the Scene view.
        internal static readonly Color EditYellow = new Color(1f, 0.85f, 0.1f, 1f);

        // Scene view handles: kept (green), dropped / chosen to remove (red), not chosen (grey), a chain's reach (yellow).
        internal static readonly Color HandleOk = new Color(0.3f, 1f, 0.4f, 0.95f);
        internal static readonly Color HandleDrop = new Color(1f, 0.3f, 0.25f, 0.95f);
        internal static readonly Color HandleIdle = new Color(0.6f, 0.6f, 0.6f, 0.8f);
        internal static readonly Color HandleReach = new Color(1f, 0.85f, 0.2f, 0.9f);

        // The thin line under each row of the Bounds list.
        internal static readonly Color RowLine = new Color(0f, 0f, 0f, 0.2f);

        // Copy tab, transforms: the badge and the values of a blocked row. Read at paint time (theme switch).
        internal static Color GreyedBadge => EditorGUIUtility.isProSkin ? new Color(0.35f, 0.35f, 0.35f) : new Color(0.62f, 0.62f, 0.62f);
        internal static readonly Color GreyedValue = new Color32(0x70, 0x70, 0x70, 0xFF);
    }
}

using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Shared small UI builders (buttons, labels) used by several tabs. Mostly thin wrappers: the real helpers are in
    // ToggleTweakUi.cs (stateless, also used by CT and other windows).
    public partial class ToggleTweakWindow
    {
        // One small button. marginLeft < 0 keeps the default margin. compactHeight >= 0 switches on the compact look
        // (font 10, padding 0/5, fixed height, marginTop/Bottom = compactMarginY, marginRight 0).
        private static Button MakeSmallButton(string text, string tooltip, Action onClick, float marginLeft = -1f,
            float compactHeight = -1f, float compactMarginY = 0f, bool lockMinHeight = false)
            => ToggleTweakUi.MakeSmallButton(text, tooltip, onClick, marginLeft, compactHeight, compactMarginY, lockMinHeight);

        private static Label MakeEmptyState(string text) => ToggleTweakUi.MakeEmptyState(text);

        private static Button MakeAnimButton(string text, string tooltip, Action onClick)
        {
            return MakeSmallButton(text, tooltip, onClick, 2f, 16f, 0f, true);
        }

        private static Button MakeRulesHeaderButton(string text, string tooltip, Action onClick)
        {
            return MakeSmallButton(text, tooltip, onClick, 3f, 18f, 1f, false);
        }

        // One label builder. Every option is optional; null keeps the default.
        private static Label MakeLabel(string text, Color? color = null, FontStyle? fontStyle = null, bool wrap = false,
            float? flexShrink = null, float? minWidth = null, float? fontSize = null, float? marginLeft = null,
            float? marginRight = null, float? marginTop = null, bool tooltipIsText = false)
            => ToggleTweakUi.MakeLabel(text, color, fontStyle, wrap, flexShrink, minWidth, fontSize, marginLeft, marginRight, marginTop, tooltipIsText);

        private static Label MakeDbtLine(string text, Color color, FontStyle fontStyle)
        {
            return MakeLabel(text, color, fontStyle, true, 1f, 0f);
        }

        private static Label MakeRulesReportLine(string text, Color color)
        {
            return MakeLabel(text, color, null, true, null, null, 10f, null, null, 1f, true);
        }

        private static Label MakeSmallLabel(string text, float marginLeft)
            => ToggleTweakUi.MakeSmallLabel(text, marginLeft);

        // Shows the 'Avatar Required' dialog.
        private const string AvatarSelectMessage = "Select the avatar in the Settings tab first.";
        private const string AvatarSetMessage = "Set the avatar first. Use the Avatar field or Detect Avatar.";

        private static void RequireAvatar(string message)
        {
            UnityEditor.EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, message, "OK");
        }
    }
}

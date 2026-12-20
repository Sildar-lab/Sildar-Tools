using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The DBT / Layer chip on the toggle rows of the Tree Menu tab, and the small orange "Sync" chip. It only reads data.
    public partial class ToggleTweakWindow
    {
        private static Label MakeDbtChip(string text, Color color, string tooltip, bool compact = false)
        {
            var chip = new Label(text);
            chip.tooltip = tooltip;
            chip.style.color = Color.white;
            chip.style.backgroundColor = color;
            chip.style.unityFontStyleAndWeight = FontStyle.Bold;
            chip.style.paddingLeft = 4;
            chip.style.paddingRight = 4;
            chip.style.marginRight = compact ? 3 : 6;
            chip.style.flexShrink = 0;
            if (compact)
            {
                chip.style.fontSize = 10;
                chip.style.paddingLeft = 3;
                chip.style.paddingRight = 3;
                chip.style.marginTop = 0;
                chip.style.marginBottom = 0;
            }
            ToggleTweakStyle.Round(chip, 3);
            return chip;
        }

        // The chips of a toggle: teal "DBT", gray "Layer", or one orange "Sync" chip when the toggle is out of sync.
        // null = no chip (not applied yet).
        private VisualElement MakeToggleChip(ToggleConfiguration toggle, bool compact = false)
        {
            // The avatar's FX controller: the chips then follow Apply / Sync DBT (stale DBT mark, hand-made readers).
            UnityEditor.Animations.AnimatorController fx = avatarRoot != null ? AvatarDescriptorUtility.GetFxController(avatarRoot, false) : null;
            string text = DbtIndicator.ChipFor(projectData, toggle, fx);
            if (text.Length == 0)
                return null;

            var holder = new VisualElement();
            ToggleTweakUi.Row(holder);
            holder.style.flexShrink = 0;
            if (text == "DBT")
                holder.Add(MakeDbtChip(text, DbtIndicator.TealColor, DbtIndicator.DbtTip(projectData, toggle), compact));
            else if (text == "Sync")
            {
                Label sync = MakeDbtChip(text, ToggleTweakStyle.Orange, DbtIndicator.SyncTip(projectData, toggle, fx), compact);
                sync.style.color = ToggleTweakStyle.DarkText;
                holder.Add(sync);
            }
            else
            {
                // Own FX layer: a plain grey "?" (no chip); the tooltip says why it is not in the DBT.
                Label why = ToggleTweakUi.MakeLabel("?", ToggleTweakStyle.Grey, FontStyle.Bold, flexShrink: 0, marginLeft: 4, marginRight: 4);
                why.tooltip = DbtIndicator.LayerReason(projectData, toggle, fx);
                holder.Add(why);
            }
            return holder;
        }
    }
}

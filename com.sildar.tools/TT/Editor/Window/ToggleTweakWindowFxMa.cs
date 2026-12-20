using System.Collections.Generic;
using System.Linq;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // FX Layers tab, the "Added at build by Modular Avatar" fold under the layer list: one row per Merge Animator that merges into the
    // picked playable layer (controller, add-on, layer count, "match avatar WD" note, ping and Animator buttons), and its layers
    // inside (same columns, owner "MA", no trash, no Write Defaults fix). Read only; both folds start closed (MaBuildParts).
    public partial class ToggleTweakWindow
    {
        private bool fxMaOpen;
        private readonly HashSet<string> fxMaOpenControllers = new HashSet<string>();   // controller asset paths or names
        private List<MaMergePart> fxMaParts = new List<MaMergePart>();

        // Reads the Merge Animators of the picked playable layer (called when the tab is built).
        private void LoadFxMaParts(string playableLabel)
        {
            fxMaParts = MaBuildParts.Parts(avatarRoot, playableLabel);
        }

        // The fold, or null when the avatar has no Merge Animator for this playable layer.
        private VisualElement BuildFxMaSection()
        {
            if (fxMaParts.Count == 0)
                return null;
            int layers = fxMaParts.Sum(p => p.rows.Count);
            var box = new VisualElement();
            box.style.flexShrink = 0;
            ToggleTweakUi.Margin(box, 6, 0, 2, 0);

            VisualElement bar = FxRowShell();
            bar.Add(FxFoldSlot(ToggleTweakUi.MakeFoldButton(!fxMaOpen, () =>
            {
                fxMaOpen = !fxMaOpen;
                RebuildFxList();
            })));
            Label title = ToggleTweakUi.MakeLabel("Added at build by Modular Avatar (" + CountText(fxMaParts.Count, "controller", "controllers")
                + ", " + CountText(layers, "layer", "layers") + ")");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            ToggleTweakUi.Flex(title, 1, 1);
            ToggleTweakUi.Ellipsis(title, true);
            title.tooltip = "Modular Avatar merges these controllers into the " + (fxMaParts[0].animator.layerType) + " layer when the avatar is built. "
                + "Read only: edit them where they come from.";
            bar.Add(title);
            box.Add(bar);
            if (!fxMaOpen)
                return box;

            foreach (MaMergePart part in fxMaParts)
                box.Add(BuildFxMaController(part));
            return box;
        }

        private VisualElement BuildFxMaController(MaMergePart part)
        {
            AnimatorController controller = part.animator.controller;
            string key = controller.name + "|" + part.animator.component.GetInstanceID();
            bool open = fxMaOpenControllers.Contains(key);
            var wrap = new VisualElement();
            wrap.style.flexShrink = 0;
            wrap.style.borderLeftWidth = FxBarWidth;
            wrap.style.borderLeftColor = ToggleTweakStyle.LightGrey;
            wrap.style.backgroundColor = ToggleTweakStyle.RowStripeA;

            VisualElement line = FxRowShell();
            if (part.rows.Count > 0)
                line.Add(FxFoldSlot(ToggleTweakUi.MakeFoldButton(!open, () =>
                {
                    if (!fxMaOpenControllers.Remove(key))
                        fxMaOpenControllers.Add(key);
                    RebuildFxList();
                })));
            else
                line.Add(FxFoldSlot(null));
            string addOn = string.IsNullOrEmpty(part.animator.addOn) ? "" : " (" + part.animator.addOn + ")";
            Label name = ToggleTweakUi.MakeLabel(controller.name + addOn + "  -  " + CountText(part.rows.Count, "layer", "layers")
                + (part.animator.matchAvatarWriteDefaults ? "  -  WD: match avatar" : ""));
            ToggleTweakUi.Flex(name, 1, 1);
            name.style.minWidth = 60;
            ToggleTweakUi.Ellipsis(name, true);
            name.tooltip = "Merge Animator on '" + part.animator.component.gameObject.name + "', path mode " + part.animator.pathMode + "."
                + (part.animator.matchAvatarWriteDefaults ? "\nMatch avatar WD: MA sets the Write Defaults of these states to the avatar's at build." : "");
            line.Add(name);
            line.Add(ToggleTweakUi.MakePingButton(() => controller, "Show the controller asset in the Project window."));
            line.Add(ToggleTweakUi.MakeSmallButton("Animator", "Open this controller in the Animator window.", () => OpenInAnimator(controller, -1, null), 4f, 16f));
            wrap.Add(line);

            if (open)
            {
                int stripe = 1;
                foreach (FxLayerRow row in part.rows)
                    wrap.Add(BuildFxMaLayerRow(row, stripe++));
            }
            return wrap;
        }

        private VisualElement BuildFxMaLayerRow(FxLayerRow row, int stripe)
        {
            VisualElement line = FxRowShell();
            line.style.backgroundColor = stripe % 2 == 0 ? ToggleTweakStyle.RowStripeA : ToggleTweakStyle.RowStripeB;
            line.style.paddingLeft = 4 + 20;
            line.Add(FxFoldSlot(null));
            Label name = ToggleTweakUi.MakeLabel(string.IsNullOrEmpty(row.name) ? "(no name)" : row.name);
            ToggleTweakUi.Flex(name, 1, 1);
            name.style.minWidth = 60;
            ToggleTweakUi.Ellipsis(name, true);
            name.tooltip = "Layer " + row.index + " of the merged controller.";
            line.Add(name);
            Label owner = FxCell("MA", FxOwnerWidth, TextAnchor.MiddleCenter);
            owner.style.color = ToggleTweakStyle.LightGrey;
            line.Add(owner);
            line.Add(FxCell(row.weight.ToString("0.##"), FxWeightWidth, TextAnchor.MiddleCenter));
            line.Add(FxCell(row.stateCount.ToString(), FxStatesWidth, TextAnchor.MiddleCenter));
            line.Add(BuildFxWdCell(row));
            return line;
        }
    }
}

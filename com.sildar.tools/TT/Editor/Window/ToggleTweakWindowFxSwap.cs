using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The swap clips panel of the FX Layers tab: opened from "Swap clips" in the state list of a creator layer of the TT_ FX copy.
    // One line per clip the layer uses, with an object field for the new clip, then "Swap" (asks first) and "Reset". Logic: Fx/ClipSwap.cs.
    public partial class ToggleTweakWindow
    {
        private const int FxSwapListMax = 60;

        private string fxSwapLayer;   // name of the layer whose panel is open; null = none (a name, not an index: a removed layer above shifts indexes)
        private readonly Dictionary<AnimationClip, AnimationClip> fxSwapMap = new Dictionary<AnimationClip, AnimationClip>();

        // After the rows are re-read: open rows and the swap panel of a layer that is gone drop out; their picked clips go too.
        private void ForgetGoneFxLayers()
        {
            fxOpenRows.RemoveWhere(n => !fxRows.Any(r => (r.name ?? "") == n));
            if (fxSwapLayer != null && !fxRows.Any(r => (r.name ?? "") == fxSwapLayer))
            {
                fxSwapLayer = null;
                fxSwapMap.Clear();
            }
        }

        // The "Swap clips" button in the state list: opens or closes the panel of this layer.
        private Button BuildFxSwapButton(FxLayerRow row, bool leftAlone)
        {
            string layerName = row.name ?? "";
            Button button = ToggleTweakUi.MakeSmallButton("Swap clips", "Replace a clip with another one in the states of this layer.", () =>
            {
                fxSwapLayer = fxSwapLayer == layerName ? null : layerName;
                fxSwapMap.Clear();
                RebuildFxList();
            }, 4f);
            button.SetEnabled(!leftAlone);
            if (leftAlone)
                button.tooltip = "Toggle Tweak layers keep their clips (Apply rebuilds them).";
            return button;
        }

        // The panel under the buttons.
        private VisualElement BuildFxSwapPanel(FxLayerRow row)
        {
            var box = new VisualElement();
            box.style.flexShrink = 0;
            ToggleTweakUi.Pad(box, 0, 2, 2, 0);
            List<FxClipUse> clips = ClipSwap.ClipsOf(fxController, projectData, row.index);
            if (clips.Count == 0)
            {
                box.Add(ToggleTweakUi.MakeLabel("This layer uses no clips.", ToggleTweakStyle.LightGrey, null, true));
                return box;
            }
            int shown = 0;
            foreach (FxClipUse use in clips)
            {
                if (++shown > FxSwapListMax)
                {
                    box.Add(ToggleTweakUi.MakeLabel("... " + (clips.Count - FxSwapListMax) + " more clips not listed.", ToggleTweakStyle.LightGrey, null, true));
                    break;
                }
                AnimationClip clip = use.clip;
                var line = new VisualElement();
                ToggleTweakUi.Row(line);
                line.style.flexShrink = 0;
                Label name = ToggleTweakUi.MakeLabel(clip.name);
                ToggleTweakUi.Flex(name, 1, 1);
                name.style.minWidth = 60;
                ToggleTweakUi.Ellipsis(name, true);
                name.tooltip = clip.name + "\n" + AssetDatabase.GetAssetPath(clip);
                line.Add(name);
                string usesText = use.uses + (use.uses == 1 ? " use" : " uses");
                if (use.lockedUses > 0)
                    usesText += " + " + use.lockedUses + " locked";
                Label count = ToggleTweakUi.MakeLabel(usesText, ToggleTweakStyle.LightGrey);
                count.tooltip = use.lockedUses > 0 ? "Locked uses are in a blend tree saved as its own file or shared with a Toggle Tweak layer: left as it is." : "States and blend tree children that use this clip.";
                ToggleTweakUi.SizeFixed(count, 90f);
                count.style.flexShrink = 0;
                line.Add(count);
                var field = new ObjectField { objectType = typeof(AnimationClip), allowSceneObjects = false };
                AnimationClip current;
                field.SetValueWithoutNotify(fxSwapMap.TryGetValue(clip, out current) ? current : null);
                field.tooltip = "The new clip for " + clip.name + ".";
                field.style.width = 150;
                field.style.flexShrink = 0;
                field.RegisterValueChangedCallback(evt =>
                {
                    var picked = evt.newValue as AnimationClip;
                    if (picked == null || picked == clip) fxSwapMap.Remove(clip); else fxSwapMap[clip] = picked;
                });
                line.Add(field);
                box.Add(line);
            }
            var buttons = new VisualElement();
            ToggleTweakUi.Row(buttons);
            buttons.style.flexShrink = 0;
            buttons.style.marginTop = 2;
            string layerName = row.name ?? "";
            buttons.Add(ToggleTweakUi.MakeSmallButton("Swap", "Replace the clips you picked (asks first).", () => ConfirmFxSwap(layerName), 0f));
            buttons.Add(ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Reset", "Forget the clips you picked.", () =>
            {
                fxSwapMap.Clear();
                RebuildFxList();
            }, 4f), "rotate-ccw", "Reset"));
            box.Add(buttons);
            return box;
        }

        private void ConfirmFxSwap(string layerName)
        {
            if (!FxCanWriteWd())
                return;
            FxLayerRow layerRow = fxRows.FirstOrDefault(r => (r.name ?? "") == layerName);
            if (layerRow == null)
            {
                fxSwapLayer = null;
                fxSwapMap.Clear();
                fxMessage = "That layer is gone.";
                RebuildContent();
                return;
            }
            int layerIndex = layerRow.index;
            FxSwapPlan plan = ClipSwap.Plan(fxController, projectData, fxSwapMap, layerIndex);
            if (plan.replacements == 0)
            {
                fxMessage = fxSwapMap.Count == 0 ? "Pick a new clip first." : "Nothing to change: no writable state uses the clips you picked.";
                RebuildContent();
                return;
            }
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, ClipSwap.ConfirmText(plan, fxSwapMap), "Swap", "Cancel"))
                return;
            FxSwapResult result = ClipSwap.Swap(fxController, projectData, fxSwapMap, layerIndex);
            fxMessage = ClipSwap.ResultText(result);
            if (result.ok)
                fxSwapMap.Clear();
            RebuildContent();
        }
    }
}

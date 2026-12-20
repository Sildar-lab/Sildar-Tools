using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The Write Defaults parts of the FX Layers tab: a "Write Defaults" box with "Set all on / off" for the TT_ FX copy, and the
    // state list of one layer (folded open from its row) with warnings, "View" and per-layer set buttons. Logic: Fx/WriteDefaultsFix.cs.
    public partial class ToggleTweakWindow
    {
        private const int FxStateListMax = 150;

        private bool fxSkipDirect = true;

        // The controller can be written: it is the FX one and a TT_ copy.
        private bool FxCanWriteWd()
        {
            return fxIsFx && fxController != null && AvatarCopies.IsTtCopy(fxController);
        }

        // The "Write Defaults" box under the totals: counts, "Skip direct blend trees", "Set all WD on", "Set all WD off".
        private VisualElement BuildFxWdBox()
        {
            var box = new VisualElement();
            box.style.flexShrink = 0;
            box.style.marginTop = 4;
            int on = fxRows.Count(r => r.writeDefaults == FxWriteDefaults.On);
            int off = fxRows.Count(r => r.writeDefaults == FxWriteDefaults.Off);
            int mixed = fxRows.Count(r => r.writeDefaults == FxWriteDefaults.Mixed);
            bool vrcFury = HasVrcFury();
            var status = new VisualElement();
            ToggleTweakUi.Row(status);
            status.style.flexShrink = 0;
            status.tooltip = "Set Write Defaults on every state of the creator layers in the TT_ FX copy. Toggle Tweak layers keep their own.";
            status.Add(ToggleTweakUi.MakeDotSlot(ToggleTweakUi.MakeStatusDot(FxWdDotColor(on, off, mixed, vrcFury), FxWdDotTooltip(on, off, mixed, vrcFury))));
            Label title = ToggleTweakUi.MakeLabel("Write Defaults");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            status.Add(title);
            Label counts = ToggleTweakUi.MakeLabel(on + " on, " + off + " off, " + mixed + " mixed",
                FxWdDotColor(on, off, mixed, vrcFury) == ToggleTweakStyle.Orange ? ToggleTweakStyle.WarningText : ToggleTweakStyle.LightGrey);
            counts.style.marginLeft = 8;
            status.Add(counts);
            box.Add(status);

            var line = new VisualElement();
            ToggleTweakUi.Row(line);
            line.style.flexWrap = Wrap.Wrap;
            line.style.flexShrink = 0;
            line.style.marginTop = 2;
            bool canWrite = FxCanWriteWd();
            Button setOn = ToggleTweakUi.MakeSmallButton("Set all WD on", "Turn Write Defaults on for every state of the creator layers (asks first).",
                () => ConfirmFxSetWd(true, -1), 0f);
            Button setOff = ToggleTweakUi.MakeSmallButton("Set all WD off", "Turn Write Defaults off for every state of the creator layers (asks first).",
                () => ConfirmFxSetWd(false, -1), 4f);
            setOn.SetEnabled(canWrite);
            setOff.SetEnabled(canWrite);
            if (!canWrite)
            {
                string why = "Make the TT_ copies first (Settings): the creator's own controller is never changed.";
                setOn.tooltip = why;
                setOff.tooltip = why;
            }
            line.Add(setOn);
            line.Add(setOff);
            Toggle skip = ToggleTweakUi.MakeLabeledCheck("Skip direct blend trees", fxSkipDirect,
                "Leave states with a direct blend tree as they are (they usually need Write Defaults on).");
            skip.style.marginLeft = 8;
            skip.RegisterValueChangedCallback(evt => fxSkipDirect = evt.newValue);
            line.Add(skip);
            box.Add(line);
            if (!canWrite)
                box.Add(ToggleTweakUi.MakeLabel("Read only here: this controller is not a TT_ copy.", ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 2f));
            return box;
        }

        // The Write Defaults dot: green when every layer with states is on, or every one off; orange when layers differ or a layer
        // mixes (yellow with VRCFury, whose Fix Write Defaults evens them out at upload).
        internal static Color FxWdDotColor(int on, int off, int mixed, bool vrcFury)
        {
            if (mixed == 0 && (on == 0 || off == 0))
                return ToggleTweakStyle.Green;
            return vrcFury ? ToggleTweakStyle.Yellow : ToggleTweakStyle.Orange;
        }

        internal static string FxWdDotTooltip(int on, int off, int mixed, bool vrcFury)
        {
            if (mixed == 0 && (on == 0 || off == 0))
                return "Every layer uses the same Write Defaults.";
            string why = mixed > 0 ? "Some layers mix Write Defaults on and off." : "Some layers use Write Defaults on, others off.";
            return why + (vrcFury ? " VRCFury's Fix Write Defaults evens them out at upload." : " That can make states jump or hide things on the first frame: use Set all WD on or off.");
        }

        // Asks, then writes. layerIndex < 0 = all creator layers.
        private void ConfirmFxSetWd(bool on, int layerIndex)
        {
            if (!FxCanWriteWd())
                return;
            FxWdPlan plan = WriteDefaultsFix.Plan(fxController, projectData, on, fxSkipDirect, layerIndex);
            if (plan.willChange == 0)
            {
                fxMessage = plan.layers == 0
                    ? "Nothing to change: Toggle Tweak and synced layers keep their own Write Defaults."
                    : "Nothing to change: Write Defaults is already " + (on ? "on" : "off") + " there.";
                RebuildContent();
                return;
            }
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    WriteDefaultsFix.ConfirmText(plan, on, HasVrcFury(), fxSkipDirect), "Set", "Cancel"))
                return;
            FxWdResult result = WriteDefaultsFix.SetAll(fxController, projectData, on, fxSkipDirect, layerIndex);
            fxMessage = WriteDefaultsFix.ResultText(result, on);
            RebuildContent();
        }

        // The state list of one layer: warnings, per-layer set buttons (creator layers of the TT_ copy), then one line per state.
        private VisualElement BuildFxStateList(FxLayerRow row)
        {
            var box = new VisualElement();
            box.style.flexShrink = 0;
            ToggleTweakUi.Pad(box, 0, 4, 2, 24);
            List<FxStateRow> states = WriteDefaultsFix.StatesOf(fxController, row.index);
            if (states.Count == 0)
                return box;
            foreach (string warning in WriteDefaultsFix.Warnings(states))
                box.Add(ToggleTweakUi.MakeLabel(warning, ToggleTweakStyle.WarningText, null, true));

            bool leftAlone = row.owner != FxLayerOwner.Creator;
            if (FxCanWriteWd())
            {
                var buttons = new VisualElement();
                ToggleTweakUi.Row(buttons);
                buttons.style.flexShrink = 0;
                int index = row.index;
                Button on = ToggleTweakUi.MakeSmallButton("This layer WD on", "Turn Write Defaults on for the states of this layer.",
                    () => ConfirmFxSetWd(true, index), 0f);
                Button off = ToggleTweakUi.MakeSmallButton("This layer WD off", "Turn Write Defaults off for the states of this layer.",
                    () => ConfirmFxSetWd(false, index), 4f);
                on.SetEnabled(!leftAlone);
                off.SetEnabled(!leftAlone);
                if (leftAlone)
                {
                    on.tooltip = "Toggle Tweak layers keep their own Write Defaults (Apply rebuilds them).";
                    off.tooltip = on.tooltip;
                }
                buttons.Add(on);
                buttons.Add(off);
                buttons.Add(BuildFxSwapButton(row, leftAlone));
                box.Add(buttons);
                if (fxSwapLayer == (row.name ?? "") && !leftAlone)
                    box.Add(BuildFxSwapPanel(row));
            }

            int shown = 0;
            foreach (FxStateRow s in states)
            {
                if (++shown > FxStateListMax)
                {
                    box.Add(ToggleTweakUi.MakeLabel("... " + (states.Count - FxStateListMax) + " more states not listed.", ToggleTweakStyle.LightGrey, null, true));
                    break;
                }
                var line = new VisualElement();
                ToggleTweakUi.Row(line);
                line.style.flexShrink = 0;
                Label name = ToggleTweakUi.MakeLabel(s.path);
                ToggleTweakUi.Flex(name, 1, 1);
                name.style.minWidth = 60;
                ToggleTweakUi.Ellipsis(name, true);
                name.tooltip = s.path + (s.noMotion ? "\nNo motion." : "\nMotion: " + s.motion + (s.directBlendTree ? " (direct blend tree)" : ""));
                line.Add(name);
                Label motion = ToggleTweakUi.MakeLabel(s.noMotion ? "no motion" : s.motion, s.noMotion ? ToggleTweakStyle.WarningText : ToggleTweakStyle.LightGrey);
                ToggleTweakUi.Flex(motion, 1, 1);
                motion.style.minWidth = 40;
                ToggleTweakUi.Ellipsis(motion, true);
                line.Add(motion);
                Label wd = ToggleTweakUi.MakeLabel(s.writeDefaults ? "WD on" : "WD off");
                ToggleTweakUi.SizeFixed(wd, 48f);
                wd.style.flexShrink = 0;
                line.Add(wd);
                AnimatorState state = s.state;
                line.Add(ToggleTweakUi.MakeSmallButton("View", "Select this state: the Inspector shows its Write Defaults and the rest.",
                    () => Selection.activeObject = state, 2f, 16f));
                box.Add(line);
            }
            return box;
        }
    }
}

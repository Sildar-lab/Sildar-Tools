using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The merge panel of the FX Layers tab: "Merge controller" in the layer picker row's view switch opens it (TT_ FX copy only). Pick a controller and a suffix
    // for clashing names; per parameter a new name and whether it goes to the Expression Parameters (synced or not). "Merge" asks first with
    // the layers, parameters and sync bits and refuses over 256 bits. Logic: Fx/ControllerMerge.cs; FxMergeRun below joins the merge and the
    // Expression Parameters add into one Undo step.
    public partial class ToggleTweakWindow
    {
        private const float FxMergeTypeWidth = 44f;
        private const float FxMergeNameWidth = 130f;
        private const int FxMergeListMax = 80;

        private bool fxMergeOpen;
        private AnimatorController fxMergeSource;
        private string fxMergeSuffix = "_2";
        private readonly Dictionary<string, string> fxMergeRenames = new Dictionary<string, string>();
        private readonly HashSet<string> fxMergeLeftOut = new HashSet<string>();     // source names not added to the Expression Parameters
        private readonly HashSet<string> fxMergeUnsynced = new HashSet<string>();    // source names added with Synced off

        private void ResetFxMerge(AnimatorController source)
        {
            fxMergeSource = source;
            fxMergeRenames.Clear();
            fxMergeLeftOut.Clear();
            fxMergeUnsynced.Clear();
        }

        // The panel under the layer picker row.
        private VisualElement BuildFxMergePanel()
        {
            VisualElement box = ToggleTweakUi.MakeSettingsSection("Merge controller",
                "Copy the layers, states and parameters of another controller into the TT_ FX copy. The other controller is only read.");

            var pickLine = new VisualElement();
            ToggleTweakUi.Row(pickLine);
            pickLine.style.flexShrink = 0;
            var field = new ObjectField { objectType = typeof(AnimatorController), allowSceneObjects = false };
            field.SetValueWithoutNotify(fxMergeSource);
            field.tooltip = "The controller to copy from.";
            ToggleTweakUi.Flex(field, 1, 1);
            field.RegisterValueChangedCallback(evt =>
            {
                ResetFxMerge(evt.newValue as AnimatorController);
                RebuildContent();
            });
            pickLine.Add(ToggleTweakUi.MakeLabel("Controller"));
            pickLine.Add(field);
            var suffix = new TextField { value = fxMergeSuffix, isDelayed = true };
            suffix.tooltip = "Added to a layer or parameter name the FX controller already has.";
            suffix.style.width = 60;
            suffix.style.flexShrink = 0;
            suffix.RegisterValueChangedCallback(evt =>
            {
                fxMergeSuffix = string.IsNullOrEmpty(evt.newValue) ? "_2" : evt.newValue;
                fxMergeRenames.Clear();
                RebuildContent();
            });
            pickLine.Add(ToggleTweakUi.MakeLabel("Suffix", null, null, false, null, null, null, 6f));
            pickLine.Add(suffix);
            box.Add(pickLine);

            FxMergePlan plan = fxMergeSource != null ? ControllerMerge.Plan(fxController, fxMergeSource, fxMergeSuffix, fxMergeRenames) : null;
            if (plan == null)
                box.Add(ToggleTweakUi.MakeLabel("Pick a controller to merge.", ToggleTweakStyle.LightGrey, null, true));
            else if (plan.error.Length > 0)
                box.Add(ToggleTweakUi.MakeLabel(plan.error, ToggleTweakStyle.WarningText, null, true));
            else
                BuildFxMergeDetails(box, plan);

            var buttons = new VisualElement();
            ToggleTweakUi.Row(buttons);
            buttons.style.flexShrink = 0;
            buttons.style.marginTop = 3;
            Button merge = ToggleTweakUi.MakeSmallButton("Merge", "Copy the layers and parameters into the TT_ FX copy (asks first).", ConfirmFxMerge, 0f);
            merge.SetEnabled(plan != null && plan.error.Length == 0 && plan.layers.Count > 0 && !plan.parameters.Any(p => p.conflict));
            buttons.Add(merge);
            buttons.Add(ToggleTweakUi.MakeSmallButton("Cancel", "Close the merge panel.", () =>
            {
                fxMergeOpen = false;
                ResetFxMerge(null);
                RebuildContent();
            }, 4f));
            box.Add(buttons);
            return box;
        }

        // Totals, one line per parameter (new name, Expression param, Synced) and the sync bits.
        private void BuildFxMergeDetails(VisualElement box, FxMergePlan plan)
        {
            box.Add(ToggleTweakUi.MakeLabel(plan.layers.Count + (plan.layers.Count == 1 ? " layer" : " layers") + " (" + plan.states +
                (plan.states == 1 ? " state" : " states") + "), " + plan.ParametersToAdd + (plan.ParametersToAdd == 1 ? " new parameter" : " new parameters") +
                (plan.layersRenamed > 0 ? ", " + plan.layersRenamed + " layer name(s) get the suffix" : "") + ".",
                ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 2f));

            VRCExpressionParameters asset = FxExpressionParameters();
            string refusal = ParameterEdit.AssetRefusal(asset);
            if (refusal != null && plan.parameters.Any(FxMergeRun.Expressible))
                box.Add(ToggleTweakUi.MakeLabel(refusal + " The parameters go to the controller only.", ToggleTweakStyle.WarningText, null, true));

            int shown = 0;
            foreach (FxMergeParam p in plan.parameters)
            {
                if (++shown > FxMergeListMax)
                {
                    box.Add(ToggleTweakUi.MakeLabel("... " + (plan.parameters.Count - FxMergeListMax) + " more parameters not listed.", ToggleTweakStyle.LightGrey, null, true));
                    break;
                }
                box.Add(BuildFxMergeParamLine(p, asset, refusal == null));
            }

            if (refusal == null)
            {
                List<ParameterEdit.NewParameter> items = FxMergeRun.ExpressionItems(plan, fxMergeLeftOut, fxMergeUnsynced);
                int now = asset.CalcTotalCost();
                int total = ParameterEdit.CostAfterAdd(asset, items, true);
                int max = VRCExpressionParameters.MAX_PARAMETER_COST;
                box.Add(ToggleTweakUi.MakeLabel("Sync budget: " + now + " now, " + total + " of " + max + " after the merge." +
                    (total > max ? " Too many: uncheck some Expression param or Synced boxes." : ""),
                    total > max ? ToggleTweakStyle.WarningText : ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 2f));
            }
        }

        private VisualElement BuildFxMergeParamLine(FxMergeParam p, VRCExpressionParameters asset, bool canAdd)
        {
            var line = new VisualElement();
            ToggleTweakUi.Row(line);
            line.style.flexShrink = 0;
            Label name = ToggleTweakUi.MakeLabel(p.source, p.conflict ? ToggleTweakStyle.WarningText : (Color?)null);
            ToggleTweakUi.Flex(name, 1, 1);
            name.style.minWidth = 60;
            ToggleTweakUi.Ellipsis(name, true);
            name.tooltip = p.conflict ? p.target + " already exists with another type (or is used twice). Pick another name." : p.source;
            line.Add(name);
            Label type = ToggleTweakUi.MakeLabel(p.type.ToString(), ToggleTweakStyle.LightGrey);
            ToggleTweakUi.SizeFixed(type, FxMergeTypeWidth);
            type.style.flexShrink = 0;
            line.Add(type);

            if (p.builtIn || (p.exists && !p.conflict))
            {
                Label shared = ToggleTweakUi.MakeLabel(p.builtIn ? (p.exists ? "built-in, shared" : "built-in") : "shared: " + p.target, ToggleTweakStyle.LightGrey);
                shared.tooltip = p.builtIn ? "A VRChat built-in parameter keeps its name." : "The FX controller already has this name and type: both use it.";
                ToggleTweakUi.SizeFixed(shared, FxMergeNameWidth);
                ToggleTweakUi.Ellipsis(shared, true);
                shared.style.flexShrink = 0;
                line.Add(shared);
            }
            else
            {
                var rename = new TextField { value = p.target, isDelayed = true };
                rename.tooltip = "The name in the FX controller after the merge.";
                rename.style.width = FxMergeNameWidth;
                rename.style.flexShrink = 0;
                string source = p.source;
                rename.RegisterValueChangedCallback(evt =>
                {
                    if (string.IsNullOrEmpty(evt.newValue) || evt.newValue == source) fxMergeRenames.Remove(source); else fxMergeRenames[source] = evt.newValue;
                    RebuildContent();
                });
                line.Add(rename);
            }

            bool expressible = FxMergeRun.Expressible(p);
            bool already = expressible && asset != null && asset.FindParameter(p.target) != null;
            Toggle add = ToggleTweakUi.MakeLabeledCheck("Expression param", expressible && !already && !fxMergeLeftOut.Contains(p.source));
            add.style.marginLeft = 6;
            add.SetEnabled(canAdd && expressible && !already);
            add.tooltip = !expressible ? (p.type == AnimatorControllerParameterType.Trigger ? "A trigger cannot be an Expression parameter." : "Not a new parameter.")
                : already ? "Already in the Expression Parameters." : "Add it to the Expression Parameters, so a menu or OSC can set it.";
            string key = p.source;
            add.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue) fxMergeLeftOut.Remove(key); else fxMergeLeftOut.Add(key);
                RebuildContent();
            });
            line.Add(add);
            Toggle synced = ToggleTweakUi.MakeLabeledCheck("Synced", add.value && !fxMergeUnsynced.Contains(p.source));
            synced.style.marginLeft = 6;
            synced.SetEnabled(add.enabledSelf && add.value);
            synced.tooltip = "Send it to other players (costs sync bits).";
            synced.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue) fxMergeUnsynced.Remove(key); else fxMergeUnsynced.Add(key);
                RebuildContent();
            });
            line.Add(synced);
            return line;
        }

        private VRCExpressionParameters FxExpressionParameters()
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            return descriptor != null ? descriptor.expressionParameters : null;
        }

        private void ConfirmFxMerge()
        {
            if (!FxCanWriteWd() || fxMergeSource == null)
                return;
            FxMergePlan plan = ControllerMerge.Plan(fxController, fxMergeSource, fxMergeSuffix, fxMergeRenames);
            if (plan.error.Length > 0)
            {
                fxMessage = plan.error;
                RebuildContent();
                return;
            }
            VRCExpressionParameters asset = FxExpressionParameters();
            List<ParameterEdit.NewParameter> items = ParameterEdit.AssetRefusal(asset) == null
                ? FxMergeRun.ExpressionItems(plan, fxMergeLeftOut, fxMergeUnsynced) : new List<ParameterEdit.NewParameter>();
            string refusal = FxMergeRun.ExpressionRefusal(asset, items);
            if (refusal != null)
            {
                fxMessage = refusal;
                RebuildContent();
                return;
            }
            string text = ControllerMerge.ConfirmText(plan, fxMergeSource.name);
            if (items.Count > 0)
                text += "\n\n" + items.Count + (items.Count == 1 ? " parameter goes" : " parameters go") + " to the Expression Parameters (" +
                    ParameterEdit.CostAfterAdd(asset, items, true) + " of " + VRCExpressionParameters.MAX_PARAMETER_COST + " sync bits after).";
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Merge", "Cancel"))
                return;
            int added;
            FxMergeResult result = FxMergeRun.Run(fxController, fxMergeSource, projectData, fxMergeSuffix, fxMergeRenames, asset, items, out added);
            fxMessage = ControllerMerge.ResultText(result);
            if (result.ok && added > 0)
                fxMessage += " Added " + added + (added == 1 ? " parameter" : " parameters") + " to the Expression Parameters.";
            if (result.ok)
            {
                fxMergeOpen = false;
                ResetFxMerge(null);
            }
            RebuildContent();
        }
    }

    // The merge plus the Expression Parameters add, as one Undo step (the panel above and the tests use it).
    internal static class FxMergeRun
    {
        // A new parameter the merge adds that can be an Expression parameter (not built-in, not shared, not a trigger).
        internal static bool Expressible(FxMergeParam p)
        {
            return p != null && !p.builtIn && !p.exists && !p.conflict && p.type != AnimatorControllerParameterType.Trigger;
        }

        internal static VRCExpressionParameters.ValueType ExpressionType(AnimatorControllerParameterType type)
        {
            switch (type)
            {
                case AnimatorControllerParameterType.Int: return VRCExpressionParameters.ValueType.Int;
                case AnimatorControllerParameterType.Float: return VRCExpressionParameters.ValueType.Float;
                default: return VRCExpressionParameters.ValueType.Bool;
            }
        }

        // The Expression Parameters entries for a plan, under their new names: every expressible parameter except those left out.
        internal static List<ParameterEdit.NewParameter> ExpressionItems(FxMergePlan plan, ICollection<string> leftOut, ICollection<string> unsynced)
        {
            var items = new List<ParameterEdit.NewParameter>();
            foreach (FxMergeParam p in plan.parameters)
            {
                if (!Expressible(p) || (leftOut != null && leftOut.Contains(p.source)))
                    continue;
                float value = p.type == AnimatorControllerParameterType.Int ? p.defaultInt
                    : p.type == AnimatorControllerParameterType.Float ? p.defaultFloat : (p.defaultBool ? 1f : 0f);
                items.Add(new ParameterEdit.NewParameter
                {
                    name = p.target, type = ExpressionType(p.type), synced = unsynced == null || !unsynced.Contains(p.source), defaultValue = value
                });
            }
            return items;
        }

        // Why the Expression Parameters part may not run (null = it may): checked before the merge, so a refusal changes nothing.
        internal static string ExpressionRefusal(VRCExpressionParameters asset, IList<ParameterEdit.NewParameter> items)
        {
            if (items == null || items.Count == 0)
                return null;
            string refusal = ParameterEdit.AssetRefusal(asset);
            if (refusal != null)
                return refusal + " Nothing was changed.";
            int total = ParameterEdit.CostAfterAdd(asset, items, true);
            int max = VRCExpressionParameters.MAX_PARAMETER_COST;
            return total > max ? "The merge would use " + total + " of " + max + " sync bits. Uncheck some Expression param or Synced boxes. Nothing was changed." : null;
        }

        // Merges source into the TT_ controller, then adds the items to the Expression Parameters; Ctrl+Z undoes both at once.
        internal static FxMergeResult Run(AnimatorController target, AnimatorController source, ToggleTweakProjectData project, string suffix,
            IDictionary<string, string> renames, VRCExpressionParameters asset, IList<ParameterEdit.NewParameter> items, out int added, string backupRoot = null)
        {
            added = 0;
            string refusal = ExpressionRefusal(asset, items);
            if (refusal != null)
                return new FxMergeResult { error = refusal };
            FxMergeResult result = ControllerMerge.Merge(target, source, project, suffix, renames, backupRoot);
            if (!result.ok || result.layersAdded == 0 || items == null || items.Count == 0)
                return result;
            int group = Undo.GetCurrentGroup();     // the merge's group
            int before = asset.parameters != null ? asset.parameters.Length : 0;
            string problem = ParameterEdit.AddParameters(asset, items, true, true);
            Undo.SetCurrentGroupName("Merge controller");   // before the collapse: after it, the name opens an empty Undo step in front
            Undo.CollapseUndoOperations(group);
            if (problem != null)
            {
                result.error = problem;
                Debug.LogWarning("Toggle Tweak: merge done, but the Expression Parameters were not changed: " + problem);
            }
            added = (asset.parameters != null ? asset.parameters.Length : 0) - before;
            return result;
        }
    }
}

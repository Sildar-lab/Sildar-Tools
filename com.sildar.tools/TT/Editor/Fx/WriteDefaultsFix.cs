using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Write Defaults list and fix (FX Layers tab): the states of a layer with their motion and Write Defaults, the warnings
    // (mixed, no motion, direct blend tree), and "set all on / off" on the TT_ FX copy. TT-owned layers (cards, old option
    // layers, the combined DBT layer, presets, rules, vector defaults) and synced layers are never written: Apply (Apply rules for
    // the rule layers) rebuilds them with its own Write Defaults and the DBT layer needs it on. Direct blend tree states are skipped unless asked, and "off"
    // never writes an additive layer (it needs Write Defaults on). A copy of the controller goes to the Trash folder
    // first, then one Undo group writes the states. Only a TT_ copy is ever written, never the creator's original.
    internal sealed class FxStateRow
    {
        public AnimatorState state;
        public string path = "";        // sub state machines in front of the name: "Sub/State"
        public string motion = "";      // clip or blend tree name, "" when none
        public bool writeDefaults;
        public bool noMotion;
        public bool directBlendTree;    // the motion is a Direct blend tree (usually needs Write Defaults on)
    }

    internal sealed class FxWdPlan
    {
        public int layers;              // layers that are written
        public int willChange;          // states whose value changes
        public int alreadySet;          // states that already have the value
        public int skippedTtLayers;     // layers left to Apply (TT card, old option layer, DBT, preset, rule, vector defaults)
        public int skippedSynced;       // synced layers (they use the states of another layer)
        public int skippedDirect;       // direct blend tree states left as they are
        public int skippedAdditive;     // additive layers left as they are (only when setting off)
    }

    internal sealed class FxWdResult
    {
        public bool ok;
        public int changed;
        public string backup = "";
        public string error = "";
    }

    internal static class WriteDefaultsFix
    {
        // The states of a layer, sub state machines included (path "Sub/State").
        public static List<FxStateRow> StatesOf(AnimatorController controller, int layerIndex)
        {
            var rows = new List<FxStateRow>();
            if (controller == null || layerIndex < 0 || layerIndex >= controller.layers.Length)
                return rows;
            Collect(controller.layers[layerIndex].stateMachine, "", rows, new HashSet<AnimatorStateMachine>());
            return rows;
        }

        private static void Collect(AnimatorStateMachine machine, string prefix, List<FxStateRow> rows, HashSet<AnimatorStateMachine> seen)
        {
            if (machine == null || !seen.Add(machine))
                return;
            foreach (ChildAnimatorState cs in machine.states)
            {
                AnimatorState s = cs.state;
                if (s == null) continue;
                var tree = s.motion as BlendTree;
                rows.Add(new FxStateRow
                {
                    state = s,
                    path = prefix + s.name,
                    motion = s.motion != null ? s.motion.name : "",
                    writeDefaults = s.writeDefaultValues,
                    noMotion = s.motion == null,
                    directBlendTree = tree != null && tree.blendType == BlendTreeType.Direct
                });
            }
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                Collect(sub.stateMachine, prefix + (sub.stateMachine != null ? sub.stateMachine.name : "") + "/", rows, seen);
        }

        // Warnings for the states of one layer (empty list = nothing to say).
        public static List<string> Warnings(IList<FxStateRow> rows)
        {
            var list = new List<string>();
            if (rows == null || rows.Count == 0)
                return list;
            int on = rows.Count(r => r.writeDefaults);
            if (on > 0 && on < rows.Count)
                list.Add("Write Defaults is mixed: " + on + " on, " + (rows.Count - on) + " off.");
            int none = rows.Count(r => r.noMotion);
            if (none > 0)
                list.Add(none + (none == 1 ? " state has" : " states have") + " no motion.");
            int direct = rows.Count(r => r.directBlendTree);
            if (direct > 0)
                list.Add(direct + (direct == 1 ? " state uses" : " states use") + " a direct blend tree (these usually need Write Defaults on).");
            return list;
        }

        // True for a layer that Set all never writes: not a creator layer, or a synced layer.
        internal static bool IsLeftAlone(AnimatorControllerLayer layer, ToggleTweakProjectData project, out bool synced)
        {
            synced = layer.syncedLayerIndex >= 0;
            ToggleConfiguration card;
            FxLayerOwner owner = FxLayerOwners.OwnerOf(project, layer.name, out card);
            return synced || owner != FxLayerOwner.Creator;
        }

        // True for an additive layer when setting off: it needs Write Defaults on, so "off" leaves it as it is.
        internal static bool IsAdditiveSkipped(AnimatorControllerLayer layer, bool on)
        {
            return !on && layer.blendingMode == AnimatorLayerBlendingMode.Additive;
        }

        // What Set all would do. layerIndex < 0 = every layer; otherwise that one layer (a TT-owned layer gives zero layers).
        public static FxWdPlan Plan(AnimatorController controller, ToggleTweakProjectData project, bool on, bool skipDirect, int layerIndex = -1)
        {
            var plan = new FxWdPlan();
            if (controller == null)
                return plan;
            AnimatorControllerLayer[] layers = controller.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layerIndex >= 0 && i != layerIndex)
                    continue;
                bool synced;
                if (IsLeftAlone(layers[i], project, out synced))
                {
                    if (synced) plan.skippedSynced++; else plan.skippedTtLayers++;
                    continue;
                }
                if (IsAdditiveSkipped(layers[i], on))
                {
                    plan.skippedAdditive++;
                    continue;
                }
                plan.layers++;
                foreach (FxStateRow r in StatesOf(controller, i))
                {
                    if (skipDirect && r.directBlendTree)
                    {
                        plan.skippedDirect++;
                        continue;
                    }
                    if (r.writeDefaults == on) plan.alreadySet++; else plan.willChange++;
                }
            }
            return plan;
        }

        // The words of the confirm dialog.
        internal static string ConfirmText(FxWdPlan plan, bool on, bool vrcFury, bool skipDirect)
        {
            string value = on ? "on" : "off";
            string text = "Set Write Defaults " + value + " on " + plan.willChange + (plan.willChange == 1 ? " state" : " states") +
                " in " + plan.layers + (plan.layers == 1 ? " layer" : " layers") + " of the TT_ FX copy?";
            if (plan.skippedTtLayers > 0)
                text += "\n\nToggle Tweak layers (" + plan.skippedTtLayers + ": cards, presets, rules, DBT) keep their own Write Defaults: Apply (or Apply rules) rebuilds them, and the combined DBT layer needs it on.";
            if (plan.skippedSynced > 0)
                text += "\nSynced layers (" + plan.skippedSynced + ") use the states of the layer they sync and are left alone.";
            if (skipDirect && plan.skippedDirect > 0)
                text += "\nStates with a direct blend tree (" + plan.skippedDirect + ") are left as they are.";
            if (plan.skippedAdditive > 0)
                text += "\nAdditive layers (" + plan.skippedAdditive + ") are left as they are: they need Write Defaults on.";
            if (vrcFury)
                text += "\n\nVRCFury is on this avatar: its Fix Write Defaults can make this even at upload, so this may not be needed.";
            text += "\n\nA copy of the controller goes to the Trash folder first. Ctrl+Z also undoes it.";
            return text;
        }

        // The message when Set all has no state to write.
        internal static string NothingText(FxWdPlan plan, bool on)
        {
            if (plan.layers > 0)
                return "Nothing to change: Write Defaults is already " + (on ? "on" : "off") + " there.";
            if (plan.skippedAdditive > 0)
                return "Nothing to change: additive layers are left as they are, they need Write Defaults on.";
            return "Nothing to change: Toggle Tweak and synced layers keep their own Write Defaults.";
        }

        // Writes Write Defaults on or off. Refuses a controller that is not a TT_ copy. backupRoot: folder for the controller copy
        // (null = the Trash folder of the project).
        public static FxWdResult SetAll(AnimatorController controller, ToggleTweakProjectData project, bool on, bool skipDirect,
            int layerIndex = -1, string backupRoot = null)
        {
            var result = new FxWdResult();
            if (controller == null)
            {
                result.error = "No FX controller.";
                return result;
            }
            string path = AssetDatabase.GetAssetPath(controller);
            if (string.IsNullOrEmpty(path) || !AvatarCopies.IsTtCopy(controller))
            {
                result.error = "Only a TT_ copy is changed. Make the TT_ copies first (Settings).";
                return result;
            }
            FxWdPlan plan = Plan(controller, project, on, skipDirect, layerIndex);
            if (plan.willChange == 0)
            {
                result.ok = true;
                return result;
            }
            AssetDatabase.SaveAssets();
            string root = backupRoot ?? ToggleAssetManager.TrashFolder(project);
            string folder = ToggleAssetManager.EnsureFolder(root + "/" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + "_before_write_defaults");
            string target = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + System.IO.Path.GetFileName(path));
            if (!AssetDatabase.CopyAsset(path, target))
            {
                result.error = "Could not save a copy of the FX controller in the Trash folder. Nothing was changed.";
                return result;
            }
            result.backup = target;
            int group = UndoGroup.Begin("Set Write Defaults " + (on ? "on" : "off"));
            try
            {
                AnimatorControllerLayer[] layers = controller.layers;
                for (int i = 0; i < layers.Length; i++)
                {
                    if (layerIndex >= 0 && i != layerIndex)
                        continue;
                    bool synced;
                    if (IsLeftAlone(layers[i], project, out synced) || IsAdditiveSkipped(layers[i], on))
                        continue;
                    foreach (FxStateRow r in StatesOf(controller, i))
                    {
                        if (r.writeDefaults == on || (skipDirect && r.directBlendTree))
                            continue;
                        Undo.RecordObject(r.state, "Set Write Defaults");
                        r.state.writeDefaultValues = on;
                        EditorUtility.SetDirty(r.state);
                        result.changed++;
                    }
                }
                EditorUtility.SetDirty(controller);
                Undo.CollapseUndoOperations(group);
                AssetDatabase.SaveAssets();
                FxLayerCache.Invalidate();
                result.ok = true;
            }
            catch (Exception e)
            {
                result.error = UndoGroup.Failed("Set Write Defaults", e);
            }
            return result;
        }

        // One line for the message under the layer picker row.
        internal static string ResultText(FxWdResult result, bool on)
        {
            if (!result.ok)
                return result.error;
            if (result.changed == 0)
                return "Nothing to change: Write Defaults is already " + (on ? "on" : "off") + " there.";
            return "Write Defaults set " + (on ? "on" : "off") + " on " + result.changed + (result.changed == 1 ? " state" : " states") +
                ". Copy of the controller: " + result.backup + ". Ctrl+Z undoes it.";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // FX Layers model (FX Layers tab): one FxLayerRow per layer of a playable layer controller (states incl. sub state machines,
    // Write Defaults on / off / mixed, parameters read, flags, owner), totals, and FxLayerCache (rows kept until the
    // controller or project is dirtied). Read only.
    internal enum FxWriteDefaults
    {
        None,   // no states
        On,
        Off,
        Mixed
    }

    [Flags]
    internal enum FxLayerFlags
    {
        None = 0,
        Empty = 1,              // no state in the layer
        WeightZero = 2,         // the layer does nothing
        UndrivenParameter = 4,  // reads a parameter the controller does not have
        DuplicateName = 8       // another layer has the same name
    }

    // One row of the FX Layers tab. Works on any playable layer controller (FX first).
    internal sealed class FxLayerRow
    {
        public int index;
        public string name = "";
        public float weight;
        public int stateCount;              // incl. sub state machines
        public FxWriteDefaults writeDefaults;
        public List<string> parameters = new List<string>();   // read by transitions, blend trees and state fields
        public List<string> undriven = new List<string>();     // parameters that are not in the controller
        public FxLayerFlags flags;
        public FxLayerOwner owner;
        public ToggleConfiguration card;
        public bool couldGoToDbt;           // a TT card layer that ShouldBeInDbt would put into the combined DBT
        public bool divider;                // a creator layer with no states named like "-----Body-----": a heading, never flagged empty / weight 0
        public string dividerLabel = "";    // its name without the dashes ("Body"; "" for a name of dashes only)
    }

    internal sealed class FxLayerTotals
    {
        public int layers;
        public int states;
        public int ttLayers;
        public int flagged;
        public int couldGoToDbt;
    }

    // Reads the layers of an AnimatorController: states (sub state machines too), Write Defaults on / off / mixed, the
    // parameters each layer reads, flags and owner. Read only. FxLayerCache keeps the rows until the controller or the
    // project is dirtied (Apply, Undo / Redo and every edit raise the dirty count).
    internal static class FxLayerRows
    {
        public static List<FxLayerRow> Build(AnimatorController controller, ToggleTweakProjectData project)
        {
            var rows = new List<FxLayerRow>();
            if (controller == null)
                return rows;
            var known = new HashSet<string>(controller.parameters.Select(p => p.name));
            AnimatorControllerLayer[] layers = controller.layers;
            var nameCount = new Dictionary<string, int>();
            foreach (AnimatorControllerLayer l in layers)
            {
                int n;
                nameCount.TryGetValue(l.name ?? "", out n);
                nameCount[l.name ?? ""] = n + 1;
            }
            for (int i = 0; i < layers.Length; i++)
            {
                AnimatorControllerLayer layer = layers[i];
                var row = new FxLayerRow { index = i, name = layer.name ?? "", weight = layer.defaultWeight };
                var used = new List<string>();
                var states = new List<AnimatorState>();
                if (layer.stateMachine != null)
                    Collect(layer.stateMachine, states, used, new HashSet<AnimatorStateMachine>());
                row.stateCount = states.Count;
                row.writeDefaults = WriteDefaultsOf(states);
                row.parameters = used.Distinct().ToList();
                row.undriven = row.parameters.Where(p => !known.Contains(p)).ToList();
                if (row.stateCount == 0) row.flags |= FxLayerFlags.Empty;
                if (i > 0 && Mathf.Approximately(row.weight, 0f)) row.flags |= FxLayerFlags.WeightZero;
                if (row.undriven.Count > 0) row.flags |= FxLayerFlags.UndrivenParameter;
                if (nameCount[row.name] > 1) row.flags |= FxLayerFlags.DuplicateName;
                row.owner = FxLayerOwners.OwnerOf(project, row.name, out row.card);
                if (row.stateCount == 0 && row.owner == FxLayerOwner.Creator && IsDividerName(row.name, out row.dividerLabel))
                {
                    row.divider = true;
                    row.flags &= ~(FxLayerFlags.Empty | FxLayerFlags.WeightZero);
                }
                if (row.owner == FxLayerOwner.TtCard && project != null)
                {
                    string reason;
                    row.couldGoToDbt = GameObjectToggleBuilder.ShouldBeInDbt(project, row.card, out reason, controller);
                }
                rows.Add(row);
            }
            return rows;
        }

        private const string DividerChars = "-=_*~#";

        // A divider name starts with at least 3 of - = _ * ~ # ("-----Body-----", "=== Hair ===", "--------"). label = the
        // name without those characters and spaces at both ends.
        internal static bool IsDividerName(string name, out string label)
        {
            label = "";
            string t = (name ?? "").Trim();
            int lead = 0;
            while (lead < t.Length && DividerChars.IndexOf(t[lead]) >= 0)
                lead++;
            if (lead < 3)
                return false;
            label = t.Trim((DividerChars + " ").ToCharArray());
            return true;
        }

        public static FxLayerTotals Totals(IEnumerable<FxLayerRow> rows)
        {
            var t = new FxLayerTotals();
            foreach (FxLayerRow r in rows)
            {
                t.layers++;
                t.states += r.stateCount;
                if (r.owner != FxLayerOwner.Creator) t.ttLayers++;
                if (r.flags != FxLayerFlags.None) t.flagged++;
                if (r.couldGoToDbt) t.couldGoToDbt++;
            }
            return t;
        }

        public static FxWriteDefaults WriteDefaultsOf(IList<AnimatorState> states)
        {
            if (states == null || states.Count == 0)
                return FxWriteDefaults.None;
            int on = states.Count(s => s.writeDefaultValues);
            return on == states.Count ? FxWriteDefaults.On : on == 0 ? FxWriteDefaults.Off : FxWriteDefaults.Mixed;
        }

        // Every state of the machine and its sub state machines, and every parameter name they read.
        private static void Collect(AnimatorStateMachine machine, List<AnimatorState> states, List<string> used, HashSet<AnimatorStateMachine> seen)
        {
            if (machine == null || !seen.Add(machine))
                return;
            foreach (AnimatorStateTransition t in machine.anyStateTransitions) Conditions(t, used);
            foreach (AnimatorTransition t in machine.entryTransitions) Conditions(t, used);
            foreach (ChildAnimatorState cs in machine.states)
            {
                AnimatorState s = cs.state;
                if (s == null) continue;
                states.Add(s);
                if (s.speedParameterActive) Add(used, s.speedParameter);
                if (s.mirrorParameterActive) Add(used, s.mirrorParameter);
                if (s.timeParameterActive) Add(used, s.timeParameter);
                if (s.cycleOffsetParameterActive) Add(used, s.cycleOffsetParameter);
                foreach (AnimatorStateTransition t in s.transitions) Conditions(t, used);
                BlendTreeParameters(s.motion as BlendTree, used, new HashSet<BlendTree>());
            }
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
            {
                foreach (AnimatorTransition t in machine.GetStateMachineTransitions(sub.stateMachine)) Conditions(t, used);
                Collect(sub.stateMachine, states, used, seen);
            }
        }

        private static void Conditions(AnimatorTransitionBase t, List<string> used)
        {
            if (t == null) return;
            foreach (AnimatorCondition c in t.conditions) Add(used, c.parameter);
        }

        private static void BlendTreeParameters(BlendTree tree, List<string> used, HashSet<BlendTree> seen)
        {
            if (tree == null || !seen.Add(tree)) return;
            if (tree.blendType != BlendTreeType.Direct)
            {
                Add(used, tree.blendParameter);
                if (tree.blendType == BlendTreeType.SimpleDirectional2D || tree.blendType == BlendTreeType.FreeformDirectional2D ||
                    tree.blendType == BlendTreeType.FreeformCartesian2D)
                    Add(used, tree.blendParameterY);
            }
            foreach (ChildMotion c in tree.children)
            {
                if (tree.blendType == BlendTreeType.Direct) Add(used, c.directBlendParameter);
                BlendTreeParameters(c.motion as BlendTree, used, seen);
            }
        }

        private static void Add(List<string> used, string name)
        {
            if (!string.IsNullOrEmpty(name)) used.Add(name);
        }
    }

    // Rows kept per controller until the controller or the project is dirtied (cheap on a 196-layer FX).
    internal static class FxLayerCache
    {
        private static AnimatorController cachedController;
        private static ToggleTweakProjectData cachedProject;
        private static int controllerDirty = -1;
        private static int projectDirty = -1;
        private static List<FxLayerRow> cachedRows;

        public static List<FxLayerRow> Get(AnimatorController controller, ToggleTweakProjectData project)
        {
            if (controller == null)
                return new List<FxLayerRow>();
            int cd = Signature(controller);
            int pd = project != null ? EditorUtility.GetDirtyCount(project) : -1;
            if (cachedRows == null || controller != cachedController || project != cachedProject || cd != controllerDirty || pd != projectDirty)
            {
                cachedRows = FxLayerRows.Build(controller, project);
                cachedController = controller;
                cachedProject = project;
                controllerDirty = cd;
                projectDirty = pd;
            }
            return cachedRows;
        }

        public static void Invalidate()
        {
            cachedRows = null;
        }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            Undo.undoRedoPerformed -= Invalidate;
            Undo.undoRedoPerformed += Invalidate;
        }

        // Dirty counts of the controller and of what a layer is made of (state machines, states, state transitions, blend
        // trees): an edit of a state calls SetDirty on that sub-asset, which does not always raise the controller's count.
        public static int Signature(AnimatorController controller)
        {
            unchecked
            {
                int sum = EditorUtility.GetDirtyCount(controller);
                foreach (AnimatorControllerLayer layer in controller.layers)
                    sum = sum * 31 + SignatureOf(layer.stateMachine, new HashSet<AnimatorStateMachine>());
                return sum;
            }
        }

        private static int SignatureOf(AnimatorStateMachine machine, HashSet<AnimatorStateMachine> seen)
        {
            if (machine == null || !seen.Add(machine))
                return 0;
            unchecked
            {
                int sum = EditorUtility.GetDirtyCount(machine);
                foreach (ChildAnimatorState cs in machine.states)
                {
                    if (cs.state == null) continue;
                    sum = sum * 31 + EditorUtility.GetDirtyCount(cs.state);
                    foreach (AnimatorStateTransition t in cs.state.transitions)
                        if (t != null) sum = sum * 31 + EditorUtility.GetDirtyCount(t);
                    BlendTree tree = cs.state.motion as BlendTree;
                    if (tree != null) sum = sum * 31 + EditorUtility.GetDirtyCount(tree);
                }
                foreach (AnimatorStateTransition t in machine.anyStateTransitions)
                    if (t != null) sum = sum * 31 + EditorUtility.GetDirtyCount(t);
                foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                    sum = sum * 31 + SignatureOf(sub.stateMachine, seen);
                return sum;
            }
        }
    }
}

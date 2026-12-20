using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Finds and removes objects that are stored INSIDE an FX controller file but that no layer uses
    // (old blend trees, states and transitions, for example from layers that were deleted earlier).
    // Clips are never touched: they are separate files. Only objects of the types below are ever removed.
    internal static class ControllerCleaner
    {
        public class Report
        {
            public readonly List<UnityEngine.Object> unused = new List<UnityEngine.Object>();
            public int blendTrees;
            public int states;
            public int stateMachines;
            public int transitions;
            public int behaviours;
            // Clips that only the unused objects use (they stay in the project; the controller no longer points to them).
            public int clipsOnlyUsedByUnused;

            public string Describe()
            {
                var parts = new List<string>();
                if (blendTrees > 0) parts.Add(ToggleTweakWindow.CountText(blendTrees, "blend tree", "blend trees"));
                if (states > 0) parts.Add(ToggleTweakWindow.CountText(states, "state", "states"));
                if (stateMachines > 0) parts.Add(ToggleTweakWindow.CountText(stateMachines, "sub-state machine", "sub-state machines"));
                if (transitions > 0) parts.Add(ToggleTweakWindow.CountText(transitions, "transition", "transitions"));
                if (behaviours > 0) parts.Add(ToggleTweakWindow.CountText(behaviours, "state behaviour", "state behaviours"));
                string text = string.Join(", ", parts.ToArray());
                if (clipsOnlyUsedByUnused > 0)
                    text += ". They point to " + ToggleTweakWindow.CountText(clipsOnlyUsedByUnused, "clip", "clips") + " that nothing else in this controller uses (the clip files are not touched)";
                return text;
            }
        }

        private static bool IsCandidate(UnityEngine.Object o)
        {
            return o is BlendTree || o is AnimatorState || o is AnimatorStateMachine ||
                   o is AnimatorStateTransition || o is AnimatorTransition || o is StateMachineBehaviour;
        }

        // Everything that a layer reaches: state machines, states, transitions, behaviours, blend trees (also in synced layers).
        private static HashSet<UnityEngine.Object> BuildReachable(AnimatorController controller, HashSet<AnimationClip> liveClips)
        {
            var reach = new HashSet<UnityEngine.Object>();

            Action<Motion> visitMotion = null;
            visitMotion = motion =>
            {
                if (motion == null)
                    return;
                var clip = motion as AnimationClip;
                if (clip != null)
                {
                    liveClips.Add(clip);
                    return;
                }
                var tree = motion as BlendTree;
                if (tree == null || !reach.Add(tree))
                    return;
                foreach (ChildMotion child in tree.children)
                    visitMotion(child.motion);
            };

            Action<AnimatorStateMachine> visitMachine = null;
            visitMachine = machine =>
            {
                if (machine == null || !reach.Add(machine))
                    return;
                foreach (ChildAnimatorState child in machine.states)
                {
                    AnimatorState state = child.state;
                    if (state == null)
                        continue;
                    reach.Add(state);
                    visitMotion(state.motion);
                    foreach (AnimatorStateTransition t in state.transitions) reach.Add(t);
                    foreach (StateMachineBehaviour b in state.behaviours) reach.Add(b);
                }
                foreach (AnimatorStateTransition t in machine.anyStateTransitions) reach.Add(t);
                foreach (AnimatorTransition t in machine.entryTransitions) reach.Add(t);
                foreach (StateMachineBehaviour b in machine.behaviours) reach.Add(b);
                foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                {
                    foreach (AnimatorTransition t in machine.GetStateMachineTransitions(sub.stateMachine)) reach.Add(t);
                    visitMachine(sub.stateMachine);
                }
            };

            AnimatorControllerLayer[] layers = controller.layers;
            foreach (AnimatorControllerLayer layer in layers)
            {
                visitMachine(layer.stateMachine);

                // A synced layer has its own motions and behaviours for the states of the layer it copies.
                if (layer.syncedLayerIndex >= 0 && layer.syncedLayerIndex < layers.Length && layers[layer.syncedLayerIndex].stateMachine != null)
                {
                    // States inside sub-state machines have overrides too.
                    foreach (AnimatorState state in AllStates(layers[layer.syncedLayerIndex].stateMachine))
                    {
                        visitMotion(layer.GetOverrideMotion(state));
                        StateMachineBehaviour[] overrides = layer.GetOverrideBehaviours(state);
                        if (overrides != null)
                            foreach (StateMachineBehaviour b in overrides)
                                reach.Add(b);
                    }
                }
            }
            return reach;
        }

        // Every state of a machine and of its sub-state machines.
        private static List<AnimatorState> AllStates(AnimatorStateMachine root)
        {
            var result = new List<AnimatorState>();
            var seen = new HashSet<AnimatorStateMachine>();
            var stack = new Stack<AnimatorStateMachine>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                AnimatorStateMachine machine = stack.Pop();
                if (machine == null || !seen.Add(machine))
                    continue;
                foreach (ChildAnimatorState child in machine.states)
                    if (child.state != null)
                        result.Add(child.state);
                foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                    stack.Push(sub.stateMachine);
            }
            return result;
        }

        public static Report Find(AnimatorController controller)
        {
            var report = new Report();
            if (controller == null)
                return report;
            string path = AssetDatabase.GetAssetPath(controller);
            if (string.IsNullOrEmpty(path))
                return report;

            var liveClips = new HashSet<AnimationClip>();
            HashSet<UnityEngine.Object> reach = BuildReachable(controller, liveClips);

            foreach (UnityEngine.Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (o == null || o == controller || !IsCandidate(o) || reach.Contains(o))
                    continue;
                report.unused.Add(o);
                if (o is BlendTree) report.blendTrees++;
                else if (o is AnimatorState) report.states++;
                else if (o is AnimatorStateMachine) report.stateMachines++;
                else if (o is AnimatorStateTransition || o is AnimatorTransition) report.transitions++;
                else report.behaviours++;
            }

            // Clips that only unused objects point to (information only).
            var unusedClips = new HashSet<AnimationClip>();
            foreach (UnityEngine.Object o in report.unused)
            {
                var tree = o as BlendTree;
                if (tree != null)
                    foreach (ChildMotion child in tree.children)
                    {
                        var clip = child.motion as AnimationClip;
                        if (clip != null) unusedClips.Add(clip);
                    }
                var state = o as AnimatorState;
                if (state != null && state.motion is AnimationClip)
                    unusedClips.Add((AnimationClip)state.motion);
            }
            report.clipsOnlyUsedByUnused = unusedClips.Count(c => !liveClips.Contains(c));
            return report;
        }

        // Why a controller file may not be written ("" = it may): it lives in a package (read only) or is not open for edit.
        internal static string WriteRefusal(string path)
        {
            if (path.StartsWith("Packages/", StringComparison.Ordinal))
                return "The FX controller is inside a package and can not be changed. Nothing was changed.";
            if (!AssetDatabase.IsOpenForEdit(path))
                return "The FX controller is not open for edit (read only or locked). Nothing was changed.";
            return "";
        }

        // Saves a copy of the controller in "<Trash>/<date_time>_before_clean", then removes the unused objects.
        // Nothing is removed when the copy can not be made. Undo (Ctrl+Z) does not bring these objects back:
        // move the copy back from the trash folder instead.
        public static bool Remove(ToggleTweakProjectData project, AnimatorController controller,
            out int removed, out string backup, out string error)
        {
            removed = 0;
            backup = "";
            error = "";

            string path = controller != null ? AssetDatabase.GetAssetPath(controller) : "";
            if (string.IsNullOrEmpty(path))
            {
                error = "The FX controller is not an asset file.";
                return false;
            }

            error = WriteRefusal(path);
            if (error.Length != 0)
                return false;

            Report report = Find(controller);
            if (report.unused.Count == 0)
                return true;

            AssetDatabase.SaveAssets();
            string folder = ToggleAssetManager.EnsureFolder(
                ToggleAssetManager.TrashFolder(project) + "/" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + "_before_clean");
            string target = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + Path.GetFileName(path));
            if (!AssetDatabase.CopyAsset(path, target))
            {
                error = "Could not save a copy of the FX controller in the trash folder. Nothing was changed.";
                return false;
            }
            backup = target;

            foreach (UnityEngine.Object o in report.unused)
            {
                // Only objects that are stored inside this controller file.
                if (o == null || AssetDatabase.GetAssetPath(o) != path || AssetDatabase.IsMainAsset(o))
                    continue;
                AssetDatabase.RemoveObjectFromAsset(o);
                UnityEngine.Object.DestroyImmediate(o, true);
                removed++;
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return true;
        }
    }
}

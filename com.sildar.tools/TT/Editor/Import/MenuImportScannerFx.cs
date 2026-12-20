using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // FX lookups of the Import Menu scan (also used by FX import, take over, Eyes setup and the copies): the layer that reads a
    // parameter, every state and transition of a controller, a blend tree that reads a parameter. Moved unchanged
    // from MenuImportScanner.cs.
    internal static partial class MenuImportScanner
    {
        private static string FindLayerUsing(Ctx c, string parameter)
        {
            if (c.controller == null)
                return null;

            foreach (AnimatorControllerLayer layer in c.controller.layers)
            {
                if (layer.stateMachine == null)
                    continue;
                foreach (AnimatorTransitionBase transition in AllTransitions(layer.stateMachine))
                    foreach (AnimatorCondition condition in transition.conditions)
                        if (condition.parameter == parameter)
                            return layer.name;
                foreach (AnimatorState state in AllStates(layer.stateMachine))
                    if (BlendUses(state.motion as BlendTree, parameter, 0))
                        return layer.name;
            }
            return null;
        }

        internal static bool BlendUses(BlendTree tree, string parameter, int depth)
        {
            if (tree == null || depth > 6)
                return false;
            if (tree.blendParameter == parameter || tree.blendParameterY == parameter)
                return true;
            foreach (ChildMotion child in tree.children)
            {
                if (child.directBlendParameter == parameter)
                    return true;
                if (BlendUses(child.motion as BlendTree, parameter, depth + 1))
                    return true;
            }
            return false;
        }

        internal static IEnumerable<AnimatorTransitionBase> AllTransitions(AnimatorStateMachine machine, int guard = 0)
        {
            if (machine == null || guard > 8)
                yield break;

            foreach (AnimatorTransitionBase t in machine.anyStateTransitions) yield return t;
            foreach (AnimatorTransitionBase t in machine.entryTransitions) yield return t;
            foreach (ChildAnimatorState child in machine.states)
                if (child.state != null)
                    foreach (AnimatorTransitionBase t in child.state.transitions)
                        yield return t;

            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                foreach (AnimatorTransitionBase t in AllTransitions(sub.stateMachine, guard + 1))
                    yield return t;
        }

        internal static IEnumerable<AnimatorState> AllStates(AnimatorStateMachine machine, int guard = 0)
        {
            if (machine == null || guard > 8)
                yield break;

            foreach (ChildAnimatorState child in machine.states)
                if (child.state != null)
                    yield return child.state;

            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                foreach (AnimatorState state in AllStates(sub.stateMachine, guard + 1))
                    yield return state;
        }
    }
}

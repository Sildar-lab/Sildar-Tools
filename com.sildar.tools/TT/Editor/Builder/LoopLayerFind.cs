using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;

namespace Sildar.ToggleTweak.Editor
{
    // Read only: finds the creator's blink layer in an FX controller for the Blink setup (Settings). A layer is blink-like when
    // one of its states plays a looping clip that animates only BlendShapes (a bone loop like Tail Idle never counts). A
    // blink-like layer that passes the strict "simple loop" check is a candidate; one that fails is listed with the reason
    // (a gesture-driven blink, a driver on its Bool, ...). Nothing is ever guessed: two candidates are both listed. Also reports
    // the descriptor's built-in blink and the other layers that write the same curves, with their place. Toggle Tweak's own
    // layers (an older blink card's layer) are skipped, and a still pose with Loop Time on is not a loop.
    internal sealed class LoopLayerCandidate
    {
        public int index;
        public string layerName = "";
        // The Bool that switches the loop; "" when the layer always loops.
        public string parameter = "";
        public AnimatorState loopState;
        public AnimationClip loopClip;
        // The other state (writes nothing or resets the same curves); null when the layer has one state.
        public AnimatorState otherState;
        // "path|blendShape.Name" of every curve of the loop clip.
        public readonly List<string> curves = new List<string>();
        // The layer or clip name says blink / eye: sorts the list, never decides.
        public bool nameHint;
        // Other FX layers that write one of the same curves: "'Headpat' (before)" etc.
        public readonly List<LoopLayerOtherWriter> otherWriters = new List<LoopLayerOtherWriter>();
    }

    internal sealed class LoopLayerOtherWriter
    {
        public int index;
        public string layerName = "";
        public bool before;
    }

    internal sealed class LoopLayerRefused
    {
        public int index;
        public string layerName = "";
        public string reason = "";
        // A base, VRChat, gesture or face tracking layer (sorted last: the refusal names the likely blink layer first).
        public bool handsOff;
        public bool nameHint;
    }

    internal sealed class LoopLayerFindResult
    {
        public readonly List<LoopLayerCandidate> candidates = new List<LoopLayerCandidate>();
        public readonly List<LoopLayerRefused> refused = new List<LoopLayerRefused>();
        // VRChat's built-in blink (descriptor Eye Look, eyelids as BlendShapes).
        public bool descriptorBlink;

        // Why no layer can be replaced and no new one may be built; null when one can (or a new layer may be built).
        public string Refusal
        {
            get
            {
                if (candidates.Count > 0)
                    return null;
                if (descriptorBlink)
                    return "The avatar blinks with VRChat's built-in eyelids (Avatar Descriptor, Eye Look). That would need a descriptor change.";
                if (refused.Count > 0)
                    return "The blink layer '" + refused[0].layerName + "' can not be replaced: " + refused[0].reason;
                return null;
            }
        }
    }

    internal static class LoopLayerFind
    {
        public static LoopLayerFindResult Find(AnimatorController fx, VRCAvatarDescriptor descriptor, ToggleTweakProjectData project)
        {
            var result = new LoopLayerFindResult { descriptorBlink = HasDescriptorBlink(descriptor) };
            if (fx == null)
                return result;

            List<AnimatorController> others = OtherControllers(descriptor, fx);
            HashSet<string> ttLayers = TtLayerNames(project);
            AnimatorControllerLayer[] layers = fx.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                // A Toggle Tweak layer (an older blink card's own layer) is never the creator's blink layer.
                if (IsTtLayer(layers[i].name, ttLayers))
                    continue;
                AnimatorStateMachine machine = layers[i].stateMachine;
                AnimatorState loopState = MenuImportScanner.AllStates(machine).FirstOrDefault(s => IsBlendShapeLoop(s.motion as AnimationClip));
                if (loopState == null)
                    continue;

                var candidate = new LoopLayerCandidate { index = i, layerName = layers[i].name };
                string reason = StrictCheck(fx, i, others, project, candidate);
                if (reason != null)
                {
                    result.refused.Add(new LoopLayerRefused
                    {
                        index = i, layerName = layers[i].name, reason = reason,
                        handsOff = AvatarPartKinds.IsHandsOffLayer(fx, i),
                        nameHint = HasHint(layers[i].name) || HasHint(loopState.motion.name)
                    });
                    continue;
                }
                candidate.curves.AddRange(CurveKeys(candidate.loopClip));
                candidate.nameHint = HasHint(layers[i].name) || HasHint(candidate.loopClip.name);
                AddOtherWriters(fx, candidate);
                result.candidates.Add(candidate);
            }
            // Stable: name hints first, then FX order.
            List<LoopLayerCandidate> sorted = result.candidates.OrderBy(c => c.nameHint ? 0 : 1).ThenBy(c => c.index).ToList();
            result.candidates.Clear();
            result.candidates.AddRange(sorted);
            // The refusal names the layer most likely to be the blink: not a hands-off layer (a gesture face), name hint first.
            List<LoopLayerRefused> refusedSorted = result.refused.OrderBy(r => r.handsOff ? 1 : 0).ThenBy(r => r.nameHint ? 0 : 1).ThenBy(r => r.index).ToList();
            result.refused.Clear();
            result.refused.AddRange(refusedSorted);
            return result;
        }

        // The layers Toggle Tweak made: every card's layer, and any layer with the TT prefix ("TT Blink Anim", "TT DBT").
        private static HashSet<string> TtLayerNames(ToggleTweakProjectData project)
        {
            var names = new HashSet<string>();
            if (project != null && project.toggles != null)
                foreach (ToggleConfiguration t in project.toggles)
                    if (t != null && !string.IsNullOrEmpty(t.layerName))
                        names.Add(t.layerName);
            return names;
        }

        private static bool IsTtLayer(string name, HashSet<string> ttLayers) =>
            !string.IsNullOrEmpty(name) && (ttLayers.Contains(name) || name.StartsWith(GameObjectToggleBuilder.LayerPrefix, StringComparison.Ordinal));

        // A looping clip that animates at least one curve, all of them BlendShapes, and moves at least one of them (a still pose
        // with Loop Time on, Unity's default for a new clip, is not a blink).
        internal static bool IsBlendShapeLoop(AnimationClip clip)
        {
            if (!IsMovingLoop(clip))
                return false;
            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
            return bindings.Length > 0 && AnimationUtility.GetObjectReferenceCurveBindings(clip).Length == 0 &&
                   bindings.All(b => b.propertyName.StartsWith("blendShape.", StringComparison.Ordinal));
        }

        // Loop Time on and at least one float curve whose value changes over time.
        internal static bool IsMovingLoop(AnimationClip clip)
        {
            if (clip == null || !AnimationUtility.GetAnimationClipSettings(clip).loopTime)
                return false;
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
                if (curve == null || curve.length < 2)
                    continue;
                float first = curve.keys[0].value;
                if (curve.keys.Any(k => !Mathf.Approximately(k.value, first)))
                    return true;
            }
            return false;
        }

        internal static List<string> CurveKeys(AnimationClip clip)
        {
            if (clip == null)
                return new List<string>();
            return AnimationUtility.GetCurveBindings(clip).Select(b => b.path + "|" + b.propertyName).ToList();
        }

        private static bool HasHint(string name) =>
            !string.IsNullOrEmpty(name) &&
            (name.IndexOf("blink", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("eye", StringComparison.OrdinalIgnoreCase) >= 0);

        // Eye Look on, eyelids as BlendShapes, a blink shape set.
        internal static bool HasDescriptorBlink(VRCAvatarDescriptor descriptor)
        {
            if (descriptor == null || !descriptor.enableEyeLook)
                return false;
            var eye = descriptor.customEyeLookSettings;
            return eye.eyelidType == VRCAvatarDescriptor.EyelidType.Blendshapes &&
                   eye.eyelidsBlendshapes != null && eye.eyelidsBlendshapes.Length > 0 && eye.eyelidsBlendshapes[0] >= 0;
        }

        // The other playable controllers of the descriptor (a slot set to default is not used).
        private static List<AnimatorController> OtherControllers(VRCAvatarDescriptor descriptor, AnimatorController fx)
        {
            var list = new List<AnimatorController>();
            if (descriptor == null)
                return list;
            var slots = (descriptor.baseAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0])
                .Concat(descriptor.specialAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0]);
            foreach (VRCAvatarDescriptor.CustomAnimLayer slot in slots)
            {
                var c = slot.isDefault ? null : slot.animatorController as AnimatorController;
                if (c != null && c != fx && !list.Contains(c))
                    list.Add(c);
            }
            return list;
        }

        private static string HandsOffName(AvatarPartKind kind)
        {
            switch (kind)
            {
                case AvatarPartKind.Base: return "the base layer";
                case AvatarPartKind.Vrchat: return "a VRChat layer";
                case AvatarPartKind.Gestures: return "a gesture layer";
                default: return "a face tracking layer";
            }
        }

        // Null when the layer is a simple loop that may be replaced; else the reason. Fills the candidate's states and Bool.
        private static string StrictCheck(AnimatorController fx, int index, List<AnimatorController> others,
                                          ToggleTweakProjectData project, LoopLayerCandidate candidate)
        {
            AnimatorControllerLayer layer = fx.layers[index];
            if (AvatarPartKinds.IsHandsOffLayer(fx, index))
                return "it is " + HandsOffName(AvatarPartKinds.LayerKind(fx, index, null)) + " (Toggle Tweak never changes those).";
            if (layer.syncedLayerIndex >= 0 || fx.layers.Any(l => l.syncedLayerIndex == index))
                return "it is a synced layer.";
            if (layer.blendingMode == AnimatorLayerBlendingMode.Additive)
                return "it is an additive layer.";
            if (layer.avatarMask != null)
                return "it has an Avatar Mask.";
            if (!Mathf.Approximately(layer.defaultWeight, 1f))
                return "its weight is " + layer.defaultWeight + ", not 1.";

            AnimatorStateMachine machine = layer.stateMachine;
            if (machine == null)
                return "it has no state machine.";
            if (machine.stateMachines.Length > 0)
                return "it has a sub-state machine.";
            if (machine.anyStateTransitions.Length > 0)
                return "it has Any State transitions.";
            if (machine.entryTransitions.Length > 0)
                return "it has Entry transitions.";
            if (machine.behaviours.Length > 0)
                return "its state machine has a behaviour.";
            ChildAnimatorState[] states = machine.states;
            if (states.Length == 0 || states.Length > 2)
                return "it has " + states.Length + " states (a simple loop has one or two).";

            foreach (ChildAnimatorState child in states)
            {
                if (child.state.motion is BlendTree)
                    return "the state '" + child.state.name + "' plays a blend tree.";
                if (child.state.behaviours.Length > 0)
                    return "the state '" + child.state.name + "' has a behaviour (" + child.state.behaviours[0].GetType().Name + ").";
            }
            // A still Off clip with Loop Time on (Unity's default) is not a second loop.
            List<AnimatorState> loops = states.Select(s => s.state)
                .Where(s => s.motion is AnimationClip clip && IsMovingLoop(clip)).ToList();
            if (loops.Count != 1)
                return "it has " + loops.Count + " looping states.";
            candidate.loopState = loops[0];
            candidate.loopClip = (AnimationClip)loops[0].motion;
            candidate.otherState = states.Select(s => s.state).FirstOrDefault(s => s != candidate.loopState);
            if (candidate.otherState != null && candidate.otherState.motion != null)
            {
                var clip = candidate.otherState.motion as AnimationClip;
                HashSet<string> loopCurves = new HashSet<string>(CurveKeys(candidate.loopClip));
                if (clip == null || AnimationUtility.GetObjectReferenceCurveBindings(clip).Length > 0 ||
                    CurveKeys(clip).Any(k => !loopCurves.Contains(k)))
                    return "the state '" + candidate.otherState.name + "' writes other curves than the loop.";
            }

            // Transitions: only between the two states, each with Bool conditions on one and the same Bool.
            var bools = new HashSet<string>();
            foreach (ChildAnimatorState child in states)
            {
                foreach (AnimatorStateTransition t in child.state.transitions)
                {
                    if (t.isExit || t.destinationStateMachine != null || t.destinationState == null)
                        return "the state '" + child.state.name + "' has a transition out of the layer.";
                    if (t.conditions.Length == 0)
                        return "a transition of '" + child.state.name + "' has no condition.";
                    foreach (AnimatorCondition cond in t.conditions)
                    {
                        if (cond.mode != AnimatorConditionMode.If && cond.mode != AnimatorConditionMode.IfNot)
                            return "a transition tests '" + cond.parameter + "' with a number, not a Bool.";
                        bools.Add(cond.parameter);
                    }
                }
            }
            if (bools.Count > 1)
                return "it is switched by more than one parameter (" + string.Join(", ", bools.OrderBy(b => b)) + ").";
            candidate.parameter = bools.FirstOrDefault() ?? "";
            if (candidate.parameter.Length > 0)
            {
                AnimatorControllerParameter p = fx.parameters.FirstOrDefault(x => x.name == candidate.parameter);
                if (p == null || p.type != AnimatorControllerParameterType.Bool)
                    return "its parameter '" + candidate.parameter + "' is not a Bool in the FX.";
                string driven = DriverOf(candidate.parameter, fx, others, project);
                if (driven != null)
                    return "its parameter '" + candidate.parameter + "' is set by " + driven + ".";
            }

            foreach (AnimatorControllerLayer l in fx.layers)
                if (FxLayerRemove.FxLayerControls(l.stateMachine, 0).Any(c => c.layer == index))
                    return "a layer control in '" + l.name + "' changes its weight.";
            foreach (AnimatorController other in others)
                foreach (AnimatorControllerLayer l in other.layers)
                    if (FxLayerRemove.FxLayerControls(l.stateMachine, 0).Any(c => c.layer == index))
                        return "a layer control in '" + other.name + "' (layer '" + l.name + "') changes its weight.";
            return null;
        }

        // Who writes the parameter: a Parameter Driver in the FX or another controller, or a Toggle Tweak preset. Null = nobody.
        private static string DriverOf(string parameter, AnimatorController fx, List<AnimatorController> others, ToggleTweakProjectData project)
        {
            foreach (AnimatorController c in new[] { fx }.Concat(others))
                foreach (AnimatorControllerLayer l in c.layers)
                    if (Drivers(l.stateMachine, 0).Any(d => d.parameters != null && d.parameters.Any(p => p != null && p.name == parameter)))
                        return "a Parameter Driver in '" + c.name + "' (layer '" + l.name + "')";
            if (project != null && project.presets != null && project.toggles != null)
            {
                foreach (PresetConfiguration preset in project.presets)
                {
                    if (preset == null || preset.rows == null)
                        continue;
                    foreach (PresetRow row in preset.rows)
                    {
                        ToggleConfiguration target = row == null ? null : project.toggles.FirstOrDefault(t => t != null && t.Id == row.targetToggleId);
                        if (target != null && target.parameterName == parameter)
                            return "the Toggle Tweak preset '" + preset.presetName + "'";
                    }
                }
            }
            return null;
        }

        private static IEnumerable<VRC_AvatarParameterDriver> Drivers(AnimatorStateMachine machine, int guard)
        {
            if (machine == null || guard > 8)
                yield break;
            foreach (StateMachineBehaviour b in machine.behaviours)
                if (b is VRC_AvatarParameterDriver d)
                    yield return d;
            foreach (ChildAnimatorState child in machine.states)
                if (child.state != null)
                    foreach (StateMachineBehaviour b in child.state.behaviours)
                        if (b is VRC_AvatarParameterDriver d)
                            yield return d;
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                foreach (VRC_AvatarParameterDriver d in Drivers(sub.stateMachine, guard + 1))
                    yield return d;
        }

        // Other FX layers whose clips (also inside blend trees) write one of the loop's curves.
        private static void AddOtherWriters(AnimatorController fx, LoopLayerCandidate candidate)
        {
            var mine = new HashSet<string>(candidate.curves);
            AnimatorControllerLayer[] layers = fx.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                if (i == candidate.index)
                    continue;
                foreach (AnimatorState state in MenuImportScanner.AllStates(layers[i].stateMachine))
                {
                    AnimationClip hit = Clips(state.motion, 0).FirstOrDefault(c => CurveKeys(c).Any(mine.Contains));
                    if (hit == null)
                        continue;
                    candidate.otherWriters.Add(new LoopLayerOtherWriter
                    {
                        index = i, layerName = layers[i].name, before = i < candidate.index
                    });
                    break;
                }
            }
        }

        private static IEnumerable<AnimationClip> Clips(Motion motion, int depth)
        {
            if (motion is AnimationClip clip)
                yield return clip;
            else if (motion is BlendTree tree && depth < 8)
                foreach (ChildMotion child in tree.children)
                    foreach (AnimationClip c in Clips(child.motion, depth + 1))
                        yield return c;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDKBase;
using static Sildar.ToggleTweak.Editor.ExternalProps;

namespace Sildar.ToggleTweak.Editor
{
    // The Check tab's "may never run" lines: a transition condition reads a parameter that nothing on the avatar sets, so it
    // stays at its start value and some states can not be reached. Read only, VRCFury and Modular Avatar too. It errs to
    // "something sets it": a wrong line could make someone delete a working animation.
    internal sealed class NeverSetParameter
    {
        public string name;
        public float value;     // where it stays
        public int states;      // states that may never run
        public int total;       // states that can run with the parameter free, in those layers
        public readonly List<string> layers = new List<string>();
    }

    internal static class NeverSetParameters
    {
        private sealed class Layer
        {
            public AnimatorController controller;
            public string label;
            public AnimatorStateMachine root;
            public readonly List<AnimatorStateMachine> machines = new List<AnimatorStateMachine>();
            public readonly Dictionary<AnimatorStateMachine, AnimatorStateMachine> parent = new Dictionary<AnimatorStateMachine, AnimatorStateMachine>();
            public readonly Dictionary<AnimatorState, AnimatorStateMachine> home = new Dictionary<AnimatorState, AnimatorStateMachine>();
            public readonly HashSet<string> reads = new HashSet<string>();
        }

        // Every state of one layer that can be reached when the conditions on "stuck" have the result of "value" and every
        // other condition can be true. Transition order and exit time are ignored, so it finds too much rather than too little.
        private sealed class Walk
        {
            private readonly Layer layer;
            private readonly string stuck;
            private readonly float value;
            private readonly HashSet<AnimatorState> seen = new HashSet<AnimatorState>();
            private readonly HashSet<AnimatorStateMachine> entered = new HashSet<AnimatorStateMachine>();
            private readonly HashSet<AnimatorStateMachine> exited = new HashSet<AnimatorStateMachine>();
            private readonly Stack<AnimatorState> todo = new Stack<AnimatorState>();

            public Walk(Layer layer, string stuck, float value)
            {
                this.layer = layer;
                this.stuck = stuck;
                this.value = value;
            }

            public int Count()
            {
                Enter(layer.root);
                foreach (AnimatorStateMachine machine in layer.machines)
                    Follow(machine.anyStateTransitions, machine);
                while (todo.Count > 0)
                {
                    AnimatorState state = todo.Pop();
                    AnimatorStateMachine machine;
                    Follow(state.transitions, layer.home.TryGetValue(state, out machine) ? machine : layer.root);
                }
                return seen.Count;
            }

            private void Add(AnimatorState state)
            {
                if (state != null && seen.Add(state))
                    todo.Push(state);
            }

            private void Enter(AnimatorStateMachine machine)
            {
                if (machine == null || !entered.Add(machine))
                    return;
                Add(machine.defaultState);
                Follow(machine.entryTransitions, machine);
            }

            // Leaving a sub state machine: its transitions in the parent, or the parent's entry.
            private void Exit(AnimatorStateMachine machine)
            {
                AnimatorStateMachine up;
                if (machine == null || !layer.parent.TryGetValue(machine, out up) || !exited.Add(machine))
                    return;
                Follow(up.GetStateMachineTransitions(machine), up);
                Enter(up);
            }

            private void Follow(IEnumerable<AnimatorTransitionBase> transitions, AnimatorStateMachine from)
            {
                List<AnimatorTransitionBase> list = transitions.Where(t => t != null).ToList();
                bool solo = list.Any(t => t.solo);
                foreach (AnimatorTransitionBase t in list)
                {
                    if (t.mute || (solo && !t.solo) || !t.conditions.All(Passes))
                        continue;
                    if (t.destinationState != null)
                        Add(t.destinationState);
                    else if (t.destinationStateMachine != null)
                        Enter(t.destinationStateMachine);
                    else if (t.isExit)
                        Exit(from);
                }
            }

            private bool Passes(AnimatorCondition c)
            {
                if (c.parameter != stuck)
                    return true;
                switch (c.mode)
                {
                    case AnimatorConditionMode.If: return value != 0f;
                    case AnimatorConditionMode.IfNot: return value == 0f;
                    case AnimatorConditionMode.Greater: return value > c.threshold;
                    case AnimatorConditionMode.Less: return value < c.threshold;
                    case AnimatorConditionMode.Equals: return Mathf.RoundToInt(value) == Mathf.RoundToInt(c.threshold);
                    case AnimatorConditionMode.NotEqual: return Mathf.RoundToInt(value) != Mathf.RoundToInt(c.threshold);
                    default: return true;
                }
            }
        }

        // The stuck parameters with the states they cost, by name. Every playable layer controller of the avatar is read.
        // Nothing when an add-on part can not be read: it may set anything.
        public static List<NeverSetParameter> Find(VRCAvatarDescriptor descriptor, ToggleTweakProjectData project, ISet<string> buildTimeNames)
        {
            var result = new List<NeverSetParameter>();
            if (descriptor == null)
                return result;
            GameObject avatar = descriptor.gameObject;
            List<AnimatorController> controllers = CleanScanner.AllControllers(descriptor).ToList();
            if (controllers.Count == 0 || MaBuildParts.HasUnreadable(avatar) || ExternalToggles.HasUnreadableFury(avatar))
                return result;

            List<Layer> layers = controllers.SelectMany(c => LayersOf(c, Suffix(descriptor, c))).ToList();
            var candidates = new HashSet<string>(layers.SelectMany(l => l.reads));
            candidates.RemoveWhere(n => string.IsNullOrEmpty(n) || MenuParameterCheck.IsSetByVrchat(n) || AvatarPartKinds.IsFaceTrackingParameter(n));
            if (candidates.Count == 0)
                return result;

            // The controllers that VRCFury / Modular Avatar merge at build: they can set a parameter as well.
            List<AnimatorController> all = controllers
                .Concat(ExternalToggles.FullControllerAnimators(avatar))
                .Concat(MaBuildParts.MergeAnimators(avatar).Select(m => m.controller))
                .Where(c => c != null).Distinct().ToList();
            candidates.ExceptWith(SetNames(descriptor, project, buildTimeNames, all));
            RemoveAnimated(candidates, all);

            VRCExpressionParameters asset = descriptor.expressionParameters;
            var free = new Dictionary<Layer, int>();
            foreach (string name in candidates.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                var found = new NeverSetParameter { name = name };
                VRCExpressionParameters.Parameter own = asset != null ? asset.FindParameter(name) : null;
                foreach (Layer layer in layers)
                {
                    if (!layer.reads.Contains(name))
                        continue;
                    AnimatorControllerParameter declared = layer.controller.parameters.FirstOrDefault(p => p.name == name);
                    if (declared == null || declared.type == AnimatorControllerParameterType.Trigger)
                        continue;
                    float value = own != null ? own.defaultValue : DefaultOf(declared);
                    int count;
                    if (!free.TryGetValue(layer, out count))
                        free[layer] = count = new Walk(layer, null, 0f).Count();
                    int dead = count - new Walk(layer, name, value).Count();
                    if (dead <= 0)
                        continue;
                    found.value = value;
                    found.states += dead;
                    found.total += count;
                    found.layers.Add(layer.label);
                }
                if (found.states > 0)
                    result.Add(found);
            }
            return result;
        }

        private static float DefaultOf(AnimatorControllerParameter p)
        {
            if (p.type == AnimatorControllerParameterType.Float)
                return p.defaultFloat;
            return p.type == AnimatorControllerParameterType.Int ? p.defaultInt : (p.defaultBool ? 1f : 0f);
        }

        // " (Gesture)" behind the layer names of another playable layer than FX.
        private static string Suffix(VRCAvatarDescriptor descriptor, AnimatorController controller)
        {
            foreach (VRCAvatarDescriptor.CustomAnimLayer layer in (descriptor.baseAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0])
                .Concat(descriptor.specialAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0]))
                if (layer.animatorController == controller)
                    return layer.type == VRCAvatarDescriptor.AnimLayerType.FX ? "" : " (" + layer.type + ")";
            return "";
        }

        // The layers of a controller with what their transitions read. A synced layer has the same transitions as its source.
        private static IEnumerable<Layer> LayersOf(AnimatorController controller, string suffix)
        {
            foreach (AnimatorControllerLayer source in controller.layers)
            {
                if (source.syncedLayerIndex >= 0 || source.stateMachine == null)
                    continue;
                var layer = new Layer { controller = controller, label = source.name + suffix, root = source.stateMachine };
                layer.machines.Add(source.stateMachine);
                for (int i = 0; i < layer.machines.Count; i++)
                {
                    AnimatorStateMachine machine = layer.machines[i];
                    Read(layer, machine.anyStateTransitions);
                    Read(layer, machine.entryTransitions);
                    foreach (ChildAnimatorState child in machine.states)
                    {
                        if (child.state == null)
                            continue;
                        layer.home[child.state] = machine;
                        Read(layer, child.state.transitions);
                    }
                    foreach (ChildAnimatorStateMachine child in machine.stateMachines)
                    {
                        if (child.stateMachine == null || layer.machines.Contains(child.stateMachine))
                            continue;
                        layer.parent[child.stateMachine] = machine;
                        layer.machines.Add(child.stateMachine);
                        Read(layer, machine.GetStateMachineTransitions(child.stateMachine));
                    }
                }
                yield return layer;
            }
        }

        private static void Read(Layer layer, IEnumerable<AnimatorTransitionBase> transitions)
        {
            foreach (AnimatorTransitionBase t in transitions)
                if (t != null)
                    foreach (AnimatorCondition c in t.conditions)
                        layer.reads.Add(c.parameter);
        }

        // Everything that sets a parameter, but the animation clips (RemoveAnimated): menu controls, PhysBones and contacts,
        // Parameter Drivers, build-time names, the add-on components and Toggle Tweak cards and presets (their menu entry
        // may still wait for Apply).
        private static HashSet<string> SetNames(VRCAvatarDescriptor descriptor, ToggleTweakProjectData project, ISet<string> buildTimeNames,
            List<AnimatorController> controllers)
        {
            GameObject avatar = descriptor.gameObject;
            var names = new HashSet<string>(ToggleTweakWindow.ParameterMenuPlaces(descriptor.expressionsMenu).Keys);
            foreach (ExternalToggle external in ExternalToggles.Find(avatar))
                if (external.fullMenu != null)
                    names.UnionWith(ToggleTweakWindow.ParameterMenuPlaces(external.fullMenu).Keys);
            names.UnionWith(ParameterHints.ComponentParameterNames(avatar));
            if (buildTimeNames != null)
                names.UnionWith(buildTimeNames);
            names.UnionWith(AddOnTexts(avatar));

            foreach (AnimatorController controller in controllers)
                foreach (var driver in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(controller)).OfType<VRC_AvatarParameterDriver>())
                    foreach (VRC_AvatarParameterDriver.Parameter p in driver.parameters ?? new List<VRC_AvatarParameterDriver.Parameter>())
                        names.Add(p.name);

            if (project != null && project.toggles != null)
                foreach (ToggleConfiguration card in project.toggles.Where(t => t != null))
                {
                    names.Add(card.parameterName);
                    names.UnionWith(GameObjectToggleBuilder.OwnedParameterNames(card));
                }
            if (project != null && project.presets != null)
                foreach (PresetConfiguration preset in project.presets.Where(p => p != null))
                    names.Add(preset.parameterName);
            return names;
        }

        // Every text in the VRCFury and Modular Avatar components: a parameter they name may be set by them at build.
        private static HashSet<string> AddOnTexts(GameObject avatar)
        {
            var texts = new HashSet<string>();
            foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
            {
                string type = mb != null ? mb.GetType().FullName ?? "" : "";
                if (!type.StartsWith("VF.", StringComparison.Ordinal) && !type.StartsWith(MaPrefix, StringComparison.Ordinal))
                    continue;
                using (var serialized = new SerializedObject(mb))
                {
                    SerializedProperty property = serialized.GetIterator();
                    while (property.Next(true))
                        if (property.propertyType == SerializedPropertyType.String && !string.IsNullOrEmpty(property.stringValue))
                            texts.Add(property.stringValue);
                }
            }
            return texts;
        }

        // Drops the names that a clip animates on the Animator. Clips are read only while a name is left (big controllers).
        private static void RemoveAnimated(HashSet<string> candidates, List<AnimatorController> controllers)
        {
            var done = new HashSet<AnimationClip>();
            foreach (AnimatorController controller in controllers)
            {
                if (candidates.Count == 0)
                    return;
                foreach (AnimationClip clip in controller.animationClips)
                {
                    if (candidates.Count == 0)
                        return;
                    if (clip == null || !done.Add(clip))
                        continue;
                    foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
                        if (binding.type == typeof(Animator) && string.IsNullOrEmpty(binding.path))
                            candidates.Remove(binding.propertyName);
                }
            }
        }

    }
}

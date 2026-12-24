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
    // stays at its start value and some states can not be reached. A Parameter Driver counts only when its own state can be
    // reached and it changes the start value (RemoveDriven); one left in the file by a deleted layer never does. Read only, VRCFury and Modular Avatar too. It errs to "something
    // sets it": a wrong line could make someone delete a working animation.
    internal sealed class NeverSetParameter
    {
        public string name;
        public float value;     // where it stays
        public int states;      // states that may never run
        public int total;       // states that can run with the parameter free, in those layers
        public bool driven;     // a Parameter Driver would change it, but only on states that can not run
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
            public readonly Dictionary<AnimatorState, List<VRC_AvatarParameterDriver>> drivers = new Dictionary<AnimatorState, List<VRC_AvatarParameterDriver>>();
        }

        // Every state of one layer that can be reached when the parameters in "held" stay at their value there and every
        // other condition can be true. Transition order and exit time are ignored, so it finds too much rather than too little.
        private sealed class Walk
        {
            private readonly Layer layer;
            private readonly Dictionary<string, float> held;
            private readonly HashSet<AnimatorState> seen = new HashSet<AnimatorState>();
            private readonly HashSet<AnimatorStateMachine> entered = new HashSet<AnimatorStateMachine>();
            private readonly HashSet<AnimatorStateMachine> exited = new HashSet<AnimatorStateMachine>();
            private readonly Stack<AnimatorState> todo = new Stack<AnimatorState>();

            public Walk(Layer layer, Dictionary<string, float> held)
            {
                this.layer = layer;
                this.held = held;
            }

            public HashSet<AnimatorState> Reached()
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
                return seen;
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
                float value;
                if (c.parameter == null || !held.TryGetValue(c.parameter, out value))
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
            candidates.ExceptWith(SetNames(descriptor, project, buildTimeNames, controllers, all, layers));
            Dictionary<AnimatorController, Dictionary<string, float>> starts = controllers.ToDictionary(c => c,
                c => StartValues(c, candidates, descriptor.expressionParameters));
            RemoveDriven(candidates, layers, starts);
            int left = candidates.Count;
            RemoveAnimated(candidates, all);
            if (candidates.Count < left)
                RemoveDriven(candidates, layers, starts); // an animated name can open the way to a driver

            var driven = new HashSet<string>(layers.SelectMany(l => l.drivers.Values).SelectMany(d => d).SelectMany(Rows)
                .Where(p => Changes(p, starts)).Select(p => p.name));
            var nothingHeld = new Dictionary<string, float>();
            var free = new Dictionary<Layer, int>();
            foreach (string name in candidates.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                var found = new NeverSetParameter { name = name, driven = driven.Contains(name) };
                foreach (Layer layer in layers)
                {
                    if (!layer.reads.Contains(name))
                        continue;
                    float value;
                    if (!starts[layer.controller].TryGetValue(name, out value))
                        continue;
                    int count;
                    if (!free.TryGetValue(layer, out count))
                        free[layer] = count = new Walk(layer, nothingHeld).Reached().Count;
                    int dead = count - new Walk(layer, new Dictionary<string, float> { { name, value } }).Reached().Count;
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

        // Where each name stays in this controller while nothing sets it. Not for a Trigger or a name it does not declare.
        private static Dictionary<string, float> StartValues(AnimatorController controller, ISet<string> names, VRCExpressionParameters asset)
        {
            var result = new Dictionary<string, float>();
            var declared = new HashSet<string>();
            foreach (AnimatorControllerParameter p in controller.parameters)
            {
                if (!names.Contains(p.name) || !declared.Add(p.name) || p.type == AnimatorControllerParameterType.Trigger)
                    continue;
                VRCExpressionParameters.Parameter own = asset != null ? asset.FindParameter(p.name) : null;
                result[p.name] = own != null ? own.defaultValue : DefaultOf(p);
            }
            return result;
        }

        // Drops the names that a Parameter Driver changes on a state that can be reached while the names left stay at their
        // start value. It repeats: a dropped name can open the way to the next driver.
        private static void RemoveDriven(HashSet<string> candidates, List<Layer> layers,
            Dictionary<AnimatorController, Dictionary<string, float>> starts)
        {
            bool changed = true;
            while (changed && candidates.Count > 0)
            {
                changed = false;
                foreach (Layer layer in layers.Where(l => l.drivers.Count > 0))
                {
                    Dictionary<string, float> held = starts[layer.controller].Where(s => candidates.Contains(s.Key))
                        .ToDictionary(s => s.Key, s => s.Value);
                    foreach (AnimatorState state in new Walk(layer, held).Reached())
                    {
                        List<VRC_AvatarParameterDriver> drivers;
                        if (!layer.drivers.TryGetValue(state, out drivers))
                            continue;
                        foreach (VRC_AvatarParameterDriver.Parameter p in drivers.SelectMany(Rows))
                            if (Changes(p, starts) && candidates.Remove(p.name))
                                changed = true;
                    }
                }
            }
        }

        // False for a row that leaves the parameter at its start value: "Set 0" on a parameter that starts at 0.
        private static bool Changes(VRC_AvatarParameterDriver.Parameter p, Dictionary<AnimatorController, Dictionary<string, float>> starts)
        {
            if (string.IsNullOrEmpty(p.name))
                return false;
            if (p.type == VRC_AvatarParameterDriver.ChangeType.Add)
                return p.value != 0f;
            if (p.type != VRC_AvatarParameterDriver.ChangeType.Set)
                return true;
            float start;
            return starts.Values.Any(s => s.TryGetValue(p.name, out start) && start != p.value);
        }

        private static IEnumerable<VRC_AvatarParameterDriver.Parameter> Rows(VRC_AvatarParameterDriver driver)
        {
            return (driver.parameters ?? new List<VRC_AvatarParameterDriver.Parameter>()).Where(p => p != null);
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
                        List<VRC_AvatarParameterDriver> drivers = child.state.behaviours.OfType<VRC_AvatarParameterDriver>().ToList();
                        if (drivers.Count > 0)
                            layer.drivers[child.state] = drivers;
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
        // Parameter Drivers that are not on a state (those: RemoveDriven), build-time names, the add-on components
        // and Toggle Tweak cards and presets (their menu entry may still wait for Apply).
        private static HashSet<string> SetNames(VRCAvatarDescriptor descriptor, ToggleTweakProjectData project, ISet<string> buildTimeNames,
            List<AnimatorController> own, List<AnimatorController> all, List<Layer> layers)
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

            // The avatar's own controllers: not the whole file, it can still hold the states of deleted layers.
            names.UnionWith(layers.SelectMany(l => l.machines).SelectMany(m => m.behaviours).OfType<VRC_AvatarParameterDriver>()
                .Concat(own.SelectMany(c => SyncedDrivers(c, layers))).SelectMany(Rows).Select(p => p.name));
            foreach (AnimatorController controller in all.Except(own))
                foreach (var driver in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(controller)).OfType<VRC_AvatarParameterDriver>())
                    names.UnionWith(Rows(driver).Select(p => p.name));

            if (project != null && project.toggles != null)
                foreach (ToggleConfiguration card in project.toggles.Where(t => t != null))
                {
                    if (!GameObjectToggleBuilder.IsSwitchless(card))
                        names.Add(card.parameterName);
                    names.UnionWith(GameObjectToggleBuilder.OwnedParameterNames(card));
                }
            if (project != null && project.presets != null)
                foreach (PresetConfiguration preset in project.presets.Where(p => p != null))
                    names.Add(preset.parameterName);
            return names;
        }

        // The drivers that a synced layer puts on the states of its source layer.
        private static IEnumerable<VRC_AvatarParameterDriver> SyncedDrivers(AnimatorController controller, List<Layer> layers)
        {
            List<AnimatorState> states = layers.Where(l => l.controller == controller).SelectMany(l => l.home.Keys).ToList();
            return controller.layers.Where(l => l.syncedLayerIndex >= 0)
                .SelectMany(l => states.SelectMany(s => l.GetOverrideBehaviours(s) ?? new StateMachineBehaviour[0]))
                .OfType<VRC_AvatarParameterDriver>();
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

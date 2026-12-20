using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Merge another controller into the TT_ FX copy (FX Layers tab, logic only): copies the layers, sub state machines, states,
    // transitions, blend trees and state behaviours of the source controller and adds its parameters. A parameter whose name already exists
    // in the TT_ controller gets a suffix everywhere it is used (conditions, blend trees, state speed / time fields, Parameter Driver names
    // and sources, audio parameter); VRChat built-in parameters keep their name and are shared. Layer control behaviours that point at an
    // FX layer are moved by the number of layers already in the TT_ controller. Clips and avatar masks are shared with the source, not copied.
    // Every created sub-asset is registered with Undo, a copy of the controller goes to the Trash folder first, one Undo group.
    // The source controller is only read. Only a TT_ copy is ever written. Idea from VRLabs AV3 Manager "Add animator to merge" (MIT),
    // written our own way.
    internal sealed class FxMergeParam
    {
        public string source = "";          // name in the source controller
        public string target = "";          // name in the TT_ controller after the merge
        public AnimatorControllerParameterType type;
        public bool builtIn;                // VRChat built-in: name kept
        public bool exists;                 // the TT_ controller already has the target name (shared, not added)
        public bool conflict;               // the TT_ controller has that name with another type (merge refuses)
        public float defaultFloat;
        public int defaultInt;
        public bool defaultBool;
        public bool Renamed { get { return source != target; } }
    }

    internal sealed class FxMergePlan
    {
        public List<string> layers = new List<string>();        // new layer names
        public List<FxMergeParam> parameters = new List<FxMergeParam>();
        public int states;
        public int layersRenamed;
        public string error = "";
        public int ParametersToAdd { get { return parameters.Count(p => !p.exists && !p.conflict); } }
        public int ParametersRenamed { get { return parameters.Count(p => p.Renamed); } }
    }

    internal sealed class FxMergeResult
    {
        public bool ok;
        public int layersAdded;
        public int parametersAdded;
        public int parametersRenamed;
        public string backup = "";
        public string error = "";
    }

    internal static class ControllerMerge
    {
        // VRChat built-in avatar parameters: never renamed, shared with the TT_ controller when it has them.
        private static readonly HashSet<string> BuiltIn = new HashSet<string>
        {
            "IsLocal", "Viseme", "Voice", "GestureLeft", "GestureRight", "GestureLeftWeight", "GestureRightWeight", "AngularY",
            "VelocityX", "VelocityY", "VelocityZ", "VelocityMagnitude", "Upright", "Grounded", "Seated", "AFK", "TrackingType", "VRMode",
            "MuteSelf", "InStation", "Earmuffs", "ScaleModified", "ScaleFactor", "ScaleFactorInverse", "EyeHeightAsMeters",
            "EyeHeightAsPercent", "IsOnFriendsList", "AvatarVersion", "IsAnimatorEnabled", "PreviewMode"
        };

        internal static bool IsBuiltIn(string name)
        {
            return BuiltIn.Contains(name);
        }

        // What Merge would do. suffix: appended to a clashing parameter and layer name. renames: source name -> wanted target name
        // (from the panel); a name that already exists in the TT_ controller with the same type is shared.
        public static FxMergePlan Plan(AnimatorController target, AnimatorController source, string suffix,
            IDictionary<string, string> renames = null)
        {
            var plan = new FxMergePlan();
            if (target == null || source == null)
            {
                plan.error = "Pick a controller to merge.";
                return plan;
            }
            if (target == source)
            {
                plan.error = "That is the FX controller itself.";
                return plan;
            }
            if (string.IsNullOrEmpty(suffix))
                suffix = "_2";

            var targetParams = new Dictionary<string, AnimatorControllerParameterType>();
            foreach (AnimatorControllerParameter p in target.parameters)
                targetParams[p.name] = p.type;
            var taken = new HashSet<string>(targetParams.Keys);
            // source names that keep their name: a suffixed name must not land on one of them
            var reserved = new HashSet<string>();
            foreach (AnimatorControllerParameter p in source.parameters)
                if (IsBuiltIn(p.name) || !targetParams.ContainsKey(p.name))
                    reserved.Add(p.name);

            foreach (AnimatorControllerParameter p in source.parameters)
            {
                var row = new FxMergeParam
                {
                    source = p.name, target = p.name, type = p.type, builtIn = IsBuiltIn(p.name),
                    defaultFloat = p.defaultFloat, defaultInt = p.defaultInt, defaultBool = p.defaultBool
                };
                string wanted;
                if (renames != null && renames.TryGetValue(p.name, out wanted) && !string.IsNullOrEmpty(wanted))
                    row.target = wanted;
                else if (!row.builtIn && targetParams.ContainsKey(p.name))
                    row.target = Unique(p.name + suffix, taken, reserved);
                AnimatorControllerParameterType existing;
                if (targetParams.TryGetValue(row.target, out existing))
                {
                    row.exists = true;
                    row.conflict = existing != p.type;
                }
                else if (!taken.Add(row.target))
                    row.conflict = true;        // two source parameters were renamed to the same new name
                plan.parameters.Add(row);
            }

            var layerNames = new HashSet<string>(target.layers.Select(l => l.name));
            foreach (AnimatorControllerLayer l in source.layers)
            {
                // Toggle Tweak's own layer names ('TT DBT', 'TT Vector Defaults', 'TT_Rule_...') always get a new name: Toggle
                // Tweak finds those layers by name and would adopt or delete the merged one (audit FX-2).
                string name;
                if (IsReservedTtLayerName(l.name))
                {
                    string wanted = l.name.StartsWith(GameObjectToggleBuilder.RuleLayerPrefix, StringComparison.Ordinal)
                        ? "Merged " + l.name
                        : l.name + (string.IsNullOrEmpty(suffix) ? " merged" : suffix);
                    name = Unique(wanted, layerNames);
                }
                else
                    name = layerNames.Contains(l.name) ? Unique(l.name + suffix, layerNames) : l.name;
                if (name != l.name)
                    plan.layersRenamed++;
                layerNames.Add(name);
                plan.layers.Add(name);
                plan.states += CountStates(l.stateMachine, new HashSet<AnimatorStateMachine>());
            }
            return plan;
        }

        // Layer names Toggle Tweak finds its own layers by: the combined DBT, the vector defaults, the rule layers.
        internal static bool IsReservedTtLayerName(string name)
        {
            return name == GameObjectToggleBuilder.DbtLayerName || name == GameObjectToggleBuilder.VectorDefaultsLayerName ||
                   (name ?? "").StartsWith(GameObjectToggleBuilder.RuleLayerPrefix, StringComparison.Ordinal);
        }

        private static string Unique(string name, HashSet<string> taken, HashSet<string> reserved = null)
        {
            if (!taken.Contains(name) && (reserved == null || !reserved.Contains(name)))
                return name;
            for (int i = 2; ; i++)
                if (!taken.Contains(name + i) && (reserved == null || !reserved.Contains(name + i)))
                    return name + i;
        }

        private static int CountStates(AnimatorStateMachine machine, HashSet<AnimatorStateMachine> seen)
        {
            if (machine == null || !seen.Add(machine))
                return 0;
            int n = machine.states.Length;
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                n += CountStates(sub.stateMachine, seen);
            return n;
        }

        // The words of the confirm dialog.
        internal static string ConfirmText(FxMergePlan plan, string sourceName)
        {
            string text = "Merge " + sourceName + " into the TT_ FX copy?\n\n" + plan.layers.Count + (plan.layers.Count == 1 ? " layer" : " layers") +
                " (" + plan.states + (plan.states == 1 ? " state" : " states") + "), " + plan.ParametersToAdd +
                (plan.ParametersToAdd == 1 ? " new parameter" : " new parameters") + ".";
            if (plan.layersRenamed > 0)
                text += "\n" + plan.layersRenamed + " layer name(s) already exist and get the suffix.";
            if (plan.ParametersRenamed > 0)
                text += "\n" + plan.ParametersRenamed + " parameter name(s) already exist and get the suffix.";
            text += "\n\nA copy of the controller goes to the Trash folder first. Ctrl+Z also undoes it.";
            return text;
        }

        // Merges source into target. Refuses a target that is not a TT_ copy. backupRoot: folder for the controller copy (null = Trash folder).
        public static FxMergeResult Merge(AnimatorController target, AnimatorController source, ToggleTweakProjectData project, string suffix,
            IDictionary<string, string> renames = null, string backupRoot = null)
        {
            var result = new FxMergeResult();
            string path = target != null ? AssetDatabase.GetAssetPath(target) : "";
            if (string.IsNullOrEmpty(path) || !AvatarCopies.IsTtCopy(target))
            {
                result.error = "Only a TT_ copy is changed. Make the TT_ copies first (Settings).";
                return result;
            }
            FxMergePlan plan = Plan(target, source, suffix, renames);
            if (plan.error.Length > 0)
            {
                result.error = plan.error;
                return result;
            }
            FxMergeParam bad = plan.parameters.FirstOrDefault(p => p.conflict);
            if (bad != null)
            {
                result.error = "Parameter " + bad.target + " already exists with another type (or is used twice). Pick another name. Nothing was changed.";
                return result;
            }
            if (plan.layers.Count == 0)
            {
                result.ok = true;
                return result;
            }

            AssetDatabase.SaveAssets();
            string root = backupRoot ?? ToggleAssetManager.TrashFolder(project);
            string folder = ToggleAssetManager.EnsureFolder(root + "/" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + "_before_merge_controller");
            string copy = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + System.IO.Path.GetFileName(path));
            if (!AssetDatabase.CopyAsset(path, copy))
            {
                result.error = "Could not save a copy of the FX controller in the Trash folder. Nothing was changed.";
                return result;
            }
            result.backup = copy;

            var cloner = new Cloner { controller = target, layerOffset = target.layers.Length, sourceLayers = source.layers.Length };
            foreach (FxMergeParam p in plan.parameters)
                if (p.Renamed)
                    cloner.paramMap[p.source] = p.target;

            int group = UndoGroup.Begin("Merge controller");
            try
            {
                Undo.RecordObject(target, "Merge controller");
                foreach (FxMergeParam p in plan.parameters)
                {
                    if (p.exists)
                        continue;
                    target.AddParameter(new AnimatorControllerParameter
                    {
                        name = p.target, type = p.type, defaultFloat = p.defaultFloat, defaultInt = p.defaultInt, defaultBool = p.defaultBool
                    });
                    result.parametersAdded++;
                }
                result.parametersRenamed = plan.ParametersRenamed;

                AnimatorControllerLayer[] src = source.layers;
                var added = new AnimatorControllerLayer[src.Length];
                for (int i = 0; i < src.Length; i++)         // creator layers first: a synced layer shares the copy of its source layer
                    if (src[i].syncedLayerIndex < 0)
                        added[i] = cloner.CloneLayer(src[i], plan.layers[i], i, src);
                for (int i = 0; i < src.Length; i++)
                    if (src[i].syncedLayerIndex >= 0)
                        added[i] = cloner.CloneLayer(src[i], plan.layers[i], i, src);
                foreach (AnimatorControllerLayer l in added)
                    target.AddLayer(l);
                result.layersAdded = added.Length;

                EditorUtility.SetDirty(target);
                Undo.CollapseUndoOperations(group);
                AssetDatabase.SaveAssets();
                FxLayerCache.Invalidate();
                result.ok = true;
            }
            catch (Exception e)
            {
                result.error = UndoGroup.Failed("Merge controller", e);
            }
            return result;
        }

        // One layer (not synced) copied into `target` as a new layer object that is NOT added yet: states, transitions, behaviours
        // and blend trees are copies stored in the target controller (Undo registered); clips are shared. Mask, blending, weight and
        // IK pass come from the source layer. Null when the source layer is synced or has no machine. Used by Blink setup's Remove.
        internal static AnimatorControllerLayer CloneLayerOnly(AnimatorControllerLayer source, AnimatorController target, string name)
        {
            if (source == null || target == null || source.stateMachine == null || source.syncedLayerIndex >= 0)
                return null;
            var cloner = new Cloner { controller = target, layerOffset = target.layers.Length, sourceLayers = 1 };
            return cloner.CloneLayer(source, name, 1, new[] { source });
        }

        // One merge: the maps from source objects to their copies (a state, machine or tree reached twice is copied once).
        private sealed class Cloner
        {
            public AnimatorController controller;
            public int layerOffset;
            public int sourceLayers;
            public Dictionary<string, string> paramMap = new Dictionary<string, string>();
            private readonly Dictionary<AnimatorState, AnimatorState> states = new Dictionary<AnimatorState, AnimatorState>();
            private readonly Dictionary<AnimatorStateMachine, AnimatorStateMachine> machines = new Dictionary<AnimatorStateMachine, AnimatorStateMachine>();
            private readonly Dictionary<BlendTree, BlendTree> trees = new Dictionary<BlendTree, BlendTree>();

            private string P(string name)
            {
                string renamed;
                return name != null && paramMap.TryGetValue(name, out renamed) ? renamed : name;
            }

            private T Register<T>(T asset) where T : UnityEngine.Object
            {
                asset.hideFlags = HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(asset, controller);
                Undo.RegisterCreatedObjectUndo(asset, "Merge controller");
                return asset;
            }

            public AnimatorControllerLayer CloneLayer(AnimatorControllerLayer src, string name, int index, AnimatorControllerLayer[] all)
            {
                bool synced = src.syncedLayerIndex >= 0;
                AnimatorStateMachine machine = null;
                if (synced)
                {
                    // a synced layer shows the machine of its source layer: the copy of that layer (made first)
                    AnimatorStateMachine from = src.syncedLayerIndex < all.Length ? all[src.syncedLayerIndex].stateMachine : null;
                    if (from != null)
                        machines.TryGetValue(from, out machine);
                }
                else
                {
                    machine = CloneMachine(src.stateMachine);
                    FillTransitions(src.stateMachine, new HashSet<AnimatorStateMachine>());
                    if (machine != null)
                        machine.name = name;
                }
                var layer = new AnimatorControllerLayer
                {
                    name = name,
                    stateMachine = machine,
                    avatarMask = src.avatarMask,
                    blendingMode = src.blendingMode,
                    defaultWeight = index == 0 ? 1f : src.defaultWeight,   // the base layer of a controller always counts as 1
                    iKPass = src.iKPass,
                    syncedLayerIndex = synced && machine != null ? src.syncedLayerIndex + layerOffset : -1,
                    syncedLayerAffectsTiming = src.syncedLayerAffectsTiming
                };
                if (synced && machine != null && src.syncedLayerIndex < all.Length)
                    CloneOverrides(src, layer, all[src.syncedLayerIndex].stateMachine, new HashSet<AnimatorStateMachine>());
                return layer;
            }

            // Synced layer: its own motion for the states of the source layer (override), set on the copied states. Behaviour overrides are not copied.
            private void CloneOverrides(AnimatorControllerLayer src, AnimatorControllerLayer layer, AnimatorStateMachine machine,
                HashSet<AnimatorStateMachine> seen)
            {
                if (machine == null || !seen.Add(machine))
                    return;
                foreach (ChildAnimatorState cs in machine.states)
                {
                    AnimatorState copy;
                    Motion over = cs.state != null ? src.GetOverrideMotion(cs.state) : null;
                    if (over != null && states.TryGetValue(cs.state, out copy))
                        layer.SetOverrideMotion(copy, CloneMotion(over));
                }
                foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                    CloneOverrides(src, layer, sub.stateMachine, seen);
            }

            private AnimatorStateMachine CloneMachine(AnimatorStateMachine src)
            {
                if (src == null)
                    return null;
                AnimatorStateMachine done;
                if (machines.TryGetValue(src, out done))
                    return done;
                var m = Register(new AnimatorStateMachine { name = src.name });
                machines[src] = m;
                m.entryPosition = src.entryPosition;
                m.anyStatePosition = src.anyStatePosition;
                m.exitPosition = src.exitPosition;
                m.parentStateMachinePosition = src.parentStateMachinePosition;

                // states and sub machines (transitions come after, in FillTransitions, when every destination exists)
                ChildAnimatorState[] srcStates = src.states;
                var newStates = new ChildAnimatorState[srcStates.Length];
                for (int i = 0; i < srcStates.Length; i++)
                    newStates[i] = new ChildAnimatorState { state = CloneState(srcStates[i].state), position = srcStates[i].position };
                m.states = newStates;
                ChildAnimatorStateMachine[] srcSubs = src.stateMachines;
                var newSubs = new ChildAnimatorStateMachine[srcSubs.Length];
                for (int i = 0; i < srcSubs.Length; i++)
                    newSubs[i] = new ChildAnimatorStateMachine { stateMachine = CloneMachine(srcSubs[i].stateMachine), position = srcSubs[i].position };
                m.stateMachines = newSubs;
                if (src.defaultState != null)
                    m.defaultState = CloneState(src.defaultState);

                CloneBehaviours(src.behaviours, m);
                return m;
            }

            // Pass 2 of a layer: every state and machine of the layer has its copy now; a destination outside the layer is dropped.
            private void FillTransitions(AnimatorStateMachine src, HashSet<AnimatorStateMachine> seen)
            {
                if (src == null || !seen.Add(src) || !machines.ContainsKey(src))
                    return;
                AnimatorStateMachine m = machines[src];
                foreach (ChildAnimatorState cs in src.states)
                {
                    if (cs.state == null)
                        continue;
                    var list = new List<AnimatorStateTransition>();
                    foreach (AnimatorStateTransition t in cs.state.transitions)
                        AddIf(list, CloneStateTransition(t));
                    states[cs.state].transitions = list.ToArray();
                }
                var anys = new List<AnimatorStateTransition>();
                foreach (AnimatorStateTransition t in src.anyStateTransitions)
                    AddIf(anys, CloneStateTransition(t));
                m.anyStateTransitions = anys.ToArray();
                var entries = new List<AnimatorTransition>();
                foreach (AnimatorTransition t in src.entryTransitions)
                    AddIf(entries, CloneBaseTransition(t));
                m.entryTransitions = entries.ToArray();
                foreach (ChildAnimatorStateMachine sub in src.stateMachines)
                {
                    if (sub.stateMachine == null)
                        continue;
                    var list = new List<AnimatorTransition>();
                    foreach (AnimatorTransition t in src.GetStateMachineTransitions(sub.stateMachine))
                        AddIf(list, CloneBaseTransition(t));
                    m.SetStateMachineTransitions(machines[sub.stateMachine], list.ToArray());
                    FillTransitions(sub.stateMachine, seen);
                }
            }

            private AnimatorState CloneState(AnimatorState src)
            {
                if (src == null)
                    return null;
                AnimatorState done;
                if (states.TryGetValue(src, out done))
                    return done;
                var s = Register(new AnimatorState { name = src.name });
                states[src] = s;
                s.speed = src.speed;
                s.speedParameterActive = src.speedParameterActive;
                s.speedParameter = P(src.speedParameter);
                s.cycleOffset = src.cycleOffset;
                s.cycleOffsetParameterActive = src.cycleOffsetParameterActive;
                s.cycleOffsetParameter = P(src.cycleOffsetParameter);
                s.mirror = src.mirror;
                s.mirrorParameterActive = src.mirrorParameterActive;
                s.mirrorParameter = P(src.mirrorParameter);
                s.timeParameterActive = src.timeParameterActive;
                s.timeParameter = P(src.timeParameter);
                s.iKOnFeet = src.iKOnFeet;
                s.writeDefaultValues = src.writeDefaultValues;
                s.tag = src.tag;
                s.motion = CloneMotion(src.motion);
                CloneBehaviours(src.behaviours, s);
                return s;
            }

            private Motion CloneMotion(Motion motion)
            {
                var tree = motion as BlendTree;
                return tree != null ? CloneTree(tree) : motion;     // a clip is shared with the source
            }

            private BlendTree CloneTree(BlendTree src)
            {
                BlendTree done;
                if (trees.TryGetValue(src, out done))
                    return done;
                var t = Register(new BlendTree { name = src.name });
                trees[src] = t;
                t.blendType = src.blendType;
                t.blendParameter = P(src.blendParameter);
                t.blendParameterY = P(src.blendParameterY);
                t.minThreshold = src.minThreshold;
                t.maxThreshold = src.maxThreshold;
                t.useAutomaticThresholds = src.useAutomaticThresholds;
                ChildMotion[] children = src.children;
                for (int i = 0; i < children.Length; i++)
                {
                    children[i].motion = CloneMotion(children[i].motion);
                    children[i].directBlendParameter = P(children[i].directBlendParameter);
                }
                t.children = children;
                return t;
            }

            private AnimatorCondition[] Conditions(AnimatorCondition[] src)
            {
                var list = new AnimatorCondition[src.Length];
                for (int i = 0; i < src.Length; i++)
                    list[i] = new AnimatorCondition { parameter = P(src[i].parameter), mode = src[i].mode, threshold = src[i].threshold };
                return list;
            }

            private static void AddIf<T>(List<T> list, T item) where T : class
            {
                if (item != null)
                    list.Add(item);
            }

            // A transition whose destination is not part of the merged layer (and that is not an exit) is dropped: it would have no target.
            private bool Resolves(AnimatorTransitionBase src)
            {
                return src.isExit || (src.destinationState != null && states.ContainsKey(src.destinationState)) ||
                       (src.destinationStateMachine != null && machines.ContainsKey(src.destinationStateMachine));
            }

            private AnimatorStateTransition CloneStateTransition(AnimatorStateTransition src)
            {
                if (!Resolves(src))
                    return null;
                var t = Register(new AnimatorStateTransition { name = src.name });
                t.hasExitTime = src.hasExitTime;
                t.exitTime = src.exitTime;
                t.hasFixedDuration = src.hasFixedDuration;
                t.duration = src.duration;
                t.offset = src.offset;
                t.interruptionSource = src.interruptionSource;
                t.orderedInterruption = src.orderedInterruption;
                t.canTransitionToSelf = src.canTransitionToSelf;
                t.solo = src.solo;
                t.mute = src.mute;
                t.isExit = src.isExit;
                t.conditions = Conditions(src.conditions);
                SetDestination(t, src.destinationState, src.destinationStateMachine);
                return t;
            }

            private AnimatorTransition CloneBaseTransition(AnimatorTransition src)
            {
                if (!Resolves(src))
                    return null;
                var t = Register(new AnimatorTransition { name = src.name });
                t.solo = src.solo;
                t.mute = src.mute;
                t.isExit = src.isExit;
                t.conditions = Conditions(src.conditions);
                SetDestination(t, src.destinationState, src.destinationStateMachine);
                return t;
            }

            // A destination is a copy made in pass 1; one that was not reached (outside the layer) stays empty.
            private void SetDestination(AnimatorTransitionBase t, AnimatorState state, AnimatorStateMachine machine)
            {
                AnimatorState s;
                AnimatorStateMachine m;
                if (state != null && states.TryGetValue(state, out s))
                    t.destinationState = s;
                else if (machine != null && machines.TryGetValue(machine, out m))
                    t.destinationStateMachine = m;
            }

            private void CloneBehaviours(StateMachineBehaviour[] src, UnityEngine.Object owner)
            {
                var state = owner as AnimatorState;
                var machine = owner as AnimatorStateMachine;
                foreach (StateMachineBehaviour b in src)
                {
                    if (b == null)
                        continue;
                    ScriptableObject made = state != null ? state.AddStateMachineBehaviour(b.GetType()) : machine.AddStateMachineBehaviour(b.GetType());
                    if (made == null)
                        continue;
                    Undo.RegisterCreatedObjectUndo(made, "Merge controller");
                    EditorUtility.CopySerialized(b, made);
                    FixBehaviour(made);
                }
            }

            // Renames parameter names in the copy (leaf fields name / source / ParameterName: Parameter Driver, Play Audio) and moves a
            // layer control that points at an FX layer by the number of layers the TT_ controller had before the merge.
            private void FixBehaviour(ScriptableObject behaviour)
            {
                var so = new SerializedObject(behaviour);
                SerializedProperty p = so.GetIterator();
                bool playableFx = false;
                SerializedProperty layer = null;
                bool enter = true;
                while (p.Next(enter))
                {
                    enter = true;
                    if (p.propertyType == SerializedPropertyType.String && paramMap.Count > 0 &&
                        (p.name == "name" || p.name == "source" || p.name == "ParameterName") && paramMap.ContainsKey(p.stringValue))
                        p.stringValue = paramMap[p.stringValue];
                    else if (p.name == "playable" && p.propertyType == SerializedPropertyType.Enum && p.enumValueIndex >= 0 &&
                             p.enumValueIndex < p.enumNames.Length)
                        playableFx = p.enumNames[p.enumValueIndex] == "FX";
                    else if (p.name == "layer" && p.propertyType == SerializedPropertyType.Integer)
                        layer = p.Copy();
                }
                if (playableFx && layer != null && layer.intValue >= 0 && layer.intValue < sourceLayers)
                    layer.intValue += layerOffset;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // One line for the message under the layer picker row.
        internal static string ResultText(FxMergeResult result)
        {
            if (!result.ok)
                return result.error;
            if (result.layersAdded == 0)
                return "Nothing to merge: the controller has no layers.";
            return "Merged " + result.layersAdded + (result.layersAdded == 1 ? " layer" : " layers") + " and " + result.parametersAdded +
                (result.parametersAdded == 1 ? " parameter" : " parameters") + ". Copy of the controller: " + result.backup + ". Ctrl+Z undoes it.";
        }
    }
}

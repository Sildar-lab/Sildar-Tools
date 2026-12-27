using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Clean scan of the FX controller and the expression parameters (layers, parameters, DBT layer, referenced parameters).
    internal static partial class CleanScanner
    {
        // The parameter names of the Toggle Tweak cards and presets, and the ones that belong to something else (typed / external:
        // OSC, other tools). Both are never offered for removal.
        private static void CollectToolParameters(ToggleTweakProjectData project, out HashSet<string> toolParameters, out HashSet<string> externalParameters)
        {
            toolParameters = new HashSet<string>();
            externalParameters = new HashSet<string>();
            if (project == null)
                return;
            foreach (ToggleConfiguration t in project.toggles)
                if (t != null)
                    foreach (string owned in GameObjectToggleBuilder.OwnedParameterNames(t))
                    {
                        toolParameters.Add(owned);
                        // A typed or external parameter belongs to something else (OSC, other tools): it is never offered.
                        if (t.parameterIsExternal)
                            externalParameters.Add(owned);
                    }
            foreach (PresetConfiguration preset in project.presets)
                if (preset != null && !string.IsNullOrEmpty(preset.parameterName))
                    toolParameters.Add(preset.parameterName);
        }

        // The one definition of "FX parameter nothing uses": not read by any layer of the FX, not an Expression Parameter, not a
        // card / preset parameter, not a VRChat built-in, not external, not a gesture / face tracking parameter, not the DBT weight
        // while the DBT layer exists. The Clean scan and the Parameters tab "Leftover" section both call this.
        private static void AddUnusedFxParameters(AnimatorController fx, VRCExpressionParameters parameters, HashSet<string> toolParameters,
                                                  HashSet<string> externalParameters, bool dbtLayerExists, List<CleanItem> items)
        {
            HashSet<string> referenced = CollectReferencedParameters(fx);
            var expressionNames = new HashSet<string>(parameters != null && parameters.parameters != null
                ? parameters.parameters.Where(p => p != null).Select(p => p.name)
                : Enumerable.Empty<string>());

            foreach (AnimatorControllerParameter p in fx.parameters)
            {
                if (referenced.Contains(p.name) || expressionNames.Contains(p.name) ||
                    toolParameters.Contains(p.name) || MenuParameterCheck.IsBuiltIn(p.name) ||
                    IsProtectedParameter(p.name, externalParameters, dbtLayerExists))
                    continue;

                items.Add(new CleanItem
                {
                    category = CleanCategory.FxParameters,
                    action = CleanAction.RemoveFxParameter,
                    label = p.name,
                    detail = p.type.ToString(),
                    name = p.name,
                    include = true
                });
            }
        }

        // The unused FX parameters of an avatar as Clean items (Execute removes the ones with include set, one Undo step). Empty
        // when the avatar has no FX controller.
        internal static List<CleanItem> FindUnusedFxParameters(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor)
        {
            var items = new List<CleanItem>();
            AnimatorController fx = descriptor == null ? null : GetFx(descriptor);
            if (fx == null)
                return items;
            CollectToolParameters(project, out HashSet<string> toolParameters, out HashSet<string> externalParameters);
            bool dbtLayerExists = fx.layers.Any(l => l.name == GameObjectToggleBuilder.DbtLayerName);
            AddUnusedFxParameters(fx, descriptor.expressionParameters, toolParameters, externalParameters, dbtLayerExists, items);
            return items;
        }

        // The Expression Parameter rows the Parameters tab "Remove unused" button takes (the same rows, built the same way as
        // RemoveUnusedParameters), so Clean and the tab always list the same names. Empty without an Expression Parameters asset.
        internal static List<ParameterRow> UnusedExpressionRows(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor)
        {
            VRCExpressionParameters parameters = descriptor == null ? null : descriptor.expressionParameters;
            if (parameters == null || parameters.parameters == null)
                return new List<ParameterRow>();
            GameObject avatar = descriptor.gameObject;
            if (MaBuildParts.HasUnreadable(avatar))
                return new List<ParameterRow>();   // fail closed: a Merge Animator we can not read may use any parameter
            List<ParameterRow> rows = ParameterRows.Build(project, parameters, ParameterOwners.BuildTimeNames(avatar),
                AvatarDescriptorUtility.GetFxController(descriptor, false));
            HashSet<string> unused = ParameterHints.UnusedNames(rows, AllControllers(descriptor), descriptor.expressionsMenu, avatar);
            return ParameterEdit.UnusedRows(rows, true, unused);
        }

        // Parameters and layers of the current avatar.
        private static void ScanAvatar(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, CleanScan scan)
        {
            VRCExpressionParameters parameters = descriptor.expressionParameters;
            var fx = GetFx(descriptor);
            scan.fxPath = fx != null ? AssetDatabase.GetAssetPath(fx) : "";
            scan.parametersPath = parameters != null ? AssetDatabase.GetAssetPath(parameters) : "";

            CollectToolParameters(project, out HashSet<string> toolParameters, out HashSet<string> externalParameters);
            bool dbtLayerExists = fx != null && fx.layers.Any(l => l.name == GameObjectToggleBuilder.DbtLayerName);
            // Another avatar with the same files (PC and Quest): what it still uses goes to "Other or unknown".
            List<SharedAvatarFiles.Share> shares = SharedAvatarFiles.Find(descriptor);
            scan.notes.AddRange(SharedAvatarFiles.CleanNotes(shares));
            List<HashSet<string>> unusedByOthers = parameters == null ? new List<HashSet<string>>() : shares
                .Where(s => s.other.expressionParameters == parameters)
                .Select(s => new HashSet<string>(UnusedExpressionRows(project, s.other).Select(r => r.name))).ToList();

            // Expression parameters: the Parameters tab "Remove unused" list (UnusedNames + UnusedRows), the one rule for both.
            foreach (ParameterRow row in UnusedExpressionRows(project, descriptor))
            {
                VRCExpressionParameters.Parameter p = parameters.parameters[row.index];
                bool madeByTool = p.name.StartsWith(GameObjectToggleBuilder.ParameterPrefix, StringComparison.Ordinal);
                bool otherUses = unusedByOthers.Any(unused => !unused.Contains(p.name));
                scan.items.Add(new CleanItem
                {
                    category = CleanCategory.ExpressionParameters,
                    action = CleanAction.RemoveExpressionParameter,
                    label = p.name,
                    detail = p.valueType + (p.networkSynced ? ", synced (" + p.GetBitWidthByType() + " bits)" : ", not synced") +
                             (madeByTool ? ", made by Toggle Tweak" : ""),
                    name = p.name,
                    include = madeByTool,
                    thisAvatar = !otherUses
                });
            }

            if (fx == null)
            {
                scan.notes.Add("The avatar has no FX controller, so FX parameters and layers were not checked.");
                return;
            }

            // Leftovers: layers named "TT ..." that no toggle of the Toggles tab owns.
            ScanLeftovers(project, fx, shares, toolParameters, scan);

            // FX parameters that nothing in the FX controller uses.
            AddUnusedFxParameters(fx, parameters, toolParameters, externalParameters, dbtLayerExists, scan.items);

            // Empty layers (never the first layer).
            AnimatorControllerLayer[] layers = fx.layers;
            for (int i = 1; i < layers.Length; i++)
            {
                AnimatorStateMachine machine = layers[i].stateMachine;
                bool empty = machine == null || (machine.states.Length == 0 && machine.stateMachines.Length == 0);
                if (!empty || layers[i].syncedLayerIndex >= 0 || IsVrcLayerName(layers[i].name) || AvatarPartKinds.IsHandsOffLayer(fx, i))
                    continue;
                // The shared DBT layer is never listed as empty while it is owned.
                if (layers[i].name == GameObjectToggleBuilder.DbtLayerName && DbtLayerOwned(project, machine))
                    continue;

                scan.items.Add(new CleanItem
                {
                    category = CleanCategory.FxLayers,
                    action = CleanAction.RemoveFxLayer,
                    label = layers[i].name,
                    detail = "Layer " + i + ", no states",
                    name = layers[i].name,
                    include = true
                });
            }

            ScanUnusedControllerObjects(fx, scan);
        }

        private static void ScanLeftovers(ToggleTweakProjectData project, AnimatorController fx, List<SharedAvatarFiles.Share> shares,
                                          HashSet<string> toolParameters, CleanScan scan)
        {
            if (project == null)
                return;

            var owned = new HashSet<string>(project.toggles.Where(t => t != null && !string.IsNullOrEmpty(t.layerName)).Select(t => t.layerName));
            // The Vector defaults layer belongs to Toggle Tweak itself (Apply keeps it up to date).
            owned.Add(GameObjectToggleBuilder.VectorDefaultsLayerName);
            foreach (PresetConfiguration preset in project.presets)
                if (preset != null && !string.IsNullOrEmpty(preset.layerName))
                    owned.Add(preset.layerName);
            var parameterTypes = new Dictionary<string, AnimatorControllerParameterType>();
            foreach (AnimatorControllerParameter p in fx.parameters)
                parameterTypes[p.name] = p.type;
            List<ToggleTweakProjectData> otherData = null;
            var owners = new SortedSet<string>(StringComparer.Ordinal);

            foreach (AnimatorControllerLayer layer in fx.layers)
            {
                if (!layer.name.StartsWith(GameObjectToggleBuilder.LayerPrefix, StringComparison.Ordinal) || layer.stateMachine == null || IsVrcLayerName(layer.name))
                    continue;

                // The shared DBT layer (state "(WD On) TT DBT" or the old "DBT", the menu folders, the "TT <name>" leaves, parameter TT_Weight)
                // is never listed while it is owned. Only a leaf on a parameter that no toggle uses any more is reported.
                if (layer.name == GameObjectToggleBuilder.DbtLayerName)
                {
                    if (owned.Contains(layer.name) || DbtLayerOwned(project, layer.stateMachine))
                    {
                        ReportUnusedDbtLeaves(project, layer.stateMachine, scan);
                        continue;
                    }
                }
                else if (owned.Contains(layer.name))
                {
                    continue;
                }

                // The parameter of the layer: the one used in its transitions or blend tree (TT_ first). Never one a card or
                // preset of this avatar has ("Only while" reads it): cleaning would take that card's menu button.
                // A Reaction card's layer also reads values (Voice, a contact): only its own yes/no menu switch counts.
                bool isLive = GameObjectToggleBuilder.HasLiveStates(layer);
                var names = new HashSet<string>();
                CollectFromMachine(layer.stateMachine, names);
                names.ExceptWith(toolParameters);
                if (isLive)
                    names.RemoveWhere(n => !n.StartsWith(GameObjectToggleBuilder.ParameterPrefix, StringComparison.Ordinal) ||
                                           !parameterTypes.TryGetValue(n, out AnimatorControllerParameterType t) || t != AnimatorControllerParameterType.Bool);
                string parameter = names.Where(parameterTypes.ContainsKey)
                    .OrderBy(n => n.StartsWith(GameObjectToggleBuilder.ParameterPrefix, StringComparison.Ordinal) ? 0 : 1)
                    .FirstOrDefault() ?? "";

                // Its clips: the Off and On states or the first and last motion of a blend tree.
                AnimationClip onClip = null, offClip = null;
                foreach (ChildAnimatorState child in layer.stateMachine.states)
                {
                    if (child.state == null)
                        continue;
                    var tree = child.state.motion as BlendTree;
                    if (tree != null && tree.children.Length > 0)
                    {
                        offClip = tree.children[0].motion as AnimationClip;
                        onClip = tree.children[tree.children.Length - 1].motion as AnimationClip;
                    }
                    else if (child.state.name == "On")
                        onClip = child.state.motion as AnimationClip;
                    else if (child.state.name == "Off")
                        offClip = child.state.motion as AnimationClip;
                }

                // A Reaction's tree has its clips in any order: Idle plays the Off clip, the other one is On.
                if (isLive)
                {
                    offClip = layer.stateMachine.states.First(s => s.state.name == GameObjectToggleBuilder.IdleStateName).state.motion as AnimationClip;
                    onClip = GameObjectToggleBuilder.AllClips(layer.stateMachine.states.First(s => s.state.name == GameObjectToggleBuilder.LiveStateName).state.motion, 0)
                        .FirstOrDefault(c => c != offClip);
                }

                bool isSlider = parameterTypes.TryGetValue(parameter, out AnimatorControllerParameterType type) &&
                                type == AnimatorControllerParameterType.Float;
                // A card of an avatar that shares the menu or parameters: cleaning would take that avatar's button and parameter.
                bool otherOwns = shares.Any(s => s.OwnsLayer(layer, project));
                if (!otherOwns)
                {
                    // The same, but that avatar is not in an open scene: its Avatar Data still has the card.
                    if (otherData == null)
                        otherData = OtherAvatarData(project);
                    ToggleTweakProjectData owner = otherData.FirstOrDefault(d => HasCardOf(d, layer, parameter));
                    otherOwns = owner != null;
                    if (otherOwns)
                        owners.Add(owner.name);
                }
                int clips = (onClip != null ? 1 : 0) + (offClip != null && offClip != onClip ? 1 : 0);
                scan.items.Add(new CleanItem
                {
                    category = CleanCategory.Leftovers,
                    action = CleanAction.RemoveLeftover,
                    label = layer.name,
                    detail = (parameter.Length > 0 ? "parameter " + parameter : "no parameter") + ", " + clips + (clips == 1 ? " clip" : " clips") +
                             (isSlider ? ", Radial" : "") + (isLive ? ", Reaction" : ""),
                    layerName = layer.name,
                    parameterName = parameter,
                    isSlider = isSlider,
                    isLive = isLive,
                    onClip = onClip,
                    offClip = offClip,
                    include = true,
                    thisAvatar = !otherOwns
                });
            }
            foreach (string name in owners.Take(3))
                scan.notes.Add("Careful: the Toggle Tweak data '" + name + "' still has cards for some leftovers here (an avatar in another scene, or older data). " +
                               "They are under 'Other or unknown'.");
        }

        // Every other Avatar Data in the project (not the backups in Trash and backup folders).
        private static List<ToggleTweakProjectData> OtherAvatarData(ToggleTweakProjectData project)
        {
            List<ToggleTweakProjectData> all = CollectDataAssets(project, new HashSet<string>());
            all.Remove(project);
            return all;
        }

        // True when a card or preset of `data` made this layer: the same layer name and one of its clips plays in it (a card), or
        // the same layer name and parameter (a preset). A name alone is not enough: many avatars have a "TT Hat".
        private static bool HasCardOf(ToggleTweakProjectData data, AnimatorControllerLayer layer, string parameter)
        {
            if (parameter.Length > 0 && data.presets.Any(p => p != null && p.layerName == layer.name && p.parameterName == parameter))
                return true;
            List<ToggleConfiguration> cards = data.toggles.Where(t => t != null && (t.layerName == layer.name ||
                t.inDbt && layer.name == GameObjectToggleBuilder.DbtLayerName)).ToList();
            if (cards.Count == 0)
                return false;
            var clips = new HashSet<AnimationClip>(MenuImportScanner.AllStates(layer.stateMachine)
                .SelectMany(s => GameObjectToggleBuilder.AllClips(s.motion, 0)).Where(c => c != null));
            return cards.Any(t => GameObjectToggleBuilder.ClipsOf(t).Any(c => c != null && clips.Contains(c)));
        }

        private static readonly HashSet<string> VrcLayerNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Base Layer", "Base", "Additive", "Gesture", "Action", "FX", "Sitting", "TPose", "IKPose", "AllParts", "All Parts",
            "Left Hand", "Right Hand", "LeftHand", "RightHand", "Head", "Left Foot", "Right Foot", "Left Finger", "Right Finger"
        };

        // The VRChat layers are never listed.
        private static bool IsVrcLayerName(string name)
        {
            return !string.IsNullOrEmpty(name) && VrcLayerNames.Contains(name.Trim());
        }

        // External parameters, TT_Weight while the DBT layer exists, and gesture and face tracking parameters (face tracking is
        // often only set by OSC, so it looks unused) are never offered for removal.
        private static bool IsProtectedParameter(string name, HashSet<string> externalParameters, bool dbtLayerExists)
        {
            return externalParameters.Contains(name) || IsProtectedName(name, dbtLayerExists);
        }

        // The names "unused" never offers, whoever owns them: TT_Weight while the DBT layer exists, gesture and face tracking
        // names. ParameterHints.UnusedNames (Clean and the Parameters tab) skips them too.
        internal static bool IsProtectedName(string name, bool dbtLayerExists)
        {
            return (dbtLayerExists && name == GameObjectToggleBuilder.DbtWeightParameter) ||
                   AvatarPartKinds.IsGestureParameter(name) || AvatarPartKinds.IsFaceTrackingParameter(name);
        }

        // The shared DBT layer is owned while: a toggle has inDbt, OR a leaf runs on the parameter of a toggle (typed names and
        // external parameters too), OR a folder or leaf is named from a menu ("(WD On) <menu>") or a toggle ("TT <toggle name>").
        internal static bool DbtLayerOwned(ToggleTweakProjectData project, AnimatorStateMachine machine)
        {
            if (project == null || project.toggles == null)
                return false;
            if (project.toggles.Any(t => t != null && t.inDbt))
                return true;
            if (machine == null)
                return false;

            var parameters = new HashSet<string>();
            var leafNames = new HashSet<string>();
            foreach (ToggleConfiguration toggle in project.toggles)
            {
                if (toggle == null)
                    continue;
                foreach (string owned in GameObjectToggleBuilder.OwnedParameterNames(toggle))
                    parameters.Add(owned);
                if (!string.IsNullOrWhiteSpace(toggle.toggleName))
                {
                    leafNames.Add(GameObjectToggleBuilder.DbtLeafName(toggle.toggleName));
                    leafNames.Add(GameObjectToggleBuilder.DbtLeafName(toggle.toggleName.Trim()));
                }
            }
            var menuNames = new List<string>();
            if (project.groups != null)
                foreach (ToggleGroup group in project.groups)
                    if (group != null)
                        menuNames.Add(GameObjectToggleBuilder.DbtWdOnPrefix + (string.IsNullOrWhiteSpace(group.groupName) ? "Menu" : group.groupName.Trim()));

            var trees = new List<BlendTree>();
            CollectDbtTrees(machine, trees);
            foreach (BlendTree tree in trees)
            {
                if (tree.blendType != BlendTreeType.Direct && parameters.Contains(tree.blendParameter ?? ""))
                    return true;
                if (leafNames.Contains(tree.name))
                    return true;
                foreach (string menu in menuNames)
                    if (tree.name == menu || tree.name.StartsWith(menu + " [", StringComparison.Ordinal))
                        return true;
            }

            var used = new HashSet<string>();
            CollectFromMachine(machine, used);
            return parameters.Any(used.Contains);
        }

        private static void CollectDbtTrees(AnimatorStateMachine machine, List<BlendTree> trees)
        {
            if (machine == null)
                return;
            foreach (ChildAnimatorState child in machine.states)
                if (child.state != null)
                    CollectDbtTrees(child.state.motion as BlendTree, trees, 0);
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                CollectDbtTrees(sub.stateMachine, trees);
        }

        private static void CollectDbtTrees(BlendTree tree, List<BlendTree> trees, int depth)
        {
            if (tree == null || depth > 16 || trees.Contains(tree))
                return;
            trees.Add(tree);
            foreach (ChildMotion child in tree.children)
                CollectDbtTrees(child.motion as BlendTree, trees, depth + 1);
        }

        // The DBT layer is owned, but a leaf runs on a parameter that no toggle uses any more. Only reported: Clean cannot remove
        // a child of a blend tree safely, so the item has no check box and Execute ignores it.
        private static void ReportUnusedDbtLeaves(ToggleTweakProjectData project, AnimatorStateMachine machine, CleanScan scan)
        {
            if (project == null || project.toggles == null)
                return;
            var parameters = new HashSet<string>(project.toggles
                .Where(t => t != null).SelectMany(t => GameObjectToggleBuilder.OwnedParameterNames(t)));

            var trees = new List<BlendTree>();
            CollectDbtTrees(machine, trees);
            var seen = new HashSet<BlendTree>();
            foreach (BlendTree folder in trees.Where(tree => tree.blendType == BlendTreeType.Direct))
                foreach (ChildMotion child in folder.children)
                {
                    var leaf = child.motion as BlendTree;
                    if (leaf == null || leaf.blendType == BlendTreeType.Direct || string.IsNullOrEmpty(leaf.blendParameter) ||
                        leaf.blendParameter == GameObjectToggleBuilder.DbtWeightParameter || parameters.Contains(leaf.blendParameter) ||
                        !seen.Add(leaf))
                        continue;

                    scan.items.Add(new CleanItem
                    {
                        category = CleanCategory.UnusedControllerObjects,
                        action = CleanAction.RemoveUnusedControllerObjects,
                        label = "Unused DBT leaf",
                        detail = "'" + leaf.name + "' runs on the parameter '" + leaf.blendParameter + "' that no toggle uses. Only reported: Clean does not remove it.",
                        name = scan.fxPath,
                        include = false,
                        reportOnly = true
                    });
                }
        }

        // Objects inside the FX controller file that no layer uses. Nothing is checked at first.
        private static void ScanUnusedControllerObjects(AnimatorController fx, CleanScan scan)
        {
            ControllerCleaner.Report found = ControllerCleaner.Find(fx);
            if (found.unused.Count == 0)
                return;

            scan.items.Add(new CleanItem
            {
                category = CleanCategory.UnusedControllerObjects,
                action = CleanAction.RemoveUnusedControllerObjects,
                label = Path.GetFileName(scan.fxPath),
                detail = found.Describe(),
                name = scan.fxPath,
                include = false
            });
        }

        private static AnimatorController GetFx(VRCAvatarDescriptor descriptor)
        {
            return AvatarDescriptorUtility.GetFxController(descriptor, true);
        }

        internal static IEnumerable<AnimatorController> AllControllers(VRCAvatarDescriptor descriptor)
        {
            var result = new List<AnimatorController>();
            foreach (var group in new[] { descriptor.baseAnimationLayers, descriptor.specialAnimationLayers })
            {
                if (group == null)
                    continue;
                foreach (VRCAvatarDescriptor.CustomAnimLayer layer in group)
                {
                    var controller = layer.animatorController as AnimatorController;
                    if (controller != null && !result.Contains(controller))
                        result.Add(controller);
                }
            }
            return result;
        }

        // Every parameter name that the controller uses: conditions, blend trees, state settings,
        // and any text field of a state behaviour (for example an Avatar Parameter Driver).
        // keepLayer (optional): only the layers with a name that it accepts are read.
        internal static HashSet<string> CollectReferencedParameters(AnimatorController controller, System.Predicate<string> keepLayer = null)
        {
            var names = new HashSet<string>();
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                if (keepLayer != null && !keepLayer(layer.name))
                    continue;
                CollectFromLayer(controller, layer, names);
            }
            return names;
        }

        // The parameter names one layer of the controller uses (the same reading as CollectReferencedParameters).
        internal static HashSet<string> CollectLayerParameters(AnimatorController controller, AnimatorControllerLayer layer)
        {
            var names = new HashSet<string>();
            CollectFromLayer(controller, layer, names);
            return names;
        }

        private static void CollectFromLayer(AnimatorController controller, AnimatorControllerLayer layer, HashSet<string> names)
        {
            if (layer.stateMachine != null)
                CollectFromMachine(layer.stateMachine, names);
            if (layer.syncedLayerIndex >= 0)
                foreach (UnityEngine.Object motion in AllSyncedMotions(controller, layer))
                    CollectFromMotion(motion as Motion, names);
        }

        private static IEnumerable<UnityEngine.Object> AllSyncedMotions(AnimatorController controller, AnimatorControllerLayer layer)
        {
            var list = new List<UnityEngine.Object>();
            AnimatorControllerLayer source = controller.layers[layer.syncedLayerIndex];
            if (source.stateMachine == null)
                return list;
            foreach (ChildAnimatorState child in source.stateMachine.states)
                list.Add(layer.GetOverrideMotion(child.state));
            return list;
        }

        private static void CollectFromMachine(AnimatorStateMachine machine, HashSet<string> names)
        {
            foreach (AnimatorStateTransition t in machine.anyStateTransitions)
                CollectConditions(t.conditions, names);
            foreach (AnimatorTransition t in machine.entryTransitions)
                CollectConditions(t.conditions, names);
            CollectBehaviours(machine.behaviours, names);

            foreach (ChildAnimatorState child in machine.states)
            {
                AnimatorState state = child.state;
                if (state == null)
                    continue;
                foreach (AnimatorStateTransition t in state.transitions)
                    CollectConditions(t.conditions, names);
                if (state.speedParameterActive) names.Add(state.speedParameter);
                if (state.timeParameterActive) names.Add(state.timeParameter);
                if (state.mirrorParameterActive) names.Add(state.mirrorParameter);
                if (state.cycleOffsetParameterActive) names.Add(state.cycleOffsetParameter);
                CollectFromMotion(state.motion, names);
                CollectBehaviours(state.behaviours, names);
            }

            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
            {
                if (sub.stateMachine == null)
                    continue;
                foreach (AnimatorTransition t in machine.GetStateMachineTransitions(sub.stateMachine))
                    CollectConditions(t.conditions, names);
                CollectFromMachine(sub.stateMachine, names);
            }
        }

        private static void CollectConditions(AnimatorCondition[] conditions, HashSet<string> names)
        {
            if (conditions == null)
                return;
            foreach (AnimatorCondition c in conditions)
                names.Add(c.parameter);
        }

        private static void CollectFromMotion(Motion motion, HashSet<string> names)
        {
            var tree = motion as BlendTree;
            if (tree == null)
                return;
            names.Add(tree.blendParameter);
            names.Add(tree.blendParameterY);
            foreach (ChildMotion child in tree.children)
            {
                if (tree.blendType == BlendTreeType.Direct)
                    names.Add(child.directBlendParameter);
                CollectFromMotion(child.motion, names);
            }
        }

        private static void CollectBehaviours(StateMachineBehaviour[] behaviours, HashSet<string> names)
        {
            if (behaviours == null)
                return;
            foreach (StateMachineBehaviour behaviour in behaviours)
            {
                if (behaviour == null)
                    continue;
                var so = new SerializedObject(behaviour);
                SerializedProperty it = so.GetIterator();
                while (it.Next(true))
                    if (it.propertyType == SerializedPropertyType.String && !string.IsNullOrEmpty(it.stringValue))
                        names.Add(it.stringValue);
            }
        }
    }
}

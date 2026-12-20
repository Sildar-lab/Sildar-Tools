using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The three kinds of parameter a toggle can use.
    //   Toggle: Bool parameter, on/off, one Toggle control.
    //   Slider: Float parameter (0 to 1), a blend tree in the FX layer, one Radial Puppet control.
    //   Choice: used only by Import Menu to describe one Int option of an old menu (the old choice list is gone).
    //   ChoiceCard: Int parameter of one Choice card (ToggleKind.Choice). The card has all options;
    //           its menu control is a sub-menu with one Toggle button per option.
    //   Puppet: Float parameters (2 or 4) of one puppet card (ToggleKind.Puppet); one TwoAxis or FourAxis Puppet control.
    internal enum ToggleParameterKind
    {
        Toggle,
        Slider,
        Choice,
        ChoiceCard,
        Puppet
    }

    internal static partial class GameObjectToggleBuilder
    {
        private const string SliderStateName = "Slider";

        public static ToggleGroup FindGroupOf(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            if (project == null || toggle == null || string.IsNullOrEmpty(toggle.groupId))
                return null;
            return project.groups.FirstOrDefault(g => g != null && g.Id == toggle.groupId);
        }

        public static ToggleParameterKind GetKind(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            if (toggle.kind == ToggleKind.Choice)
                return ToggleParameterKind.ChoiceCard;
            if (toggle.kind == ToggleKind.Puppet)
                return ToggleParameterKind.Puppet;
            if (toggle.kind == ToggleKind.Slider)
                return ToggleParameterKind.Slider;
            return ToggleParameterKind.Toggle;
        }

        // Saved: whether VRChat remembers the parameter value.
        public static bool GetSaved(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            return toggle.saved;
        }

        // Synced: whether the parameter is sent to other players (and costs bits).
        public static bool GetSynced(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            return toggle.synced;
        }

        public static string KindTypeName(ToggleParameterKind kind)
        {
            switch (kind)
            {
                case ToggleParameterKind.Slider:
                case ToggleParameterKind.Puppet: return "Float";
                case ToggleParameterKind.ChoiceCard: return "Int";
                default: return "Bool";
            }
        }

        private static AnimatorControllerParameterType AnimatorTypeOf(ToggleParameterKind kind)
        {
            switch (kind)
            {
                case ToggleParameterKind.Slider:
                case ToggleParameterKind.Puppet: return AnimatorControllerParameterType.Float;
                case ToggleParameterKind.ChoiceCard: return AnimatorControllerParameterType.Int;
                default: return AnimatorControllerParameterType.Bool;
            }
        }

        private static VRCExpressionParameters.ValueType ExpressionTypeOf(ToggleParameterKind kind)
        {
            switch (kind)
            {
                case ToggleParameterKind.Slider:
                case ToggleParameterKind.Puppet: return VRCExpressionParameters.ValueType.Float;
                case ToggleParameterKind.ChoiceCard: return VRCExpressionParameters.ValueType.Int;
                default: return VRCExpressionParameters.ValueType.Bool;
            }
        }

        // ------------------------------------------------------------ default value

        // The default of the parameter as a number (Bool: 0 or 1, Float: 0 to 1, Int: the option value).
        private static float GetDefaultValue(ToggleConfiguration toggle, ToggleParameterKind kind)
        {
            switch (kind)
            {
                case ToggleParameterKind.Slider:
                    return Mathf.Clamp01(toggle.defaultSlider);
                case ToggleParameterKind.ChoiceCard:
                    return toggle.defaultChoice;
                case ToggleParameterKind.Puppet:
                    return 0f;
                default:
                    return toggle.defaultEnabled ? 1f : 0f;
            }
        }

        // ------------------------------------------------------------ parameter names

        // Errors that depend on the kind. Nothing is changed.
        private static void AddKindErrors(ToggleConfiguration toggle, string parameterName, List<string> errors)
        {
            AddChoiceCardErrors(toggle, errors);
            AddPuppetErrors(toggle, errors);

            if (!string.IsNullOrWhiteSpace(toggle.parameterName) && toggle.parameterName.Trim() != parameterName)
                errors.Add("This toggle is on the avatar with the parameter '" + toggle.parameterName +
                           "', but it now needs '" + parameterName + "' because its type or menu changed. " +
                           "Remove the toggle from the avatar first, then Apply again.");
        }

        // ------------------------------------------------------------ parameters

        private static void EnsureAnimatorParameterOfKind(
            AnimatorController controller, string name, ToggleParameterKind kind, float defaultValue, bool leaveExisting = false)
        {
            AnimatorControllerParameterType type = AnimatorTypeOf(kind);
            AnimatorControllerParameter[] existing = controller.parameters;
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].name != name)
                    continue;

                if (existing[i].type != type || leaveExisting)
                    return;

                bool changed = false;
                if (type == AnimatorControllerParameterType.Bool && existing[i].defaultBool != (defaultValue > 0.5f))
                {
                    existing[i].defaultBool = defaultValue > 0.5f;
                    changed = true;
                }
                else if (type == AnimatorControllerParameterType.Int && existing[i].defaultInt != Mathf.RoundToInt(defaultValue))
                {
                    existing[i].defaultInt = Mathf.RoundToInt(defaultValue);
                    changed = true;
                }
                else if (type == AnimatorControllerParameterType.Float && !Mathf.Approximately(existing[i].defaultFloat, defaultValue))
                {
                    existing[i].defaultFloat = defaultValue;
                    changed = true;
                }

                if (changed)
                    controller.parameters = existing;
                return;
            }

            controller.AddParameter(new AnimatorControllerParameter
            {
                name = name,
                type = type,
                defaultBool = defaultValue > 0.5f,
                defaultInt = Mathf.RoundToInt(defaultValue),
                defaultFloat = defaultValue
            });
        }

        // Creates the Expression Parameter or updates its default and Saved flag.
        // Synced is always on, because other players must see the change.
        private static void EnsureExpressionParameterOfKind(
            VRCExpressionParameters parameters, string name, ToggleParameterKind kind, float defaultValue, bool saved, bool synced,
            SyncSettings sync, bool leaveExisting = false)
        {
            List<VRCExpressionParameters.Parameter> list = parameters.parameters.ToList();
            VRCExpressionParameters.Parameter existing = list.FirstOrDefault(p => p != null && p.name == name);

            // An existing parameter is not made by Toggle Tweak: nothing in it is changed.
            if (existing != null && leaveExisting)
                return;

            if (existing != null)
            {
                existing.defaultValue = defaultValue;
                existing.saved = saved;
                existing.networkSynced = synced;
                ApplySync(existing, kind, sync);
            }
            else
            {
                var created = new VRCExpressionParameters.Parameter
                {
                    name = name,
                    valueType = ExpressionTypeOf(kind),
                    defaultValue = defaultValue,
                    saved = saved,
                    networkSynced = synced
                };
                ApplySync(created, kind, sync);
                list.Add(created);
            }

            parameters.parameters = list.ToArray();
        }

        // ------------------------------------------------------------ layers

        // One state with a 1D blend tree on the Float parameter: the Off clip at 0 and the On clip at 1.
        private static void EnsureSliderStates(
            AnimatorController controller, AnimatorStateMachine machine, ToggleConfiguration toggle,
            string parameterName, bool writeDefaults)
        {
            AnimatorState state = FindState(machine, SliderStateName);
            if (state == null)
            {
                if (machine.states.Length != 0)
                {
                    Debug.LogWarning("Toggle Tweak: layer '" + toggle.layerName +
                        "' has a different structure than expected. It was left unchanged.");
                    return;
                }

                state = AddStateForUndo(machine, SliderStateName, new Vector3(300f, 0f, 0f));
                state.writeDefaultValues = writeDefaults;
            }

            if (state.motion == null)
            {
                var tree = new BlendTree
                {
                    name = "Slider " + toggle.toggleName,
                    blendType = BlendTreeType.Simple1D,
                    blendParameter = parameterName,
                    useAutomaticThresholds = false,
                    hideFlags = HideFlags.HideInHierarchy
                };
                AssetDatabase.AddObjectToAsset(tree, controller);
                Undo.RegisterCreatedObjectUndo(tree, "Toggle Tweak");
                RecordNow(tree);
                tree.children = RadialChildren(toggle);
                SetMotion(state, tree);
            }
            else if (state.motion is BlendTree existing && existing.blendType == BlendTreeType.Simple1D)
            {
                // Refreshed on every Apply, so added or removed middle steps reach the layer (same children as before
                // for a card without steps).
                ChildMotion[] wanted = RadialChildren(toggle);
                if (!SameChildren(existing.children, wanted))
                {
                    RecordNow(existing);
                    existing.children = wanted;
                    EditorUtility.SetDirty(existing);
                }
            }

            SetDefaultState(machine, state);
            EditorUtility.SetDirty(machine);
        }

        // The children of a Radial card's 1D tree: Off at 0, the middle steps, On at 1 (redesign plan Stage 2b).
        internal static ChildMotion[] RadialChildren(ToggleConfiguration toggle)
        {
            var children = new List<ChildMotion> { new ChildMotion { motion = toggle.offClip, threshold = 0f, timeScale = 1f } };
            if (toggle.radialSteps != null)
                foreach (RadialStep step in toggle.radialSteps.Where(s => s != null && s.clip != null && s.threshold > 0f && s.threshold < 1f)
                             .OrderBy(s => s.threshold))
                    children.Add(new ChildMotion { motion = step.clip, threshold = step.threshold, timeScale = 1f });
            children.Add(new ChildMotion { motion = toggle.onClip, threshold = 1f, timeScale = 1f });
            return children.ToArray();
        }

        private static bool SameChildren(ChildMotion[] a, ChildMotion[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i].motion != b[i].motion || !Mathf.Approximately(a[i].threshold, b[i].threshold))
                    return false;
            return true;
        }

        // The blend trees of a layer (sub-assets of the controller): every state's tree and the trees nested inside it, in
        // sub-state machines too. They are removed with the layer (redesign plan Stage 1b: nested trees were left behind).
        private static List<BlendTree> FindLayerBlendTrees(AnimatorControllerLayer layer)
        {
            var trees = new List<BlendTree>();
            if (layer.stateMachine == null)
                return trees;
            foreach (AnimatorState state in MenuImportScanner.AllStates(layer.stateMachine))
                AddTreeAndChildren(state != null ? state.motion as BlendTree : null, trees, 0);
            return trees;
        }

        private static void AddTreeAndChildren(BlendTree tree, List<BlendTree> trees, int depth)
        {
            if (tree == null || depth > 16 || trees.Contains(tree))
                return;
            trees.Add(tree);
            foreach (ChildMotion child in tree.children)
                AddTreeAndChildren(child.motion as BlendTree, trees, depth + 1);
        }

        // Removes a layer (synced layers kept right) and its blend trees. A tree another layer still uses is kept.
        internal static void RemoveLayerWithTrees(AnimatorController controller, int index)
        {
            if (controller == null || index < 0 || index >= controller.layers.Length)
                return;
            List<BlendTree> trees = FindLayerBlendTrees(controller.layers[index]);
            RemoveLayerKeepSync(controller, index);
            var stillUsed = new HashSet<BlendTree>();
            foreach (AnimatorControllerLayer layer in controller.layers)
                foreach (BlendTree tree in FindLayerBlendTrees(layer))
                    stillUsed.Add(tree);
            DeleteBlendTrees(controller, trees.Where(t => !stillUsed.Contains(t)).ToList());
        }

        private static void DeleteBlendTrees(AnimatorController controller, List<BlendTree> trees)
        {
            string controllerPath = AssetDatabase.GetAssetPath(controller);
            foreach (BlendTree tree in trees)
            {
                if (tree == null)
                    continue;

                // Only blend trees that are stored inside this controller file are removed.
                if (AssetDatabase.GetAssetPath(tree) != controllerPath || AssetDatabase.IsMainAsset(tree))
                    continue;

                // Through Undo: Ctrl+Z after Remove or Move into DBT brings the blend tree back.
                Undo.DestroyObjectImmediate(tree);
            }
        }

        // ------------------------------------------------------------ menu controls

        private static bool ControlMatches(
            VRCExpressionsMenu.Control control, string parameterName, ToggleParameterKind kind)
        {
            if (control == null)
                return false;

            if (kind == ToggleParameterKind.Puppet)
                return PuppetControlMatches(control, parameterName);

            if (kind == ToggleParameterKind.Slider)
            {
                return control.type == VRCExpressionsMenu.Control.ControlType.RadialPuppet &&
                       control.subParameters != null && control.subParameters.Length > 0 &&
                       control.subParameters[0] != null && control.subParameters[0].name == parameterName;
            }

            return control.type == VRCExpressionsMenu.Control.ControlType.Toggle &&
                   control.parameter != null && control.parameter.name == parameterName;
        }

        private static VRCExpressionsMenu.Control NewToggleControl(
            ToggleConfiguration toggle, string parameterName, ToggleParameterKind kind)
        {
            if (kind == ToggleParameterKind.Puppet)
                return NewPuppetControl(toggle, parameterName);

            if (kind == ToggleParameterKind.Slider)
            {
                return new VRCExpressionsMenu.Control
                {
                    name = toggle.toggleName,
                    type = VRCExpressionsMenu.Control.ControlType.RadialPuppet,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = "" },
                    value = 1f,
                    subParameters = new[] { new VRCExpressionsMenu.Control.Parameter { name = parameterName } }
                };
            }

            return new VRCExpressionsMenu.Control
            {
                name = toggle.toggleName,
                type = VRCExpressionsMenu.Control.ControlType.Toggle,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = parameterName },
                value = 1f,
                subParameters = new VRCExpressionsMenu.Control.Parameter[0]
            };
        }
    }
}

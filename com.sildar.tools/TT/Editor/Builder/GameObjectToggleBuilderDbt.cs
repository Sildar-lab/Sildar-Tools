using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Combined DBT (optional mode).
    // Plain on/off toggles, sliders and Choice cards share ONE FX layer "TT DBT" with one state "(WD On) TT DBT" and one Direct Blend Tree.
    // Inside the root tree there is one folder (a Direct Blend Tree) per Toggle Tweak menu that has DBT toggles; a sub-menu is a
    // folder inside the folder of its parent menu. Toggles without a menu are direct children of the root.
    // Every toggle is a leaf: a 1D blend tree "TT <name>" on its own parameter (Off clip at 0, On clip at 1).
    // A constant Float parameter "TT_Weight" (default 1, not in the Expression Parameters) drives every child of the root and folders.
    // The Animator parameter of such a toggle is a Float; its Expression parameter stays a Bool
    // (VRChat "Expression Parameter Mismatching": Bool false/true becomes 0.0/1.0).
    // The "(WD On) " prefix tells the Avatars 3.0 Manager to skip these when it sets Write Defaults.
    // DBT does not reduce the synced bits. It gives fewer FX layers.
    internal static partial class GameObjectToggleBuilder
    {
        public const string DbtLayerName = "TT DBT";
        public const string DbtWeightParameter = "TT_Weight";
        public const string DbtWdOnPrefix = "(WD On) ";
        // Name of the state and of the root blend tree of the DBT layer.
        public const string DbtStateName = DbtWdOnPrefix + DbtLayerName;
        // Undo group name of Sync DBT (also matched by the window to find the group in the Undo stack).
        internal const string DbtSyncUndoName = "Toggle Tweak: Sync DBT";
        // Name of the blend tree leaf of one toggle in the DBT layer ("TT <name>").
        internal static string DbtLeafName(string toggleName)
        {
            return LayerPrefix + toggleName;
        }
        // State name of older versions. It is still found; the sync plan (or the next Apply) renames it.
        private const string LegacyDbtStateName = "DBT";
        private const int DbtMaxDepth = 12;

        // ------------------------------------------------------------ blockers

        // Why this toggle can not be in the DBT. An empty text means: it can.
        // Checked every time, so a later change (a new rule, a preset row, a toggle on the same property) is noticed.
        public static string GetDbtBlocker(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            if (project == null || toggle == null)
                return "No Toggle Tweak data.";

            if (toggle.liveSetup)
                return "A live value drives it, so it keeps its own FX layer.";

            // The DBT must never touch the parameters or layers of VRChat itself (GestureLeft, Viseme, ...).
            string reserved = ReservedParameterBlocker(toggle.parameterName);
            if (reserved.Length > 0)
                return reserved;

            ToggleParameterKind kind = GetKind(project, toggle);
            if (kind == ToggleParameterKind.Choice)
                return "Toggles on a shared Int parameter use their own FX layer.";
            if (!IsDbtKind(kind))
                return "This kind of toggle is not supported in the DBT.";

            if (toggle.actions == null || toggle.actions.Count == 0 || toggle.actions.Any(a => a == null))
                return "The toggle has no valid actions.";

            if (UsesVectorParts(toggle))
                return "It changes a part of a Vector property. This needs the 'TT Vector Defaults' layer.";

            string rule = DbtRuleBlocker(project, toggle);
            if (rule.Length > 0)
                return rule;

            // Presets set the toggle with a Parameter Driver and keep using the toggle's own layer.
            if (project.presets != null)
            {
                foreach (PresetConfiguration preset in project.presets)
                {
                    if (preset == null)
                        continue;
                    if (preset.rows != null && preset.rows.Any(r => r != null && r.targetToggleId == toggle.Id))
                        return "The preset '" + preset.presetName + "' sets it with a Parameter Driver. Toggles used by presets keep their own FX layer.";
                    if (preset.turnOffRest && GetTurnOffTargets(project, preset, false).Contains(toggle))
                        return "The preset '" + preset.presetName + "' turns it off ('Turn off menus'). Toggles used by presets keep their own FX layer.";
                }
            }

            // Two toggles that change the same property would ADD their values in a DBT.
            var mine = new HashSet<string>(toggle.actions.Select(BindingKey));
            foreach (ToggleConfiguration other in project.toggles)
            {
                if (other == null || other == toggle || other.actions == null)
                    continue;
                foreach (ToggleAction theirs in other.actions)
                {
                    if (theirs != null && mine.Contains(BindingKey(theirs)))
                        return "It changes the same property as '" + other.toggleName + "' (" +
                               LastPart(theirs.targetPath) + ", " + theirs.BindingProperty + "). In a DBT the values would add up.";
                }
            }

            return "";
        }

        // Kinds that can be a leaf of the DBT: on/off toggles, Radials and Choice cards (VRCFury review 2026-11-10: a Choice
        // card is a 1D tree on its Int, one option clip at each option value, so it needs no layer of its own).
        internal static bool IsDbtKind(ToggleParameterKind kind)
        {
            return kind == ToggleParameterKind.Toggle || kind == ToggleParameterKind.Slider || kind == ToggleParameterKind.ChoiceCard;
        }

        // The children of a toggle's DBT leaf. Choice card: each option's clip at its value (the menu only sets option
        // values, and a synced Int arrives as a whole number, so one option plays at a time). Others: Off, steps, On.
        internal static ChildMotion[] DbtLeafChildren(ToggleConfiguration toggle)
        {
            if (!IsChoiceCard(toggle))
                return RadialChildren(toggle);
            return CardOptions(toggle).Where(o => o.clip != null).GroupBy(o => o.value).Select(g => g.First()).OrderBy(o => o.value)
                .Select(o => new ChildMotion { motion = o.clip, threshold = o.value, timeScale = 1f }).ToArray();
        }

        // VRChat built-in Animator layer names. Toggle Tweak never removes or edits these layers.
        private static readonly HashSet<string> VrchatLayerNames = new HashSet<string>
        {
            "Base Layer", "AllParts", "Left Hand", "Right Hand", "LeftHand", "RightHand", "Sitting", "TPose", "IKPose",
            "Action", "Additive", "Gesture", "FX", "Locomotion", "Emote"
        };

        // Empty = this parameter name may be used by a DBT toggle. Otherwise the reason it may not.
        internal static string ReservedParameterBlocker(string parameterName)
        {
            if (MenuParameterCheck.IsBuiltIn(parameterName))
                return "Uses a VRChat built-in parameter.";
            if (parameterName == DbtWeightParameter)
                return "Uses the reserved DBT weight parameter '" + DbtWeightParameter + "'.";
            return "";
        }

        // True for a layer that is not owned by a Toggle Tweak toggle: a VRChat layer, or the shared DBT layer.
        internal static bool IsProtectedLayerName(string layerName)
        {
            return !string.IsNullOrEmpty(layerName) && (VrchatLayerNames.Contains(layerName) || layerName == DbtLayerName);
        }

        // A toggle that is used by any rule (as source or target) keeps its own layer.
        private static string DbtRuleBlocker(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            if (project.rules == null || string.IsNullOrEmpty(toggle.Id))
                return "";
            foreach (ToggleRule rule in project.rules)
            {
                if (rule == null || rule.toggleIds == null)
                    continue;
                int at = rule.toggleIds.IndexOf(toggle.Id);
                if (at < 0)
                    continue;

                string role;
                switch (rule.type)
                {
                    case ToggleRuleType.Link:
                        role = at == 0 ? "the source of a Link rule" : "a target of a Link rule";
                        break;
                    case ToggleRuleType.Requires:
                        role = at == 0 ? "the required toggle of a Requires rule" : "a target of a Requires rule";
                        break;
                    default:
                        role = "in an Exclusive rule";
                        break;
                }
                string[] others = rule.toggleIds
                    .Where(id => id != toggle.Id)
                    .Select(id => project.toggles.FirstOrDefault(t => t != null && t.Id == id))
                    .Where(t => t != null)
                    .Select(t => "'" + t.toggleName + "'")
                    .ToArray();
                return "It is " + role + (others.Length > 0 ? " (with " + string.Join(", ", others) + ")" : "") +
                       ". Toggles used by rules keep their own FX layer.";
            }
            return "";
        }

        // Where this toggle belongs. reason = why it is (or stays) a layer; empty when it belongs in the DBT.
        //   - Something blocks it: own layer.
        //   - It is in the DBT now: it stays (even if the project setting is off now).
        //   - Otherwise it joins only when Combined DBT is on.
        public static bool ShouldBeInDbt(ToggleTweakProjectData project, ToggleConfiguration toggle, out string reason,
                                         AnimatorController controller = null)
        {
            reason = GetDbtBlocker(project, toggle);
            if (reason.Length > 0)
                return false;
            // With the FX controller the same rules as Apply (WantsDbt with the controller): a stale DBT flag counts as not
            // set, and other layers that read the parameter keep a card out (not one that is really in the DBT).
            bool really = IsReallyInDbt(toggle, controller);
            if (controller != null && !really)
            {
                reason = FxReaderBlocker(project, toggle, controller, toggle.parameterName);
                if (reason.Length > 0)
                    return false;
            }
            if (really)
                return true;
            // Taken over from a creator's Direct Blend Tree (no own layer yet): Apply puts it into the DBT even when the setting is off.
            if (ImportedFromDbt(toggle) && string.IsNullOrEmpty(toggle.layerName))
                return true;
            if (!project.combinedDbt)
            {
                reason = "Combined DBT is off.";
                return false;
            }
            return true;
        }

        // True when Apply puts this toggle into the DBT layer.
        //   - A toggle that is already in the DBT stays there (even if the project setting is off now).
        //   - A toggle that already has its own layer stays a layer (Move into DBT or the DBT sync moves it).
        //   - Otherwise: the project setting must be on and nothing may block the toggle.
        public static bool WantsDbt(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            if (project == null || toggle == null)
                return false;
            return toggle.inDbt || WantsDbtFresh(project, toggle);
        }

        // WantsDbt for Apply, with the FX controller:
        //   - In the DBT with its leaf: stays.
        //   - Marked as DBT, but the DBT has no leaf for it (layer or leaf deleted by hand): planned like a fresh card
        //     (DBT only when Combined DBT is on and nothing blocks it, own layer otherwise).
        //   - Other FX layers that read its parameter as a Bool / Int keep it out of the DBT.
        internal static bool WantsDbt(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller, string parameterName)
        {
            if (project == null || toggle == null)
                return false;
            // A stale flag counts as not set, so Apply and Sync DBT (which clears it) end the same way.
            if (toggle.inDbt && DbtHasChild(controller, parameterName))
                return true;
            return WantsDbtFresh(project, toggle) && FxReaderBlocker(project, toggle, controller, parameterName).Length == 0;
        }

        // True when the card is in the DBT: marked, and (when the FX controller is known) its leaf exists. Without the
        // controller only the mark can be read.
        internal static bool IsReallyInDbt(ToggleConfiguration toggle, AnimatorController controller)
        {
            return toggle != null && toggle.inDbt && (controller == null || DbtHasChild(controller, toggle.parameterName));
        }

        // True when the card says "in the DBT" but the DBT has no leaf on its parameter (the layer or the leaf was deleted by hand).
        internal static bool HasStaleDbtFlag(ToggleConfiguration toggle, AnimatorController controller, string parameterName)
        {
            return toggle != null && toggle.inDbt && !DbtHasChild(controller, parameterName);
        }

        // Why other FX layers keep this card out of the DBT: they read its parameter as a Bool (on/off) or an Int (Choice card),
        // which stops working when it becomes a Float. Empty = nothing reads it. The card's own layer does not count.
        internal static string FxReaderBlocker(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller, string parameterName)
        {
            if (project == null || toggle == null || controller == null || string.IsNullOrEmpty(parameterName))
                return "";
            ToggleParameterKind kind = GetKind(project, toggle);
            List<string> readers = FindDbtConditionUsers(controller, parameterName, kind).Where(n => n != toggle.layerName).ToList();
            if (readers.Count == 0)
                return "";
            return (readers.Count == 1 ? "The FX layer " : "The FX layers ") + string.Join(", ", readers.Select(n => "'" + n + "'").ToArray()) +
                   (readers.Count == 1 ? " reads '" : " read '") + parameterName + "' as " +
                   (kind == ToggleParameterKind.Toggle ? "a Bool" : "an Int (Equals)") + ". It keeps its own FX layer.";
        }

        // WantsDbt for a card that is not in the DBT.
        private static bool WantsDbtFresh(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            // Taken over from a creator's Direct Blend Tree: its Animator parameter is a Float, so it goes into the TT DBT too.
            if (ImportedFromDbt(toggle) && string.IsNullOrEmpty(toggle.layerName))
                return GetDbtBlocker(project, toggle).Length == 0;
            if (!project.combinedDbt)
                return false;
            if (!string.IsNullOrEmpty(toggle.layerName))
                return false;
            return GetDbtBlocker(project, toggle).Length == 0;
        }

        // ------------------------------------------------------------ the DBT layer

        private static AnimatorState FindDbtState(AnimatorStateMachine machine)
        {
            if (machine == null)
                return null;
            return FindState(machine, DbtStateName) ?? FindState(machine, LegacyDbtStateName);
        }

        // The root Direct blend tree of the 'TT DBT' layer, or null if the layer or the tree is missing.
        private static BlendTree GetDbtRoot(AnimatorController controller, out AnimatorState state)
        {
            state = null;
            if (controller == null)
                return null;
            int index = FindLayerIndex(controller, DbtLayerName);
            if (index < 0)
                return null;
            state = FindDbtState(controller.layers[index].stateMachine);
            BlendTree root = state != null ? state.motion as BlendTree : null;
            if (root == null || root.blendType != BlendTreeType.Direct)
                return null;
            return root;
        }

        private static bool IsDbtFolder(Motion motion)
        {
            var tree = motion as BlendTree;
            return tree != null && tree.blendType == BlendTreeType.Direct;
        }

        // The leaf (1D tree) on this parameter anywhere under the tree, and the tree that holds it.
        private static BlendTree FindDbtLeaf(BlendTree tree, string parameterName, out BlendTree parent, int depth)
        {
            parent = null;
            if (tree == null || depth > DbtMaxDepth || string.IsNullOrEmpty(parameterName))
                return null;
            foreach (ChildMotion child in tree.children)
            {
                var sub = child.motion as BlendTree;
                if (sub == null)
                    continue;
                if (sub.blendType == BlendTreeType.Direct)
                {
                    BlendTree found = FindDbtLeaf(sub, parameterName, out parent, depth + 1);
                    if (found != null)
                        return found;
                }
                else if (sub.blendParameter == parameterName)
                {
                    parent = tree;
                    return sub;
                }
            }
            parent = null;
            return null;
        }

        // Number of motions (leaves and anything else) under the tree. Folders are not counted.
        private static int CountDbtMotions(BlendTree tree, int depth)
        {
            if (tree == null || depth > DbtMaxDepth)
                return 0;
            int count = 0;
            foreach (ChildMotion child in tree.children)
            {
                if (child.motion == null)
                    continue;
                if (IsDbtFolder(child.motion))
                    count += CountDbtMotions((BlendTree)child.motion, depth + 1);
                else
                    count++;
            }
            return count;
        }

        // The tree and every blend tree under it.
        private static void CollectDbtTrees(BlendTree tree, List<BlendTree> into, int depth)
        {
            if (tree == null || depth > DbtMaxDepth || into.Contains(tree))
                return;
            into.Add(tree);
            foreach (ChildMotion child in tree.children)
                CollectDbtTrees(child.motion as BlendTree, into, depth + 1);
        }

        // True when the DBT layer has a leaf on this parameter (in any folder).
        public static bool DbtHasChild(AnimatorController controller, string parameterName)
        {
            if (string.IsNullOrEmpty(parameterName))
                return false;
            AnimatorState state;
            BlendTree root = GetDbtRoot(controller, out state);
            BlendTree parent;
            return root != null && FindDbtLeaf(root, parameterName, out parent, 0) != null;
        }

        // Why the 'TT DBT' layer can not be used as it is. Empty = fine (or it does not exist yet).
        public static string DbtLayerProblem(AnimatorController controller)
        {
            if (controller == null || FindLayerIndex(controller, DbtLayerName) < 0)
                return "";
            AnimatorState state;
            if (GetDbtRoot(controller, out state) == null)
                return "The FX layer '" + DbtLayerName + "' exists but does not have the state '" + DbtStateName + "' with a Direct Blend Tree. It was probably changed by hand.";
            AnimatorControllerParameter weight = controller.parameters.FirstOrDefault(p => p.name == DbtWeightParameter);
            if (weight != null && weight.type != AnimatorControllerParameterType.Float)
                return "The Animator parameter '" + DbtWeightParameter + "' exists and is not a Float.";
            return "";
        }

        private static void EnsureDbtWeightParameter(AnimatorController controller)
        {
            AnimatorControllerParameter existing = controller.parameters.FirstOrDefault(p => p.name == DbtWeightParameter);
            if (existing != null)
            {
                if (existing.type != AnimatorControllerParameterType.Float)
                    throw new System.InvalidOperationException("The Animator parameter '" + DbtWeightParameter + "' exists and is not a Float.");
                return;
            }
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = DbtWeightParameter,
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });
        }

        // A new Direct blend tree inside the controller (root or folder).
        private static BlendTree NewDbtDirectTree(AnimatorController controller, string name)
        {
            var tree = new BlendTree
            {
                name = name,
                blendType = BlendTreeType.Direct,
                blendParameter = DbtWeightParameter,
                useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(tree, controller);
            Undo.RegisterCreatedObjectUndo(tree, UndoName);
            SetNormalizedBlendValuesOff(tree);
            return tree;
        }

        private static bool IsNormalizedBlendValuesOn(BlendTree tree)
        {
            if (tree == null)
                return false;
            var so = new SerializedObject(tree);
            SerializedProperty property = so.FindProperty("m_NormalizedBlendValues");
            return property != null && property.boolValue;
        }

        private static void SetNormalizedBlendValuesOff(BlendTree tree)
        {
            if (tree == null)
                return;
            var so = new SerializedObject(tree);
            SerializedProperty property = so.FindProperty("m_NormalizedBlendValues");
            if (property == null || !property.boolValue)
                return;
            property.boolValue = false;
            so.ApplyModifiedProperties();
        }

        // Makes the 'TT DBT' layer (one state, Write Defaults ON, one Direct Blend Tree) if needed, and makes or
        // refreshes the leaf of this toggle: a 1D blend tree on the toggle's parameter, Off clip at 0, On clip at 1.
        // A new leaf is added to the root; the caller then calls RebuildDbtStructure to sort it into its folder.
        private static void EnsureDbtChild(AnimatorController controller, ToggleConfiguration toggle, string parameterName)
        {
            if (ReservedParameterBlocker(parameterName).Length > 0)
                throw new System.InvalidOperationException("The parameter '" + parameterName + "' belongs to VRChat or to the DBT and is never changed.");
            EnsureDbtWeightParameter(controller);

            int index = FindLayerIndex(controller, DbtLayerName);
            if (index < 0)
                index = AddLayerFullWeight(controller, DbtLayerName);

            AnimatorStateMachine machine = controller.layers[index].stateMachine;
            AnimatorState state = FindDbtState(machine);
            if (state == null)
            {
                if (machine.states.Length != 0)
                    throw new System.InvalidOperationException("The FX layer '" + DbtLayerName + "' has a different structure than expected.");
                state = AddStateForUndo(machine, DbtStateName, new Vector3(300f, 0f, 0f));
            }
            RecordNow(state);
            state.writeDefaultValues = true;
            // A DBT state from an old version is still named "DBT": it gets today's name on the next DBT Apply (audit OLD-13).
            if (state.name == LegacyDbtStateName)
                state.name = DbtStateName;

            BlendTree root = state.motion as BlendTree;
            if (root == null)
            {
                root = NewDbtDirectTree(controller, DbtStateName);
                SetMotion(state, root);
            }
            else if (root.blendType != BlendTreeType.Direct)
            {
                throw new System.InvalidOperationException("The FX layer '" + DbtLayerName + "' has a different structure than expected.");
            }
            if (machine.defaultState != state)
                SetDefaultState(machine, state);

            BlendTree parent;
            BlendTree childTree = FindDbtLeaf(root, parameterName, out parent, 0);
            if (childTree == null)
            {
                childTree = new BlendTree
                {
                    name = DbtLeafName(toggle.toggleName),
                    blendType = BlendTreeType.Simple1D,
                    blendParameter = parameterName,
                    useAutomaticThresholds = false,
                    hideFlags = HideFlags.HideInHierarchy
                };
                AssetDatabase.AddObjectToAsset(childTree, controller);
                Undo.RegisterCreatedObjectUndo(childTree, UndoName);
                RecordNow(root);
                root.AddChild(childTree);
                parent = root;
            }

            RecordNow(childTree);
            childTree.name = DbtLeafName(toggle.toggleName);
            // Off at 0, On at 1, and a Radial card's middle steps between them; a Choice card's options at their values.
            childTree.children = DbtLeafChildren(toggle);

            // Every child of the tree that holds the leaf is driven by the constant parameter.
            SetDbtDirectWeights(parent);

            EditorUtility.SetDirty(root);
            EditorUtility.SetDirty(childTree);
            EditorUtility.SetDirty(machine);
        }

        private static void SetDbtDirectWeights(BlendTree tree)
        {
            if (tree == null)
                return;
            ChildMotion[] all = tree.children;
            if (all.All(ch => ch.directBlendParameter == DbtWeightParameter))
                return;
            RecordNow(tree);
            for (int i = 0; i < all.Length; i++)
                all[i].directBlendParameter = DbtWeightParameter;
            tree.children = all;
            EditorUtility.SetDirty(tree);
        }

        // Names of the other FX layers that read this parameter as a Bool (If / IfNot). After the Animator
        // parameter became a Float these conditions no longer work.
        public static List<string> FindBoolConditionUsers(AnimatorController controller, string parameterName)
        {
            return FindConditionUsers(controller, parameterName, BoolModes);
        }

        // Names of the other FX layers that read this parameter with Int Equals / NotEqual. A Float has no such conditions.
        public static List<string> FindIntEqualsUsers(AnimatorController controller, string parameterName)
        {
            return FindConditionUsers(controller, parameterName, IntEqualsModes);
        }

        // The other layers whose conditions stop working when this parameter becomes a Float in the DBT (by kind).
        internal static List<string> FindDbtConditionUsers(AnimatorController controller, string parameterName, ToggleParameterKind kind)
        {
            if (kind == ToggleParameterKind.Toggle) return FindBoolConditionUsers(controller, parameterName);
            if (kind == ToggleParameterKind.ChoiceCard) return FindIntEqualsUsers(controller, parameterName);
            return new List<string>();
        }

        // Names of the FX layers (not 'TT DBT') that use this parameter as a Float: in a blend tree, or with Greater / Less.
        // Turning the parameter into a Bool or an Int would break them.
        internal static List<string> FindFloatUsers(AnimatorController controller, string parameterName)
        {
            List<string> names = FindConditionUsers(controller, parameterName, FloatModes);
            if (controller == null || string.IsNullOrEmpty(parameterName))
                return names;
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                if (layer.name == DbtLayerName || layer.stateMachine == null || names.Contains(layer.name))
                    continue;
                if (MachineBlendUses(layer.stateMachine, parameterName, 0))
                    names.Add(layer.name);
            }
            return names;
        }

        private static bool MachineBlendUses(AnimatorStateMachine machine, string parameterName, int depth)
        {
            if (machine == null || depth > 8)
                return false;
            foreach (ChildAnimatorState child in machine.states)
                if (child.state != null && TreeUses(child.state.motion as BlendTree, parameterName, 0))
                    return true;
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                if (MachineBlendUses(sub.stateMachine, parameterName, depth + 1))
                    return true;
            return false;
        }

        private static bool TreeUses(BlendTree tree, string parameterName, int depth)
        {
            if (tree == null || depth > DbtMaxDepth)
                return false;
            if (tree.blendType == BlendTreeType.Direct)
            {
                if (tree.children.Any(c => c.directBlendParameter == parameterName))
                    return true;
            }
            else if (tree.blendParameter == parameterName ||
                     (tree.blendType != BlendTreeType.Simple1D && tree.blendParameterY == parameterName))
            {
                return true;
            }
            return tree.children.Any(c => TreeUses(c.motion as BlendTree, parameterName, depth + 1));
        }

        // Animator parameter Float -> Bool (on/off toggle) or Int (Choice card); name and default stay. Other kinds: no change.
        private static void FloatParameterBackToKind(AnimatorController controller, string parameterName, ToggleParameterKind kind)
        {
            if (kind != ToggleParameterKind.Toggle && kind != ToggleParameterKind.ChoiceCard)
                return;
            AnimatorControllerParameter[] parameters = controller.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].name != parameterName || parameters[i].type != AnimatorControllerParameterType.Float)
                    continue;
                parameters[i].type = AnimatorTypeOf(kind);
                parameters[i].defaultBool = parameters[i].defaultFloat > 0.5f;
                parameters[i].defaultInt = Mathf.RoundToInt(parameters[i].defaultFloat);
                controller.parameters = parameters;
                return;
            }
        }

        // True when a card with a stale DBT flag that gets its own layer can turn its Float Animator parameter back into a
        // Bool / Int: the parameter is a Float and no other FX layer uses it as one.
        private static bool CanTurnStaleFloatBack(AnimatorController controller, string parameterName, ToggleParameterKind kind)
        {
            if (kind != ToggleParameterKind.Toggle && kind != ToggleParameterKind.ChoiceCard)
                return false;
            AnimatorControllerParameter parameter = controller.parameters.FirstOrDefault(p => p.name == parameterName);
            return parameter != null && parameter.type == AnimatorControllerParameterType.Float &&
                   FindFloatUsers(controller, parameterName).Count == 0;
        }

        private static readonly AnimatorConditionMode[] FloatModes = { AnimatorConditionMode.Greater, AnimatorConditionMode.Less };
        private static readonly AnimatorConditionMode[] BoolModes = { AnimatorConditionMode.If, AnimatorConditionMode.IfNot };
        private static readonly AnimatorConditionMode[] IntEqualsModes = { AnimatorConditionMode.Equals, AnimatorConditionMode.NotEqual };

        private static List<string> FindConditionUsers(AnimatorController controller, string parameterName, AnimatorConditionMode[] modes)
        {
            var names = new List<string>();
            if (controller == null || string.IsNullOrEmpty(parameterName))
                return names;
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                if (layer.name == DbtLayerName || layer.stateMachine == null)
                    continue;
                if (MachineReads(layer.stateMachine, parameterName, modes, 0))
                    names.Add(layer.name);
            }
            return names;
        }

        private static bool MachineReads(AnimatorStateMachine machine, string parameterName, AnimatorConditionMode[] modes, int depth)
        {
            if (machine == null || depth > 8)
                return false;
            foreach (AnimatorTransitionBase t in machine.anyStateTransitions)
                if (Reads(t, parameterName, modes)) return true;
            foreach (AnimatorTransitionBase t in machine.entryTransitions)
                if (Reads(t, parameterName, modes)) return true;
            foreach (ChildAnimatorState child in machine.states)
            {
                if (child.state == null)
                    continue;
                foreach (AnimatorTransitionBase t in child.state.transitions)
                    if (Reads(t, parameterName, modes)) return true;
            }
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
            {
                foreach (AnimatorTransitionBase t in machine.GetStateMachineTransitions(sub.stateMachine))
                    if (Reads(t, parameterName, modes)) return true;
                if (MachineReads(sub.stateMachine, parameterName, modes, depth + 1)) return true;
            }
            return false;
        }

        private static bool Reads(AnimatorTransitionBase transition, string parameterName, AnimatorConditionMode[] modes)
        {
            if (transition == null)
                return false;
            foreach (AnimatorCondition condition in transition.conditions)
                if (condition.parameter == parameterName && modes.Contains(condition.mode))
                    return true;
            return false;
        }

        // Plan lines for a toggle that goes into the DBT layer.
        private static void AddDbtPlanLines(ApplyPlan plan, Context c, ToggleTweakProjectData project, ToggleConfiguration toggle,
                                            string parameterName, ToggleParameterKind kind)
        {
            bool layerExists = FindLayerIndex(c.controller, DbtLayerName) >= 0;
            bool hasChild = DbtHasChild(c.controller, parameterName);
            string folder = GetDbtFolderPath(project, toggle);
            string where = folder.Length == 0 ? "the root of the DBT" : "the folder '" + folder + "'";

            string problem = DbtLayerProblem(c.controller);
            if (problem.Length > 0)
                plan.errors.Add(problem);

            if (!layerExists)
                plan.create.Add("FX layer '" + DbtLayerName + "' (state '" + DbtStateName + "', one Direct Blend Tree, Write Defaults on) with a blend tree for this toggle in " + where);
            else if (!hasChild)
                plan.modify.Add("FX layer '" + DbtLayerName + "': add a blend tree for this toggle in " + where);
            else
                plan.modify.Add("FX layer '" + DbtLayerName + "': refresh the blend tree of this toggle (" + where + ")");
            plan.modify.Add("FX layer '" + DbtLayerName + "': the folders follow the menus (rebuilt from the data)");

            if (!c.controller.parameters.Any(p => p.name == DbtWeightParameter))
                plan.create.Add("Animator Float parameter '" + DbtWeightParameter + "' (default 1, not in the Expression Parameters, 0 bits)");

            if (kind == ToggleParameterKind.Toggle)
                plan.warnings.Add("Combined DBT: this toggle has a Float Animator parameter and a Bool Expression parameter " +
                                  "(VRChat parameter mismatching: Off = 0.0, On = 1.0). The synced cost stays 1 bit.");
            else if (kind == ToggleParameterKind.ChoiceCard)
                plan.warnings.Add("Combined DBT: this Choice card has a Float Animator parameter and an Int Expression parameter " +
                                  "(VRChat parameter mismatching). Each option's clip plays at its value; the synced bits do not change.");
            else
                plan.warnings.Add("Combined DBT: the Radial blend tree moves into the shared layer. Bit width and Lerp are settings of the " +
                                  "Expression parameter and do not change.");

            List<string> readers = FindDbtConditionUsers(c.controller, parameterName, kind);
            if (readers.Count > 0)
                plan.warnings.Add("These FX layers read '" + parameterName + "' as " + (kind == ToggleParameterKind.Toggle ? "a Bool" : "an Int (Equals)") +
                                  " and will stop working when it is a Float: " +
                                  string.Join(", ", readers.Select(n => "'" + n + "'").ToArray()) + ".");
        }

        // Number of leaves in the 'TT DBT' layer, in all folders (0 if there is no usable layer).
        public static int DbtChildCount(AnimatorController controller)
        {
            AnimatorState state;
            BlendTree root = GetDbtRoot(controller, out state);
            return root == null ? 0 : CountDbtMotions(root, 0);
        }

        // Removes the leaf of this parameter from the 'TT DBT' layer. Folders that become empty go too.
        // When nothing is left, the layer goes (with all its blend trees), and 'TT_Weight' if nothing else uses it.
        // The parameter of the toggle itself is handled by the caller.
        private static void RemoveDbtChild(AnimatorController controller, string parameterName)
        {
            AnimatorState state;
            BlendTree root = GetDbtRoot(controller, out state);
            if (root == null)
                return;

            BlendTree parent;
            BlendTree leaf = FindDbtLeaf(root, parameterName, out parent, 0);
            if (leaf == null || parent == null)
                return;

            RecordNow(parent);
            parent.children = parent.children.Where(ch => ch.motion != leaf).ToArray();
            EditorUtility.SetDirty(parent);

            var dead = new List<BlendTree> { leaf };
            PruneEmptyDbtFolders(root, dead, 0);

            if (CountDbtMotions(root, 0) == 0)
                RemoveDbtLayer(controller);
            DeleteBlendTrees(controller, dead);
        }

        // Removes the folders under the tree that have nothing in them (also folders that only hold empty folders).
        private static void PruneEmptyDbtFolders(BlendTree tree, List<BlendTree> dead, int depth)
        {
            if (tree == null || depth > DbtMaxDepth)
                return;
            var keep = new List<ChildMotion>();
            bool changed = false;
            foreach (ChildMotion child in tree.children)
            {
                var sub = child.motion as BlendTree;
                if (sub != null && sub.blendType == BlendTreeType.Direct)
                {
                    PruneEmptyDbtFolders(sub, dead, depth + 1);
                    if (sub.children.Length == 0)
                    {
                        if (!dead.Contains(sub))
                            dead.Add(sub);
                        changed = true;
                        continue;
                    }
                }
                keep.Add(child);
            }
            if (!changed)
                return;
            RecordNow(tree);
            tree.children = keep.ToArray();
            EditorUtility.SetDirty(tree);
        }

        // Removes the whole 'TT DBT' layer with all its blend trees, and 'TT_Weight' if nothing else uses it.
        private static void RemoveDbtLayer(AnimatorController controller)
        {
            int index = FindLayerIndex(controller, DbtLayerName);
            if (index < 0)
                return;

            var trees = new List<BlendTree>();
            AnimatorState state;
            BlendTree root = GetDbtRoot(controller, out state);
            if (root != null)
                CollectDbtTrees(root, trees, 0);
            foreach (BlendTree tree in FindLayerBlendTrees(controller.layers[index]))
                if (!trees.Contains(tree))
                    trees.Add(tree);

            RemoveLayerKeepSync(controller, index);
            DeleteBlendTrees(controller, trees);

            if (FindAnimatorParameterUsers(controller, DbtWeightParameter, -1).Count == 0)
            {
                AnimatorControllerParameter[] parameters = controller.parameters;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (parameters[i].name == DbtWeightParameter)
                    {
                        controller.RemoveParameter(i);
                        break;
                    }
                }
            }
        }
    }
}

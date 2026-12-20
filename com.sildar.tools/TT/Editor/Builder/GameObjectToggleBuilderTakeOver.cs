using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // Import Menu with actions: a card read from the creator's FX driver takes that driver over on its first Apply.
    // The driver is removed only from a TT_ copy of the FX (never from an original file), after a backup in Trash.
    internal static partial class GameObjectToggleBuilder
    {
        // The prefix Duplicate gives the avatar file copies (Settings tab).
        internal const string TtCopyPrefix = "TT_";

        // Controllers already backed up in this Apply / Apply All (one backup per batch, not one per toggle).
        private static readonly HashSet<int> takeOverBackups = new HashSet<int>();

        internal static bool IsTtCopy(AnimatorController controller)
        {
            return controller != null &&
                   System.IO.Path.GetFileName(AssetDatabase.GetAssetPath(controller)).StartsWith(TtCopyPrefix, System.StringComparison.Ordinal);
        }

        internal static bool ImportedFromDbt(ToggleConfiguration toggle)
        {
            return toggle != null && !string.IsNullOrEmpty(toggle.importedDriver) &&
                   toggle.importedDriver.StartsWith("dbt|", System.StringComparison.Ordinal);
        }

        // True when this Apply will remove the creator's driver (so a Float/Bool/Int clash of that parameter is solved by it).
        private static bool WillTakeOver(ToggleConfiguration toggle, AnimatorController controller)
        {
            return toggle != null && !string.IsNullOrEmpty(toggle.importedDriver) && IsTtCopy(controller);
        }

        // Plan lines for the takeover (shown before Apply).
        private static void PlanTakeOver(
            VRCAvatarDescriptor descriptor, ToggleConfiguration toggle, AnimatorController controller, string cardParameter, ApplyPlan plan)
        {
            if (string.IsNullOrEmpty(toggle.importedDriver))
                return;
            if (IsTtCopy(controller))
            {
                PlanKeptDriverParameter(descriptor, toggle, controller, cardParameter, plan);
                List<int> uncovered = UncoveredDriverValues(controller, toggle);
                if (uncovered.Count > 0)
                    plan.warnings.Add("The creator's layer for '" + DriverParameter(toggle.importedDriver) + "' is kept: it also drives value" +
                                      (uncovered.Count == 1 ? " " : "s ") + string.Join(", ", uncovered.Select(v => v.ToString()).ToArray()) +
                                      ", which this card does not cover. Both run; check the result in Play mode.");
                else if (DriverLayerShared(controller, toggle.importedDriver))
                    plan.modify.Add("FX: the creator's layer for '" + DriverParameter(toggle.importedDriver) + "' also holds other toggles; it is removed " +
                                    "when all of them are applied Toggle Tweak cards (Apply All does that in one go)");
                else
                    plan.modify.Add("FX: remove the creator's driver of '" + DriverParameter(toggle.importedDriver) + "' (backup in Trash)");
            }
            else
                plan.warnings.Add("'" + toggle.toggleName + "' was imported from the FX, but the FX is not a TT_ copy: the creator's driver stays " +
                                  "and runs too. Press Make TT copies in the Settings tab first.");
        }

        // The driven parameter of the creator's driver, when it is not the card's own parameter: Apply does not make it
        // again, so it stays while anything outside the creator's layer still uses it. The plan says so.
        private static void PlanKeptDriverParameter(
            VRCAvatarDescriptor descriptor, ToggleConfiguration toggle, AnimatorController controller, string cardParameter, ApplyPlan plan)
        {
            string[] parts = toggle.importedDriver.Split('|');
            if (parts.Length < 3)
                return;
            string parameter = string.Join("|", parts.Skip(2));
            if (parameter == cardParameter || !controller.parameters.Any(p => p.name == parameter))
                return;
            int driverLayer = System.Array.FindIndex(controller.layers, l => l.name == parts[1]);
            List<string> users = FindParameterUsers(descriptor, controller, parameter, driverLayer);
            if (users.Count > 0)
                plan.warnings.Add("The Animator parameter '" + parameter + "' stays on the avatar: it is still used by " +
                                  string.Join(", ", users.ToArray()) + ".");
        }

        // Removes the creator's driver (a Direct Blend Tree child, or a layer that only tests the parameter) from a TT_ copy.
        // The Animator parameter goes too when nothing else uses it, so Apply can make it with the type the card needs.
        // cardParameter: the parameter this Apply makes for the card.
        private static void TakeOverImportedDriver(
            ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, AnimatorController controller, ToggleConfiguration toggle,
            string cardParameter)
        {
            if (!WillTakeOver(toggle, controller))
                return;
            string[] parts = toggle.importedDriver.Split('|');
            toggle.importedDriver = "";
            if (parts.Length < 3)
                return;
            bool dbt = parts[0] == "dbt";
            string layerName = parts[1];
            string parameter = string.Join("|", parts.Skip(2));

            // A copy made before the graph was copied still shares blend trees with the creator's files: it gets its own now,
            // so the take-over below never edits an original.
            ControllerGraphCopy.MakeOwn(controller);

            if (takeOverBackups.Add(controller.GetInstanceID()))
                BackupController(project, controller, "takeover");

            if (IsPuppet(toggle))
            {
                TakeOverPuppetDriver(controller, toggle, layerName, dbt);
                return;
            }

            AnimatorControllerLayer[] layers = controller.layers;
            int index = System.Array.FindIndex(layers, l => l.name == layerName);
            // The base layer, VRChat, gesture and face tracking layers are never changed (AvatarPartKinds).
            if (index >= 0 && !AvatarPartKinds.IsHandsOffLayer(controller, index))
            {
                if (dbt)
                {
                    foreach (AnimatorState state in MenuImportScanner.AllStates(layers[index].stateMachine))
                        RemoveDirectChild(state.motion as BlendTree, parameter, 0);
                }
                else if (MenuImportScanner.AllTransitions(layers[index].stateMachine)
                             .SelectMany(t => t.conditions).All(cond => cond.parameter == parameter) &&
                         UncoveredLayerValues(layers[index], parameter, toggle).Count == 0)
                {
                    // A layer whose other Int values no card covers stays (Steppies 2.0: the card drives value 1 of 7 states).
                    RemoveLayerWithTrees(controller, index);
                }
                else if (SharedLayerOwned(project, layers[index], parameter, toggle) &&
                         UncoveredLayerValues(layers[index], parameter, toggle).Count == 0)
                {
                    // The same check as above: an Int value of this parameter that no card covers keeps the layer (audit TAB-4).
                    // A layer of several Bool toggles (Snezha Style/top) goes once every one of them is an applied Toggle Tweak card.
                    RemoveLayerWithTrees(controller, index);
                }
            }

            // A smoothing / AAP chain: the menu parameter only set the driven parameter. That outer link goes too: only a child
            // whose clips write the driven parameter (the link itself), never another effect on the same menu parameter, and
            // never in a hands-off layer (audit TAB-3: a creator effect on the menu parameter was removed with the link).
            string menuParameter = toggle.parameterName;
            if (!string.IsNullOrEmpty(menuParameter) && menuParameter != parameter)
            {
                AnimatorControllerLayer[] all = controller.layers;
                for (int i = 0; i < all.Length; i++)
                    if (all[i].stateMachine != null && !AvatarPartKinds.IsHandsOffLayer(controller, i))
                        foreach (AnimatorState state in MenuImportScanner.AllStates(all[i].stateMachine))
                            RemoveDirectChild(state.motion as BlendTree, menuParameter, 0, parameter);
            }

            // Parameters nothing uses any more go, so Apply makes them with the type the card needs.
            foreach (string name in new[] { parameter, menuParameter }.Where(n => !string.IsNullOrEmpty(n)).Distinct())
            {
                // The card's own parameter is made again by this Apply (a driver finds it by name), so the check is unchanged.
                // Any other parameter would be gone for good: it stays while anything on the avatar still uses it
                // (also a VRC Avatar Parameter Driver that sets it, in the FX or in another playable layer controller).
                bool used = name == cardParameter
                    ? ParameterUsed(controller, name)
                    : FindParameterUsers(descriptor, controller, name, -1).Count > 0;
                if (used)
                    continue;
                AnimatorControllerParameter old = controller.parameters.FirstOrDefault(p => p.name == name);
                if (old != null)
                    controller.RemoveParameter(old);
            }
            EditorUtility.SetDirty(controller);
        }

        // A puppet card: the creator's puppet leaves the TT_ copy (its layer, or its tree inside a Direct tree) and so do the
        // parameters nothing else uses; Apply makes the card's own layer and parameters right after. Hands-off layers stay.
        private static void TakeOverPuppetDriver(AnimatorController controller, ToggleConfiguration toggle, string layerName, bool dbt)
        {
            List<string> names = PuppetParameterNames(toggle);
            if (names.Count >= 2)
            {
                AnimatorControllerLayer[] layers = controller.layers;
                int index = System.Array.FindIndex(layers, l => l.name == layerName);
                if (index >= 0 && layers[index].stateMachine != null && !AvatarPartKinds.IsHandsOffLayer(controller, index))
                {
                    if (dbt)
                    {
                        foreach (AnimatorState state in MenuImportScanner.AllStates(layers[index].stateMachine))
                            RemoveDirectPuppetTree(state.motion as BlendTree, names[0], names[1], 0);
                    }
                    else if (LayerOnlyDrivesPuppet(layers[index], names))
                    {
                        RemoveLayerWithTrees(controller, index);
                    }
                }
            }

            foreach (string name in names)
            {
                AnimatorControllerParameter old = controller.parameters.FirstOrDefault(p => p.name == name);
                if (old != null && !ParameterUsed(controller, name))
                    controller.RemoveParameter(old);
            }
            EditorUtility.SetDirty(controller);
        }

        // True when no transition of the layer tests another parameter and every state is empty or holds the puppet tree.
        private static bool LayerOnlyDrivesPuppet(AnimatorControllerLayer layer, List<string> names)
        {
            if (MenuImportScanner.AllTransitions(layer.stateMachine).SelectMany(t => t.conditions).Any(c => !names.Contains(c.parameter)))
                return false;
            foreach (AnimatorState state in MenuImportScanner.AllStates(layer.stateMachine))
            {
                var tree = state.motion as BlendTree;
                if (state.motion != null && (tree == null || tree.blendType != BlendTreeType.FreeformDirectional2D ||
                                             tree.blendParameter != names[0] || tree.blendParameterY != names[1]))
                    return false;
            }
            return true;
        }

        // Removes the child of a Direct tree (nested too) that is the 2D tree on (x, y).
        private static void RemoveDirectPuppetTree(BlendTree tree, string x, string y, int depth)
        {
            if (tree == null || tree.blendType != BlendTreeType.Direct || depth > 6)
                return;
            ChildMotion[] children = tree.children;
            var kept = new List<ChildMotion>();
            foreach (ChildMotion child in children)
            {
                var inner = child.motion as BlendTree;
                if (inner != null && inner.blendType == BlendTreeType.FreeformDirectional2D && inner.blendParameter == x && inner.blendParameterY == y)
                    continue;
                RemoveDirectPuppetTree(inner, x, y, depth + 1);
                kept.Add(child);
            }
            if (kept.Count != children.Length)
            {
                Undo.RecordObject(tree, "Toggle Tweak: Take over imported driver");
                tree.children = kept.ToArray();
                EditorUtility.SetDirty(tree);
            }
        }

        // A layer shared by several toggles: true when every other parameter it tests belongs to an applied Toggle Tweak card
        // (not external), so nothing the creator made still needs it. This card is being applied now.
        private static bool SharedLayerOwned(ToggleTweakProjectData project, AnimatorControllerLayer layer, string parameter, ToggleConfiguration toggle)
        {
            if (layer.stateMachine == null || project == null || project.toggles == null)
                return false;
            var others = new HashSet<string>(MenuImportScanner.AllTransitions(layer.stateMachine)
                .SelectMany(t => t.conditions).Select(c => c.parameter).Where(p => p != parameter));
            if (others.Count == 0)
                return false;
            return others.All(p => project.toggles.Any(t => t != null && t != toggle && t.parameterName == p && t.applied && !t.parameterIsExternal));
        }

        // True when the driver is a whole layer that also tests other parameters (TakeOverImportedDriver keeps such a layer).
        private static bool DriverLayerShared(AnimatorController controller, string importedDriver)
        {
            string[] parts = (importedDriver ?? "").Split('|');
            if (parts.Length < 3 || parts[0] == "dbt" || controller == null)
                return false;
            string parameter = string.Join("|", parts.Skip(2));
            AnimatorControllerLayer layer = controller.layers.FirstOrDefault(l => l.name == parts[1]);
            return layer != null && layer.stateMachine != null &&
                   MenuImportScanner.AllTransitions(layer.stateMachine).SelectMany(t => t.conditions).Any(c => c.parameter != parameter);
        }

        // The Int values the creator's layer tests (Equals / NotEqual) that the card does not cover, 0 excluded.
        // A Choice card covers its option values, any other card covers 1. Empty for a DBT driver or a missing layer.
        private static List<int> UncoveredDriverValues(AnimatorController controller, ToggleConfiguration toggle)
        {
            string[] parts = (toggle.importedDriver ?? "").Split('|');
            if (parts.Length < 3 || parts[0] == "dbt" || controller == null)
                return new List<int>();
            AnimatorControllerLayer layer = controller.layers.FirstOrDefault(l => l.name == parts[1]);
            return layer != null ? UncoveredLayerValues(layer, string.Join("|", parts.Skip(2)), toggle) : new List<int>();
        }

        internal static List<int> UncoveredLayerValues(AnimatorControllerLayer layer, string parameter, ToggleConfiguration toggle)
        {
            var covered = new HashSet<int> { 0 };
            if (toggle.kind == ToggleKind.Choice && toggle.choiceOptions != null)
            {
                foreach (ChoiceOption option in toggle.choiceOptions)
                    if (option != null)
                        covered.Add(option.value);
            }
            else
            {
                covered.Add(1);
            }
            var values = new SortedSet<int>();
            if (layer.stateMachine != null)
                foreach (AnimatorTransitionBase t in MenuImportScanner.AllTransitions(layer.stateMachine))
                    foreach (AnimatorCondition c in t.conditions)
                        if (c.parameter == parameter && (c.mode == AnimatorConditionMode.Equals || c.mode == AnimatorConditionMode.NotEqual))
                        {
                            int v = Mathf.RoundToInt(c.threshold);
                            if (!covered.Contains(v))
                                values.Add(v);
                        }
            return values.ToList();
        }

        // Removes the child of a Direct Blend Tree (nested too) that the parameter drives: its weight, or a 1D tree on it.
        // mustWrite (optional): only a child whose clips write this Animator parameter (an AAP link) is removed.
        private static bool RemoveDirectChild(BlendTree tree, string parameter, int depth, string mustWrite = null)
        {
            if (tree == null || tree.blendType != BlendTreeType.Direct || depth > 6)
                return false;
            ChildMotion[] children = tree.children;
            var kept = new List<ChildMotion>();
            bool removed = false;
            foreach (ChildMotion child in children)
            {
                var inner = child.motion as BlendTree;
                bool driven = child.directBlendParameter == parameter ||
                              (inner != null && inner.blendType == BlendTreeType.Simple1D && inner.blendParameter == parameter);
                if (driven && (mustWrite == null || WritesAnimatorParameter(child.motion, mustWrite, 0)))
                {
                    removed = true;
                    continue;
                }
                if (RemoveDirectChild(inner, parameter, depth + 1, mustWrite))
                    removed = true;
                kept.Add(child);
            }
            if (kept.Count != children.Length)
            {
                Undo.RecordObject(tree, "Toggle Tweak: Take over imported driver");
                tree.children = kept.ToArray();
                EditorUtility.SetDirty(tree);
            }
            return removed;
        }

        // True when the clip (or a clip in the blend tree) has a curve on this Animator parameter (Animated Animator Parameter).
        internal static bool WritesAnimatorParameter(Motion motion, string parameter, int depth)
        {
            if (motion == null || depth > 6)
                return false;
            var clip = motion as AnimationClip;
            if (clip != null)
                return AnimationUtility.GetCurveBindings(clip).Any(b => b.type == typeof(Animator) && b.propertyName == parameter);
            var tree = motion as BlendTree;
            return tree != null && tree.children.Any(c => WritesAnimatorParameter(c.motion, parameter, depth + 1));
        }

        private static bool ParameterUsed(AnimatorController controller, string parameter)
        {
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                if (layer.stateMachine == null)
                    continue;
                if (MenuImportScanner.AllTransitions(layer.stateMachine).Any(t => t.conditions.Any(cond => cond.parameter == parameter)))
                    return true;
                if (MenuImportScanner.AllStates(layer.stateMachine).Any(s => MenuImportScanner.BlendUses(s.motion as BlendTree, parameter, 0)))
                    return true;
            }
            return false;
        }

        private static string DriverParameter(string driver)
        {
            string[] parts = driver.Split('|');
            return parts.Length >= 3 ? string.Join("|", parts.Skip(2)) : driver;
        }
    }
}

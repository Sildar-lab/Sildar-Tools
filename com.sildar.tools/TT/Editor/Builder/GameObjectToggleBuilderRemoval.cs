using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Remove a card (or a group's menus) from the avatar: BuildRemovalPlan, Remove (a short list of steps in RemoveRun, in GameObjectToggleBuilderRemoveRun.cs), RemoveGroupMenus.

    // Describes what removing a toggle from the avatar will do, before anything is changed.
    internal class RemovalPlan
    {
        public readonly List<string> remove = new List<string>();
        public readonly List<string> skip = new List<string>();
        public readonly List<string> warnings = new List<string>();
        // What is put back (Blink setup: the creator's layer and parameter).
        public readonly List<string> restore = new List<string>();

        // Files in the Project window that are deleted after the removal.
        public readonly List<string> deleteFiles = new List<string>();
        public readonly List<string> errors = new List<string>();

        public bool HasErrors => errors.Count > 0;

        public string ToText()
        {
            var sb = new StringBuilder();
            if (errors.Count > 0)
            {
                sb.AppendLine("Cannot remove:");
                foreach (string e in errors) sb.AppendLine("  - " + e);
                return sb.ToString().TrimEnd();
            }

            Append(sb, "Will remove:", remove);
            Append(sb, "Will come back:", restore);
            Append(sb, "Will skip (left unchanged):", skip);
            Append(sb, "Warnings:", warnings);
            Append(sb, "Files that will be moved to the Trash folder:", deleteFiles);
            if (deleteFiles.Count > 0)
                sb.AppendLine("Moved files are not restored by Undo. You can move them back from the Trash folder.");
            return sb.ToString().TrimEnd();
        }

        private static void Append(StringBuilder sb, string title, List<string> lines)
        {
            if (lines.Count == 0) return;
            sb.AppendLine(title);
            foreach (string line in lines) sb.AppendLine("  - " + line);
            sb.AppendLine();
        }
    }

    // Removing content that Toggle Tweak created for one toggle. Only these things are touched:
    // the FX layer (if it still has the expected structure), the Animator and Expression parameter
    // (if nothing else uses them) and the menu control. Anything else is left alone.
    internal static partial class GameObjectToggleBuilder
    {
        // True if the toggle has (or may have) content on the avatar.
        public static bool HasAppliedContent(ToggleConfiguration toggle)
        {
            return toggle != null &&
                   IsOnAvatar(toggle);
        }

        // True if the path is a file inside the asset folder of this Toggle Tweak project.
        // Only such files are ever deleted.
        private static bool IsInsideAssetRoot(ToggleTweakProjectData project, string path)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(project.assetRoot))
                return false;

            return path.StartsWith(project.assetRoot.TrimEnd('/') + "/", StringComparison.Ordinal);
        }

        private static void AddClipFilesToDelete(
            ToggleTweakProjectData project, ToggleConfiguration toggle, List<string> files)
        {
            foreach (AnimationClip clip in ClipsOf(toggle))
            {
                // A Use clip of a Reactions card is the person's own: never moved away.
                if (toggle.reactionSetup && !toggle.eyeReactions.Any(r => r != null && r.clip == clip && r.created))
                    continue;
                string path = clip != null ? AssetDatabase.GetAssetPath(clip) : "";
                if (IsInsideAssetRoot(project, path) && !files.Contains(path) && !IsClipUsedByAnotherToggle(project, toggle, clip))
                    files.Add(path);
            }
        }

        // A clip that another toggle of the project also uses is never moved away.
        private static bool IsClipUsedByAnotherToggle(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimationClip clip)
        {
            foreach (ToggleConfiguration other in project.toggles)
                if (other != null && other != toggle && ClipsOf(other).Contains(clip))
                    return true;
            return false;
        }

        private static void AddMenuFileToDelete(
            ToggleTweakProjectData project, VRCExpressionsMenu menu, List<string> files)
        {
            string path = menu != null ? AssetDatabase.GetAssetPath(menu) : "";
            if (IsInsideAssetRoot(project, path) && !files.Contains(path))
                files.Add(path);
        }

        private static void DeleteToggleTweakFiles(ToggleTweakProjectData project, List<string> paths)
        {
            // The files are moved to the Trash folder of the tool (like the Trash tab does), so they can be moved back.
            string trashRoot = ToggleAssetManager.TrashFolder(project) + "/" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
            foreach (string path in paths.Distinct().ToList())
            {
                if (!IsInsideAssetRoot(project, path) || AssetDatabase.LoadMainAssetAtPath(path) == null)
                    continue;

                string destination = trashRoot + "/" + path.Substring("Assets/".Length);
                ToggleAssetManager.EnsureFolder(System.IO.Path.GetDirectoryName(destination).Replace('\\', '/'));
                string error = AssetDatabase.MoveAsset(path, destination);
                if (!string.IsNullOrEmpty(error))
                    Debug.LogWarning("Toggle Tweak: could not move '" + path + "' to the Trash folder: " + error);
            }

            AssetDatabase.SaveAssets();
        }

        private class RemovalContext
        {
            public VRCAvatarDescriptor descriptor;
            public AnimatorController controller;
            public VRCExpressionParameters parameters;
            public VRCExpressionsMenu menu;
        }

        // What exists on the avatar for this toggle.
        private class RemovalInfo
        {
            public string parameterName;
            public int layerIndex = -1;
            public bool layerRemovable;
            // Blink setup card: where the creator's layer comes back from (null: nothing to restore, restoreProblem says why).
            public RestoreSource restore;
            public string restoreProblem;
            // Reactions card: the creator layers it replaced and where each comes back from; what could not be found.
            public List<ReactionRestore> reactionRestores = new List<ReactionRestore>();
            public readonly List<string> reactionProblems = new List<string>();
            // Combined DBT: the child of this toggle in the shared 'TT DBT' layer.
            public int dbtLayerIndex = -1;
            public bool dbtChild;
            public bool animParamExists;
            public bool exprParamExists;
            public bool parametersInUse;
            // The parameter was not made by Toggle Tweak (or nothing of this toggle is on the avatar): never delete it.
            public bool external;
            public ControlLocation control;
            // Choice card without a sub-menu: its option buttons in the avatar menus.
            public List<ControlLocation> choiceButtons = new List<ControlLocation>();
            public readonly List<string> users = new List<string>();
            // Puppet card: the 2nd, 3rd, ... parameter (the first is parameterName above).
            public readonly List<ExtraParameter> extraParameters = new List<ExtraParameter>();
            // Reaction card: the other FX parameters it added (the value, the pause values).
            public readonly List<ExtraParameter> liveParameters = new List<ExtraParameter>();
            // Reaction card: its switch's FX parameter was not added by the card, so it stays in the FX.
            public bool animParamNotAdded;
        }

        private class ExtraParameter
        {
            public string name;
            public bool animExists;
            public bool exprExists;
            public readonly List<string> users = new List<string>();
            // Reaction card: another Reaction card that reads the parameter; it takes it over.
            public ToggleConfiguration heir;
        }

        private static RemovalContext ResolveForRemoval(
            ToggleTweakProjectData project, GameObject avatar, List<string> errors)
        {
            VRCAvatarDescriptor descriptor = ResolveBase(project, avatar, errors, false);
            if (descriptor == null)
                return null;
            var c = new RemovalContext { descriptor = descriptor };

            c.controller = GetFxAnimatorController(c.descriptor);
            if (c.controller == null)
                errors.Add("The FX layer has no Animator Controller that Toggle Tweak can edit.");

            c.parameters = c.descriptor.expressionParameters;
            if (c.parameters == null)
                errors.Add("Assign an Expression Parameters asset in the Avatar Descriptor.");

            c.menu = c.descriptor.expressionsMenu;
            if (c.menu == null)
                errors.Add(ApplyProblems.NoExpressionsMenu);

            return errors.Count == 0 ? c : null;
        }

        // The FX controller of the descriptor as an editable AnimatorController, or null.
        private static AnimatorController GetFxAnimatorController(VRCAvatarDescriptor descriptor)
        {
            return AvatarDescriptorUtility.GetFxController(descriptor, true);
        }

        // ------------------------------------------------------------ analysis

        private static RemovalInfo AnalyzeRemoval(
            ToggleTweakProjectData project, ToggleConfiguration toggle, RemovalContext c)
        {
            var info = new RemovalInfo { parameterName = toggle.parameterName };
            bool live = toggle.liveSetup && toggle.live != null;

            // A card without a menu switch keeps the name for later. It is the card's only while the old switch is still on
            // the avatar (tick taken off, not applied): else something else may have that name by now.
            if (IsSwitchless(toggle) &&
                (!HasSwitchOnAvatar(toggle, c.controller, toggle.parameterName) ||
                 (!toggle.live.addedParameters.Contains(toggle.parameterName) &&
                  project.toggles.Any(t => t != null && t != toggle && t.parameterName == toggle.parameterName))))
            {
                info.parameterName = "";
                info.external = toggle.parameterIsExternal;
            }

            if (!string.IsNullOrEmpty(toggle.layerName))
            {
                info.layerIndex = FindLayerIndex(c.controller, toggle.layerName);
                if (info.layerIndex >= 0)
                    info.layerRemovable = HasExpectedLayerStructure(c.controller.layers[info.layerIndex], toggle.loopSetup, toggle.reactionSetup, toggle.liveSetup) ||
                                          (!toggle.loopSetup && !toggle.reactionSetup && !toggle.liveSetup &&
                                           HasOffOtherOnStructure(c.controller.layers[info.layerIndex]));
                if (info.layerRemovable && toggle.loopSetup && !string.IsNullOrEmpty(toggle.loopSourceLayer))
                    info.restore = FindRestoreSource(project, toggle, c.descriptor, c.controller, out info.restoreProblem);
                if (info.layerRemovable && toggle.reactionSetup)
                    info.reactionRestores = ReactionRestores(project, toggle, c.descriptor, c.controller, info.reactionProblems);
            }

            if (toggle.inDbt && !string.IsNullOrEmpty(info.parameterName))
            {
                info.dbtLayerIndex = FindLayerIndex(c.controller, DbtLayerName);
                info.dbtChild = DbtHasChild(c.controller, info.parameterName);
            }

            if (!string.IsNullOrEmpty(info.parameterName))
            {
                info.animParamExists = c.controller.parameters.Any(p => p.name == info.parameterName);
                info.animParamNotAdded = live && !toggle.live.addedParameters.Contains(info.parameterName);
                info.exprParamExists = c.parameters.parameters.Any(p => p != null && p.name == info.parameterName);
                ToggleParameterKind removeKind = GetKind(project, toggle);
                info.control = removeKind == ToggleParameterKind.ChoiceCard
                    ? FindSubMenuControlLocation(project, c.menu, toggle.choiceMenu)
                    : FindToggleControlLocation(project, c.menu, info.parameterName, removeKind);

                // Is the parameter used by anything else? The layer of this toggle does not count
                // when it will be removed. A preset row or a rule that is on the avatar counts through its
                // FX layer (its VRC Avatar Parameter Driver sets this parameter).
                int excluded = info.layerRemovable ? info.layerIndex : -1;
                if (info.dbtChild)
                    excluded = info.dbtLayerIndex;
                info.users.AddRange(FindParameterUsers(c.descriptor, c.controller, info.parameterName, excluded));
                // An exclusive partner's "Off (other on)" state reads it too, but Remove rebuilds that layer without this card.
                foreach (ToggleConfiguration partner in ExclusivePartners(project, toggle, c.controller))
                {
                    int at = partner.inDbt || string.IsNullOrEmpty(partner.layerName) ? -1 : FindLayerIndex(c.controller, partner.layerName);
                    if (at >= 0 && HasOffOtherOnStructure(c.controller.layers[at]))
                        info.users.Remove("layer '" + partner.layerName + "'");
                }

                foreach (ToggleConfiguration other in project.toggles)
                    if (other != null && other != toggle && other.parameterName == info.parameterName)
                        info.users.Add("another toggle configuration '" + other.toggleName + "'");

                if (IsChoiceCard(toggle))
                    info.choiceButtons = FindChoiceButtons(project, c.menu, info.parameterName);
                int menuUses = 0;
                foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                    menuUses += page.controls.Count(ctrl => ctrl != null && ctrl.parameter != null &&
                                                            ctrl.parameter.name == info.parameterName);
                if (menuUses > Math.Max(1, info.choiceButtons.Count))
                    info.users.Add("another menu control");

                foreach (PresetConfiguration preset in project.presets)
                    if (preset != null && preset.parameterName == info.parameterName)
                        info.users.Add("preset '" + preset.presetName + "'");

                info.parametersInUse = info.users.Count > 0;

                // Only content that Apply made is removed. A toggle that was never applied owns no parameter and no menu control.
                bool toolBuilt = IsOnAvatar(toggle);
                info.external = toggle.parameterIsExternal || !toolBuilt;
                if (!toolBuilt)
                {
                    info.control = null;
                    info.choiceButtons = new List<ControlLocation>();
                }

                // A puppet card owns more parameters: each is checked on its own.
                if (IsPuppet(toggle))
                {
                    foreach (string name in PuppetParameterNames(toggle))
                    {
                        if (name == info.parameterName)
                            continue;
                        var extra = new ExtraParameter { name = name };
                        extra.animExists = c.controller.parameters.Any(p => p.name == name);
                        extra.exprExists = c.parameters.parameters.Any(p => p != null && p.name == name);
                        extra.users.AddRange(FindParameterUsers(c.descriptor, c.controller, name, excluded));
                        foreach (ToggleConfiguration other in project.toggles)
                            if (other != null && other != toggle && OwnedParameterNames(other).Contains(name))
                                extra.users.Add("another toggle configuration '" + other.toggleName + "'");
                        info.extraParameters.Add(extra);
                    }
                }
            }

            if (live && IsOnAvatar(toggle))
                AddLiveParameters(project, toggle, c, info);

            return info;
        }

        // The FX parameters Toggle Tweak added for a Reaction card besides its switch, each with what else uses it.
        private static void AddLiveParameters(
            ToggleTweakProjectData project, ToggleConfiguration toggle, RemovalContext c, RemovalInfo info)
        {
            int excluded = info.layerRemovable ? info.layerIndex : -1;
            foreach (string name in toggle.live.addedParameters.Distinct())
            {
                if (name == info.parameterName || !c.controller.parameters.Any(p => p.name == name))
                    continue;
                var extra = new ExtraParameter { name = name, animExists = true };
                extra.users.AddRange(FindParameterUsers(c.descriptor, c.controller, name, excluded));
                foreach (ToggleConfiguration other in project.toggles)
                {
                    if (other == null || other == toggle || !IsOnAvatar(other))
                        continue;
                    if (OwnedParameterNames(other).Contains(name))
                        extra.users.Add("another toggle configuration '" + other.toggleName + "'");
                    int at = other.liveSetup && other.live != null ? FindLayerIndex(c.controller, other.layerName) : -1;
                    if (extra.heir == null && at >= 0 && StateMachineUsesParameter(c.controller.layers[at].stateMachine, name))
                        extra.heir = other;
                }
                info.liveParameters.Add(extra);
            }
        }

        // The layer made by Toggle Tweak has exactly the states Off and On and nothing else.
        // A Blink setup card's layer (loopCard) has Off, Idle and On.
        // A Reactions card's layer (reactionCard) has Idle and only the states Headpat, Poke Both, Poke L and Poke R besides.
        // A Reaction card's layer (liveCard) has exactly Idle and Live.
        private static bool HasExpectedLayerStructure(AnimatorControllerLayer layer, bool loopCard = false, bool reactionCard = false,
                                                      bool liveCard = false)
        {
            AnimatorStateMachine machine = layer.stateMachine;
            if (machine == null) return false;
            if (machine.stateMachines.Length != 0) return false;
            if (liveCard) return HasLiveStates(layer);
            if (reactionCard)
            {
                var allowed = new[] { IdleStateName, HeadpatStateName, PokeBothStateName, PokeLeftStateName, PokeRightStateName };
                return machine.states.Length > 0 && FindState(machine, IdleStateName) != null && machine.states.All(s => allowed.Contains(s.state.name));
            }
            if (loopCard && machine.states.Length == 3)
                return FindState(machine, OffStateName) != null && FindState(machine, IdleStateName) != null && FindState(machine, OnStateName) != null;
            // A Choice card layer has one state per option, named "<value>: <name>".
            if (IsChoiceCardLayerStructure(machine)) return true;
            // A slider layer has one state with a blend tree.
            if (machine.states.Length == 1)
                return FindState(machine, SliderStateName) != null || FindState(machine, PuppetStateName) != null;
            if (machine.states.Length != 2) return false;
            return FindState(machine, OffStateName) != null && FindState(machine, OnStateName) != null;
        }

        // A card in an exclusive group: Off, On and the "Off (other on)" state Apply added.
        private static bool HasOffOtherOnStructure(AnimatorControllerLayer layer)
        {
            AnimatorStateMachine machine = layer.stateMachine;
            return machine != null && machine.stateMachines.Length == 0 && machine.states.Length == 3 &&
                   FindState(machine, OffStateName) != null && FindState(machine, OnStateName) != null &&
                   FindState(machine, OffOtherOnStateName) != null;
        }

        // What on the avatar still uses a parameter: the layers of the FX controller (except one) and the other
        // playable layer controllers of the descriptor (Gesture, Action, ...). Read with the Clean walker, so a
        // state behaviour (a VRC Avatar Parameter Driver that sets the parameter) counts as a user too.
        private static List<string> FindParameterUsers(
            VRCAvatarDescriptor descriptor, AnimatorController controller, string name, int excludedLayer)
        {
            var users = new List<string>();
            AnimatorControllerLayer[] layers = controller.layers;
            for (int i = 0; i < layers.Length; i++)
                if (i != excludedLayer && CleanScanner.CollectLayerParameters(controller, layers[i]).Contains(name))
                    users.Add("layer '" + layers[i].name + "'");

            if (descriptor != null)
                foreach (AnimatorController other in CleanScanner.AllControllers(descriptor))
                    if (other != controller && CleanScanner.CollectReferencedParameters(other).Contains(name))
                        users.Add("the controller '" + other.name + "'");
            return users;
        }

        // Finds uses of an Animator parameter in all layers (except one), in transitions,
        // state parameters and blend trees.
        internal static List<string> FindAnimatorParameterUsers(AnimatorController controller, string name, int excludedLayer)
        {
            var users = new List<string>();
            AnimatorControllerLayer[] layers = controller.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                if (i == excludedLayer || layers[i].stateMachine == null) continue;
                if (StateMachineUsesParameter(layers[i].stateMachine, name))
                    users.Add("layer '" + layers[i].name + "'");
            }
            return users;
        }

        private static bool StateMachineUsesParameter(AnimatorStateMachine machine, string name)
        {
            if (TransitionsUseParameter(machine.anyStateTransitions, name)) return true;
            if (TransitionsUseParameter(machine.entryTransitions, name)) return true;

            foreach (ChildAnimatorState child in machine.states)
            {
                AnimatorState state = child.state;
                if (state == null) continue;

                if (TransitionsUseParameter(state.transitions, name)) return true;
                if (state.speedParameterActive && state.speedParameter == name) return true;
                if (state.mirrorParameterActive && state.mirrorParameter == name) return true;
                if (state.timeParameterActive && state.timeParameter == name) return true;
                if (state.cycleOffsetParameterActive && state.cycleOffsetParameter == name) return true;
                if (MotionUsesParameter(state.motion, name, 0)) return true;
            }

            foreach (ChildAnimatorStateMachine child in machine.stateMachines)
            {
                if (child.stateMachine == null) continue;
                if (TransitionsUseParameter(machine.GetStateMachineTransitions(child.stateMachine), name)) return true;
                if (StateMachineUsesParameter(child.stateMachine, name)) return true;
            }

            return false;
        }

        private static bool TransitionsUseParameter(AnimatorTransitionBase[] transitions, string name)
        {
            foreach (AnimatorTransitionBase transition in transitions)
                if (transition != null && transition.conditions.Any(cond => cond.parameter == name))
                    return true;
            return false;
        }

        private static bool MotionUsesParameter(Motion motion, string name, int depth)
        {
            var tree = motion as BlendTree;
            if (tree == null || depth > 12) return false;

            if (tree.blendParameter == name || tree.blendParameterY == name) return true;
            foreach (ChildMotion child in tree.children)
            {
                if (child.directBlendParameter == name) return true;
                if (MotionUsesParameter(child.motion, name, depth + 1)) return true;
            }
            return false;
        }

        // ------------------------------------------------------------ plan

        public static RemovalPlan BuildRemovalPlan(
            ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar, bool keepClips = false, bool keepFiles = false)
        {
            var plan = new RemovalPlan();
            RemovalContext c = ResolveForRemoval(project, avatar, plan.errors);
            if (c == null)
                return plan;

            RemovalInfo info = AnalyzeRemoval(project, toggle, c);

            // FX layer.
            if (info.layerIndex >= 0)
            {
                if (info.layerRemovable)
                {
                    plan.remove.Add("FX layer '" + toggle.layerName + "'");
                    if (info.restore != null)
                    {
                        plan.restore.Add("The creator's FX layer '" + toggle.loopSourceLayer + "' in the place of '" + toggle.layerName + "' (copied from " + info.restore.origin + ")");
                        if (info.restore.changed)
                            plan.warnings.Add("The creator's layer '" + toggle.loopSourceLayer + "' in the original FX is not the one the Blink setup replaced " +
                                              "(the creator updated it). The current one comes back.");
                        if (!string.IsNullOrEmpty(toggle.loopSourceParameter))
                            plan.restore.Add("Parameter '" + toggle.loopSourceParameter + "' (Animator and Expression Parameter, Bool, default on) when it is missing; no menu button");
                    }
                    else if (info.restoreProblem != null)
                        plan.warnings.Add("The avatar will not blink after this: " + info.restoreProblem + ".");
                    foreach (ReactionRestore restore in info.reactionRestores)
                        plan.restore.Add("The creator's FX layer '" + restore.layerName + "' (copied from " + restore.source.origin + ")");
                    foreach (string problem in info.reactionProblems)
                        plan.warnings.Add("A creator layer of the Reactions card cannot come back: " + problem + ".");
                }
                else
                {
                    plan.skip.Add("FX layer '" + toggle.layerName + "'");
                    plan.warnings.Add("The layer '" + toggle.layerName + "' does not have only the states " +
                                      (toggle.liveSetup ? "Idle and Live. " : "Off and On. ") +
                                      "It was probably changed by hand, so it is left on the avatar.");
                }
            }

            // Combined DBT: only the child of this toggle. The shared layer goes when it becomes empty.
            if (info.dbtChild)
            {
                plan.remove.Add("Child '" + toggle.toggleName + "' in the FX layer '" + DbtLayerName + "'");
                if (DbtChildCount(c.controller) <= 1)
                    plan.remove.Add("FX layer '" + DbtLayerName + "' (no other toggle is in it) and the Animator parameter '" + DbtWeightParameter + "'");
            }
            else if (toggle.inDbt)
                plan.warnings.Add("The child of this toggle was not found in the FX layer '" + DbtLayerName + "'.");

            // Parameters.
            if (!string.IsNullOrEmpty(info.parameterName))
            {
                string usedBy = string.Join(", ", info.users.ToArray());
                if (info.animParamExists)
                {
                    if (info.external)
                        plan.skip.Add("Animator parameter '" + info.parameterName + "' (not made by Toggle Tweak)");
                    else if (info.parametersInUse)
                    {
                        plan.skip.Add("Animator parameter '" + info.parameterName + "' (still used by " + usedBy + ")");
                    }
                    else if (info.animParamNotAdded)
                        plan.skip.Add("Animator parameter '" + info.parameterName + "' (was in the FX before this card)");
                    else
                        plan.remove.Add("Animator parameter '" + info.parameterName + "'");
                }

                if (info.exprParamExists)
                {
                    if (info.external)
                        plan.skip.Add("Expression parameter '" + info.parameterName + "' (not made by Toggle Tweak)");
                    else if (info.parametersInUse)
                        plan.skip.Add("Expression parameter '" + info.parameterName + "' (still used by " + usedBy + ")");
                    else
                        plan.remove.Add("Expression parameter '" + info.parameterName + "'");
                }

                foreach (ExtraParameter extra in info.extraParameters)
                {
                    string extraUsedBy = string.Join(", ", extra.users.ToArray());
                    if (extra.animExists)
                        AddParameterPlanLine(plan, "Animator parameter", extra.name, info.external, extraUsedBy);
                    if (extra.exprExists)
                        AddParameterPlanLine(plan, "Expression parameter", extra.name, info.external, extraUsedBy);
                }

                // Menu control and the cleanup of menus that become empty.
                if (info.control != null)
                {
                    plan.remove.Add("Menu control '" + info.control.control.name + "' in " +
                                    OwnerLabel(c.menu, info.control.owner) +
                                    (info.control.pageIndex > 0 ? " (extra page " + (info.control.pageIndex + 1) + ")" : ""));

                    var counts = new Dictionary<VRCExpressionsMenu, int>();
                    counts[info.control.page] = info.control.page.controls.Count - 1;
                    PlanCleanup(project, c.menu, info.control.owner, info.control.pageIndex, counts, plan.remove, plan.deleteFiles);
                }
            }

            PlanChoiceButtonRemoval(project, c.menu, info, plan);
            PlanLiveParameters(toggle, c.descriptor.gameObject, info, plan);

            // The clip files of this toggle are deleted too, unless its layer stays on the avatar.
            if (!keepClips && !keepFiles && (info.layerIndex < 0 || info.layerRemovable))
                AddClipFilesToDelete(project, toggle, plan.deleteFiles);

            // A Choice card: the menu with its option buttons (and its extra pages).
            if (IsChoiceCard(toggle) && toggle.choiceMenu != null)
            {
                plan.remove.Add("Menu of the options of '" + toggle.toggleName + "'" + (keepFiles ? " (the menu file stays in the project)" : ""));
                foreach (VRCExpressionsMenu page in GetCardPages(toggle))
                    AddMenuFileToDelete(project, page, plan.deleteFiles);
            }

            // Remove mode: no file is moved or deleted.
            if (keepFiles)
                plan.deleteFiles.Clear();

            if (plan.remove.Count == 0 && plan.skip.Count == 0)
                plan.warnings.Add("Nothing of this toggle was found on the avatar.");

            return plan;
        }

        // Reaction card: the parameters it added, and the PhysBone's own name, which stays on the component.
        private static void PlanLiveParameters(ToggleConfiguration toggle, GameObject avatar, RemovalInfo info, RemovalPlan plan)
        {
            foreach (ExtraParameter extra in info.liveParameters)
                AddParameterPlanLine(plan, "Animator parameter", extra.name, false, string.Join(", ", extra.users.ToArray()));
            if (!toggle.liveSetup || toggle.live == null || toggle.live.source != LiveSource.PhysBone || !IsOnAvatar(toggle))
                return;
            LiveSourceItem item = LiveValues.Resolve(toggle.live, avatar);
            if (item != null && !string.IsNullOrEmpty(item.parameter))
                plan.skip.Add("Parameter name '" + item.parameter + "' of the PhysBone on '" + item.component.name + "' (stays on the PhysBone)");
        }

        private static void AddParameterPlanLine(RemovalPlan plan, string what, string name, bool external, string usedBy)
        {
            if (external)
                plan.skip.Add(what + " '" + name + "' (not made by Toggle Tweak)");
            else if (usedBy.Length > 0)
                plan.skip.Add(what + " '" + name + "' (still used by " + usedBy + ")");
            else
                plan.remove.Add(what + " '" + name + "'");
        }

        private static int PageCountOf(VRCExpressionsMenu page, Dictionary<VRCExpressionsMenu, int> counts)
        {
            int count;
            return counts.TryGetValue(page, out count) ? count : page.controls.Count;
        }

        // Describes the cleanup that RemoveControlAndCleanup will do. Nothing is changed here.
        private static void PlanCleanup(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, ToggleGroup owner, int pageIndex,
            Dictionary<VRCExpressionsMenu, int> counts, List<string> lines, List<string> files)
        {
            List<VRCExpressionsMenu> pages = GetPages(project, rootMenu, owner);
            VRCExpressionsMenu page = pages[pageIndex];
            if (PageCountOf(page, counts) > 0 || IsMenuUsedByAddOn(rootMenu, page))
                return;

            if (pageIndex > 0)
            {
                VRCExpressionsMenu previous = pages[pageIndex - 1];
                lines.Add("'" + MoreControlName + "' control to the empty extra page '" + page.name + "'");
                AddMenuFileToDelete(project, page, files);
                counts[previous] = PageCountOf(previous, counts) - 1;
                PlanCleanup(project, rootMenu, owner, pageIndex - 1, counts, lines, files);
            }
            else if (owner != null)
            {
                ControlLocation loc = FindSubMenuControlLocation(project, rootMenu, owner.subMenu);
                AddMenuFileToDelete(project, owner.subMenu, files);
                if (loc == null) return;

                lines.Add("Sub-menu control '" + owner.groupName + "' in " + OwnerLabel(rootMenu, loc.owner) +
                          " (the menu file is empty now)");
                counts[loc.page] = PageCountOf(loc.page, counts) - 1;
                PlanCleanup(project, rootMenu, loc.owner, loc.pageIndex, counts, lines, files);
            }
        }

        // ------------------------------------------------------------ remove

        // Removes a control and then removes empty extra pages and empty group menus.
        // The menu assets themselves are never deleted.
        private static void RemoveControlAndCleanup(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, ControlLocation loc, List<string> deletePaths)
        {
            loc.page.controls.Remove(loc.control);
            EditorUtility.SetDirty(loc.page);
            CleanupEmptyPage(project, rootMenu, loc.owner, loc.pageIndex, deletePaths);
        }

        // Takes an extra page out of the page list of its menu, with the "More" control that opens it.
        private static void TakeOutExtraPage(ToggleTweakProjectData project, ToggleGroup owner, VRCExpressionsMenu previous,
                                             VRCExpressionsMenu page, List<string> deletePaths)
        {
            if (owner == null) project.rootOverflowPages.Remove(page);
            else owner.overflowPages.Remove(page);
            EditorUtility.SetDirty(project);

            VRCExpressionsMenu.Control link = FindSubMenuControl(previous, page);
            if (link != null)
            {
                previous.controls.Remove(link);
                EditorUtility.SetDirty(previous);
            }

            AddMenuFileToDelete(project, page, deletePaths);
        }

        // After an Apply that moved controls: the extra pages at the end of a menu that are empty now go, their files to the
        // Trash folder (Squishy-cat 38). The menus themselves stay, also when empty, and so does a page an add-on points at. Not inside an asset batch (it moves files);
        // the changes join the Undo group of the caller.
        internal static void RemoveEmptyExtraPages(ToggleTweakProjectData project, GameObject avatar)
        {
            VRCAvatarDescriptor descriptor = avatar != null ? AvatarDescriptorUtility.GetDescriptor(avatar) : null;
            VRCExpressionsMenu rootMenu = descriptor != null ? descriptor.expressionsMenu : null;
            if (project == null || rootMenu == null)
                return;

            UnityEngine.Object[] undoObjects = null;
            var files = new List<string>();
            foreach (ToggleGroup owner in AllOwners(project))
            {
                List<VRCExpressionsMenu> pages = GetPages(project, rootMenu, owner);
                for (int i = pages.Count - 1; i > 0 && pages[i].controls.Count == 0 && !IsMenuUsedByAddOn(rootMenu, pages[i]); i--)
                {
                    if (undoObjects == null)
                    {
                        undoObjects = AllMenuAssets(project, rootMenu).Cast<UnityEngine.Object>().Concat(new UnityEngine.Object[] { project }).ToArray();
                        Undo.RegisterCompleteObjectUndo(undoObjects, "Toggle Tweak: Remove empty pages");
                    }
                    TakeOutExtraPage(project, owner, pages[i - 1], pages[i], files);
                }
            }
            if (undoObjects == null)
                return;
            AssetDatabase.SaveAssets();
            DeleteToggleTweakFiles(project, files);
            RecordFinalState(undoObjects);
        }

        private static void CleanupEmptyPage(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, ToggleGroup owner, int pageIndex,
            List<string> deletePaths)
        {
            List<VRCExpressionsMenu> pages = GetPages(project, rootMenu, owner);
            if (pageIndex >= pages.Count) return;

            VRCExpressionsMenu page = pages[pageIndex];
            if (page.controls.Count > 0 || IsMenuUsedByAddOn(rootMenu, page))
                return;

            if (pageIndex > 0)
            {
                // Empty extra page: take it out of the page list, remove the "More" control
                // and delete the page file.
                TakeOutExtraPage(project, owner, pages[pageIndex - 1], page, deletePaths);
                CleanupEmptyPage(project, rootMenu, owner, pageIndex - 1, deletePaths);
            }
            else if (owner != null)
            {
                // Empty group menu: remove the control that opens it and delete the menu file.
                ControlLocation loc = FindSubMenuControlLocation(project, rootMenu, owner.subMenu);
                AddMenuFileToDelete(project, owner.subMenu, deletePaths);
                owner.subMenu = null;
                EditorUtility.SetDirty(project);

                if (loc != null)
                {
                    loc.page.controls.Remove(loc.control);
                    EditorUtility.SetDirty(loc.page);
                    CleanupEmptyPage(project, rootMenu, loc.owner, loc.pageIndex, deletePaths);
                }
            }
        }

        // The menu files of groups: the menu and its extra pages. Only files inside the tool folder.
        public static List<string> GetGroupMenuFiles(ToggleTweakProjectData project, List<ToggleGroup> groups)
        {
            var files = new List<string>();
            foreach (ToggleGroup group in groups)
            {
                AddMenuFileToDelete(project, group.subMenu, files);
                if (group.overflowPages != null)
                    foreach (VRCExpressionsMenu page in group.overflowPages)
                        AddMenuFileToDelete(project, page, files);
            }
            return files;
        }

        private static int GroupDepth(ToggleTweakProjectData project, ToggleGroup group)
        {
            int depth = 0;
            ToggleGroup current = group;
            while (current != null && !string.IsNullOrEmpty(current.parentGroupId) && depth < 50)
            {
                string parentId = current.parentGroupId;
                current = project.groups.FirstOrDefault(g => g != null && g.Id == parentId);
                depth++;
            }
            return depth;
        }

        // Deletes the menus of groups, the inner menus first: the control that opens each menu leaves its parent menu
        // and the menu files (with extra pages) go to the Trash folder. What is still inside those menus goes with them.
        public static bool RemoveGroupMenus(
            ToggleTweakProjectData project, List<ToggleGroup> groups, GameObject avatar, out string message, bool keepFiles = false)
        {
            TogglePreview.Stop(); // a running Scene preview is reset before the avatar is changed
            var errors = new List<string>();
            RemovalContext c = ResolveForRemoval(project, avatar, errors);
            if (c == null)
            {
                message = string.Join("\n", errors.ToArray());
                return false;
            }

            int undoGroup = UndoGroup.Begin("Toggle Tweak: Delete Menu files");

            try
            {
                var undoObjects = new List<UnityEngine.Object> { project, c.parameters, c.menu, c.controller };
                foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                    if (!undoObjects.Contains(page))
                        undoObjects.Add(page);
                Undo.RegisterCompleteObjectUndo(undoObjects.ToArray(), "Toggle Tweak: Delete Menu files");

                List<string> deletePaths = GetGroupMenuFiles(project, groups);
                foreach (ToggleGroup group in groups.OrderByDescending(g => GroupDepth(project, g)))
                {
                    ControlLocation loc = FindSubMenuControlLocation(project, c.menu, group.subMenu);
                    if (loc == null)
                        continue;
                    loc.page.controls.Remove(loc.control);
                    EditorUtility.SetDirty(loc.page);
                    CleanupEmptyPage(project, c.menu, loc.owner, loc.pageIndex, deletePaths);
                }

                EditorUtility.SetDirty(project);
                AssetDatabase.SaveAssets();
                if (!keepFiles)
                    DeleteToggleTweakFiles(project, deletePaths);
                RecordFinalState(undoObjects.ToArray());
                message = "";
                return true;
            }
            catch (Exception exception)
            {
                message = UndoGroup.Failed("Deleting the menus", exception);
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }

        public static bool Remove(
            ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar, out string message,
            bool keepClips = false, bool keepFiles = false)
        {
            TogglePreview.Stop(); // a running Scene preview is reset before the avatar is changed
            var errors = new List<string>();
            RemovalContext c = ResolveForRemoval(project, avatar, errors);
            if (c == null)
            {
                message = string.Join("\n", errors);
                return false;
            }

            RemovalPlan plan = BuildRemovalPlan(project, toggle, avatar, keepClips, keepFiles);
            if (plan.HasErrors)
            {
                message = plan.ToText();
                return false;
            }

            int undoGroup = UndoGroup.Begin("Remove Toggle Tweak: " + toggle.toggleName);

            try
            {
                var run = new RemoveRun { project = project, toggle = toggle, avatar = avatar, keepClips = keepClips, keepFiles = keepFiles, c = c, plan = plan };
                run.CollectUndoObjects();
                run.Analyze();
                run.RemoveFxLayer();
                run.RemoveCombinedDbtChild();
                run.RemoveOwnParameters();
                run.RemoveExtraParameters();
                run.RemoveLiveParameters();
                run.RestoreBlinkParameter();
                run.RemoveMenuParts();
                run.ForgetClipFiles();
                run.ForgetChoiceMenu();
                run.ResetAppliedState();
                run.RebuildPartnersAndVectorDefaults();
                run.SaveAndDeleteFiles();
                message = run.Message();
                return true;
            }
            catch (Exception exception)
            {
                message = UndoGroup.Failed("Removing the toggle", exception);
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }
    }
}

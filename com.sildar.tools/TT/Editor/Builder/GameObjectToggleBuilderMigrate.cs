using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Moving one toggle between its own layer and the shared DBT layer (MigrateOneToDbt / MigrateOneBack) and why it can or
    // cannot move (GetMigrateToDbtBlocker / GetMigrateBackBlocker). Sync DBT (GameObjectToggleBuilderDbtSync) runs them.

    // Step 3: moves toggles and sliders that already have their own FX layer into the Combined DBT,
    // and back. The menu and the Expression parameters are not changed. Before anything changes,
    // a copy of the FX controller is saved in the Toggle Tweak Trash folder.
    internal static partial class GameObjectToggleBuilder
    {
        // Why this toggle can not move into the DBT now. Empty = it can.
        private static string GetMigrateToDbtBlocker(
            ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller)
        {
            string blocker = GetDbtBlocker(project, toggle);
            if (blocker.Length > 0)
                return blocker;

            if (string.IsNullOrEmpty(toggle.parameterName))
                return "It has no parameter name.";
            if (!HasDbtClips(toggle))
                return "It has no clips.";
            if (IsProtectedLayerName(toggle.layerName))
                return "The FX layer '" + toggle.layerName + "' is not a Toggle Tweak layer.";

            ToggleParameterKind kind = GetKind(project, toggle);
            int index = FindLayerIndex(controller, toggle.layerName);
            if (index < 0)
                return "The FX layer '" + toggle.layerName + "' is not in the FX controller.";

            AnimatorControllerLayer layer = controller.layers[index];
            if (!HasExpectedLayerStructure(layer) || !LayerMatchesToggle(layer, toggle, kind))
                return "The FX layer '" + toggle.layerName + "' was changed by hand or is out of date. Apply again first.";

            AnimatorControllerParameter parameter = controller.parameters.FirstOrDefault(p => p.name == toggle.parameterName);
            if (parameter == null)
                return "The Animator parameter '" + toggle.parameterName + "' is missing.";
            if (kind == ToggleParameterKind.Toggle && parameter.type != AnimatorControllerParameterType.Bool)
                return "The Animator parameter '" + toggle.parameterName + "' is not a Bool.";
            if (kind == ToggleParameterKind.Slider && parameter.type != AnimatorControllerParameterType.Float)
                return "The Animator parameter '" + toggle.parameterName + "' is not a Float.";
            if (kind == ToggleParameterKind.ChoiceCard && parameter.type != AnimatorControllerParameterType.Int)
                return "The Animator parameter '" + toggle.parameterName + "' is not an Int.";

            List<string> readers = FindDbtConditionUsers(controller, toggle.parameterName, kind)
                .Where(n => n != toggle.layerName).ToList();
            if (readers.Count > 0)
                return "These FX layers read '" + toggle.parameterName + "' as " + (kind == ToggleParameterKind.Toggle ? "a Bool" : "an Int (Equals)") + ": " +
                       string.Join(", ", readers.Select(n => "'" + n + "'").ToArray()) + ".";

            if (DbtHasChild(controller, toggle.parameterName))
                return "The DBT layer already has a child for '" + toggle.parameterName + "'.";

            return "";
        }

        // Why this toggle can not move back to its own layer now. Empty = it can.
        internal static string GetMigrateBackBlocker(
            ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller)
        {
            string reserved = ReservedParameterBlocker(toggle.parameterName);
            if (reserved.Length > 0)
                return reserved;
            ToggleParameterKind kind = GetKind(project, toggle);
            if (!IsDbtKind(kind))
                return "Only on/off toggles, Radials and Choice cards can use their own layer this way.";
            if (string.IsNullOrEmpty(toggle.parameterName))
                return "It has no parameter name.";
            // Missing clips do not block: MigrateOneBack makes them (a Choice option added after the last Apply, a deleted
            // clip file). Apply refuses a card that cannot stay in the DBT, so only this step can make them.
            if (IsChoiceCard(toggle) && CardOptions(toggle).Count == 0)
                return "It has no options.";
            if (!DbtHasChild(controller, toggle.parameterName))
                return "The DBT layer has no child for '" + toggle.parameterName + "'.";

            AnimatorControllerParameter parameter = controller.parameters.FirstOrDefault(p => p.name == toggle.parameterName);
            if (parameter == null)
                return "The Animator parameter '" + toggle.parameterName + "' is missing.";
            if (parameter.type != AnimatorControllerParameterType.Float)
                return "The Animator parameter '" + toggle.parameterName + "' is not a Float.";
            // Float -> Bool / Int would break another FX layer that reads it as a Float (Greater / Less, a blend tree).
            if (kind == ToggleParameterKind.Toggle || kind == ToggleParameterKind.ChoiceCard)
            {
                List<string> floatUsers = FindFloatUsers(controller, toggle.parameterName);
                if (floatUsers.Count > 0)
                    return "Other FX layers read '" + toggle.parameterName + "' as a Float: " +
                           string.Join(", ", floatUsers.Select(n => "'" + n + "'").ToArray()) + ".";
            }
            return "";
        }

        // The own layer of a toggle has exactly the content that Apply makes for it.
        private static bool LayerMatchesToggle(AnimatorControllerLayer layer, ToggleConfiguration toggle, ToggleParameterKind kind)
        {
            AnimatorStateMachine machine = layer.stateMachine;
            if (machine == null)
                return false;

            if (kind == ToggleParameterKind.Slider)
            {
                AnimatorState state = FindState(machine, SliderStateName);
                BlendTree tree = state != null ? state.motion as BlendTree : null;
                if (tree == null || tree.blendType != BlendTreeType.Simple1D || tree.blendParameter != toggle.parameterName)
                    return false;
                // Off at 0, the middle steps, On at 1 (radials with N steps, Stage 2b): the same children Apply builds.
                return SameChildren(tree.children, RadialChildren(toggle));
            }

            if (kind == ToggleParameterKind.Toggle)
            {
                AnimatorState off = FindState(machine, OffStateName);
                AnimatorState on = FindState(machine, OnStateName);
                return off != null && on != null && off.motion == toggle.offClip && on.motion == toggle.onClip;
            }

            if (kind == ToggleParameterKind.ChoiceCard)
            {
                // One state per option ("<value>: <name>") playing that option's clip, as Apply builds it.
                if (!IsChoiceCardLayerStructure(machine) || machine.states.Length != CardOptions(toggle).Count)
                    return false;
                foreach (ChildAnimatorState child in machine.states)
                {
                    TryCardStateValue(child.state, out int value);
                    ChoiceOption option = toggle.FindChoiceOption(value);
                    if (option == null || option.clip == null || child.state.motion != option.clip)
                        return false;
                }
                return true;
            }

            return false;
        }

        // The clips a DBT leaf needs: Off and On, or every option clip of a Choice card.
        private static bool HasDbtClips(ToggleConfiguration toggle)
        {
            if (IsChoiceCard(toggle))
                return CardOptions(toggle).Count > 0 && CardOptions(toggle).All(o => o.clip != null);
            return toggle.offClip != null && toggle.onClip != null;
        }

        // ------------------------------------------------------------ run

        // A copy of the FX controller (with its blend trees) in "<Trash>/<date_time>".
        // reason: the folder suffix ("migrate", "takeover", ...).
        internal static string BackupController(ToggleTweakProjectData project, AnimatorController controller, string reason = "migrate")
        {
            string source = AssetDatabase.GetAssetPath(controller);
            string folderPath = ToggleAssetManager.TrashFolder(project) + "/" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + "_before_" + reason;
            bool folderExisted = AssetDatabase.IsValidFolder(folderPath);
            string folder = ToggleAssetManager.EnsureFolder(folderPath);
            string target = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + System.IO.Path.GetFileName(source));
            // After Ctrl+Z of an Apply the controller has unsaved changes and CopyAsset refuses it (audit T1: the next Apply
            // and Apply with VRC build failed once). Save it first, so the backup is the state the user sees.
            AssetDatabase.SaveAssetIfDirty(controller);
            // Inside an asset batch the copy is only imported at the end, so the file on disk decides, not the return value.
            if (!AssetDatabase.CopyAsset(source, target) && (string.IsNullOrEmpty(target) || !System.IO.File.Exists(System.IO.Path.GetFullPath(target))))
            {
                // The folder was made by this call only to hold the copy (audit T8: empty "..._before_takeover" folders in Trash).
                if (!folderExisted && System.IO.Directory.Exists(System.IO.Path.GetFullPath(folder)) && System.IO.Directory.GetFileSystemEntries(System.IO.Path.GetFullPath(folder)).Length == 0)
                    AssetDatabase.DeleteAsset(folder);
                throw new InvalidOperationException("Could not save a backup of the FX controller. Nothing was changed.");
            }
            return target;
        }

        // Own layer -> child of the 'TT DBT' layer.
        private static void MigrateOneToDbt(ToggleConfiguration toggle, AnimatorController controller)
        {
            string parameterName = toggle.parameterName;
            if (ReservedParameterBlocker(parameterName).Length > 0)
                throw new InvalidOperationException("The parameter '" + parameterName + "' belongs to VRChat or to the DBT and is never changed.");

            // 1. The child in the DBT layer first (it checks the layer structure).
            EnsureDbtChild(controller, toggle, parameterName);

            // 2. Animator parameter Bool or Int -> Float (name and default stay).
            AnimatorControllerParameter[] parameters = controller.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].name != parameterName || parameters[i].type == AnimatorControllerParameterType.Float)
                    continue;
                float value = parameters[i].type == AnimatorControllerParameterType.Bool ? (parameters[i].defaultBool ? 1f : 0f)
                    : parameters[i].type == AnimatorControllerParameterType.Int ? parameters[i].defaultInt
                    : parameters[i].defaultFloat;
                parameters[i].type = AnimatorControllerParameterType.Float;
                parameters[i].defaultFloat = value;
                controller.parameters = parameters;
                break;
            }

            // 3. The own layer and its blend trees.
            int index = IsProtectedLayerName(toggle.layerName) ? -1 : FindLayerIndex(controller, toggle.layerName);
            if (index >= 0)
            {
                RemoveLayerWithTrees(controller, index);
            }

            // 4. The configuration. layerName stays EMPTY for a DBT toggle.
            toggle.inDbt = true;
            toggle.layerName = "";
            foreach (AnimationClip clip in ClipsOf(toggle))
                EditorUtility.SetDirty(clip);
        }

        // Child of the 'TT DBT' layer -> own layer.
        private static void MigrateOneBack(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller)
        {
            ToggleParameterKind kind = GetKind(project, toggle);
            string parameterName = toggle.parameterName;
            if (ReservedParameterBlocker(parameterName).Length > 0)
                throw new InvalidOperationException("The parameter '" + parameterName + "' belongs to VRChat or to the DBT and is never changed.");

            // 0. Clips the own layer needs but the card does not have yet, before anything in the controller changes.
            EnsureMissingDbtClips(project, toggle);

            // 1. Remove the child. The DBT layer and TT_Weight go with the last child.
            RemoveDbtChild(controller, parameterName);

            // 2. Animator parameter Float -> Bool for an on/off toggle, Float -> Int for a Choice card (name and default stay).
            FloatParameterBackToKind(controller, parameterName, kind);

            // 3. The own layer, made like Apply makes it.
            bool writeDefaults = DetectWriteDefaults(controller, out _, out _);
            var context = new Context { controller = controller };
            string layerName = ResolveLayerName(toggle, context);
            toggle.layerName = EnsureLayer(controller, layerName, toggle, parameterName, writeDefaults, kind);
            toggle.inDbt = false;
        }

        // Makes the clips a DBT card is missing (a Choice option added after the last Apply, a deleted clip file), with the
        // names and content Apply gives them. Clips the card has are not touched: the next Apply rewrites them all.
        private static void EnsureMissingDbtClips(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            if (HasDbtClips(toggle))
                return;
            string folder = ToggleAssetManager.EnsureFolder(ClipFolderFor(project, toggle));
            if (IsChoiceCard(toggle))
            {
                string clipBase = CardClipBaseName(project, toggle, folder);
                foreach (ChoiceOption option in CardOptions(toggle))
                    if (option.clip == null)
                        option.clip = EnsureCardClip(null, folder, FreeClipName(folder, clipBase + "_V" + option.value, toggle, option), toggle, option.value);
                return;
            }
            string baseName = ClipBaseName(project, toggle, folder);
            if (toggle.onClip == null)
                toggle.onClip = EnsureClip(null, folder, baseName + "_On", toggle, true);
            if (toggle.offClip == null)
                toggle.offClip = EnsureClip(null, folder, baseName + "_Off", toggle, false);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Exclusive partners that change the same property (the creator's one-layer groups split into cards: Snezha
    // Face/eyes_type, Style/theme, Body/skin_type). Each card's Off clip writes the base values, so a later layer's Off
    // would always beat an earlier layer's On (.type_cat did nothing, 2026-11-11). While a partner is on, the card goes
    // to "Off (other on)": its Off clip without the shared properties, so the partner's On wins in any layer order.
    // With every partner off, "Off" still writes the base values. Also with Write Defaults OFF: a property the state does
    // not animate is left to the other layers (a creator avatar Ear Accessory A never showed, 2026-11-11).
    internal static partial class GameObjectToggleBuilder
    {
        private const string OffOtherOnStateName = "Off (other on)";

        // The Exclusive partners of a Bool card that are on the avatar with a Bool parameter in this controller.
        // applying: the card being applied right now counts as on the avatar (it is marked applied only at the end of
        // its Apply; without this, the last card of a group in Apply all took the state away from the others).
        private static List<ToggleConfiguration> ExclusivePartners(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller,
                                                                   ToggleConfiguration applying = null)
        {
            var partners = new List<ToggleConfiguration>();
            if (project == null || project.rules == null || toggle == null || string.IsNullOrEmpty(toggle.Id))
                return partners;
            foreach (ToggleRule rule in project.rules)
            {
                if (rule == null || rule.type != ToggleRuleType.Exclusive || rule.toggleIds == null || !rule.toggleIds.Contains(toggle.Id))
                    continue;
                foreach (string id in rule.toggleIds)
                {
                    ToggleConfiguration other = project.toggles.FirstOrDefault(t => t != null && t.Id == id);
                    if (other == null || other == toggle || (!other.applied && other != applying) || other.kind != ToggleKind.Toggle || other.onClip == null ||
                        string.IsNullOrEmpty(other.parameterName) || IsSwitchless(other) || partners.Contains(other))
                        continue;
                    if (controller.parameters.Any(p => p.name == other.parameterName && p.type == AnimatorControllerParameterType.Bool))
                        partners.Add(other);
                }
            }
            return partners;
        }

        private static string BindingKey(EditorCurveBinding binding)
        {
            return binding.path + "|" + (binding.type != null ? binding.type.FullName : "") + "|" + binding.propertyName;
        }

        private static HashSet<string> ClipBindingKeys(AnimationClip clip)
        {
            var keys = new HashSet<string>();
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip)) keys.Add(BindingKey(b));
            foreach (EditorCurveBinding b in AnimationUtility.GetObjectReferenceCurveBindings(clip)) keys.Add(BindingKey(b));
            return keys;
        }

        // Adds, updates or removes the "Off (other on)" state of a Bool card layer, and of its partners' layers
        // (a partner applied before this card did not know this card's parameter yet).
        internal static void EnsureOffOtherOnState(ToggleTweakProjectData project, AnimatorController controller, ToggleConfiguration toggle,
                                                  string parameterName, bool writeDefaults)
        {
            EnsureOffOtherOnStateOf(project, controller, toggle, parameterName, writeDefaults, toggle);
            foreach (ToggleConfiguration partner in ExclusivePartners(project, toggle, controller, toggle))
                if (partner.applied && !partner.inDbt && !string.IsNullOrEmpty(partner.layerName))
                    EnsureOffOtherOnStateOf(project, controller, partner, partner.parameterName, writeDefaults, toggle);
        }

        private static void EnsureOffOtherOnStateOf(ToggleTweakProjectData project, AnimatorController controller, ToggleConfiguration toggle,
                                                    string parameterName, bool writeDefaults, ToggleConfiguration applying = null)
        {
            if (string.IsNullOrEmpty(toggle.layerName))
                return;
            int index = FindLayerIndex(controller, toggle.layerName);
            if (index < 0)
                return;
            AnimatorStateMachine machine = controller.layers[index].stateMachine;
            AnimatorState off = FindState(machine, OffStateName);
            AnimatorState on = FindState(machine, OnStateName);
            if (off == null || on == null)
                return;

            // Always rebuilt: the old state (and the transitions to it) go first.
            AnimatorState old = FindState(machine, OffOtherOnStateName);
            if (old != null)
            {
                foreach (AnimatorStateTransition t in off.transitions.Where(t => t.destinationState == old).ToArray())
                {
                    RecordNow(off);
                    off.RemoveTransition(t);
                }
                RecordNow(machine);
                machine.RemoveState(old);
            }

            AnimationClip offClip = toggle.offClip;
            List<ToggleConfiguration> partners = offClip != null
                ? ExclusivePartners(project, toggle, controller, applying) : new List<ToggleConfiguration>();
            var shared = new HashSet<string>();
            if (partners.Count > 0)
            {
                HashSet<string> mine = ClipBindingKeys(offClip);
                foreach (ToggleConfiguration partner in partners)
                    foreach (string key in ClipBindingKeys(partner.onClip))
                        if (mine.Contains(key))
                            shared.Add(key);
            }

            AnimationClip otherClip = OffOtherOnClip(offClip, shared);
            if (shared.Count == 0)
            {
                EditorUtility.SetDirty(machine);
                return;
            }

            AnimatorState other = AddStateForUndo(machine, OffOtherOnStateName, new Vector3(550f, 0f, 0f));
            other.writeDefaultValues = writeDefaults;
            SetMotion(other, otherClip);
            // Any partner on: Off -> Off (other on). All partners off: back to Off. This card on: On.
            foreach (ToggleConfiguration partner in partners)
                AddBoolTransition(off, other, partner.parameterName, true);
            AnimatorStateTransition back = AddTransitionForUndo(other, off);
            back.hasExitTime = false;
            back.hasFixedDuration = true;
            back.duration = 0f;
            back.exitTime = 0f;
            back.interruptionSource = TransitionInterruptionSource.None;
            foreach (ToggleConfiguration partner in partners)
                back.AddCondition(AnimatorConditionMode.IfNot, 0f, partner.parameterName);
            AddBoolTransition(other, on, parameterName, true);
            EditorUtility.SetDirty(machine);
        }

        // The Off clip without the shared properties, kept inside the Off clip's file (removed with it).
        // No shared properties: an old copy is deleted and null is returned.
        private static AnimationClip OffOtherOnClip(AnimationClip offClip, HashSet<string> shared)
        {
            if (offClip == null)
                return null;
            string path = AssetDatabase.GetAssetPath(offClip);
            AnimationClip clip = string.IsNullOrEmpty(path) ? null
                : AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c != offClip && c.name == OffOtherOnStateName);
            if (shared.Count == 0)
            {
                if (clip != null)
                    Undo.DestroyObjectImmediate(clip);
                return null;
            }
            if (clip == null)
            {
                clip = new AnimationClip { name = OffOtherOnStateName };
                if (!string.IsNullOrEmpty(path))
                    AssetDatabase.AddObjectToAsset(clip, offClip);
                Undo.RegisterCreatedObjectUndo(clip, UndoName);
            }
            RecordNow(clip);
            clip.ClearCurves();
            foreach (EditorCurveBinding b in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                AnimationUtility.SetObjectReferenceCurve(clip, b, null);
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(offClip))
                if (!shared.Contains(BindingKey(b)))
                    AnimationUtility.SetEditorCurve(clip, b, AnimationUtility.GetEditorCurve(offClip, b));
            foreach (EditorCurveBinding b in AnimationUtility.GetObjectReferenceCurveBindings(offClip))
                if (!shared.Contains(BindingKey(b)))
                    AnimationUtility.SetObjectReferenceCurve(clip, b, AnimationUtility.GetObjectReferenceCurve(offClip, b));
            EditorUtility.SetDirty(clip);
            return clip;
        }
    }
}

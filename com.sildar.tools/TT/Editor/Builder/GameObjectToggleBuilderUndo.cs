using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Undo helpers for building FX layers.
    // Redo (Ctrl+Y) replays the recorded steps in order. A change that points to an object made in the same
    // action (a blend tree, a new state) must be recorded AFTER that object exists, or Redo loses the link.
    // So every change is recorded right before it happens: first the open records are closed (Flush), then the
    // object is recorded again. A record without a change adds nothing to the Undo list.
    internal static partial class GameObjectToggleBuilder
    {
        internal const string UndoName = "Toggle Tweak";

        private static void RecordNow(Object target)
        {
            if (target == null)
                return;
            Undo.FlushUndoRecordObjects();
            Undo.RecordObject(target, UndoName);
        }

        private static AnimatorState AddStateForUndo(AnimatorStateMachine machine, string name, Vector3 position)
        {
            AnimatorState state = machine.AddState(name, position);
            RecordNow(state);
            return state;
        }

        private static void SetMotion(AnimatorState state, Motion motion)
        {
            RecordNow(state);
            state.motion = motion;
        }

        private static void SetDefaultState(AnimatorStateMachine machine, AnimatorState state)
        {
            RecordNow(machine);
            machine.defaultState = state;
        }

        private static AnimatorStateTransition AddTransitionForUndo(AnimatorState from, AnimatorState to)
        {
            AnimatorStateTransition transition = from.AddTransition(to);
            RecordNow(transition);
            return transition;
        }

        // Call at the end of an action, inside its Undo group. A full Undo record only keeps the changes that were made
        // before the next record started, so Redo (Ctrl+Y) would miss later changes. One more full record of every
        // changed file (for the FX controller: every object inside it) gives Redo the final state. Undo is not affected.
        internal static void RecordFinalState(params Object[] targets)
        {
            var all = new List<Object>();
            var seen = new HashSet<Object>();
            foreach (Object target in targets)
            {
                if (target == null || !seen.Add(target))
                    continue;
                all.Add(target);
                if (!(target is AnimatorController))
                    continue;
                string path = AssetDatabase.GetAssetPath(target);
                if (string.IsNullOrEmpty(path))
                    continue;
                foreach (Object part in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (part != null && seen.Add(part))
                        all.Add(part);
            }
            if (all.Count == 0)
                return;
            Undo.FlushUndoRecordObjects();
            Undo.RegisterCompleteObjectUndo(all.ToArray(), UndoName);
        }

        // Removes a layer. Unity does not update the numbers of synced layers after it, so this does:
        // a layer synced to a later layer keeps pointing to that same layer. A layer synced to the removed layer
        // is no longer synced (with a warning in the Console).
        internal static void RemoveLayerKeepSync(AnimatorController controller, int index)
        {
            AnimatorControllerLayer[] layers = controller.layers;
            if (index < 0 || index >= layers.Length)
                return;

            // VRChat Animator Layer Controls of this controller that point at a later FX layer follow it one place up, like the
            // FX Layers tab's remove does (FxLayerRemove). One that points at the removed layer is left, with a warning.
            for (int i = 0; i < layers.Length; i++)
            {
                if (i == index)
                    continue; // its own behaviours go with it
                foreach (VRC.SDKBase.VRC_AnimatorLayerControl c in FxLayerRemove.FxLayerControls(layers[i].stateMachine, 0).ToList())
                {
                    if (c.layer > index)
                    {
                        Undo.RecordObject(c, UndoName);
                        c.layer--;
                        EditorUtility.SetDirty(c);
                    }
                    else if (c.layer == index)
                    {
                        Debug.LogWarning("Toggle Tweak: a layer control in the FX layer '" + layers[i].name + "' changes the weight of the removed layer '" +
                                         layers[index].name + "'. Check it in the Animator window.");
                    }
                }
            }

            // The same for layer controls in the avatar's other controllers (Action, Gesture...): TT_ copies follow, a creator's
            // original is never changed and gets a warning that says what to fix.
            foreach (string note in FxLayerRemove.ShiftOtherControllerControls(controller, index, UndoName))
                Debug.LogWarning("Toggle Tweak: " + note);

            // Unity drops synced layers when it removes a layer, so first remember where each one points,
            // then unsync them all, remove the layer, and sync them again with the new numbers.
            var newTarget = new int[layers.Length];
            bool anySynced = false;
            for (int i = 0; i < layers.Length; i++)
            {
                int synced = layers[i].syncedLayerIndex;
                newTarget[i] = -1;
                if (synced < 0)
                    continue;
                anySynced = true;
                if (synced == index)
                {
                    if (i != index)
                        Debug.LogWarning("Toggle Tweak: the layer '" + layers[i].name + "' was synced to a removed layer. It is no longer synced.");
                }
                else
                {
                    newTarget[i] = synced > index ? synced - 1 : synced;
                }
                layers[i].syncedLayerIndex = -1;
            }

            if (!anySynced)
            {
                controller.RemoveLayer(index);
                return;
            }

            RecordNow(controller);
            controller.layers = layers;
            controller.RemoveLayer(index);

            AnimatorControllerLayer[] after = controller.layers;
            bool changed = false;
            for (int old = 0; old < newTarget.Length; old++)
            {
                if (old == index || newTarget[old] < 0)
                    continue;
                int now = old > index ? old - 1 : old;
                if (now >= after.Length || newTarget[old] >= after.Length)
                    continue;
                after[now].syncedLayerIndex = newTarget[old];
                changed = true;
            }
            if (!changed)
                return;
            RecordNow(controller);
            controller.layers = after;
        }

        // Moves a layer to the place `to` (its place after the move) and keeps everything that points at layers by number right:
        // synced layers (MoveLayer), VRChat Animator Layer Controls of this controller, and those of the avatar's other controllers
        // (TT_ copies follow, a creator original gets a warning). Used by the Blink setup (RemoveLayerKeepSync is the model).
        internal static void MoveLayerKeepControls(AnimatorController controller, int from, int to)
        {
            AnimatorControllerLayer[] layers = controller.layers;
            if (from == to || from < 0 || to < 0 || from >= layers.Length || to >= layers.Length)
                return;

            var order = Enumerable.Range(0, layers.Length).ToList();
            order.RemoveAt(from);
            order.Insert(to, from);
            var newIndexOf = new int[layers.Length];
            for (int i = 0; i < order.Count; i++)
                newIndexOf[order[i]] = i;

            foreach (AnimatorControllerLayer layer in layers)
                foreach (VRC.SDKBase.VRC_AnimatorLayerControl c in FxLayerRemove.FxLayerControls(layer.stateMachine, 0).ToList())
                {
                    if (c.layer < 0 || c.layer >= newIndexOf.Length || newIndexOf[c.layer] == c.layer)
                        continue;
                    Undo.RecordObject(c, UndoName);
                    c.layer = newIndexOf[c.layer];
                    EditorUtility.SetDirty(c);
                }
            foreach (string note in FxLayerRemove.RemapOtherControllerControls(controller, newIndexOf, UndoName))
                Debug.LogWarning("Toggle Tweak: " + note);

            RecordNow(controller);
            MoveLayer(controller, from, to);
            EditorUtility.SetDirty(controller);
        }

        private static AnimatorStateTransition AddAnyStateTransitionForUndo(AnimatorStateMachine machine, AnimatorState to)
        {
            AnimatorStateTransition transition = machine.AddAnyStateTransition(to);
            RecordNow(transition);
            return transition;
        }
    }
}

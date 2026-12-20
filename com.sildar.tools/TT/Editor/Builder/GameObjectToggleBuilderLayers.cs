using System;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // FX layer helpers of Apply: find a layer or state, add a layer at full weight (AddLayerFullWeight) and count
    // Write Defaults on/off states (DetectWriteDefaults).
    internal static partial class GameObjectToggleBuilder
    {
        private static int FindLayerIndex(AnimatorController controller, string layerName)
        {
            AnimatorControllerLayer[] layers = controller.layers;
            for (int i = 0; i < layers.Length; i++)
                if (layers[i].name == layerName)
                    return i;
            return -1;
        }

        // Adds a layer at the end with weight 1 (AddLayer gives 0) and returns its index.
        private static int AddLayerFullWeight(AnimatorController controller, string layerName)
        {
            controller.AddLayer(layerName);
            int index = controller.layers.Length - 1;
            AnimatorControllerLayer[] layers = controller.layers;
            layers[index].defaultWeight = 1f;
            controller.layers = layers;
            return index;
        }

        private static AnimatorState FindState(AnimatorStateMachine machine, string stateName)
        {
            foreach (ChildAnimatorState child in machine.states)
                if (child.state != null && child.state.name == stateName)
                    return child.state;
            return null;
        }

        internal static bool DetectWriteDefaults(AnimatorController controller, out int onCount, out int offCount)
        {
            onCount = 0;
            offCount = 0;
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                // The Combined DBT layer always uses ON by design, so it does not decide the setting for new layers.
                // A synced layer uses the states of the layer it copies, so it is not counted twice.
                if (layer.stateMachine == null || layer.name == DbtLayerName || layer.syncedLayerIndex >= 0)
                    continue;

                CountWriteDefaults(layer.stateMachine, ref onCount, ref offCount, 0);
            }

            return onCount > offCount;
        }

        // Counts the states with a motion in this state machine and in its sub-state machines.
        private static void CountWriteDefaults(AnimatorStateMachine machine, ref int onCount, ref int offCount, int depth)
        {
            if (machine == null || depth > 16)
                return;
            foreach (ChildAnimatorState child in machine.states)
            {
                if (child.state == null || child.state.motion == null)
                    continue;
                if (child.state.writeDefaultValues) onCount++;
                else offCount++;
            }
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                CountWriteDefaults(sub.stateMachine, ref onCount, ref offCount, depth + 1);
        }
    }
}

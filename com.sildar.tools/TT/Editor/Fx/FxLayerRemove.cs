using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDKBase;

namespace Sildar.ToggleTweak.Editor
{
    // Remove one layer from the TT_ FX copy (the FX Layers tab's red trash button on a creator or old option layer). Refuses a
    // controller that is not a TT_ copy, a layer that changed place (name check), a layer another layer syncs to, and a layer an
    // Animator Layer Control of this controller points at. A copy of the controller goes to the Trash folder first, then one Undo
    // group removes the layer and moves the layer controls of later layers one number down. The parameters stay (the Parameters
    // tab's "Remove unused" can take them).
    internal sealed class FxLayerRemoveResult
    {
        public bool ok;
        public string backup = "";
        public string error = "";
        // Layer controls in other controllers that were not changed (creator originals): what to check by hand.
        public readonly List<string> notes = new List<string>();
    }

    internal static class FxLayerRemove
    {
        // Null when the layer can be removed, else why not.
        public static string Refusal(AnimatorController controller, int index, string layerName)
        {
            if (controller == null)
                return "No FX controller.";
            if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(controller)) || !AvatarCopies.IsTtCopy(controller))
                return "Only a TT_ copy is changed. Make the TT_ copies first (Settings).";
            AnimatorControllerLayer[] layers = controller.layers;
            if (index < 0 || index >= layers.Length || layers[index].name != layerName)
                return "The layer '" + layerName + "' changed. Reopen the tab.";
            AnimatorControllerLayer synced = layers.FirstOrDefault(l => l.syncedLayerIndex == index);
            if (synced != null)
                return "The layer '" + synced.name + "' is synced to '" + layerName + "'. Remove that layer first.";
            foreach (AnimatorControllerLayer l in layers)
                if (FxLayerControls(l.stateMachine, 0).Any(c => c.layer == index))
                    return "A layer control in '" + l.name + "' changes the weight of '" + layerName + "'. Remove or change it first.";
            OtherFxControl outside = OtherControllerFxControls(controller).FirstOrDefault(o => o.control.layer == index);
            if (outside != null)
                return "A layer control in '" + outside.controller.name + "' (layer '" + outside.layerName + "') changes the weight of '" + layerName +
                       "'. Remove or change it first.";
            return null;
        }

        // VRChat Animator Layer Control behaviours of a state machine (sub machines, states) that point at an FX layer by number.
        internal static IEnumerable<VRC_AnimatorLayerControl> FxLayerControls(AnimatorStateMachine machine, int guard)
        {
            if (machine == null || guard > 8)
                yield break;
            foreach (StateMachineBehaviour b in machine.behaviours)
                if (b is VRC_AnimatorLayerControl c && c.playable == VRC_AnimatorLayerControl.BlendableLayer.FX)
                    yield return c;
            foreach (ChildAnimatorState child in machine.states)
                if (child.state != null)
                    foreach (StateMachineBehaviour b in child.state.behaviours)
                        if (b is VRC_AnimatorLayerControl c && c.playable == VRC_AnimatorLayerControl.BlendableLayer.FX)
                            yield return c;
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                foreach (VRC_AnimatorLayerControl c in FxLayerControls(sub.stateMachine, guard + 1))
                    yield return c;
        }

        // A VRChat Animator Layer Control that points at an FX layer, in another playable controller (Action, Gesture, Base...)
        // of an avatar whose FX is this controller.
        internal sealed class OtherFxControl
        {
            public AnimatorController controller;
            public string layerName = "";
            public VRC_AnimatorLayerControl control;
        }

        // The FX layer controls in the other playable controllers of every scene avatar that uses this FX controller.
        internal static List<OtherFxControl> OtherControllerFxControls(AnimatorController fx)
        {
            var list = new List<OtherFxControl>();
            if (fx == null)
                return list;
            var seen = new HashSet<AnimatorController> { fx };
            foreach (VRC.SDK3.Avatars.Components.VRCAvatarDescriptor d in AvatarDescriptorUtility.SceneAvatars())
            {
                if (d == null || AvatarDescriptorUtility.GetFxController(d, false) != fx)
                    continue;
                var layers = (d.baseAnimationLayers ?? new VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.CustomAnimLayer[0])
                    .Concat(d.specialAnimationLayers ?? new VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.CustomAnimLayer[0]);
                foreach (VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.CustomAnimLayer playable in layers)
                {
                    // A slot set to default does not use its controller in VRChat.
                    var other = playable.isDefault ? null : playable.animatorController as AnimatorController;
                    if (other == null || !seen.Add(other))
                        continue;
                    foreach (AnimatorControllerLayer l in other.layers)
                        foreach (VRC_AnimatorLayerControl c in FxLayerControls(l.stateMachine, 0))
                            list.Add(new OtherFxControl { controller = other, layerName = l.name, control = c });
                }
            }
            return list;
        }

        // An FX layer is removed: the layer controls in the other controllers that point at a later FX layer follow it one place
        // up. Only a TT_ copy is changed (with Undo); a creator's original is never changed, so for it (and for a control that
        // pointed at the removed layer) a note says what to check. Call it before the layer is removed.
        internal static List<string> ShiftOtherControllerControls(AnimatorController fx, int index, string undoName)
        {
            var notes = new List<string>();
            foreach (OtherFxControl o in OtherControllerFxControls(fx))
            {
                int layer = o.control.layer;
                if (layer < index)
                    continue;
                // No layer numbers in the notes: a removal loop calls this once per layer and an original keeps its old number,
                // so a number would be wrong after the first removal.
                if (AvatarCopies.IsTtCopy(o.controller) && layer > index)
                {
                    Undo.RecordObject(o.control, undoName);
                    o.control.layer--;
                    EditorUtility.SetDirty(o.control);
                }
                else if (layer == index)
                {
                    notes.Add("A layer control in '" + o.controller.name + "' (layer '" + o.layerName + "') changes the weight of an FX layer that was removed. Check it.");
                }
                else
                {
                    notes.Add("A layer control in '" + o.controller.name + "' (layer '" + o.layerName + "') points at an FX layer by number, and an FX layer " +
                              "before it was removed. '" + o.controller.name + "' is not a TT_ copy, so it was not changed: check its FX layer number by hand.");
                }
            }
            return notes;
        }

        // The layers a TT_ copy dropped when it was made (Make): newIndexOf[old] = the layer's place in the copy, -1 for a dropped layer.
        // `originalFx` is the FX the avatar still uses (the descriptor points at it while the copy is made). The layer controls in the
        // avatar's other controllers follow the copy: a TT_ copy is changed (with Undo); a creator's original is never changed, so a
        // note says what to check; a control that drives a dropped layer is left and a note says so.
        internal static List<string> RemapForDroppedLayers(AnimatorController originalFx, int[] newIndexOf, string undoName)
        {
            var notes = new List<string>();
            foreach (OtherFxControl o in OtherControllerFxControls(originalFx))
            {
                int layer = o.control.layer;
                if (layer < 0 || layer >= newIndexOf.Length || newIndexOf[layer] == layer)
                    continue;
                if (newIndexOf[layer] < 0)
                {
                    notes.Add("A layer control in '" + o.controller.name + "' (layer '" + o.layerName + "') changes the weight of an FX layer that is not in the TT_ copy. Check it.");
                }
                else if (AvatarCopies.IsTtCopy(o.controller))
                {
                    Undo.RecordObject(o.control, undoName);
                    o.control.layer = newIndexOf[layer];
                    EditorUtility.SetDirty(o.control);
                }
                else
                {
                    notes.Add("A layer control in '" + o.controller.name + "' (layer '" + o.layerName + "') points at an FX layer by number, and the TT_ copy " +
                              "dropped layers before it. '" + o.controller.name + "' is not a TT_ copy, so it was not changed: check its FX layer number by hand.");
                }
            }
            return notes;
        }

        // An FX layer moved (newIndexOf[old] = its new place): the layer controls in the other controllers follow it. A TT_ copy is
        // changed (with Undo); a creator's original is never changed, so a note says what to check. Call it before the move.
        internal static List<string> RemapOtherControllerControls(AnimatorController fx, int[] newIndexOf, string undoName)
        {
            var notes = new List<string>();
            foreach (OtherFxControl o in OtherControllerFxControls(fx))
            {
                int layer = o.control.layer;
                if (layer < 0 || layer >= newIndexOf.Length || newIndexOf[layer] == layer)
                    continue;
                if (AvatarCopies.IsTtCopy(o.controller))
                {
                    Undo.RecordObject(o.control, undoName);
                    o.control.layer = newIndexOf[layer];
                    EditorUtility.SetDirty(o.control);
                }
                else
                {
                    notes.Add("A layer control in '" + o.controller.name + "' (layer '" + o.layerName + "') points at an FX layer by number, and FX layers " +
                              "were moved. '" + o.controller.name + "' is not a TT_ copy, so it was not changed: check its FX layer number by hand.");
                }
            }
            return notes;
        }

        // backupRoot: folder for the controller copy (null = the Trash folder of the project).
        public static FxLayerRemoveResult Remove(AnimatorController controller, ToggleTweakProjectData project, int index, string layerName,
            string backupRoot = null)
        {
            var result = new FxLayerRemoveResult();
            result.error = Refusal(controller, index, layerName);
            if (result.error != null)
                return result;
            result.error = "";
            string path = AssetDatabase.GetAssetPath(controller);
            AssetDatabase.SaveAssets();
            string root = backupRoot ?? ToggleAssetManager.TrashFolder(project);
            string folder = ToggleAssetManager.EnsureFolder(root + "/" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + "_before_remove_layer");
            string target = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + System.IO.Path.GetFileName(path));
            if (!AssetDatabase.CopyAsset(path, target))
            {
                result.error = "Could not save a copy of the FX controller in the Trash folder. Nothing was changed.";
                return result;
            }
            result.backup = target;
            int group = UndoGroup.Begin("Remove FX layer");
            try
            {
                // Layers synced to a later layer point one place lower once it moves up.
                AnimatorControllerLayer[] layers = controller.layers;
                bool shifted = false;
                foreach (AnimatorControllerLayer l in layers)
                    if (l.syncedLayerIndex > index)
                    {
                        l.syncedLayerIndex--;
                        shifted = true;
                    }
                // Layer controls that point at a later FX layer follow it one place up (none points at this one: Refusal).
                foreach (AnimatorControllerLayer l in layers)
                    foreach (VRC_AnimatorLayerControl c in FxLayerControls(l.stateMachine, 0).Where(x => x.layer > index).ToList())
                    {
                        Undo.RecordObject(c, "Remove FX layer");
                        c.layer--;
                        EditorUtility.SetDirty(c);
                    }
                // Layer controls in the avatar's other controllers (Action, Gesture...): TT_ copies follow, originals get a note.
                result.notes.AddRange(ShiftOtherControllerControls(controller, index, "Remove FX layer"));
                Undo.RecordObject(controller, "Remove FX layer");
                if (shifted)
                    controller.layers = layers;
                controller.RemoveLayer(index);
                EditorUtility.SetDirty(controller);
                Undo.SetCurrentGroupName("Remove FX layer");
                Undo.CollapseUndoOperations(group);
                AssetDatabase.SaveAssets();
                FxLayerCache.Invalidate();
                result.ok = true;
            }
            catch (Exception e)
            {
                result.error = UndoGroup.Failed("Remove FX layer", e);
            }
            return result;
        }
    }
}

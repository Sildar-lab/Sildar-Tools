using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ComponentTweak.Editor
{
    // Copy tab, "Other components": the VRC Avatar Descriptor replaces a lot on the target, so the
    // window asks first. Warning() returns the question text (null = nothing to ask); Describe() names what a descriptor holds.
    internal static class CopyDescriptor
    {
        // What the target's descriptor holds that a copy replaces: always the view position, plus whatever is set.
        internal static string Describe(Component existing)
        {
            var d = existing as VRCAvatarDescriptor;
            if (d == null)
                return "its settings";
            var parts = new List<string> { "view position" };
            if (HasController(d.baseAnimationLayers) || HasController(d.specialAnimationLayers))
                parts.Add("playable layers");
            if (d.expressionsMenu != null)
                parts.Add("expressions menu");
            if (d.expressionParameters != null)
                parts.Add("expression parameters");
            return string.Join(", ", parts.ToArray());
        }

        private static bool HasController(VRCAvatarDescriptor.CustomAnimLayer[] layers)
        {
            if (layers == null)
                return false;
            foreach (VRCAvatarDescriptor.CustomAnimLayer l in layers)
                if (l.animatorController != null)
                    return true;
            return false;
        }

        // An empty VRC Avatar Descriptor on a clean avatar (one Undo step). Returns the descriptor; when the object already has one,
        // nothing is added and that one is returned. The view position, visemes and layers are the SDK's defaults, to be set later.
        internal static VRCAvatarDescriptor AddEmpty(GameObject avatar)
        {
            if (avatar == null)
                return null;
            var existing = avatar.GetComponent<VRCAvatarDescriptor>();
            if (existing != null)
                return existing;
            var added = Undo.AddComponent<VRCAvatarDescriptor>(avatar);
            if (added != null)
                EditorUtility.SetDirty(added);
            return added;
        }

        // The confirm text when the copy would overwrite a descriptor on the target; null when there is none (it is just added).
        internal static string Warning(CopyPlan plan)
        {
            if (plan == null || plan.error != null)
                return null;
            foreach (CopyEntry e in plan.entries)
                if (e.type.needsConfirm && e.CanApply && e.existing != null)
                    return "'" + plan.target.name + "' already has a VRC Avatar Descriptor. Copying replaces its " + Describe(e.existing) +
                           " with the ones from '" + plan.source.name + "'. Ctrl+Z puts them back.";
            return null;
        }
    }
}

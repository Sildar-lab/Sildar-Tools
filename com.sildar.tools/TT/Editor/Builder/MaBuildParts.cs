using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using static Sildar.ToggleTweak.Editor.ExternalProps;

namespace Sildar.ToggleTweak.Editor
{
    // One Modular Avatar Merge Animator: a controller that MA merges into the avatar's FX / Gesture / ... layer at build.
    internal sealed class MaMergeAnimator
    {
        public Component component;
        public AnimatorController controller;   // null when the component has no controller (nothing is merged) or it is unreadable
        public string layerType = "";           // "FX", "Gesture", ... (the AnimLayerType name)
        public string pathMode = "";            // "Relative" or "Absolute"
        public bool matchAvatarWriteDefaults;
        public string addOn;                    // ExternalToggles.AddOnName, or null
        public bool unreadable;                 // a field was missing or of another type (another MA version): fail closed
    }

    // One Merge Animator with the layers its controller adds (read with FxLayerRows, no project, so every owner is "creator").
    internal sealed class MaMergePart
    {
        public MaMergeAnimator animator;
        public List<FxLayerRow> rows = new List<FxLayerRow>();
    }

    // What Modular Avatar adds to the avatar's animator layers when it is built (Merge Animator). Read only: the component is
    // read by type name through SerializedObject, so there is no dependency on MA (same as ExternalToggles).
    internal static class MaBuildParts
    {
        private const string MergeAnimatorType = MaPrefix + "ModularAvatarMergeAnimator";

        public static List<MaMergeAnimator> MergeAnimators(GameObject avatar)
        {
            var result = new List<MaMergeAnimator>();
            if (avatar == null)
                return result;
            foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb.GetType().FullName != MergeAnimatorType)
                    continue;
                var item = new MaMergeAnimator { component = mb };
                try
                {
                    Read(mb, item);
                    item.addOn = ExternalToggles.AddOnName(mb, avatar);
                }
                catch (Exception e)
                {
                    item.unreadable = true;
                    Debug.LogWarning("Toggle Tweak: could not read " + MergeAnimatorType + " on '" + mb.gameObject.name + "': " + e.Message);
                }
                result.Add(item);
            }
            return result;
        }

        private static void Read(MonoBehaviour mb, MaMergeAnimator item)
        {
            using (var so = new SerializedObject(mb))
            {
                SerializedProperty animator = so.FindProperty("animator");
                SerializedProperty layerType = so.FindProperty("layerType");
                if (animator == null || animator.propertyType != SerializedPropertyType.ObjectReference ||
                    layerType == null || layerType.propertyType != SerializedPropertyType.Enum)
                {
                    item.unreadable = true;
                    Debug.LogWarning("Toggle Tweak: " + MergeAnimatorType + " on '" + mb.gameObject.name + "' has fields this version does not know.");
                    return;
                }
                item.layerType = layerType.enumValueIndex >= 0 && layerType.enumValueIndex < layerType.enumNames.Length
                    ? layerType.enumNames[layerType.enumValueIndex] : "";
                SerializedProperty path = so.FindProperty("pathMode");
                item.pathMode = path != null && path.propertyType == SerializedPropertyType.Enum && path.enumValueIndex >= 0 &&
                                path.enumValueIndex < path.enumNames.Length ? path.enumNames[path.enumValueIndex] : "";
                item.matchAvatarWriteDefaults = Bool(so, "matchAvatarWriteDefaults");
                UnityEngine.Object value = animator.objectReferenceValue;
                if (value == null)
                    return;
                var overrideController = value as AnimatorOverrideController;
                if (overrideController != null)
                    value = overrideController.runtimeAnimatorController;
                item.controller = value as AnimatorController;
                if (item.controller == null)
                    item.unreadable = true;   // an object we can not list (a controller that is not an AnimatorController)
            }
        }

        // Every parameter name of the Merge Animator controllers (they exist at build, so they are not "unused").
        public static IEnumerable<string> ParameterNames(GameObject avatar)
        {
            var names = new HashSet<string>();
            foreach (MaMergeAnimator m in MergeAnimators(avatar))
                if (m.controller != null)
                    foreach (AnimatorControllerParameter p in m.controller.parameters)
                        if (!string.IsNullOrEmpty(p.name))
                            names.Add(p.name);
            return names;
        }

        // The Merge Animators that merge into one playable layer (layerType = "FX", "Gesture", ...) with their layers. Animators with
        // no controller are left out.
        public static List<MaMergePart> Parts(GameObject avatar, string layerType)
        {
            var parts = new List<MaMergePart>();
            foreach (MaMergeAnimator m in MergeAnimators(avatar))
                if (m.controller != null && m.layerType == layerType)
                    parts.Add(new MaMergePart { animator = m, rows = FxLayerRows.Build(m.controller, null) });
            return parts;
        }

        // True when a Merge Animator can not be read: what MA adds is then unknown, so nothing may be called unused.
        public static bool HasUnreadable(GameObject avatar)
        {
            return MergeAnimators(avatar).Any(m => m.unreadable);
        }
    }
}

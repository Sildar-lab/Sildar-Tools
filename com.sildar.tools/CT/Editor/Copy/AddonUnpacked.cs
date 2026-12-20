using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Copy tab, unpacked add-ons: a direct child of the avatar root that is NOT a prefab instance
    // but holds a VRCFury or Modular Avatar component (SPS, Penetration Contact System...) is copied as a whole subtree, next to
    // the add-on prefabs. It shares AddonPrefab / plan.addons / plan.addonRoots with AddonPrefabs, so the UI list, the skip list,
    // "same name is skipped" and the by-path exclusion (CopyState.SourcePrefab) work the same. Runs BEFORE AddonPrefabs.Plan,
    // so a prefab nested inside an unpacked add-on is not copied twice.
    internal static class AddonUnpacked
    {
        // The one detector (engine, window list and report all use it): the unpacked add-on roots of the source, in child order.
        internal static List<Transform> Find(Transform root)
        {
            var list = new List<Transform>();
            if (root == null)
                return list;
            for (int i = 0; i < root.childCount; i++)
                if (IsRoot(root.GetChild(i), root))
                    list.Add(root.GetChild(i));
            return list;
        }

        // True when t is a direct child of root, no prefab link of its own (an object added to a prefab-instance avatar counts,
        // a part that comes from the avatar's own prefab does not) and holds a VRCFury or Modular Avatar component.
        internal static bool IsRoot(Transform t, Transform root)
        {
            if (t == null || t.parent != root)
                return false;
            GameObject go = t.gameObject;
            if (PrefabUtility.IsAnyPrefabInstanceRoot(go) || PrefabUtility.GetCorrespondingObjectFromSource(go) != null)
                return false;
            foreach (Component c in go.GetComponents<Component>())
                if (c != null && IsMarker(c.GetType()))
                    return true;
            return false;
        }

        private static bool IsMarker(System.Type type)
        {
            string ns = type.Namespace ?? "";
            return ns.StartsWith("VF.", System.StringComparison.Ordinal)
                   || ns.StartsWith("nadena.dev.modular_avatar", System.StringComparison.Ordinal);
        }

        // Fills plan.addons / plan.addonRoots with the unpacked add-ons and decides for each one.
        internal static void Plan(CopyPlan plan)
        {
            Transform root = plan.source.transform;
            var names = new HashSet<string>();
            foreach (Transform t in Find(root))
            {
                var a = new AddonPrefab { source = t, name = t.name, path = t.name, unpacked = true, targetParent = plan.target.transform };
                plan.addonRoots.Add(t);
                plan.addons.Add(a);
                if (plan.options.addonSkip.Contains(a.path))
                    a.Skip("Not checked.");
                else if (!names.Add(t.name))
                    a.Skip("Two add-ons named '" + t.name + "' sit side by side on the source.");
                else if (plan.target.transform.Find(t.name) != null)
                    a.Skip("'" + t.name + "' is already on the target.");
            }
        }

        // Makes the copy under the target root (same local place, same active state). Runs inside the caller's Undo group.
        // Links inside the add-on already point at the copy (Instantiate); links out to the source go through CopyReferences.Fix.
        internal static Transform Make(CopyPlan plan, AddonPrefab a)
        {
            // Made directly under the target root, so it lands in the target's scene (not the active one).
            GameObject copy = Object.Instantiate(a.source.gameObject, a.targetParent, false);
            Undo.RegisterCreatedObjectUndo(copy, ComponentCopier.UndoName);
            copy.name = a.name;
            copy.transform.localPosition = a.source.localPosition;
            copy.transform.localRotation = a.source.localRotation;
            copy.transform.localScale = a.source.localScale;
            copy.SetActive(a.source.gameObject.activeSelf);
            return copy.transform;
        }
    }
}

using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Copy tab, add-on prefabs: a prefab instance on the source avatar (GogoLoco, SPS, a prop...)
    // is made again on the target from the same prefab asset. The rules (parent by path, fallback under the avatar root,
    // same name is skipped, one Undo step) are written for CT. Plan() only looks; Apply() runs inside ComponentCopier.Apply's Undo group.
    internal sealed class AddonPrefab
    {
        public Transform source;
        public string name;
        public string path;             // object path on the source
        public string assetPath;
        public bool skipped;
        public string reason;           // why it is skipped
        public Transform targetParent;  // where the copy goes (the target root when atRoot)
        public bool atRoot;             // the parent object is missing on the target: the copy goes under the avatar root
        public string rootNote;         // the missing parent path, for the report
        public bool unpacked;           // an unpacked add-on (AddonUnpacked): no prefab, copied as a whole subtree

        public void Skip(string why)
        {
            skipped = true;
            reason = why;
        }
    }

    internal static class AddonPrefabs
    {
        // True when t is the root of an add-on prefab on the avatar 'root' (audit CP-1): its own outermost prefab instance (a
        // prefab that is part of the avatar's own prefab is not), not a model (FBX) prefab, and not holding the avatar's own Hips
        // (the avatar's model as a child instance is not an add-on: its PhysBones are the avatar's).
        internal static bool IsAddonRoot(Transform t, Transform root)
        {
            if (t == null || t == root || !PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
                return false;
            if (PrefabUtility.GetPrefabAssetType(t.gameObject) == PrefabAssetType.Model)
                return false;
            Animator animator = root != null ? root.GetComponent<Animator>() : null;
            Transform hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            return hips == null || !hips.IsChildOf(t);
        }

        // Finds the add-ons of the source and decides for each one. Fills plan.addons and plan.addonRoots.
        internal static void Plan(CopyPlan plan, SafetyChecks targetSafety)
        {
            Transform root = plan.source.transform;
            var paths = new HashSet<string>();   // same path = same name under the same parent (R2 CT7 / W10)
            foreach (Transform t in plan.source.GetComponentsInChildren<Transform>(true))
            {
                if (!IsAddonRoot(t, root))
                    continue;
                // Outermost only: parents come before children, so an add-on inside another add-on is already known.
                if (RootAbove(plan, t.parent) != null)
                    continue;

                var a = new AddonPrefab { source = t, name = t.name, path = PathOf(t, root) };
                a.assetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject);
                plan.addonRoots.Add(t);
                plan.addons.Add(a);
                if (!paths.Add(a.path) && !plan.options.addonSkip.Contains(a.path))
                    Skip(a, "Two add-ons named '" + a.name + "' sit side by side on the source.");   // same text as AddonUnpacked
                else
                    Decide(plan, a, targetSafety);
            }
        }

        // The add-on root that holds t (or is t), or null.
        internal static Transform RootAbove(CopyPlan plan, Transform t)
        {
            Transform stop = plan.source.transform;
            while (t != null && t != stop)
            {
                if (plan.addonRoots.Contains(t))
                    return t;
                t = t.parent;
            }
            return null;
        }

        private static void Decide(CopyPlan plan, AddonPrefab a, SafetyChecks targetSafety)
        {
            Transform root = plan.source.transform;
            Transform target = plan.target.transform;
            if (plan.options.addonSkip.Contains(a.path))
                { Skip(a, "Not checked."); return; }
            if (PrefabUtility.GetPrefabInstanceStatus(a.source.gameObject) == PrefabInstanceStatus.MissingAsset
                || string.IsNullOrEmpty(a.assetPath) || AssetDatabase.LoadAssetAtPath<GameObject>(a.assetPath) == null)
                { Skip(a, "The prefab asset is missing."); return; }

            if (a.source.parent == root)
                a.targetParent = target;
            else
            {
                string parentPath = PathOf(a.source.parent, root);
                a.targetParent = target.Find(parentPath);
                if (a.targetParent == null)
                {
                    a.targetParent = target;
                    a.atRoot = true;
                    a.rootNote = parentPath;
                }
            }
            if (targetSafety.AddonAbove(a.targetParent, target) != null)
                { Skip(a, "The place on the target is part of an add-on, never changed."); return; }
            if (a.targetParent.Find(a.name) != null)
                { Skip(a, "'" + a.name + "' is already on the target."); return; }
        }

        private static void Skip(AddonPrefab a, string reason)
        {
            a.skipped = true;
            a.reason = reason;
        }

        internal static string PathOf(Transform t, Transform root) => AvatarDescriptorUtility.PathOf(t, root);

        // ------------------------------------------------------------------- apply

        // Makes the copies. Returns (source root, new root) pairs for CopyReferences.Fix. Runs inside the caller's Undo group.
        internal static List<Transform[]> Apply(CopyPlan plan, CopyResult result)
        {
            var pairs = new List<Transform[]>();
            foreach (AddonPrefab a in plan.addons)
            {
                string where = "Add-on: " + a.path;
                if (a.skipped || a.source == null)
                {
                    result.skipped++;
                    result.lines.Add(where + ": skipped on " + plan.target.name + " (" + (a.reason ?? "the source object is gone") + ")");
                    continue;
                }
                if (a.unpacked)
                {
                    pairs.Add(new[] { a.source, AddonUnpacked.Make(plan, a) });
                    result.addons++;
                    result.lines.Add(where + ": copied to " + Dest(plan, a) + " (unpacked, whole subtree)");
                    continue;
                }
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(a.assetPath);
                var inst = asset != null ? PrefabUtility.InstantiatePrefab(asset) as GameObject : null;
                if (inst == null)
                {
                    result.skipped++;
                    result.lines.Add(where + ": skipped (Unity could not make the prefab)");
                    continue;
                }
                Undo.RegisterCreatedObjectUndo(inst, ComponentCopier.UndoName);

                if (plan.options.addonOverrides)
                {
                    PropertyModification[] mods = PrefabUtility.GetPropertyModifications(a.source.gameObject);
                    if (mods != null)
                        PrefabUtility.SetPropertyModifications(inst, mods);
                }
                inst.name = a.name;
                inst.SetActive(a.source.gameObject.activeSelf);
                inst.transform.SetParent(a.targetParent, false);
                if (!plan.options.addonOverrides)
                {
                    inst.transform.localPosition = a.source.localPosition;
                    inst.transform.localRotation = a.source.localRotation;
                    inst.transform.localScale = a.source.localScale;
                }
                if (a.atRoot)
                {
                    // The same place relative to the avatar root (the avatars may stand at different places in the scene).
                    Transform s = plan.source.transform, t = plan.target.transform;
                    inst.transform.SetPositionAndRotation(t.TransformPoint(s.InverseTransformPoint(a.source.position)),
                        t.rotation * Quaternion.Inverse(s.rotation) * a.source.rotation);
                }

                pairs.Add(new[] { a.source, inst.transform });
                result.addons++;
                result.lines.Add(where + ": copied to " + Dest(plan, a) + (a.atRoot ? " under the avatar root (no '" + a.rootNote + "' on the target)" : ""));
                NoteNotCopied(a, result, where);
            }
            return pairs;
        }

        // Where the copy lands, for the report: target avatar name / parent path / add-on name.
        internal static string Dest(CopyPlan plan, AddonPrefab a)
        {
            string parent = a.targetParent != null ? PathOf(a.targetParent, plan.target.transform) : "";
            return plan.target.name + "/" + (parent.Length > 0 ? parent + "/" : "") + a.name;
        }

        // What property overrides do not carry: added or removed objects and components on the add-on instance.
        private static void NoteNotCopied(AddonPrefab a, CopyResult result, string where)
        {
            GameObject go = a.source.gameObject;
            int objects = PrefabUtility.GetAddedGameObjects(go).Count + PrefabUtility.GetRemovedGameObjects(go).Count;
            int components = PrefabUtility.GetAddedComponents(go).Count + PrefabUtility.GetRemovedComponents(go).Count;
            if (objects + components > 0)
                result.lines.Add(where + ": not copied: " + objects + " added/removed objects and " + components +
                                 " added/removed components on this add-on (overrides only carry values)");
        }

        // After the paste: links inside and out of the new add-ons point at the target's objects (inside one add-on: at its own copy).
        internal static int FixReferences(CopyPlan plan, List<Transform[]> pairs, List<string> lines)
        {
            int fixedLinks = 0;
            foreach (Transform[] pair in pairs)
                foreach (Component c in pair[1].GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform)
                        continue;
                    var notes = new List<string>();
                    fixedLinks += CopyReferences.Fix(c, plan.source.transform, plan.target.transform, notes, pairs);
                    foreach (string n in notes)
                        lines.Add(c.GetType().Name + " on " + c.gameObject.name + ": " + n);
                }
            return fixedLinks;
        }
    }
}

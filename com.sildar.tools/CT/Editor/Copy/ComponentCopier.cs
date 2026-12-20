using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Copy tab engine: copies physics and constraint components from one avatar to
    // another. A component goes to the object with the same path from the avatar root. Plan() only looks; Apply() changes
    // the target as ONE Undo step. Path matching, "create missing objects", safety, Undo and report are written for CT.
    // Options (P2): Remove old, Adjust scale; links into the source avatar are re-pointed by CopyReferences after the paste.
    internal enum CopyState
    {
        Ready,          // the object exists on the target: the component is added, or overwrites the same one
        Create,         // the object is missing and "Copy GameObjects" is on: the objects are made first
        Blocked,        // something uses the target component (toggle, animation, add-on): never changed
        Missing,        // no object with this path on the target
        Ambiguous,      // two sibling objects have the same name, so the path is not clear
        SourceAddon,    // the source component belongs to a Modular Avatar / VRCFury add-on: not copied
        SourcePrefab    // the source component sits inside an add-on prefab (AddonPrefabs): it travels with the prefab, never by path
    }

    internal sealed class CopyOptions
    {
        public bool copyGameObjects;
        public bool removeOld;      // on matched objects, remove target components of the type that the source does not have
        public bool adjustScale;    // multiply sizes by (target avatar scale / source avatar scale)
        // Add-on prefabs: prefab instances of the source are made again on the target.
        public bool addonPrefabs;
        public bool addonOverrides = true;                                  // copy the property overrides of the instance
        public readonly HashSet<string> addonSkip = new HashSet<string>();  // source paths of add-ons the user unticked
        // Transforms (P3): local values of the objects that got something. All off by default.
        public bool copyPosition, copyRotation, copyScale;
        public readonly HashSet<string> transformSkip = new HashSet<string>();  // paths of objects the user unticked in the Transforms list
        // Blendshapes: weights of the shapes both meshes have. Off by default.
        public bool copyBlendShapes;
        public readonly HashSet<string> blendSkip = new HashSet<string>();      // CopyBlendShapes.KeyOf(path, shape) the user unticked
    }

    // A target component that "Remove old" would delete (or that is protected).
    internal sealed class CopyRemoval
    {
        public CopyType type;
        public Component component;
        public string path;
        public string blocker;      // null = may be removed
    }

    internal sealed class CopyEntry
    {
        public CopyType type;
        public Component source;
        public string path;                     // object path on the source (and on the target), "" = the avatar root
        public List<Transform> chain;           // source objects below the avatar root down to the component's object
        public CopyState state;
        public string reason;
        public Transform targetObject;          // null while state is Create
        public Transform deepestFound;          // the deepest target object that exists on this path
        public Component existing;              // the component it overwrites, or null when a new one is added

        public bool CanApply { get { return state == CopyState.Ready || state == CopyState.Create; } }
    }

    internal sealed class CopyPlan
    {
        public GameObject source;
        public GameObject target;
        public CopyOptions options = new CopyOptions();
        public readonly List<CopyEntry> entries = new List<CopyEntry>();
        public readonly List<CopyRemoval> removals = new List<CopyRemoval>();
        public ScanResult targetScan;
        public readonly List<AddonPrefab> addons = new List<AddonPrefab>();
        public readonly HashSet<Transform> addonRoots = new HashSet<Transform>();   // every add-on root of the source, copied or not
        public readonly List<CopyTransformEntry> transforms = new List<CopyTransformEntry>();   // objects whose transform may be copied
        public readonly List<CopyBlendEntry> blendShapes = new List<CopyBlendEntry>();         // blendshape weights that may be copied
        // Set when nothing can be copied at all (no avatar, same avatar, prefab asset, one inside the other).
        public string error;

    }

    internal sealed class CopyResult
    {
        public readonly List<string> lines = new List<string>();
        public int added, overwritten, skipped, removed, referencesFixed, addons, transforms, blendShapes;
        public string error;
    }

    internal static class ComponentCopier
    {
        internal const string UndoName = "Component Tweak: Copy components";

        // ------------------------------------------------------------------- plan (read only)

        // targetScan: a scan of the target (Toggle Tweak users, add-ons); null = scan here.
        internal static CopyPlan Plan(GameObject source, GameObject target, IEnumerable<CopyType> types, CopyOptions options, ScanResult targetScan = null)
        {
            var plan = new CopyPlan { source = source, target = target, options = options ?? new CopyOptions() };
            plan.error = CheckAvatars(source, target);
            if (plan.error != null)
                return plan;

            plan.targetScan = targetScan ?? AvatarScanner.Scan(target);
            SafetyChecks sourceSafety = SafetyChecks.For(source);
            SafetyChecks targetSafety = SafetyChecks.For(plan.targetScan);
            if (plan.options.addonPrefabs)
            {
                AddonUnpacked.Plan(plan);   // first: its roots keep prefabs inside an unpacked add-on from being copied twice
                AddonPrefabs.Plan(plan, targetSafety);
            }

            foreach (CopyType type in types)
            {
                // The n-th component of this type on one source object goes to the n-th one on the target object.
                var index = new Dictionary<Transform, int>();
                foreach (Component c in source.GetComponentsInChildren(type.type, true))
                {
                    if (c == null || (type.exactType && c.GetType() != type.type))
                        continue;
                    int n;
                    index.TryGetValue(c.transform, out n);
                    index[c.transform] = n + 1;
                    plan.entries.Add(MakeEntry(plan, type, c, n, sourceSafety, targetSafety));
                }
            }
            CopyTransforms.Plan(plan, sourceSafety, targetSafety);
            CopyBlendShapes.Plan(plan, sourceSafety, targetSafety);
            PlanRemovals(plan, types, targetSafety);
            return plan;
        }

        // Remove old: on every target object that a source component was matched to, the target components of that type
        // beyond the number the source has there. Objects whose match is unsure (add-on or ambiguous source) are left alone.
        private static void PlanRemovals(CopyPlan plan, IEnumerable<CopyType> types, SafetyChecks targetSafety)
        {
            foreach (CopyType type in types)
            {
                if (!plan.options.removeOld)
                    continue;
                var unsure = new HashSet<string>();
                var count = new Dictionary<Transform, int>();
                var pathOf = new Dictionary<Transform, string>();
                foreach (CopyEntry e in plan.entries)
                {
                    if (e.type != type)
                        continue;
                    if (e.state == CopyState.SourceAddon || e.state == CopyState.SourcePrefab || e.state == CopyState.Ambiguous)
                        unsure.Add(e.path);
                    if (e.targetObject == null)
                        continue;
                    int n;
                    count.TryGetValue(e.targetObject, out n);
                    count[e.targetObject] = n + 1;
                    pathOf[e.targetObject] = e.path;
                }
                foreach (KeyValuePair<Transform, int> kv in count)
                {
                    if (unsure.Contains(pathOf[kv.Key]))
                        continue;
                    Component[] there = CopyTypes.ComponentsOn(kv.Key, type);
                    for (int i = kv.Value; i < there.Length; i++)
                        plan.removals.Add(new CopyRemoval
                        {
                            type = type,
                            component = there[i],
                            path = pathOf[kv.Key],
                            blocker = targetSafety.CopyBlocker(there[i], kv.Key, plan.target.transform, plan.targetScan)
                        });
                }
            }
        }

        private static string CheckAvatars(GameObject source, GameObject target)
        {
            if (source == null)
                return "Choose the avatar to copy from.";
            if (target == null)
                return "There is no avatar to copy to.";
            if (source == target)
                return "The source and the target are the same avatar.";
            if (EditorUtility.IsPersistent(source) || EditorUtility.IsPersistent(target))
                return "Copy works on avatars in the scene, not on prefab assets. Drag the prefab into the scene first.";
            if (source.transform.IsChildOf(target.transform) || target.transform.IsChildOf(source.transform))
                return "One avatar is inside the other.";
            return null;
        }

        private static CopyEntry MakeEntry(CopyPlan plan, CopyType type, Component c, int index, SafetyChecks sourceSafety, SafetyChecks targetSafety)
        {
            var e = new CopyEntry { type = type, source = c, chain = ChainOf(c.transform, plan.source.transform) };
            e.path = PathOf(e.chain);

            Transform addonRoot = plan.options.addonPrefabs ? AddonPrefabs.RootAbove(plan, c.transform) : null;
            if (addonRoot != null)
            {
                e.state = CopyState.SourcePrefab;
                e.reason = "Part of the add-on '" + addonRoot.name + "', which is copied (or skipped) as a whole.";
                return e;
            }
            // Catalog types: the object that holds the add-on component counts as add-on. "Other" types: it does not (P2).
            bool inAddon = type.group == CopyTypes.GroupOther
                ? c.transform != plan.source.transform && CopyTypes.InsideAddon(c.transform, plan.source.transform, sourceSafety)
                : sourceSafety.AddonAbove(c.transform, plan.source.transform) != null;
            if (inAddon)
            {
                e.state = CopyState.SourceAddon;
                e.reason = "Part of an add-on on the source avatar.";
                return e;
            }
            foreach (Transform t in e.chain)
                if (SiblingsNamed(t) > 1)
                {
                    e.state = CopyState.Ambiguous;
                    e.reason = "Two objects named '" + t.name + "' sit side by side on the source.";
                    return e;
                }

            Resolve(plan, e);
            if (e.state == CopyState.Missing || e.state == CopyState.Ambiguous)
                return e;

            if (e.targetObject != null)
            {
                Component[] there = CopyTypes.ComponentsOn(e.targetObject, type);
                if (index < there.Length)
                    e.existing = there[index];
            }
            // Ready or Create here, so one of the two is set (Missing / Ambiguous returned above). Create: the new object goes under deepestFound.
            Transform place = e.targetObject != null ? e.targetObject : e.deepestFound;
            // "Other" types never go into a prefab instance (add-on) of the target either (P2 review); the add-on ticks do not lift this.
            string blocker = type.group == CopyTypes.GroupOther && place != plan.target.transform
                             && CopyTypes.InsideAddon(place, plan.target.transform, targetSafety)
                ? "Inside a prefab instance (add-on) on the target, never changed."
                : targetSafety.CopyBlocker(e.existing, place, plan.target.transform, plan.targetScan);
            if (blocker != null)
            {
                e.state = CopyState.Blocked;
                e.reason = blocker;
            }
            return e;
        }

        // Walks the source path down the target. Fills targetObject / deepestFound and the state (Ready when it is found).
        private static void Resolve(CopyPlan plan, CopyEntry e)
        {
            Transform cur = plan.target.transform;
            e.state = CopyState.Ready;
            for (int i = 0; i < e.chain.Count; i++)
            {
                Transform found = null;
                int count = 0;
                for (int k = 0; k < cur.childCount; k++)
                    if (cur.GetChild(k).name == e.chain[i].name)
                    {
                        found = cur.GetChild(k);
                        count++;
                    }
                if (count > 1)
                {
                    e.state = CopyState.Ambiguous;
                    e.reason = "Two objects named '" + e.chain[i].name + "' sit side by side on the target.";
                    e.deepestFound = cur;
                    return;
                }
                if (count == 0)
                {
                    e.deepestFound = cur;
                    if (plan.options.copyGameObjects)
                        e.state = CopyState.Create;
                    else
                    {
                        e.state = CopyState.Missing;
                        e.reason = "No object '" + e.path + "' on the target.";
                    }
                    return;
                }
                cur = found;
            }
            e.targetObject = cur;
            e.deepestFound = cur;
        }

        // The source objects below the avatar root down to t (the root itself = empty list).
        private static List<Transform> ChainOf(Transform t, Transform root)
        {
            var chain = new List<Transform>();
            while (t != null && t != root)
            {
                chain.Insert(0, t);
                t = t.parent;
            }
            return chain;
        }

        private static string PathOf(List<Transform> chain)
        {
            var names = new string[chain.Count];
            for (int i = 0; i < chain.Count; i++)
                names[i] = chain[i].name;
            return string.Join("/", names);
        }

        private static int SiblingsNamed(Transform t)
        {
            if (t.parent == null)
                return 1;
            int n = 0;
            for (int i = 0; i < t.parent.childCount; i++)
                if (t.parent.GetChild(i).name == t.name)
                    n++;
            return n;
        }

        // ------------------------------------------------------------------- apply

        // Changes the target as ONE Undo step ("Component Tweak: Copy components"). Any error reverts the whole step.
        internal static CopyResult Apply(CopyPlan plan)
        {
            var result = new CopyResult();
            if (plan == null || plan.error != null)
            {
                result.error = plan != null ? plan.error : "No plan.";
                return result;
            }

            float ratio = ScaleRatio(plan);
            // The root scale is copied too: both avatars are one size afterwards, so the copied sizes must not be scaled again.
            bool rootScale = CopyTransforms.CopiesRootScale(plan);
            if (rootScale)
                ratio = 1f;
            var pasted = new List<Component>();
            List<Transform[]> addonPairs = null;
            int group = Sildar.ToggleTweak.Editor.UndoGroup.Begin(UndoName);
            try
            {
                // Add-on prefabs first: they need no object of ours, and EnsureObjects below must not run before them.
                addonPairs = AddonPrefabs.Apply(plan, result);
                foreach (CopyEntry e in plan.entries)
                {
                    if (e.state == CopyState.SourcePrefab)
                        continue;   // travels with its add-on prefab; no line, the add-on has its own
                    string where = e.type.label + ": " + (e.path.Length > 0 ? e.path : plan.target.name);
                    if (!e.CanApply)
                    {
                        result.skipped++;
                        result.lines.Add(where + ": skipped (" + e.reason + ")");
                        continue;
                    }
                    if (e.source == null)
                    {
                        result.skipped++;
                        result.lines.Add(where + ": skipped (the source component is gone)");
                        continue;
                    }

                    Transform at = e.targetObject != null ? e.targetObject : EnsureObjects(plan.target.transform, e.chain);
                    Component dest = e.existing;
                    if (dest != null)
                        Undo.RecordObject(dest, UndoName);
                    else
                        dest = Undo.AddComponent(at.gameObject, e.type.type);
                    if (dest == null)
                    {
                        result.skipped++;
                        result.lines.Add(where + ": skipped (Unity could not add this component here)");
                        continue;
                    }

                    string was = e.existing != null && e.type.needsConfirm ? CopyDescriptor.Describe(e.existing) : null;
                    EditorUtility.CopySerialized(e.source, dest);
                    if (plan.options.adjustScale && HasScaleRatio(ratio))
                        AdjustScale(dest, e.type, ratio);
                    pasted.Add(dest);
                    EditorUtility.SetDirty(dest);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(dest);
                    if (e.existing != null)
                    {
                        result.overwritten++;
                        result.lines.Add(where + ": overwritten" + (was != null ? " (replaced: " + was + ")" : ""));
                    }
                    else
                    {
                        result.added++;
                        result.lines.Add(where + ": added");
                    }
                    e.existing = dest;
                }
                CopyTransforms.Apply(plan, result);
                if (rootScale && plan.options.adjustScale)
                    result.lines.Add("Adjust scale: not used, the avatar root scale is copied (both avatars are one size now)");
                CopyBlendShapes.Apply(plan, result);
                foreach (CopyRemoval r in plan.removals)
                {
                    string where = r.type.label + ": " + r.path;
                    if (r.blocker != null || r.component == null)
                    {
                        result.skipped++;
                        result.lines.Add(where + ": old one kept (" + (r.blocker ?? "already gone") + ")");
                        continue;
                    }
                    Undo.DestroyObjectImmediate(r.component);
                    result.removed++;
                    result.lines.Add(where + ": old one removed");
                }
                // Last, when every object and component exists: links into the source avatar go to the target's own objects.
                foreach (Component dest in pasted)
                {
                    var notes = new List<string>();
                    result.referencesFixed += CopyReferences.Fix(dest, plan.source.transform, plan.target.transform, notes, addonPairs);
                    foreach (string n in notes)
                        result.lines.Add(dest.GetType().Name + " on " + dest.gameObject.name + ": " + n);
                }
                result.referencesFixed += AddonPrefabs.FixReferences(plan, addonPairs, result.lines);
                Undo.CollapseUndoOperations(group);
            }
            catch (Exception ex)
            {
                Undo.CollapseUndoOperations(group);
                Undo.RevertAllDownToGroup(group);
                // Everything above was reverted: the report must not claim copies.
                result.added = result.overwritten = result.skipped = result.removed = result.referencesFixed = result.addons = result.transforms = result.blendShapes = 0;
                result.lines.Clear();
                result.error = ex.Message;
            }
            return result;
        }

        // Target avatar size / source avatar size (root scale).
        private static float ScaleRatio(CopyPlan plan)
        {
            return ScaleRatio(plan.source, plan.target);
        }

        // Same ratio for the window (the "Adjust scale" option is disabled when it is 1). 1 when either avatar is missing.
        internal static float ScaleRatio(GameObject source, GameObject target)
        {
            if (source == null || target == null)
                return 1f;
            float s = source.transform.lossyScale.y;
            float t = target.transform.lossyScale.y;
            return Mathf.Abs(s) < 1e-6f ? 1f : t / s;
        }

        // True when the ratio is far enough from 1 for "Adjust scale" to change anything.
        internal static bool HasScaleRatio(float ratio)
        {
            return Mathf.Abs(ratio - 1f) > 0.0001f;
        }

        // Multiplies the size fields of the type (float or Vector3). Goes through SerializedObject, so Undo records it.
        private static void AdjustScale(Component dest, CopyType type, float ratio)
        {
            if (type.scaleFields.Length == 0)
                return;
            var so = new SerializedObject(dest);
            foreach (string field in type.scaleFields)
            {
                SerializedProperty p = so.FindProperty(field);
                if (p == null)
                    continue;
                if (p.propertyType == SerializedPropertyType.Float)
                    p.floatValue *= ratio;
                else if (p.propertyType == SerializedPropertyType.Vector3)
                    p.vector3Value *= ratio;
            }
            so.ApplyModifiedProperties();
        }

        // Makes the missing objects of a path (same names, same local position / rotation / scale as on the source).
        private static Transform EnsureObjects(Transform targetRoot, List<Transform> chain)
        {
            Transform cur = targetRoot;
            foreach (Transform s in chain)
            {
                Transform next = null;
                for (int k = 0; k < cur.childCount; k++)
                    if (cur.GetChild(k).name == s.name)
                    {
                        next = cur.GetChild(k);
                        break;
                    }
                if (next == null)
                {
                    var go = new GameObject(s.name);
                    Undo.RegisterCreatedObjectUndo(go, UndoName);
                    Undo.SetTransformParent(go.transform, cur, UndoName);
                    go.transform.localPosition = s.localPosition;
                    go.transform.localRotation = s.localRotation;
                    go.transform.localScale = s.localScale;
                    go.layer = s.gameObject.layer;
                    go.SetActive(s.gameObject.activeSelf);
                    next = go.transform;
                }
                cur = next;
            }
            return cur;
        }
    }
}

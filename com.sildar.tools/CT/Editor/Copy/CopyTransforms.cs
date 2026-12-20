using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // One matched object whose local position / rotation / scale may be copied from the source.
    internal sealed class CopyTransformEntry
    {
        public string path;
        public Transform source;
        public Transform target;
        public string blocker;      // null = may be changed
        public string diff;         // what differs, for the window: "position, scale"
        public string group;        // body region for the window list: Hip, Spine, Chest, Head, Arms, Legs, Other
    }

    // Copy tab engine, transforms option: every object that exists on both avatars (same path) and whose chosen values differ
    // is a candidate; the window lists them and the user unticks the ones to leave out (CopyOptions.transformSkip). The avatar
    // root only for its scale (path "", group "Root"; its position and rotation are where it stands in the scene). Never an add-on (prefab, unpacked, Modular Avatar / VRCFury) on either side, never an object that an animation
    // or constraint moves (those are listed with the reason). Objects made by "Copy GameObjects" already have the source values.
    internal static class CopyTransforms
    {
        private const float PosEps = 1e-4f, RotEps = 0.01f;

        // Which of the three axes differ between the target now and the source. Position and scale compare the numbers; rotation compares
        // the angle on each axis with Mathf.DeltaAngle, so 360 on one axis is the same as 0 and is not marked. Used by the window to
        // highlight only the changed axis (the list membership still comes from Quaternion.Angle in Walk).
        internal static bool[] AxisDiff(Vector3 target, Vector3 source, bool rotation)
        {
            var d = new bool[3];
            for (int i = 0; i < 3; i++)
                d[i] = rotation ? Mathf.Abs(Mathf.DeltaAngle(target[i], source[i])) > RotEps : Mathf.Abs(target[i] - source[i]) > PosEps;
            return d;
        }

        internal static bool Any(CopyOptions o)
        {
            return o.copyPosition || o.copyRotation || o.copyScale;
        }

        internal static void Plan(CopyPlan plan, SafetyChecks sourceSafety, SafetyChecks targetSafety)
        {
            CopyOptions o = plan.options;
            if (!Any(o))
                return;
            foreach (CopyTransformEntry c in Candidates(plan.source, plan.target, o.copyPosition, o.copyRotation, o.copyScale, sourceSafety, targetSafety))
                if (!o.transformSkip.Contains(c.path))
                    plan.transforms.Add(c);
        }

        // Every matched object whose chosen values differ, in hierarchy order. Shared by the plan and the window list.
        // unclear (optional) collects the paths that are left out because two objects with the same name sit side by side.
        internal static List<CopyTransformEntry> Candidates(GameObject source, GameObject target, bool position, bool rotation, bool scale,
            SafetyChecks sourceSafety, SafetyChecks targetSafety, List<string> unclear = null)
        {
            var list = new List<CopyTransformEntry>();
            if (source == null || target == null || !(position || rotation || scale))
                return list;
            Walk(source.transform, target.transform, "", source.transform, target.transform, position, rotation, scale, sourceSafety, targetSafety, list, unclear);
            Dictionary<Transform, string> regions = HumanoidRegions(source);
            foreach (CopyTransformEntry c in list)
                c.group = RegionOf(c.source, source.transform, regions);
            if (scale && (target.transform.localScale - source.transform.localScale).sqrMagnitude > PosEps * PosEps)
                list.Insert(0, new CopyTransformEntry
                {
                    path = "", source = source.transform, target = target.transform, diff = "scale", group = RootGroup
                });
            return list;
        }

        // The groups of the window list, in the order they are shown.
        internal const string RootGroup = "Root";
        internal static readonly string[] Groups = { RootGroup, "Hip", "Spine", "Chest", "Head", "Arms", "Legs", "Other" };

        // Humanoid bone object -> region, from the source's Animator (empty when it has no humanoid avatar).
        internal static Dictionary<Transform, string> HumanoidRegions(GameObject source)
        {
            var map = new Dictionary<Transform, string>();
            var animator = source.GetComponent<Animator>();
            if (animator == null || !animator.isHuman)
                return map;
            foreach (HumanBodyBones bone in System.Enum.GetValues(typeof(HumanBodyBones)))
            {
                if (bone == HumanBodyBones.LastBone)
                    continue;
                Transform t = animator.GetBoneTransform(bone);
                string region = RegionOfBone(bone.ToString());
                if (t != null && region != null)
                    map[t] = region;
            }
            return map;
        }

        private static string RegionOfBone(string name)
        {
            if (name.Contains("Leg") || name.Contains("Foot") || name.Contains("Toes"))
                return "Legs";
            if (name.Contains("Shoulder") || name.Contains("Arm") || name.Contains("Hand") || name.Contains("Thumb") || name.Contains("Index")
                || name.Contains("Middle") || name.Contains("Ring") || name.Contains("Little"))
                return "Arms";
            if (name == "Hips")
                return "Hip";
            if (name == "Spine")
                return "Spine";
            if (name.Contains("Chest"))
                return "Chest";
            if (name == "Neck" || name == "Head" || name.Contains("Eye") || name == "Jaw")
                return "Head";
            return null;
        }

        // The region of the nearest humanoid bone at or above the object; without a humanoid avatar, a guess from the names in the path.
        internal static string RegionOf(Transform t, Transform root, Dictionary<Transform, string> map)
        {
            if (map.Count > 0)
            {
                for (Transform p = t; p != null && p != root; p = p.parent)
                {
                    string region;
                    if (map.TryGetValue(p, out region))
                        return region;
                }
                return "Other";
            }
            for (Transform p = t; p != null && p != root; p = p.parent)
            {
                string region = RegionOfName(p.name);
                if (region != null)
                    return region;
            }
            return "Other";
        }

        // A guess from a bone name such as "Leg_L", "Shoulder.R 01" or "Spine": the side and number are dropped, the rest must be a
        // known bone word (so "Armature" or "Middle_Bang_Root" are not taken for an arm).
        private static string RegionOfName(string name)
        {
            string word = Regex.Replace(name.ToLowerInvariant(), @"[ _.\-]*(l|r|left|right)?[ _.\-]*\d*$", "").Replace(" ", "").Replace("_", "");
            switch (word)
            {
                case "hips": case "hip": case "pelvis":
                    return "Hip";
                case "spine":
                    return "Spine";
                case "chest": case "upperchest":
                    return "Chest";
                case "neck": case "head": case "jaw": case "eye":
                    return "Head";
                case "shoulder": case "clavicle": case "arm": case "upperarm": case "lowerarm": case "forearm": case "elbow": case "wrist": case "hand":
                    return "Arms";
                case "leg": case "upperleg": case "lowerleg": case "thigh": case "calf": case "knee": case "foot": case "ankle": case "toe": case "toes":
                    return "Legs";
            }
            return null;
        }

        private static void Walk(Transform s, Transform t, string path, Transform sRoot, Transform tRoot, bool pos, bool rot, bool scl,
            SafetyChecks sourceSafety, SafetyChecks targetSafety, List<CopyTransformEntry> list, List<string> unclear)
        {
            for (int i = 0; i < s.childCount; i++)
            {
                Transform sc = s.GetChild(i);
                string childPath = path.Length == 0 ? sc.name : path + "/" + sc.name;
                Transform tc = UniqueChild(t, sc.name);
                bool sourceUnique = UniqueChild(s, sc.name) != null;
                if (tc == null || !sourceUnique)
                {
                    // Not on the target: nothing to do. On the target, but two objects share the name on one side: the path is not
                    // clear, so it is left out and counted for the window.
                    if (unclear != null && HasChildNamed(t, sc.name) && !unclear.Contains(childPath))
                        unclear.Add(childPath);
                    continue;
                }
                if (IsAddon(sc, sRoot, sourceSafety) || IsAddon(tc, tRoot, targetSafety))
                    continue;   // the add-on and everything below it stay as they are

                var diff = new List<string>();
                if (pos && (tc.localPosition - sc.localPosition).sqrMagnitude > PosEps * PosEps)
                    diff.Add("position");
                if (rot && Quaternion.Angle(tc.localRotation, sc.localRotation) > RotEps)
                    diff.Add("rotation");
                if (scl && (tc.localScale - sc.localScale).sqrMagnitude > PosEps * PosEps)
                    diff.Add("scale");
                if (diff.Count > 0)
                    list.Add(new CopyTransformEntry
                    {
                        path = childPath,
                        source = sc,
                        target = tc,
                        diff = string.Join(", ", diff.ToArray()),
                        blocker = targetSafety.AnimatedTransform(new[] { tc }, tRoot)
                    });
                Walk(sc, tc, childPath, sRoot, tRoot, pos, rot, scl, sourceSafety, targetSafety, list, unclear);
            }
        }

        internal static bool IsAddon(Transform t, Transform root, SafetyChecks safety)
        {
            return AddonPrefabs.IsAddonRoot(t, root) || AddonUnpacked.IsRoot(t, root) || safety.AddonAbove(t, root) != null;
        }

        // True when the object has a child with this name (the same match as UniqueChild; Transform.Find would read "/" as a path).
        private static bool HasChildNamed(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
                if (parent.GetChild(i).name == name)
                    return true;
            return false;
        }

        // The only child with this name, or null (none, or several).
        internal static Transform UniqueChild(Transform parent, string name)
        {
            Transform found = null;
            for (int i = 0; i < parent.childCount; i++)
                if (parent.GetChild(i).name == name)
                {
                    if (found != null)
                        return null;
                    found = parent.GetChild(i);
                }
            return found;
        }

        // True when the plan will set the avatar root's scale (ComponentCopier.Apply then skips Adjust scale: same size after).
        internal static bool CopiesRootScale(CopyPlan plan)
        {
            return plan.options.copyScale && plan.transforms.Exists(t => t.path.Length == 0 && t.blocker == null && t.target != null && t.source != null
                && t.target.localScale != t.source.localScale);
        }

        // Called inside the Undo group of ComponentCopier.Apply, after the components and objects exist.
        internal static void Apply(CopyPlan plan, CopyResult result)
        {
            CopyOptions o = plan.options;
            foreach (CopyTransformEntry t in plan.transforms)
            {
                string where = "Transform: " + (t.path.Length > 0 ? t.path : plan.target.name + " (avatar root)");
                if (t.blocker != null)
                {
                    result.skipped++;
                    result.lines.Add(where + ": skipped (" + t.blocker + ")");
                    continue;
                }
                if (t.source == null || t.target == null)
                {
                    result.skipped++;
                    result.lines.Add(where + ": skipped (the object is gone)");
                    continue;
                }
                var done = new List<string>();
                bool isRoot = t.path.Length == 0;   // the avatar root: scale only
                Undo.RecordObject(t.target, ComponentCopier.UndoName);
                if (!isRoot && o.copyPosition && t.target.localPosition != t.source.localPosition)
                {
                    t.target.localPosition = t.source.localPosition;
                    done.Add("position");
                }
                if (!isRoot && o.copyRotation && t.target.localRotation != t.source.localRotation)
                {
                    t.target.localRotation = t.source.localRotation;
                    done.Add("rotation");
                }
                if (o.copyScale && t.target.localScale != t.source.localScale)
                {
                    t.target.localScale = t.source.localScale;
                    done.Add("scale");
                }
                if (done.Count == 0)
                    continue;   // already the same: no line, nothing recorded
                EditorUtility.SetDirty(t.target);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t.target);
                result.transforms++;
                result.lines.Add(where + ": " + string.Join(", ", done.ToArray()) + " copied");
            }
        }
    }
}

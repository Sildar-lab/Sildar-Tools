using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Which values the transfer copies. All three are "as change": the outfit bone gets the avatar's change from its prefab on top of
    // its own value (scale: its own scale x (avatar now / avatar prefab) per axis; position: + (now - prefab); rotation: its own x
    // (prefab^-1 x now)), so an FBX scale of 100 on either side stays right.
    internal sealed class TransferOptions
    {
        public bool scale = true, position = false, rotation = false;
    }

    // One outfit bone the transfer would change.
    internal sealed class TransferEntry
    {
        public string path;             // below the target armature ("" = the armature itself)
        public Transform from, to;
        public string group;
        public bool byName;             // matched by the bone name, not by the path
        public bool physBone;           // a PhysBone sits on the target bone (scaling changes how it moves)
        public string blocker;          // null = may be changed
        public Vector3 fromPos, toPos, fromScale, toScale;
        public Quaternion fromRot, toRot;
        public bool posDiff, rotDiff, scaleDiff;
    }

    internal sealed class TransferPlan
    {
        public GameObject avatar;
        public Transform fromRoot, toRoot;
        public TransferOptions options;
        public string error;                                                            // null = a plan could be made
        public bool mergeArmature;                                                      // the target armature has Modular Avatar Merge Armature
        public readonly List<TransferEntry> entries = new List<TransferEntry>();
        public readonly List<string> notFound = new List<string>();                     // changed avatar bones the target has no partner for
        public int matched, byName, same;                                               // matched = all partners (by path or name); same = nothing to do
    }

    // Shapes tab, Transform view, Transfer: copies the avatar's bone changes onto an outfit or hair armature (Armature.1) of the same
    // avatar. From = the avatar's armature, To = the picked armature, matched by path and then by bone name. Never an add-on stop on the
    // target (it is one), a missing child does not hide its subtree, an animated / constrained bone is listed with its reason. No UI here.
    internal static class BoneTransfer
    {
        private static readonly char[] Seps = { '_', '.', '-', ' ', ':' };

        internal static TransferPlan Plan(GameObject avatar, Transform to, TransferOptions options)
        {
            var plan = new TransferPlan { avatar = avatar, toRoot = to, options = options ?? new TransferOptions() };
            plan.fromRoot = BoneTransforms.ArmatureRoot(avatar);
            if (avatar == null || plan.fromRoot == null)
            {
                plan.error = "The avatar has no armature.";
                return plan;
            }
            if (to == null)
            {
                plan.error = "Pick the armature to copy to.";
                return plan;
            }
            if (!to.gameObject.scene.IsValid())
            {
                plan.error = "Pick an object in the scene, not a prefab asset.";
                return plan;
            }
            if (to == plan.fromRoot)
            {
                plan.error = "The target is the avatar's own armature.";
                return plan;
            }
            if (to.IsChildOf(plan.fromRoot))
            {
                plan.error = "The target sits below a bone of the avatar's armature. Pick the outfit's own armature root, outside it.";
                return plan;
            }
            if (plan.fromRoot.IsChildOf(to))
            {
                plan.error = "The target contains the avatar's armature. Pick the outfit's armature root.";
                return plan;
            }
            plan.mergeArmature = HasType(to, "ModularAvatarMergeArmature") || (to.parent != null && HasType(to.parent, "ModularAvatarMergeArmature"));

            var map = new Dictionary<Transform, Transform>();
            var byNameSet = new HashSet<Transform>();
            var used = new HashSet<Transform> { to };
            map[plan.fromRoot] = to;
            Walk(plan.fromRoot, to, map, byNameSet, used);

            SafetyChecks safety = SafetyChecks.For(avatar);
            foreach (BoneEntry b in BoneTransforms.List(avatar, false))
            {
                if (!b.hasRef)
                    continue;       // only a Scale Adjuster: a Transform value has nothing to copy
                Transform tc;
                bool name = false;
                if (!map.TryGetValue(b.bone, out tc))
                {
                    tc = GlobalByName(to, b.bone.name, used);
                    if (tc == null)
                    {
                        plan.notFound.Add(b.path);
                        continue;
                    }
                    used.Add(tc);
                    name = true;
                }
                else
                    name = byNameSet.Contains(b.bone);
                plan.matched++;
                if (name)
                    plan.byName++;
                TransferEntry e = MakeEntry(b, tc, to, plan.options, name, safety, avatar);
                if (e.posDiff || e.rotDiff || e.scaleDiff)
                    plan.entries.Add(e);
                else
                    plan.same++;
            }
            return plan;
        }

        private static TransferEntry MakeEntry(BoneEntry b, Transform tc, Transform toRoot, TransferOptions o, bool byName, SafetyChecks safety,
            GameObject avatar)
        {
            var e = new TransferEntry
            {
                path = tc == toRoot ? "" : Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(tc, toRoot),
                from = b.bone, to = tc, group = b.group, byName = byName,
                physBone = HasType(tc, "VRCPhysBone"),
                blocker = safety.AnimatedTransform(new[] { tc }, avatar.transform),
                fromPos = tc.localPosition, fromRot = tc.localRotation, fromScale = tc.localScale
            };
            e.toPos = e.fromPos;
            e.toRot = e.fromRot;
            e.toScale = e.fromScale;
            if (o.scale)
            {
                Vector3 s = e.fromScale;
                for (int i = 0; i < 3; i++)
                    if (Mathf.Abs(b.refScale[i]) > 1e-6f)
                        s[i] = e.fromScale[i] * (b.scale[i] / b.refScale[i]);
                e.toScale = s;
            }
            if (o.position)
                e.toPos = e.fromPos + (b.pos - b.refPos);
            if (o.rotation)
                e.toRot = e.fromRot * (Quaternion.Inverse(b.refRot) * b.rot);
            e.scaleDiff = o.scale && (e.fromScale - e.toScale).sqrMagnitude > BoneTransforms.Eps * BoneTransforms.Eps;
            e.posDiff = o.position && (e.fromPos - e.toPos).sqrMagnitude > BoneTransforms.Eps * BoneTransforms.Eps;
            e.rotDiff = o.rotation && Quaternion.Angle(e.fromRot, e.toRot) > 0.01f;
            return e;
        }

        // Pairs the children of a source bone with the children of its partner: the same name first, then a name with a prefix / suffix
        // ("Hoodie_Chest", "Chest.1"). A child without a partner does not stop its own children: they are paired with the same parent.
        private static void Walk(Transform s, Transform t, Dictionary<Transform, Transform> map, HashSet<Transform> byNameSet, HashSet<Transform> used)
        {
            for (int i = 0; i < s.childCount; i++)
            {
                Transform sc = s.GetChild(i);
                Transform tc = CopyTransforms.UniqueChild(t, sc.name);
                bool name = false;
                if (tc != null && used.Contains(tc))
                    tc = null;
                if (tc == null)
                {
                    tc = VariantChild(t, sc.name, used);
                    name = tc != null;
                }
                if (tc != null)
                {
                    used.Add(tc);
                    map[sc] = tc;
                    if (name)
                        byNameSet.Add(sc);
                    Walk(sc, tc, map, byNameSet, used);
                }
                else
                    Walk(sc, t, map, byNameSet, used);
            }
        }

        // True when `target` is `source` with a prefix or a suffix: "Hoodie_Chest" / "Chest.1" / "Chest_end" for "Chest" (case ignored).
        internal static bool IsVariant(string source, string target)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(target) || source.Length >= target.Length)
                return false;
            if (target.EndsWith(source, StringComparison.OrdinalIgnoreCase) && Array.IndexOf(Seps, target[target.Length - source.Length - 1]) >= 0)
                return true;
            if (target.StartsWith(source, StringComparison.OrdinalIgnoreCase) && Array.IndexOf(Seps, target[source.Length]) >= 0)
                return true;
            return false;
        }

        private static Transform VariantChild(Transform parent, string name, HashSet<Transform> used)
        {
            Transform found = null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (used.Contains(c) || !IsVariant(name, c.name))
                    continue;
                if (found != null)
                    return null;    // two candidates: not clear
                found = c;
            }
            return found;
        }

        // The one unused bone below root whose name is the name or a variant of it, or null (none, or several).
        private static Transform GlobalByName(Transform root, string name, HashSet<Transform> used)
        {
            Transform found = null;
            var stack = new Stack<Transform>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                Transform t = stack.Pop();
                for (int i = 0; i < t.childCount; i++)
                {
                    Transform c = t.GetChild(i);
                    stack.Push(c);
                    if (used.Contains(c) || !(c.name == name || IsVariant(name, c.name)))
                        continue;
                    if (found != null)
                        return null;
                    found = c;
                }
            }
            return found;
        }

        internal static bool HasType(Transform t, string typeName)
        {
            foreach (Component c in t.GetComponents<Component>())
                if (c != null && c.GetType().Name == typeName)
                    return true;
            return false;
        }

        // Sets the entries not in skip (TransferEntry.path) in one Undo step. Returns how many bones changed.
        internal static int Apply(TransferPlan plan, HashSet<string> skip)
        {
            if (plan == null || plan.error != null || plan.entries.Count == 0)
                return 0;
            Undo.IncrementCurrentGroup();   // a slider edit of the same frame stays its own step
            Undo.SetCurrentGroupName("Transfer transforms");
            int group = Undo.GetCurrentGroup();
            int count = 0;
            foreach (TransferEntry e in plan.entries)
            {
                if (e.to == null || e.blocker != null || (skip != null && skip.Contains(e.path)))
                    continue;
                Undo.RecordObject(e.to, "Transfer transforms");
                if (e.posDiff) e.to.localPosition = e.toPos;
                if (e.rotDiff) e.to.localRotation = e.toRot;
                if (e.scaleDiff) e.to.localScale = e.toScale;
                EditorUtility.SetDirty(e.to);
                PrefabUtility.RecordPrefabInstancePropertyModifications(e.to);
                count++;
            }
            Undo.CollapseUndoOperations(group);
            return count;
        }
    }
}

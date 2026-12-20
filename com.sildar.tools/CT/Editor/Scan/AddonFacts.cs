using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // What a Modular Avatar add-on merges. Read only, no saved data:
    // - per add-on: the Merge Armature target, how many of its bones merge into avatar bones and how many are new;
    // - add-on colliders on clone bones that double an avatar collider on the bone they merge into;
    // - MA components on the avatar's own objects (they make the avatar's own PhysBones / colliders read only).
    // MA is read by type name through SerializedObject (no reference to the package), like AvatarScannerLinks.
    internal class AddonSummary
    {
        public string name;             // the add-on: top object under the avatar root
        public string mergeTarget;      // name of the avatar bone its Merge Armature merges into (null: no Merge Armature)
        public int mergedBones;         // clone bones that merge into an avatar bone of the same name
        public int newBones;            // bones the avatar does not have (skirt, coat tails): MA adds them
        public List<ColliderInfo> doubled = new List<ColliderInfo>();   // add-on colliders that double an avatar collider
    }

    internal static class AddonFacts
    {
        private const string MaPrefix = "nadena.dev.modular_avatar.";

        internal static void Build(GameObject avatar, ScanResult result)
        {
            result.addons.Clear();
            result.ownMaObjects.Clear();
            if (avatar == null)
                return;
            Transform root = avatar.transform;

            // Merge Armature: count merged and new bones below each one.
            var outfitTops = new HashSet<string>();
            foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb.transform == root)
                    continue;
                string type = mb.GetType().Name;
                if (type != "ModularAvatarMergeArmature" && type != "ModularAvatarBoneProxy")
                    continue;
                string top = AvatarScanner.TopUnderAvatar(mb.transform, avatar);
                outfitTops.Add(top);
                if (type != "ModularAvatarMergeArmature")
                    continue;
                AddonSummary s = SummaryOf(result, top);
                Transform target;
                using (var so = new SerializedObject(mb))
                {
                    string path = so.FindProperty("mergeTarget.referencePath")?.stringValue ?? "";
                    target = path.Length > 0 ? root.Find(path) : null;
                }
                if (target == null)
                    continue;
                if (s.mergeTarget == null)
                    s.mergeTarget = target.name;
                foreach (Transform t in mb.GetComponentsInChildren<Transform>(true))
                {
                    if (t == mb.transform)
                        continue;
                    if (BodyZones.MergedBone(t, root, true) != null)
                        s.mergedBones++;
                    else
                        s.newBones++;
                }
            }

            // Doubled colliders: an add-on collider whose clone bone merges into a bone that already has an avatar collider.
            foreach (ColliderInfo c in result.colliders)
            {
                if (!c.isAddon || c.rootTransform == null || c.component == null)
                    continue;
                Transform merged = BodyZones.MergedBone(c.rootTransform, root, true);
                if (merged == null)
                    continue;
                ColliderInfo other = result.colliders.FirstOrDefault(a => a != c && a.component != null
                    && a.rootTransform == merged && !a.isAddon);
                if (other == null)
                    continue;
                c.doubles = other;
                SummaryOf(result, c.addonName).doubled.Add(c);
            }

            // MA components on the avatar's own objects: a top object without Merge Armature / Bone Proxy that holds the
            // avatar's Hips, or a mesh skinned to the avatar's own armature. Only when the add-on has PhysBones / colliders.
            Animator animator = avatar.GetComponent<Animator>();
            Transform hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (hips == null)
                hips = HipsByName(root, outfitTops);
            var lockedTops = new HashSet<string>();
            foreach (PhysBoneInfo pb in result.physBones)
                if (pb.isAddon && pb.addonName != null) lockedTops.Add(pb.addonName);
            foreach (ColliderInfo c in result.colliders)
                if (c.isAddon && c.addonName != null) lockedTops.Add(c.addonName);
            foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb.transform == root || !(mb.GetType().FullName ?? "").StartsWith(MaPrefix, StringComparison.Ordinal))
                    continue;
                string top = AvatarScanner.TopUnderAvatar(mb.transform, avatar);
                if (top == null || outfitTops.Contains(top) || !lockedTops.Contains(top))
                    continue;
                Transform topT = TopTransform(mb.transform, root);
                bool ownArmature = hips != null && hips.IsChildOf(topT);
                bool ownMesh = hips != null && SkinnedToOwnArmature(mb.GetComponent<SkinnedMeshRenderer>(), hips);
                if (!ownArmature && !ownMesh)
                    continue;
                string line = AvatarScanner.PathOf(mb.transform, avatar) + " (MA " + ShortName(mb.GetType().Name) + ")";
                if (!result.ownMaObjects.Contains(line))
                    result.ownMaObjects.Add(line);
            }
        }

        // No Humanoid rig: the first object named "Hips" that is not inside an outfit.
        private static Transform HipsByName(Transform root, HashSet<string> outfitTops)
        {
            foreach (Transform top in root)
            {
                if (outfitTops.Contains(top.name))
                    continue;
                foreach (Transform t in top.GetComponentsInChildren<Transform>(true))
                    if (string.Equals(t.name, "Hips", StringComparison.OrdinalIgnoreCase))
                        return t;
            }
            return null;
        }

        private static AddonSummary SummaryOf(ScanResult result, string name)
        {
            AddonSummary s;
            if (!result.addons.TryGetValue(name ?? "", out s))
            {
                s = new AddonSummary { name = name ?? "" };
                result.addons[s.name] = s;
            }
            return s;
        }

        private static Transform TopTransform(Transform t, Transform root)
        {
            while (t != null && t.parent != null && t.parent != root)
                t = t.parent;
            return t;
        }

        // A mesh whose root bone (or first bone) is the avatar's own Hips or below it.
        private static bool SkinnedToOwnArmature(SkinnedMeshRenderer smr, Transform hips)
        {
            if (smr == null)
                return false;
            Transform bone = smr.rootBone != null ? smr.rootBone : smr.bones != null && smr.bones.Length > 0 ? smr.bones[0] : null;
            return bone != null && (bone == hips || bone.IsChildOf(hips));
        }

        // "ModularAvatarMeshSettings" -> "Mesh Settings".
        private static string ShortName(string type)
        {
            string n = type.StartsWith("ModularAvatar", StringComparison.Ordinal) ? type.Substring("ModularAvatar".Length) : type;
            return ObjectNames.NicifyVariableName(n);
        }
    }
}

using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Clean finder, no-mesh rule: PhysBones that move no mesh, with the helpers that read riders, constraints and weighted bones.
    internal static partial class CleanFinder
    {
        // PhysBones that move no mesh (Ask): no transform of the chain carries mesh weights (inactive meshes count). Only the
        // component goes (the bones stay), with the colliders no other PhysBone uses. Kept when its Parameter is read, or
        // something rides on or follows the chain bones. Skipped as a whole when a mesh could not be read.
        private static void AddNoMeshRule(ScanResult scan, SafetyChecks safety, List<CleanFinding> into)
        {
            bool weightsKnown;
            HashSet<Transform> weighted = WeightedBones(scan.avatar, out weightsKnown);
            // No weighted mesh at all (meshes missing or not loaded): nothing to compare with.
            if (!weightsKnown || weighted.Count == 0)
                return;
            Transform avatar = scan.avatar.transform;
            var pbRoots = new HashSet<Transform>();
            foreach (PhysBoneInfo p in scan.physBones)
                if (p.chainRoot != null)
                    pbRoots.Add(p.chainRoot);
            var colInfos = new Dictionary<VRCPhysBoneColliderBase, ColliderInfo>();
            foreach (ColliderInfo c in scan.colliders)
                if (c.component != null)
                    colInfos[c.component] = c;
            HashSet<Transform> followed = null; // Built on the first PhysBone with no mesh.

            foreach (PhysBoneInfo p in scan.physBones)
            {
                VRCPhysBoneBase pb = p.component;
                if (pb == null || p.chainRoot == null)
                    continue;
                List<Transform> chain = ChainTransforms(pb, p.chainRoot, pbRoots);
                if (chain.Count == 0)
                    continue;
                // Everything under the root follows the chain, also ignored children and nested PhysBone chains.
                var moved = new List<Transform>(p.chainRoot.GetComponentsInChildren<Transform>(true));
                bool hasMesh = false;
                foreach (Transform t in moved)
                    if (weighted.Contains(t)) { hasMesh = true; break; }
                if (hasMesh)
                    continue;
                if (followed == null)
                    followed = ConstraintReferences(scan.avatar);

                string blocked = SafetyChecks.AddonBlocker(p.addonLabel, p.isAddon) ?? safety.PhysBoneBlocker(p, false);
                if (blocked == null && !string.IsNullOrEmpty(pb.parameter))
                {
                    if (safety.animationError != null)
                        blocked = "Could not read the avatar's animations (" + safety.animationError + "), so its Parameter ('" + pb.parameter + "') may be read: kept.";
                    else if (safety.ParameterReaders(pb.parameter.Trim()).Count > 0)
                        blocked = ParameterBlock(safety, pb, "It sends parameters ('" + pb.parameter + "') to the animator.");
                }
                if (blocked == null)
                    blocked = ChainRider(moved, followed);

                // Colliders only this PhysBone uses (not global, nothing else holds them) go with it.
                var also = new List<VRCPhysBoneColliderBase>();
                var alsoNames = new List<string>();
                if (pb.colliders != null)
                    foreach (VRCPhysBoneColliderBase c in pb.colliders)
                    {
                        ColliderInfo ci;
                        if (c == null || also.Contains(c) || !colInfos.TryGetValue(c, out ci) || ci.isGlobal)
                            continue;
                        bool onlyThis = true;
                        foreach (PhysBoneInfo u in ci.users)
                            if (u.component != pb) { onlyThis = false; break; }
                        if (!onlyThis || safety.ColliderBlocker(ci, false) != null)
                            continue;
                        also.Add(c);
                        alsoNames.Add(ci.DisplayName);
                    }

                into.Add(new CleanFinding
                {
                    rule = CleanRule.NoMesh, ask = true, key = "nomesh:" + pb.GetInstanceID(), pb = pb,
                    name = p.DisplayName, path = p.objectPath, pingTarget = pb.gameObject,
                    alsoColliders = also,
                    action = "remove the PhysBone (moves " + Count(chain.Count, "bone", "bones") + ", no mesh)" +
                        (also.Count > 0 ? " and " + Count(also.Count, "collider", "colliders") + " only it uses" : "") +
                        EmptyObjectText(pb, avatar, safety),
                    detail = also.Count > 0 ? "Colliders removed with it: " + string.Join(", ", alsoNames.ToArray()) : null,
                    blocked = blocked
                });
            }
        }

        // Something on the chain bones moves with them (a mesh or accessory, particles, a contact, a constraint, ...), or a
        // constraint elsewhere follows one of them. Returns why, or null. PhysBones and colliders on the bones do not count.
        private static string ChainRider(List<Transform> chain, HashSet<Transform> followed)
        {
            foreach (Transform t in chain)
            {
                foreach (Component c in t.GetComponents<Component>())
                    if (c != null && !(c is Transform) && !(c is VRCPhysBoneBase) && !(c is VRCPhysBoneColliderBase))
                        return "'" + c.GetType().Name + "' on '" + t.name + "' moves with these bones.";
                if (followed.Contains(t))
                    return "A constraint follows '" + t.name + "'.";
            }
            return null;
        }

        // Every transform a constraint (Unity or VRChat) of the avatar points at: its sources and its target.
        private static HashSet<Transform> ConstraintReferences(GameObject avatar)
        {
            var set = new HashSet<Transform>();
            foreach (Component c in avatar.GetComponentsInChildren<Component>(true))
            {
                if (c == null || !(c is UnityEngine.Animations.IConstraint || c.GetType().Name.Contains("Constraint")))
                    continue;
                var so = new UnityEditor.SerializedObject(c);
                UnityEditor.SerializedProperty it = so.GetIterator();
                while (it.Next(true))
                {
                    if (it.propertyType != UnityEditor.SerializedPropertyType.ObjectReference || it.name == "m_GameObject")
                        continue;
                    Object o = it.objectReferenceValue;
                    if (o is Transform) set.Add((Transform)o);
                    else if (o is GameObject) set.Add(((GameObject)o).transform);
                }
            }
            return set;
        }

        // Bones that carry mesh weights in any SkinnedMeshRenderer of the avatar. known = false when a mesh could not be read.
        private static HashSet<Transform> WeightedBones(GameObject avatar, out bool known)
        {
            var set = new HashSet<Transform>();
            known = true;
            foreach (SkinnedMeshRenderer smr in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh mesh = smr.sharedMesh;
                Transform[] bones = smr.bones;
                if (mesh == null || bones == null || bones.Length == 0)
                    continue;
                try
                {
                    var used = new bool[bones.Length];
                    var weights = mesh.GetAllBoneWeights();
                    for (int i = 0; i < weights.Length; i++)
                    {
                        BoneWeight1 w = weights[i];
                        if (w.weight > 0f && w.boneIndex >= 0 && w.boneIndex < used.Length)
                            used[w.boneIndex] = true;
                    }
                    for (int b = 0; b < bones.Length; b++)
                        if (used[b] && bones[b] != null)
                            set.Add(bones[b]);
                }
                catch (System.Exception)
                {
                    known = false;
                }
            }
            return set;
        }
    }
}

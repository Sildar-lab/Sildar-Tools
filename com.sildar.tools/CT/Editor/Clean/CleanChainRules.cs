using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Clean finder, chain rules (M4b): overlapping PhysBones, end bones and tiny tips.
    internal static partial class CleanFinder
    {
        // ------------------------------------------------------------ Chain rules (M4b)

        private static void AddChainRules(ScanResult scan, SafetyChecks safety, List<CleanFinding> into)
        {
            Transform avatar = scan.avatar.transform;
            bool weightsKnown;
            HashSet<Transform> weighted = WeightedBones(scan.avatar, out weightsKnown);
            var pbRoots = new HashSet<Transform>();
            foreach (PhysBoneInfo p in scan.physBones)
                if (p.chainRoot != null)
                    pbRoots.Add(p.chainRoot);

            var chains = new Dictionary<PhysBoneInfo, List<Transform>>();
            foreach (PhysBoneInfo p in scan.physBones)
                if (p.component != null && p.chainRoot != null)
                    chains[p] = ChainTransforms(p.component, p.chainRoot, pbRoots);

            AddOverlapRules(scan, safety, avatar, chains, into);

            foreach (PhysBoneInfo p in scan.physBones)
            {
                List<Transform> chain;
                if (!chains.TryGetValue(p, out chain) || chain.Count < 2)
                    continue;
                List<Transform> leaves = ChainLeaves(p, chain, pbRoots);
                if (leaves.Count == 0)
                    continue;
                if (AddEndBones(p, leaves, chain, weighted, weightsKnown, into))
                    continue;
                AddTinyTips(p, leaves, weighted, weightsKnown, into);
            }
        }

        // Overlapping PhysBones: a second PhysBone on the same root, and a PhysBone whose chain holds another one's chain.
        private static void AddOverlapRules(ScanResult scan, SafetyChecks safety, Transform avatar,
            Dictionary<PhysBoneInfo, List<Transform>> chains, List<CleanFinding> into)
        {
            for (int i = 0; i < scan.physBones.Count; i++)
            {
                PhysBoneInfo a = scan.physBones[i];
                List<Transform> chainA;
                if (!chains.TryGetValue(a, out chainA))
                    continue;
                var setA = new HashSet<Transform>(chainA);
                var inner = new List<PhysBoneInfo>();
                for (int j = 0; j < scan.physBones.Count; j++)
                {
                    PhysBoneInfo b = scan.physBones[j];
                    if (i == j || b.chainRoot == null || b.component == null)
                        continue;
                    if (b.chainRoot == a.chainRoot)
                    {
                        if (j > i) // The second PhysBone on the same root.
                        {
                            string blocked = safety.PhysBoneBlocker(b, false);
                            if (blocked == null && !string.IsNullOrEmpty(b.component.parameter))
                                blocked = ParameterBlock(safety, b.component, "It sends parameters ('" + b.component.parameter + "') to the animator.");
                            // The one on 'a' moves the bones afterwards: it must always run (audit CT-CLEAN-3).
                            string aOff = NotAlwaysOn(safety, a, avatar);
                            if (blocked == null && aOff != null)
                                blocked = "The PhysBone that would stay (on '" + a.component.name + "') does not always run: " + aOff;
                            into.Add(new CleanFinding
                            {
                                rule = CleanRule.OverlappingPhysBones, ask = true, removePb = true,
                                key = "overlap-same:" + a.component.GetInstanceID() + ":" + b.component.GetInstanceID(), pb = b.component,
                                name = b.DisplayName, path = b.objectPath, pingTarget = b.component.gameObject,
                                // Two PhysBones on one object have the same row name: say which one goes (audit C5).
                                action = a.component.gameObject == b.component.gameObject
                                    ? "remove the 2nd PhysBone on this object (same bones as the 1st)"
                                    : "remove (same bones as the one on '" + a.component.name + "')",
                                blocked = blocked
                            });
                        }
                        continue;
                    }
                    if (setA.Contains(b.chainRoot))
                        inner.Add(b);
                }
                foreach (PhysBoneInfo b in inner)
                {
                    // Only the outermost inner chain: ignoring its root also takes out the chains inside it.
                    bool covered = false;
                    foreach (PhysBoneInfo other in inner)
                        if (other != b && b.chainRoot.IsChildOf(other.chainRoot) && other.chainRoot != b.chainRoot)
                            covered = true;
                    if (covered)
                        continue;
                    int count = 0;
                    foreach (Transform t in chainA)
                        if (t.IsChildOf(b.chainRoot))
                            count++;
                    into.Add(new CleanFinding
                    {
                        rule = CleanRule.OverlappingPhysBones, ask = true,
                        key = "overlap:" + a.component.GetInstanceID() + ":" + b.component.GetInstanceID(), pb = a.component,
                        name = a.DisplayName + " / " + b.DisplayName, path = a.objectPath, pingTarget = a.component.gameObject,
                        ignore = new List<Transform> { b.chainRoot }, ignoredCount = count,
                        action = "skip '" + b.chainRoot.name + "' (" + b.DisplayName + " already moves those " +
                            Count(count, "bone", "bones") + ")",
                        blocked = SafetyChecks.AddonBlocker(a.addonLabel, a.isAddon) ?? InnerOffBlocker(safety, b, avatar)
                    });
                }
            }
        }

        // The bones at the end of the chain (no chain child). Bones of another PhysBone's chain inside this one belong to the
        // Overlapping rule, not here.
        private static List<Transform> ChainLeaves(PhysBoneInfo p, List<Transform> chain, HashSet<Transform> pbRoots)
        {
            var chainSet = new HashSet<Transform>(chain);
            var leaves = new List<Transform>();
            foreach (Transform t in chain)
            {
                if (t == p.chainRoot || UnderOtherRoot(t, p.chainRoot, pbRoots))
                    continue;
                bool leaf = true;
                for (int k = 0; k < t.childCount; k++)
                    if (chainSet.Contains(t.GetChild(k))) { leaf = false; break; }
                if (leaf)
                    leaves.Add(t);
            }
            return leaves;
        }

        // End bones: plain end bones (no weights, no other component, one common offset) become an Endpoint. True when a finding
        // was added (Tiny tips is then skipped for this PhysBone).
        private static bool AddEndBones(PhysBoneInfo p, List<Transform> leaves, List<Transform> chain,
            HashSet<Transform> weighted, bool weightsKnown, List<CleanFinding> into)
        {
            VRCPhysBoneBase pb = p.component;
            string addon = SafetyChecks.AddonBlocker(p.addonLabel, p.isAddon);
            var chainSet = new HashSet<Transform>(chain);

            bool endBones = weightsKnown && pb.endpointPosition == Vector3.zero;
            Vector3 sum = Vector3.zero;
            foreach (Transform t in leaves)
            {
                sum += t.localPosition;
                if (t.childCount > 0 || t.GetComponents<Component>().Length != 1 || weighted.Contains(t))
                    endBones = false;
                // The parent must become a tip itself: every chain child of it is an end bone.
                Transform parent = t.parent;
                for (int k = 0; endBones && k < parent.childCount; k++)
                {
                    Transform sibling = parent.GetChild(k);
                    if (chainSet.Contains(sibling) && !leaves.Contains(sibling))
                        endBones = false;
                }
            }
            Vector3 average = sum / leaves.Count;
            if (endBones && average.magnitude > 1e-5f)
                foreach (Transform t in leaves)
                    if ((t.localPosition - average).magnitude > EndpointTolerance * average.magnitude)
                        endBones = false;

            if (endBones)
            {
                into.Add(new CleanFinding
                {
                    rule = CleanRule.EndBones, ask = true, key = "endbones:" + pb.GetInstanceID(), pb = pb,
                    name = p.DisplayName, path = p.objectPath, pingTarget = pb.gameObject,
                    ignore = leaves, ignoredCount = leaves.Count, endpoint = average,
                    action = "replace " + Count(leaves.Count, "end bone", "end bones") + " with an Endpoint",
                    detail = string.Format(CultureInfo.InvariantCulture, "Endpoint Position: ({0:0.####}, {1:0.####}, {2:0.####})",
                        average.x, average.y, average.z),
                    blocked = addon
                });
                return true;
            }
            return false;
        }

        // Tiny tips: a thin chain, tips at least 3 bones deep that carry mesh weights (or weights unknown).
        private static void AddTinyTips(PhysBoneInfo p, List<Transform> leaves, HashSet<Transform> weighted, bool weightsKnown,
            List<CleanFinding> into)
        {
            VRCPhysBoneBase pb = p.component;
            string addon = SafetyChecks.AddonBlocker(p.addonLabel, p.isAddon);
            float radius = Mathf.Max(0f, pb.radius) * Mathf.Max(1f, CurveMax(pb.radiusCurve)) * MaxScale(p.chainRoot);
            if (radius > TinyRadius)
                return;
            var tips = new List<Transform>();
            foreach (Transform t in leaves)
                if (Depth(t, p.chainRoot) >= 3 && (!weightsKnown || weighted.Contains(t)))
                    tips.Add(t);
            if (tips.Count == 0)
                return;
            into.Add(new CleanFinding
            {
                rule = CleanRule.TinyTips, ask = true, key = "tips:" + pb.GetInstanceID(), pb = pb,
                name = p.DisplayName, path = p.objectPath, pingTarget = pb.gameObject,
                ignore = tips, ignoredCount = tips.Count,
                action = string.Format(CultureInfo.InvariantCulture, "stop {0} swinging (radius {1:0.###})", Count(tips.Count, "tip", "tips"), radius),
                blocked = addon
            });
        }
    }
}

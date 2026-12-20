using System.Collections.Generic;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // The geometry part of CleanFinder (moved out of CleanFinder.cs, unchanged): chain transforms, Reach, LimbAnchors, Gap,
    // HiddenChain, ZeroScale, ColliderLever, Segment, Contains, MaxScale. Shared by the Clean rules, ColliderHelper and BodyFit.
    internal static partial class CleanFinder
    {
        // t is another PhysBone's chain root, or under one, inside this chain.
        private static bool UnderOtherRoot(Transform t, Transform root, HashSet<Transform> pbRoots)
        {
            for (Transform p = t; p != null && p != root; p = p.parent)
                if (pbRoots.Contains(p))
                    return true;
            return false;
        }

        private static int Depth(Transform t, Transform root)
        {
            int depth = 0;
            for (Transform p = t; p != null && p != root; p = p.parent)
                depth++;
            return depth;
        }

        // The transforms the PhysBone moves: the chain root and its children, minus ignored ones (and, with
        // Ignore Other PhysBones, the chains of other PhysBones). The same rules as the scan.
        internal static List<Transform> ChainTransforms(VRCPhysBoneBase pb, Transform root, HashSet<Transform> pbRoots)
        {
            var ignored = new HashSet<Transform>();
            if (pb.ignoreTransforms != null)
                foreach (Transform t in pb.ignoreTransforms)
                    if (t != null)
                        ignored.Add(t);
            var list = new List<Transform>();
            if (ignored.Contains(root))
                return list;
            var stack = new Stack<Transform>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                Transform t = stack.Pop();
                list.Add(t);
                for (int i = 0; i < t.childCount; i++)
                {
                    Transform child = t.GetChild(i);
                    if (ignored.Contains(child) || (pb.ignoreOtherPhysBones && pbRoots.Contains(child)))
                        continue;
                    stack.Push(child);
                }
            }
            return list;
        }

        // How far from the chain root any part of the chain can get: the farthest bone (or endpoint) x (1 + Max Stretch),
        // plus the PhysBone radius, plus a 10% margin. World units.
        internal static float Reach(VRCPhysBoneBase pb, Transform root, List<Transform> chain)
        {
            var chainSet = new HashSet<Transform>(chain);
            float length = 0f;
            foreach (Transform t in chain)
            {
                length = Mathf.Max(length, Vector3.Distance(root.position, t.position));
                if (pb.endpointPosition != Vector3.zero)
                {
                    bool leaf = true;
                    for (int i = 0; i < t.childCount; i++)
                        if (chainSet.Contains(t.GetChild(i))) { leaf = false; break; }
                    if (leaf)
                        length = Mathf.Max(length, Vector3.Distance(root.position, t.TransformPoint(pb.endpointPosition)));
                }
            }
            float stretch = Mathf.Max(0f, pb.maxStretch) * Mathf.Max(1f, CurveMax(pb.maxStretchCurve));
            float radius = Mathf.Max(0f, pb.radius) * Mathf.Max(1f, CurveMax(pb.radiusCurve)) * MaxScale(root);
            return (length * (1f + stretch) + radius) * ReachMargin;
        }

        // Limbs move: every Humanoid arm / leg bone (fingers and toes too) -> the bone the limb turns around (upper arm,
        // upper leg). A collider or chain on a limb can be anywhere within the limb's length of that bone, whatever the pose.
        internal static Dictionary<Transform, Transform> LimbAnchors(GameObject avatar)
        {
            var map = new Dictionary<Transform, Transform>();
            Animator animator = avatar != null ? avatar.GetComponent<Animator>() : null;
            if (animator == null || !animator.isHuman)
                return map;
            foreach (HumanBodyBones b in System.Enum.GetValues(typeof(HumanBodyBones)))
            {
                if (b == HumanBodyBones.LastBone)
                    continue;
                string n = b.ToString();
                HumanBodyBones root;
                if (n.StartsWith("Left") && (n.Contains("Arm") || n.Contains("Hand") || n.Contains("Thumb") || n.Contains("Index") ||
                                             n.Contains("Middle") || n.Contains("Ring") || n.Contains("Little")))
                    root = HumanBodyBones.LeftUpperArm;
                else if (n.StartsWith("Right") && (n.Contains("Arm") || n.Contains("Hand") || n.Contains("Thumb") || n.Contains("Index") ||
                                                   n.Contains("Middle") || n.Contains("Ring") || n.Contains("Little")))
                    root = HumanBodyBones.RightUpperArm;
                else if (n.StartsWith("Left") && (n.Contains("Leg") || n.Contains("Foot") || n.Contains("Toes")))
                    root = HumanBodyBones.LeftUpperLeg;
                else if (n.StartsWith("Right") && (n.Contains("Leg") || n.Contains("Foot") || n.Contains("Toes")))
                    root = HumanBodyBones.RightUpperLeg;
                else
                    continue;
                Transform t = animator.GetBoneTransform(b), anchor = animator.GetBoneTransform(root);
                if (t != null && anchor != null && !map.ContainsKey(t))
                    map[t] = anchor;
            }
            return map;
        }

        private static Transform AnchorOf(Transform t, Dictionary<Transform, Transform> limbs)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                Transform anchor;
                if (limbs.TryGetValue(p, out anchor))
                    return anchor;
            }
            return null;
        }

        // How close the collider's surface can get to the chain root (negative = overlaps): the smaller of the gap in the
        // current pose and the gap with the limbs moving (a hand collider far from the hair in T-pose touches it with the arm
        // up). limbMoves: only the moving limbs bring it this close.
        internal static float Gap(VRCPhysBoneColliderBase c, Transform bone, Transform chainRoot, Dictionary<Transform, Transform> limbs, out bool limbMoves)
        {
            return Gap(ColliderLever(c, bone), bone, chainRoot, limbs, out limbMoves);
        }

        // The same for a shape that is no collider yet (a fitted body part): world segment a-b with radius r on 'bone'.
        internal static float Gap(Vector3 a, Vector3 b, float r, Transform bone, Transform chainRoot, Dictionary<Transform, Transform> limbs, out bool limbMoves)
        {
            float lever = Mathf.Max(Vector3.Distance(bone.position, a), Vector3.Distance(bone.position, b)) + r;
            return Gap(lever, bone, chainRoot, limbs, out limbMoves);
        }

        private static float Gap(float lever, Transform bone, Transform chainRoot, Dictionary<Transform, Transform> limbs, out bool limbMoves)
        {
            float now = Vector3.Distance(bone.position, chainRoot.position) - lever;
            limbMoves = false;
            Transform ca = limbs != null ? AnchorOf(bone, limbs) : null;
            Transform ra = limbs != null ? AnchorOf(chainRoot, limbs) : null;
            if (ca == null && ra == null)
                return now;
            Vector3 cp = ca != null ? ca.position : bone.position;
            float cr = (ca != null ? Vector3.Distance(ca.position, bone.position) : 0f) + lever;
            Vector3 rp = ra != null ? ra.position : chainRoot.position;
            float rr = ra != null ? Vector3.Distance(ra.position, chainRoot.position) : 0f;
            float moving = Vector3.Distance(cp, rp) - cr - rr;
            if (moving < now - 0.0001f)
            {
                limbMoves = true;
                return moving;
            }
            return now;
        }

        // Why the chain can't be measured in the current pose, or null. Creators hide hairstyles and outfits by scaling their
        // bones to 0 (Snezha's ponytail and dreads): the chain then has no length and every collider looks out of reach.
        internal static string HiddenChain(Transform root, List<Transform> chain)
        {
            if (root == null)
                return null;
            if (ZeroScale(root))
                return "scaled to 0 now (hidden by a toggle?)";
            if (chain != null && chain.Count > 1 && chain.TrueForAll(t => t == null || (t.position - root.position).sqrMagnitude < 1e-8f))
                return "its bones are all at one point now";
            return null;
        }

        internal static bool ZeroScale(Transform t)
        {
            Vector3 s = t.lossyScale;
            return Mathf.Min(Mathf.Abs(s.x), Mathf.Min(Mathf.Abs(s.y), Mathf.Abs(s.z))) < 0.0001f;
        }

        // How far the collider's surface reaches from its bone (so a collider that turns around its bone, like a leg, is still covered).
        internal static float ColliderLever(VRCPhysBoneColliderBase c, Transform bone)
        {
            Vector3 a, b;
            float r;
            Segment(c, bone, out a, out b, out r);
            return Mathf.Max(Vector3.Distance(bone.position, a), Vector3.Distance(bone.position, b)) + r;
        }

        // A sphere or capsule as a segment (a = b for a sphere) and a radius, in world space.
        internal static void Segment(VRCPhysBoneColliderBase c, Transform bone, out Vector3 a, out Vector3 b, out float r)
        {
            float scale = MaxScale(bone);
            Vector3 center = bone.TransformPoint(c.position);
            r = Mathf.Max(0f, c.radius) * scale;
            if (c.shapeType == VRCPhysBoneColliderBase.ShapeType.Capsule)
            {
                float half = Mathf.Max(0f, c.height * scale * 0.5f - r);
                Vector3 axis = bone.rotation * c.rotation * Vector3.up;
                a = center + axis * half;
                b = center - axis * half;
            }
            else
            {
                a = center;
                b = center;
            }
        }

        // Inner is fully inside outer: same bone, both sphere/capsule, neither Inside Bounds, and both ends of inner's segment
        // (with its radius) inside outer.
        internal static bool Contains(VRCPhysBoneColliderBase outer, VRCPhysBoneColliderBase inner)
        {
            if (outer.insideBounds || inner.insideBounds)
                return false;
            if (outer.shapeType == VRCPhysBoneColliderBase.ShapeType.Plane || inner.shapeType == VRCPhysBoneColliderBase.ShapeType.Plane)
                return false;
            Transform bone = outer.GetRootTransform();
            if (bone == null || bone != inner.GetRootTransform() || ZeroScale(bone))
                return false; // A bone scaled to 0 shrinks every collider on it to a point: nothing to compare.
            Vector3 oa, ob, ia, ib;
            float orad, irad;
            Segment(outer, bone, out oa, out ob, out orad);
            Segment(inner, bone, out ia, out ib, out irad);
            return Contains(oa, ob, orad, ia, ib, irad);
        }

        // World space: the inner segment (with its radius) lies inside the outer one.
        internal static bool Contains(Vector3 oa, Vector3 ob, float orad, Vector3 ia, Vector3 ib, float irad)
        {
            const float epsilon = 0.0001f;
            return DistanceToSegment(ia, oa, ob) + irad <= orad + epsilon && DistanceToSegment(ib, oa, ob) + irad <= orad + epsilon;
        }

        private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float len = ab.sqrMagnitude;
            if (len < 1e-10f)
                return Vector3.Distance(p, a);
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len);
            return Vector3.Distance(p, a + ab * t);
        }

        internal static float MaxScale(Transform t)
        {
            Vector3 s = t.lossyScale;
            return Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)));
        }

        private static float CurveMax(AnimationCurve curve)
        {
            if (curve == null || curve.length == 0)
                return 1f;
            float max = 0f;
            foreach (Keyframe k in curve.keys)
                max = Mathf.Max(max, k.value);
            return max;
        }
    }
}

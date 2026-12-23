using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Scans one avatar for PhysBones and colliders. Read only: it never changes the avatar.
    // The numbers come from two sources: the VRChat SDK (AvatarScannerSdk.cs, the source of truth)
    // and the Component Tweak formula in this file (a self-check and the fallback).
    internal static partial class AvatarScanner
    {
        public static ScanResult Scan(GameObject avatar)
        {
            var result = new ScanResult { avatar = avatar };
            if (avatar == null)
                return result;

            ScanFormula(avatar, result);
            ApplySdk(avatar, result);
            ApplyLinks(avatar, result);
            FinishColliderShares(result);
            return result;
        }

        // ---------------------------------------------------------- CT formula

        private static void ScanFormula(GameObject avatar, ScanResult result)
        {
            VRCPhysBoneBase[] bones = avatar.GetComponentsInChildren<VRCPhysBoneBase>(true);
            VRCPhysBoneColliderBase[] colliders = avatar.GetComponentsInChildren<VRCPhysBoneColliderBase>(true);

            Dictionary<VRCPhysBoneColliderBase, ColliderInfo> colliderMap = ScanFormulaColliders(avatar, colliders, result);

            // VRChat counts every collider with Global Collision on as used, even when no PhysBone lists it.
            var allColliderUnion = new HashSet<VRCPhysBoneColliderBase>();
            foreach (ColliderInfo ci in result.colliders)
                if (ci.isGlobal)
                    allColliderUnion.Add(ci.component);

            HashSet<Transform> pbRoots = PhysBoneRoots(bones);

            foreach (VRCPhysBoneBase pb in bones)
            {
                if (pb == null || IsEditorOnly(pb, avatar))
                    continue;
                PhysBoneInfo info = ScanFormulaPhysBone(pb, avatar, pbRoots, colliderMap, allColliderUnion, result);
                result.physBones.Add(info);
                result.estTransforms += info.estTransforms;
                result.estChecks += info.estChecks;
            }

            result.estComponents = result.physBones.Count;
            result.estColliders = allColliderUnion.Count;
        }

        // One ColliderInfo per collider of the avatar (not EditorOnly), added to result.colliders; the map finds it by component.
        private static Dictionary<VRCPhysBoneColliderBase, ColliderInfo> ScanFormulaColliders(GameObject avatar,
            VRCPhysBoneColliderBase[] colliders, ScanResult result)
        {
            var colliderMap = new Dictionary<VRCPhysBoneColliderBase, ColliderInfo>();
            foreach (VRCPhysBoneColliderBase c in colliders)
            {
                if (c == null || IsEditorOnly(c, avatar))
                    continue;
                Transform root = c.GetRootTransform();
                var info = new ColliderInfo
                {
                    component = c,
                    rootTransform = root,
                    objectPath = PathOf(c.transform, avatar),
                    shape = c.shapeType,
                    radius = c.radius,
                    height = c.height,
                    insideBounds = c.insideBounds,
                    isGlobal = c.globalCollision != VRCPhysBoneBase.AdvancedBool.False // "Other" is global too, as the SDK counts it
                };
                colliderMap[c] = info;
                result.colliders.Add(info);
            }
            return colliderMap;
        }

        // Roots of all PhysBones: with Ignore Other PhysBones a chain stops where another PhysBone starts.
        private static HashSet<Transform> PhysBoneRoots(VRCPhysBoneBase[] bones)
        {
            var pbRoots = new HashSet<Transform>();
            foreach (VRCPhysBoneBase other in bones)
            {
                if (other == null)
                    continue;
                Transform otherRoot = other.GetRootTransform();
                if (otherRoot != null)
                    pbRoots.Add(otherRoot);
            }
            return pbRoots;
        }

        // The formula numbers of one PhysBone: chain, collider slots, estimate, and its links to the colliders.
        private static PhysBoneInfo ScanFormulaPhysBone(VRCPhysBoneBase pb, GameObject avatar, HashSet<Transform> pbRoots,
            Dictionary<VRCPhysBoneColliderBase, ColliderInfo> colliderMap, HashSet<VRCPhysBoneColliderBase> allColliderUnion,
            ScanResult result)
        {
            Transform chainRoot = pb.GetRootTransform();
            var info = new PhysBoneInfo
            {
                component = pb,
                chainRoot = chainRoot,
                bonePath = chainRoot != null ? PathOf(chainRoot, avatar) : "",
                objectPath = PathOf(pb.transform, avatar),
                radius = pb.radius,
                allowGrab = AdvancedText(pb.allowGrabbing),
                allowPose = AdvancedText(pb.allowPosing),
                isAnimated = pb.isAnimated,
                enabled = pb.enabled,
                activeInHierarchy = pb.gameObject.activeInHierarchy
            };

            CountChain(pb, chainRoot, pbRoots, out int transforms, out int rootChildrenNotIgnored, out int tips);
            List<VRCPhysBoneColliderBase> distinct = CountColliderSlots(pb, info, out int colliderSlots);
            SetFormulaEstimate(pb, info, transforms, rootChildrenNotIgnored, tips, distinct.Count, colliderSlots);
            LinkFormulaColliders(info, distinct, avatar, colliderMap, allColliderUnion, result);
            return info;
        }

        // Transforms: the chain root plus every descendant, minus each ignored transform and its subtree.
        // Disabled components and inactive objects still count (the SDK counts them too).
        private static void CountChain(VRCPhysBoneBase pb, Transform chainRoot, HashSet<Transform> pbRoots,
            out int transforms, out int rootChildrenNotIgnored, out int tips)
        {
            var ignored = new HashSet<Transform>();
            if (pb.ignoreTransforms != null)
                foreach (Transform t in pb.ignoreTransforms)
                    if (t != null)
                        ignored.Add(t);

            transforms = 0;
            rootChildrenNotIgnored = 0;
            tips = 0;   // bones without a (not ignored) child
            if (chainRoot != null)
            {
                var stack = new Stack<Transform>();
                if (!ignored.Contains(chainRoot))
                    stack.Push(chainRoot);
                while (stack.Count > 0)
                {
                    Transform t = stack.Pop();
                    transforms++;
                    int kids = 0;
                    for (int i = 0; i < t.childCount; i++)
                    {
                        Transform child = t.GetChild(i);
                        if (ignored.Contains(child))
                            continue;
                        if (pb.ignoreOtherPhysBones && pbRoots.Contains(child))
                            continue;
                        if (t == chainRoot)
                            rootChildrenNotIgnored++;
                        kids++;
                        stack.Push(child);
                    }
                    if (kids == 0)
                        tips++;
                }
            }
        }

        // Colliders: distinct, non-null entries. Empty slots do not count but are reported (info.nullColliderSlots).
        private static List<VRCPhysBoneColliderBase> CountColliderSlots(VRCPhysBoneBase pb, PhysBoneInfo info, out int colliderSlots)
        {
            var distinct = new List<VRCPhysBoneColliderBase>();
            colliderSlots = 0;   // filled slots, a collider listed twice counts twice (the SDK does too)
            if (pb.colliders != null)
                foreach (VRCPhysBoneColliderBase c in pb.colliders)
                {
                    if (c == null)
                    {
                        info.nullColliderSlots++;
                        continue;
                    }
                    colliderSlots++;
                    if (!distinct.Contains(c))
                        distinct.Add(c);
                }
            return distinct;
        }

        // Checks = collision segments x filled collider slots. Segments: one per parent -> child link, one more per tip
        // when Endpoint Position is set, minus the root's links when the root has several children and Multi-Child
        // Type is Ignore. Matches the SDK on 138/138 PhysBones of the 4 test avatar copies (incl. 2-bone chains).
        private static void SetFormulaEstimate(VRCPhysBoneBase pb, PhysBoneInfo info, int transforms, int rootChildrenNotIgnored,
            int tips, int distinctColliders, int colliderSlots)
        {
            int segments = Mathf.Max(0, transforms - 1) + (pb.endpointPosition != Vector3.zero ? tips : 0);
            if (rootChildrenNotIgnored > 1 && pb.multiChildType == VRCPhysBoneBase.MultiChildType.Ignore)
                segments -= rootChildrenNotIgnored;
            info.segments = Mathf.Max(0, segments);
            info.estTransforms = transforms;
            info.estColliders = distinctColliders;
            info.estChecks = Mathf.Max(0, segments) * colliderSlots;

            // Until the SDK step runs, the display numbers are the estimate.
            info.transforms = info.estTransforms;
            info.colliders = info.estColliders;
            info.checks = info.estChecks;
        }

        // Links the PhysBone and its listed colliders both ways; a listed collider not in the map gives a warning.
        private static void LinkFormulaColliders(PhysBoneInfo info, List<VRCPhysBoneColliderBase> distinct, GameObject avatar,
            Dictionary<VRCPhysBoneColliderBase, ColliderInfo> colliderMap, HashSet<VRCPhysBoneColliderBase> allColliderUnion,
            ScanResult result)
        {
            foreach (VRCPhysBoneColliderBase c in distinct)
            {
                allColliderUnion.Add(c);
                ColliderInfo ci;
                if (colliderMap.TryGetValue(c, out ci))
                {
                    info.colliderInfos.Add(ci);
                    ci.users.Add(info);
                }
                else
                {
                    // A listed collider outside the avatar (or EditorOnly) is not in the colliders list and is not counted.
                    bool underAvatar = c.transform.IsChildOf(avatar.transform);
                    result.warnings.Add(info.DisplayName + " lists the collider \"" + c.name + "\" that is " +
                        (underAvatar ? "EditorOnly (VRChat removes it at upload)." : "outside the avatar."));
                }
            }
        }

        // The checks each collider adds: the sum over its users of (checks / colliders of that user).
        private static void FinishColliderShares(ScanResult result)
        {
            foreach (ColliderInfo c in result.colliders)
            {
                int sum = 0;
                foreach (PhysBoneInfo user in c.users)
                    if (user.colliders > 0)
                        sum += user.checks / user.colliders;
                c.checksAdded = sum;
            }
        }

        // ------------------------------------------------------------- helpers

        // Same as the SDK: a component under an object tagged EditorOnly is ignored.
        internal static bool IsEditorOnly(Component component, GameObject avatar)
        {
            if (component == null)
                return false;
            Transform t = component.transform;
            Transform stop = avatar != null ? avatar.transform.parent : null;
            while (t != null && t != stop)
            {
                if (t.CompareTag("EditorOnly"))
                    return true;
                t = t.parent;
            }
            return false;
        }

        // Path relative to the avatar root; the avatar root itself is "".
        internal static string PathOf(Transform t, GameObject avatar) => AvatarDescriptorUtility.PathOf(t, avatar);

        private static string AdvancedText(VRCPhysBoneBase.AdvancedBool value)
        {
            switch (value)
            {
                case VRCPhysBoneBase.AdvancedBool.True: return "On";
                case VRCPhysBoneBase.AdvancedBool.False: return "Off";
                default: return "Other";
            }
        }
    }
}

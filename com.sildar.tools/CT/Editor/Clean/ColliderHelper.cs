using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Collider helper (M4c): one PhysBone at a time. For every collider in its list: can the chain reach it, is it inside
    // another collider of the list, and how many checks it costs. Uses the same reach math as the Clean rules.
    internal sealed class ChainCollider
    {
        public ColliderInfo info;
        public float gap;            // Distance from the chain root to the nearest the collider can get (negative = overlaps).
        public bool movesWithChain;  // The collider sits on a bone of the chain itself (always in reach).
        public string insideOf;      // Name of the collider it is fully inside, or null.
        public int checks;           // Checks this collider costs in this PhysBone.
        public bool suggestDrop;     // Unreachable or redundant.
        public bool hidden;          // Its bone is scaled to 0 now: its size can't be judged.
        public bool chainHidden;     // The chain is hidden now: reach can't be judged.
        public bool limbMoves;       // Only a moving arm / leg brings it this close (out of reach in this pose).
        public bool sameAs;          // insideOf is an almost identical collider (each inside the other): this copy can go.
        public bool switched;        // A toggle switches the collider or the chain: judged in today's state.

        public string Note(float reach)
        {
            return NoteText(reach) + (switched && !movesWithChain && !hidden && !chainHidden ? " (switched by a toggle: judged as it is now)" : "");
        }

        private string NoteText(float reach)
        {
            if (movesWithChain) return "moves with the chain";
            if (hidden) return "hidden now (scaled to 0)";
            if (chainHidden) return "can't judge (chain hidden)";
            if (insideOf != null) return (sameAs ? "same as '" : "inside '") + insideOf + "'";
            if (gap > reach) return string.Format(System.Globalization.CultureInfo.InvariantCulture, "out of reach ({0:0.00} m away)", gap);
            if (limbMoves) return "in reach when the arm / leg moves";
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, gap <= 0f ? "close to the chain" : "in reach ({0:0.00} m away)", gap);
        }
    }

    internal sealed class ChainAnalysis
    {
        public PhysBoneInfo pb;
        public List<Transform> chain = new List<Transform>();
        public float reach;
        public string hidden;        // Why the chain can't be measured now (scaled to 0), or null.
        public readonly List<ChainCollider> colliders = new List<ChainCollider>();
        // Checks of list entries that have no row (an EditorOnly collider, one outside the avatar): they always stay (audit COL-3).
        public int otherChecks;
    }

    internal static class ColliderHelper
    {
        internal const string UndoName = "Component Tweak: Collider Helper";

        private static readonly System.Text.RegularExpressions.Regex SideToken = new System.Text.RegularExpressions.Regex(
            // Whole words only (audit COL-6: "Upright" / "Bright" are not sides). "Left" / "Right" may also start a camelCase word
            // ("HairLeft", "RightHand"); "left" / "right" need a non-letter around them.
            @"(?<=^|[^A-Za-z])([LR])(?=$|[^A-Za-z])" +
            @"|(?<=^|[^A-Za-z]|[a-z])(Left|Right)(?=$|[^a-z])" +
            @"|(?<=^|[^A-Za-z])(left|right)(?=$|[^a-z])" +
            @"|(?<=^|[^A-Za-z])(LEFT|RIGHT)(?=$|[^A-Za-z])");

        // The left / right twin of a name (Skirt_L <-> Skirt_R, Hand.L, Ear Left <-> Ear Right), or null when it has no side.
        internal static string MirrorName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            bool changed = false;
            string mirrored = SideToken.Replace(name, m =>
            {
                changed = true;
                switch (m.Value)
                {
                    case "L": return "R";
                    case "R": return "L";
                    case "Left": return "Right";
                    case "Right": return "Left";
                    case "left": return "right";
                    case "right": return "left";
                    case "LEFT": return "RIGHT";
                    default: return "LEFT";
                }
            });
            return changed ? mirrored : null;
        }

        // The colliders of `twin` that mirror `dropped` (same name with the side swapped; a collider without a side, like the
        // chest, is the same one when the twin lists it too).
        internal static List<VRCPhysBoneColliderBase> MirrorDrops(IEnumerable<VRCPhysBoneColliderBase> dropped, PhysBoneInfo twin)
        {
            var result = new List<VRCPhysBoneColliderBase>();
            if (twin == null)
                return result;
            foreach (VRCPhysBoneColliderBase c in dropped)
            {
                if (c == null)
                    continue;
                string target = MirrorName(c.name);
                foreach (ColliderInfo ci in twin.colliderInfos)
                    if (ci.component != null && !result.Contains(ci.component) &&
                        (target != null ? ci.component.name == target : ci.component == c))
                    {
                        result.Add(ci.component);
                        break;
                    }
            }
            return result;
        }

        internal static ChainAnalysis Analyze(ScanResult scan, PhysBoneInfo p)
        {
            var result = new ChainAnalysis { pb = p };
            if (scan == null || p == null || p.component == null || p.chainRoot == null)
                return result;
            var pbRoots = new HashSet<Transform>();
            foreach (PhysBoneInfo other in scan.physBones)
                if (other.chainRoot != null)
                    pbRoots.Add(other.chainRoot);
            result.chain = CleanFinder.ChainTransforms(p.component, p.chainRoot, pbRoots);
            result.reach = CleanFinder.Reach(p.component, p.chainRoot, result.chain);
            result.hidden = CleanFinder.HiddenChain(p.chainRoot, result.chain);
            var chainSet = new HashSet<Transform>(result.chain);
            Dictionary<Transform, Transform> limbs = CleanFinder.LimbAnchors(scan.avatar);
            // Checks = segments x filled slots, so one slot costs 'segments' checks; a collider listed twice costs twice.
            var slotsOf = new Dictionary<VRCPhysBoneColliderBase, int>();
            int slots = 0;
            if (p.component.colliders != null)
                foreach (VRCPhysBoneColliderBase entry in p.component.colliders)
                {
                    if (entry == null)
                        continue;
                    slots++;
                    int n;
                    slotsOf.TryGetValue(entry, out n);
                    slotsOf[entry] = n + 1;
                }
            int segments = slots > 0 ? p.checks / slots : 0;
            // An outer collider that a toggle, an animation or an add-on can switch off is not always there (audit COL-2).
            SafetyChecks safety = SafetyChecks.For(scan);

            foreach (ColliderInfo ci in p.colliderInfos)
            {
                VRCPhysBoneColliderBase c = ci.component;
                if (c == null)
                    continue;
                int count;
                slotsOf.TryGetValue(c, out count);
                var row = new ChainCollider { info = ci, checks = segments * Mathf.Max(1, count) };
                Transform bone = c.GetRootTransform();
                if (bone == null || chainSet.Contains(bone) || bone.IsChildOf(p.chainRoot))
                    row.movesWithChain = true;
                else if (c.insideBounds || c.shapeType == VRCPhysBoneColliderBase.ShapeType.Plane)
                    row.gap = 0f; // Inside Bounds and planes are never suggested.
                else
                    row.gap = CleanFinder.Gap(c, bone, p.chainRoot, limbs, out row.limbMoves);

                // Inside another collider; two near-identical ones (each inside the other): the later one in the list goes.
                for (int o = 0; o < p.colliderInfos.Count; o++)
                {
                    ColliderInfo outer = p.colliderInfos[o];
                    if (outer == ci || outer.component == null || !CleanFinder.Contains(outer.component, c))
                        continue;
                    if (safety.ColliderBlocker(outer, true) != null)
                        continue; // the outer one can be switched off: the inner one is then the only collider there
                    bool both = CleanFinder.Contains(c, outer.component);
                    if (both && o > p.colliderInfos.IndexOf(ci))
                        continue;
                    row.insideOf = outer.component.name;
                    row.sameAs = both;
                    break;
                }
                row.switched = ci.ttUsers.Count > 0 || p.ttUsers.Count > 0 || p.isAnimated;

                bool special = c.insideBounds || c.shapeType == VRCPhysBoneColliderBase.ShapeType.Plane;
                row.hidden = !row.movesWithChain && bone != null && CleanFinder.ZeroScale(bone);
                row.chainHidden = result.hidden != null;
                row.suggestDrop = !row.movesWithChain && !special && !row.hidden &&
                                  ((!row.chainHidden && row.gap > result.reach) || row.insideOf != null);
                result.colliders.Add(row);
            }
            int rowChecks = 0;
            foreach (ChainCollider r in result.colliders)
                rowChecks += r.checks;
            result.otherChecks = Mathf.Max(0, p.checks - rowChecks);
            return result;
        }

        // Every suggestion of the whole avatar ("Apply all suggestions" of the Colliders tab): for each PhysBone, the colliders
        // Balance By PhysBone would uncheck (out of reach, or inside another collider of its list). Add-on PhysBones are skipped,
        // and so are chains or colliders hidden now (they are never suggested) and rows a toggle or an animation switches
        // (judged in today's pose only: check those one by one in Balance; dcain, 2026-11-11). As Clean findings,
        // so Cleaner.Apply removes them all as ONE Undo step with one Change history entry.
        internal static List<CleanFinding> AllSuggestions(ScanResult scan)
        {
            var result = new List<CleanFinding>();
            if (scan == null)
                return result;
            foreach (PhysBoneInfo p in scan.physBones)
            {
                if (p.component == null || p.colliders == 0 || SafetyChecks.AddonBlocker(p.addonLabel, p.isAddon) != null)
                    continue;
                ChainAnalysis a = Analyze(scan, p);
                foreach (ChainCollider row in a.colliders)
                {
                    if (!row.suggestDrop || row.switched || row.info.component == null)
                        continue;
                    bool inside = row.insideOf != null;
                    result.Add(new CleanFinding
                    {
                        rule = inside ? CleanRule.RedundantCollider : CleanRule.UnreachableCollider, ask = true,
                        key = "balance:" + p.component.GetInstanceID() + ":" + row.info.component.GetInstanceID(),
                        pb = p.component, collider = row.info.component,
                        name = p.DisplayName + " / " + row.info.DisplayName, path = p.objectPath + "  ->  " + row.info.objectPath,
                        pingTarget = row.info.component.gameObject,
                        action = "remove from " + p.DisplayName + "'s list (" + row.Note(a.reach) + ")"
                    });
                }
            }
            return result;
        }

        // Removes the given colliders from the PhysBone's list as one Undo step. Returns how many entries were removed.
        // The change is also written to the Change history of the data asset, in the same Undo step.
        internal static int Apply(VRCPhysBoneBase pb, ICollection<VRCPhysBoneColliderBase> drop, ComponentTweakProjectData data, string summary)
        {
            if (pb == null || pb.colliders == null || drop.Count == 0)
                return 0;
            int group = Sildar.ToggleTweak.Editor.UndoGroup.Begin(UndoName);
            Undo.RecordObject(pb, UndoName);
            var names = new List<string>();
            foreach (VRCPhysBoneColliderBase c in drop)
                if (c != null)
                    names.Add(c.name);
            int removed = pb.colliders.RemoveAll(c => c != null && drop.Contains(c));
            EditorUtility.SetDirty(pb);
            PrefabUtility.RecordPrefabInstancePropertyModifications(pb);
            if (removed > 0)
                Cleaner.SaveReport(data, new List<string> { pb.name + ": removed from the list: " + string.Join(", ", names.ToArray()) }, summary, UndoName);
            Undo.CollapseUndoOperations(group);
            return removed;
        }

        // Collider users: removes one collider from the lists of several PhysBones as one Undo step and one Clean report.
        // Returns how many list entries were removed.
        internal static int RemoveFromLists(VRCPhysBoneColliderBase collider, ICollection<VRCPhysBoneBase> pbs, ComponentTweakProjectData data, string summary)
        {
            if (collider == null || pbs.Count == 0)
                return 0;
            int group = Sildar.ToggleTweak.Editor.UndoGroup.Begin(UndoName);
            var lines = new List<string>();
            int removed = 0;
            foreach (VRCPhysBoneBase pb in pbs)
            {
                if (pb == null || pb.colliders == null)
                    continue;
                Undo.RecordObject(pb, UndoName);
                int n = pb.colliders.RemoveAll(c => c == collider);
                if (n == 0)
                    continue;
                removed += n;
                EditorUtility.SetDirty(pb);
                PrefabUtility.RecordPrefabInstancePropertyModifications(pb);
                lines.Add(pb.name + ": removed from the list: " + collider.name);
            }
            if (removed > 0)
                Cleaner.SaveReport(data, lines, summary, UndoName);
            Undo.CollapseUndoOperations(group);
            return removed;
        }

        // ------------------------------------------------------------ Scene view drawing

        internal static void Draw(ChainAnalysis a, ICollection<VRCPhysBoneColliderBase> drop)
        {
            if (a == null || a.pb == null || a.pb.chainRoot == null)
                return;
            Vector3 root = a.pb.chainRoot.position;
            Handles.color = CtStyle.HandleReach;
            DrawWireSphere(root, a.reach);
            Handles.Label(root, "  " + a.pb.DisplayName + " reach");

            foreach (ChainCollider row in a.colliders)
            {
                VRCPhysBoneColliderBase c = row.info.component;
                if (c == null)
                    continue;
                Transform bone = c.GetRootTransform();
                if (bone == null)
                    continue;
                bool dropped = drop.Contains(c);
                Handles.color = dropped ? CtStyle.HandleDrop : CtStyle.HandleOk;
                if (c.shapeType == VRCPhysBoneColliderBase.ShapeType.Plane)
                {
                    Vector3 center = bone.TransformPoint(c.position);
                    Vector3 normal = bone.rotation * c.rotation * Vector3.up;
                    Handles.DrawWireDisc(center, normal, 0.1f);
                    continue;
                }
                Vector3 pa, pb2;
                float r;
                CleanFinder.Segment(c, bone, out pa, out pb2, out r);
                DrawWireSphere(pa, r);
                if (pa != pb2)
                {
                    DrawWireSphere(pb2, r);
                    Handles.DrawLine(pa, pb2);
                }
                Handles.Label((pa + pb2) * 0.5f, "  " + c.name + (dropped ? " (drop)" : ""));
            }
        }

        private static void DrawWireSphere(Vector3 center, float radius)
        {
            if (radius <= 0f)
                return;
            Handles.DrawWireDisc(center, Vector3.up, radius);
            Handles.DrawWireDisc(center, Vector3.right, radius);
            Handles.DrawWireDisc(center, Vector3.forward, radius);
        }

        // A sphere (a = b) or a capsule: the end spheres and four side lines (Body colliders preview).
        internal static void DrawCapsule(Vector3 a, Vector3 b, float radius)
        {
            DrawWireSphere(a, radius);
            if ((b - a).sqrMagnitude < 1e-10f)
                return;
            DrawWireSphere(b, radius);
            Vector3 axis = (b - a).normalized;
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized * radius;
            Vector3 side2 = Vector3.Cross(axis, side);
            Handles.DrawLine(a + side, b + side);
            Handles.DrawLine(a - side, b - side);
            Handles.DrawLine(a + side2, b + side2);
            Handles.DrawLine(a - side2, b - side2);
        }
    }
}

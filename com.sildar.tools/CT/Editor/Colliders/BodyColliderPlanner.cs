using System.Collections.Generic;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // "Make body colliders" P2 (plans/ct-body-colliders.md, never in git): which old colliders on the ticked body parts the new ones replace.
    // Read only. Replace = a sphere / capsule centred inside the new shape and at most 1.5 x as thick (a breast, butt or skirt
    // collider is off-centre or bigger and is kept); a body collider an earlier run made matches too, so running it again
    // replaces it. Blocked = SafetyChecks.ColliderBlocker or Global: it stays as it is. Auto (WantedParts): chains that want a
    // part and can reach it get the new collider added; a part no PhysBone uses is not made. P3 chains table: one cell per chain
    // and region (DefaultOn = the above) the user can uncheck (no new collider, replaced ones leave the list) or check (reach).
    // Boobs / Butt (2026-11-16): their own columns; a chain never gets a collider on its own bones (OwnBone).
    // P4 floor: its own column, never on by default; any chain without a floor plane can check it, and one plane "COL Floor"
    // at the avatar root is made, or a floor plane already named "COL Floor" is used again (an earlier run's, or a creator's
    // floor Organize named so): never two. Planes are never replaced or removed.
    // (The plan's first rule, "inside the new shape + 25 %", kept nearly every creator collider: limb capsules reach past the joints.)
    internal enum OldBodyState { Replace, Keep, Blocked }

    internal sealed class OldBodyCollider
    {
        public ColliderInfo col;
        public FitPart fit;
        public OldBodyState state;
        public string why;          // Keep / Blocked: the reason
        public int users, addonUsers;
    }

    internal sealed class BodyColliderPlan
    {
        public readonly List<OldBodyCollider> old = new List<OldBodyCollider>();
        // The PhysBones whose lists may change (add-on lists are never edited).
        public readonly HashSet<VRCPhysBoneBase> editable = new HashSet<VRCPhysBoneBase>();
        // Ticked part -> the chains that want it (WantedParts), can reach it and list no collider on it yet: Make adds the new
        // collider to their lists.
        public readonly Dictionary<BodyPart, List<PhysBoneInfo>> adds = new Dictionary<BodyPart, List<PhysBoneInfo>>();
        public BodyFitResult fit;
        // P3 chains table: the editable PhysBones by component, the checked parts each can reach (own side, not listed yet:
        // what a checked default-off cell gives it), and the cells the user set (chain -> region -> on). Unset = DefaultOn.
        public readonly Dictionary<VRCPhysBoneBase, PhysBoneInfo> info = new Dictionary<VRCPhysBoneBase, PhysBoneInfo>();
        public readonly Dictionary<PhysBoneInfo, List<BodyPart>> reach = new Dictionary<PhysBoneInfo, List<BodyPart>>();
        public Dictionary<VRCPhysBoneBase, Dictionary<string, bool>> cells = new Dictionary<VRCPhysBoneBase, Dictionary<string, bool>>();
        // P4: a floor plane already named "COL Floor" (an earlier run's, or a creator's floor after Organize), or null. Make
        // uses it again.
        public VRCPhysBoneColliderBase floor;
    }

    internal static class BodyColliderPlanner
    {
        internal const string NamePrefix = "COL ";
        // An old collider thicker than this x the fitted radius is another shape (a skirt or breast collider).
        internal const float MaxRadius = 1.5f;

        internal static string ColliderName(FitPart fp) { return NamePrefix + fp.name; }

        // human / chainRoots: as BodyFit (the tests pass them directly). cells: the chains table cells the user set (window
        // state; null = all at their default).
        internal static BodyColliderPlan Build(ScanResult scan, BodyFitResult fit, ICollection<BodyPart> ticked, SafetyChecks safety,
            Dictionary<Transform, HumanBodyBones> human, ICollection<Transform> chainRoots, ComponentTweakProjectData data = null,
            Dictionary<VRCPhysBoneBase, Dictionary<string, bool>> cells = null)
        {
            var plan = new BodyColliderPlan { fit = fit };
            if (cells != null)
                plan.cells = cells;
            if (scan == null || fit == null || fit.error != null || human == null)
                return plan;
            foreach (PhysBoneInfo p in scan.physBones)
                if (p.component != null && SafetyChecks.AddonBlocker(p.addonLabel, p.isAddon) == null)
                {
                    plan.editable.Add(p.component);
                    plan.info[p.component] = p;
                }

            Transform root = scan.avatar.transform;
            FitPart floorFit = fit.Get(BodyPart.Floor);
            foreach (ColliderInfo ci in scan.colliders)
            {
                VRCPhysBoneColliderBase c = ci.component;
                if (c != null && plan.floor == null && floorFit != null && IsFloorPlane(c, root)
                    && (c.name == ColliderName(floorFit) || c.GetRootTransform() == root))
                    plan.floor = c;
                if (c == null || c.insideBounds || c.shapeType == VRCPhysBoneColliderBase.ShapeType.Plane)
                    continue;
                Transform bone = c.GetRootTransform();
                int part = BodyFit.PartOfBone(bone, root, human, chainRoots);
                if (part < 0 || !ticked.Contains((BodyPart)part))
                    continue;
                FitPart fp = fit.Get((BodyPart)part);
                if (fp == null || !fp.ok || fp.bone == null)
                    continue;

                var row = new OldBodyCollider { col = ci, fit = fp };
                foreach (PhysBoneInfo u in ci.users)
                {
                    row.users++;
                    if (u.component != null && !plan.editable.Contains(u.component))
                        row.addonUsers++;
                }
                string blocked = safety != null ? safety.ColliderBlocker(ci, true) : null;
                if (blocked == null && ci.isGlobal)
                    blocked = "Global collider: it works on every PhysBone, listed or not.";
                if (blocked != null)
                {
                    row.state = OldBodyState.Blocked;
                    row.why = blocked;
                }
                // This tool's own collider for the part (an earlier Make's "COL <part>") is always replaced, also when a hand
                // edit moved the new shape away from it (dcain, 2026-11-16: Make again replaces the old one, never two).
                else if (c.name == ColliderName(fp) || Matches(c, bone, fp))
                    row.state = OldBodyState.Replace;
                else
                {
                    row.state = OldBodyState.Keep;
                    row.why = "Another shape (off-centre or much thicker): maybe a breast, butt or skirt collider. Check it to replace it anyway.";
                }
                plan.old.Add(row);
            }
            AddWanted(plan, scan, fit, ticked, human, chainRoots, data);
            return plan;
        }

        // A chain longer than this is long hair.
        internal const float LongHair = 0.25f;
        // Hair whose root is more than this in front of / behind the head's centre (metres) is front / back hair; between: side.
        private const float HeadZone = 0.02f;
        // A chain root more than this left or right of the avatar's middle (metres) only gets the parts of its own side.
        private const float SideZone = 0.03f;

        // The parts a chain usually needs (dcain's best setup, from the creators' own lists on the test avatars):
        // skirt / dress / tail -> hips + legs + feet, coat / cape / jacket -> (upper) chest + hips + upper legs, sleeve -> lower
        // arm + hand, breasts -> arms, hair: front and side -> head, side and back -> shoulders, long (>= 0.25 m) -> (upper) chest
        // + shoulders, long front / side -> upper arms + boobs. Skirt / dress / tail and coat also get the butt, coat the boobs
        // (2026-11-16). Others: none. Reach decides in the end (a short skirt never gets the
        // feet). ahead: how far the middle of the hair's bones is in front of the head's centre (NaN = unknown).
        internal static List<BodyPart> WantedParts(PhysBoneInfo p, float reach, string group, float ahead)
        {
            var parts = new List<BodyPart>();
            string n = p.DisplayName.ToLowerInvariant();
            if (group == "Hair")
            {
                bool front = ahead > HeadZone, back = ahead < -HeadZone, isLong = reach >= LongHair;
                if (!back)
                    parts.Add(BodyPart.Head);
                if (!front || isLong)
                    parts.AddRange(new[] { BodyPart.ShoulderL, BodyPart.ShoulderR });
                if (isLong)
                    parts.AddRange(new[] { BodyPart.UpperChest, BodyPart.Chest });
                if (isLong && !back)
                    parts.AddRange(new[] { BodyPart.UpperArmL, BodyPart.UpperArmR, BodyPart.BoobL, BodyPart.BoobR });
            }
            else if (group == "Boobs" || n.Contains("boob") || n.Contains("breast"))
                parts.AddRange(new[] { BodyPart.UpperArmL, BodyPart.UpperArmR, BodyPart.LowerArmL, BodyPart.LowerArmR });
            else if (n.Contains("skirt") || n.Contains("dress") || n.Contains("tail"))
                parts.AddRange(new[] { BodyPart.Hips, BodyPart.UpperLegL, BodyPart.UpperLegR, BodyPart.LowerLegL, BodyPart.LowerLegR,
                                       BodyPart.FootL, BodyPart.FootR, BodyPart.ButtL, BodyPart.ButtR });
            else if (n.Contains("coat") || n.Contains("cape") || n.Contains("jacket"))
                parts.AddRange(new[] { BodyPart.UpperChest, BodyPart.Chest, BodyPart.Hips, BodyPart.UpperLegL, BodyPart.UpperLegR,
                                       BodyPart.BoobL, BodyPart.BoobR, BodyPart.ButtL, BodyPart.ButtR });
            else if (n.Contains("sleeve"))
                parts.AddRange(new[] { BodyPart.LowerArmL, BodyPart.LowerArmR, BodyPart.HandL, BodyPart.HandR });
            return parts;
        }

        // Fills plan.adds: every editable chain that wants a ticked part, can reach its fitted shape (the reach rules of the
        // Collider helper; a moving arm / leg counts) and lists no collider on that part yet. A chain hidden now (scaled to 0 by
        // a toggle) can't be judged and is left as it is.
        private static void AddWanted(BodyColliderPlan plan, ScanResult scan, BodyFitResult fit, ICollection<BodyPart> ticked,
            Dictionary<Transform, HumanBodyBones> human, ICollection<Transform> chainRoots, ComponentTweakProjectData data)
        {
            Transform root = scan.avatar.transform;
            Dictionary<Transform, Transform> limbs = CleanFinder.LimbAnchors(scan.avatar);
            var pbRoots = new HashSet<Transform>();
            foreach (PhysBoneInfo p in scan.physBones)
                if (p.chainRoot != null)
                    pbRoots.Add(p.chainRoot);
            FitPart head = fit.Get(BodyPart.Head);
            // +1 when the avatar's left is +right (the left shoulder / upper arm tells).
            float leftSign = 1f;
            foreach (BodyPart lp in new[] { BodyPart.ShoulderL, BodyPart.UpperArmL, BodyPart.UpperLegL })
            {
                FitPart l = fit.Get(lp);
                if (l != null && l.bone != null)
                {
                    leftSign = Vector3.Dot(l.bone.position - root.position, root.right) >= 0f ? 1f : -1f;
                    break;
                }
            }
            var partOf = new Dictionary<VRCPhysBoneColliderBase, int>();
            foreach (PhysBoneInfo p in scan.physBones)
            {
                if (p.component == null || p.chainRoot == null || !plan.editable.Contains(p.component))
                    continue;
                List<Transform> chain = CleanFinder.ChainTransforms(p.component, p.chainRoot, pbRoots);
                if (CleanFinder.HiddenChain(p.chainRoot, chain) != null)
                    continue;
                float reach = CleanFinder.Reach(p.component, p.chainRoot, chain);
                // Where the chain hangs: the middle of its bones (a bang's root can sit behind the head's centre).
                Vector3 middle = Vector3.zero;
                foreach (Transform t in chain)
                    middle += t.position;
                middle /= Mathf.Max(1, chain.Count);
                float ahead = head != null && head.ok ? Vector3.Dot(middle - head.a, root.forward) : float.NaN;
                List<BodyPart> wanted = WantedParts(p, reach, KeywordGroups.GroupOf(p, data), ahead);
                // A chain on one side (a breast, side hair) only gets its own side's arm / shoulder / leg.
                float side = Vector3.Dot(middle - root.position, root.right) * leftSign;
                System.Predicate<BodyPart> otherSide = bp => side > SideZone ? BodyFit.Mirror(bp) != bp && !IsLeft(bp)
                                                           : side < -SideZone && IsLeft(bp);
                wanted.RemoveAll(otherSide);
                var listed = new HashSet<int>();
                if (p.component.colliders != null)
                    foreach (VRCPhysBoneColliderBase c in p.component.colliders)
                    {
                        if (c == null)
                            continue;
                        int lp;
                        if (!partOf.TryGetValue(c, out lp))
                            partOf[c] = lp = IsFloorPlane(c, root) ? (int)BodyPart.Floor
                                                                   : BodyFit.PartOfBone(c.GetRootTransform(), root, human, chainRoots);
                        listed.Add(lp);
                    }
                // Every checked part on its side that it reaches and lists nothing on yet (the chains table), and of those
                // the parts its kind wants (Auto: plan.adds).
                var reachable = new List<BodyPart>();
                foreach (FitPart fp in fit.parts)
                {
                    BodyPart bp = fp.part;
                    // The floor: any chain can check it (it matters when sitting or lying down, so today's reach says little).
                    bool plane = fp.shape == VRCPhysBoneColliderBase.ShapeType.Plane;
                    if (!ticked.Contains(bp) || !fp.ok || fp.bone == null || otherSide(bp) || listed.Contains((int)bp) ||
                        CleanFinder.ZeroScale(fp.bone) || OwnBone(fp, p, chain, human) || (!plane && !Reaches(fp, p.chainRoot, reach, limbs)))
                        continue;
                    reachable.Add(bp);
                    if (!wanted.Contains(bp))
                        continue;
                    List<PhysBoneInfo> list;
                    if (!plan.adds.TryGetValue(bp, out list))
                        plan.adds[bp] = list = new List<PhysBoneInfo>();
                    list.Add(p);
                }
                if (reachable.Count > 0)
                    plan.reach[p] = reachable;
            }
        }

        // A boob / butt collider sits on a bone a PhysBone moves: that PhysBone (its chain holds the bone, or its root is on or
        // below it, or a non-Humanoid root such as "Breast_Root" is above it) never gets it (its own bones would start inside
        // the collider). A root on a Humanoid bone (a skirt on the Hips) is above every boob / butt bone: that alone is not
        // "own", so such a skirt still gets the butt.
        internal static bool OwnBone(FitPart fp, PhysBoneInfo p, List<Transform> chain, Dictionary<Transform, HumanBodyBones> human)
        {
            if (!BodyFit.IsSoft(fp.part) || fp.bone == null || p.chainRoot == null)
                return false;
            if ((chain != null && chain.Contains(fp.bone)) || p.chainRoot.IsChildOf(fp.bone))
                return true;
            Transform pbRoot = p.component != null && p.component.rootTransform != null ? p.component.rootTransform : p.chainRoot;
            foreach (Transform r in new[] { p.chainRoot, pbRoot })
                if ((human == null || !human.ContainsKey(r)) && fp.bone.IsChildOf(r))
                    return true;
            return false;
        }

        // ------------------------------------------------------------------ P3 chains table (one cell per chain and region)

        // The table's columns. The floor is never on by default.
        internal static readonly string[] ChainRegions = { "Head", "Torso", "Boobs", "Butt", "Arms", "Legs", "Floor" };

        // A plane that works as a floor: its normal is the avatar's up (a creator's floor, or "COL Floor" of an earlier run).
        internal static bool IsFloorPlane(VRCPhysBoneColliderBase c, Transform root)
        {
            if (c == null || c.shapeType != VRCPhysBoneColliderBase.ShapeType.Plane)
                return false;
            Transform bone = c.GetRootTransform();
            return bone != null && Vector3.Dot(bone.rotation * c.rotation * Vector3.up, root.up) > 0.9f;
        }

        // A cell's default: the chain lists a replaced old collider on a part of the region, or Auto adds it there.
        internal static bool DefaultOn(BodyColliderPlan plan, List<OldBodyCollider> chosen, PhysBoneInfo p, string region)
        {
            foreach (OldBodyCollider r in chosen)
                if (BodyFit.RegionOf(r.fit.part) == region && r.col.users.Contains(p))
                    return true;
            foreach (KeyValuePair<BodyPart, List<PhysBoneInfo>> kv in plan.adds)
                if (BodyFit.RegionOf(kv.Key) == region && kv.Value.Contains(p))
                    return true;
            return false;
        }

        // The cell the user set, or null.
        internal static bool? Cell(BodyColliderPlan plan, PhysBoneInfo p, string region)
        {
            Dictionary<string, bool> row;
            bool on;
            if (p.component != null && plan.cells.TryGetValue(p.component, out row) && row.TryGetValue(region, out on))
                return on;
            return null;
        }

        // On = the chain gets the region's new body colliders. Off = none, and its replaced old ones leave its list.
        internal static bool IsOn(BodyColliderPlan plan, List<OldBodyCollider> chosen, PhysBoneInfo p, string region)
        {
            return Cell(plan, p, region) ?? DefaultOn(plan, chosen, p, region);
        }

        // A cell the user can change: on by default (can be unchecked) or a checked part of the region in reach (can be checked).
        internal static bool CanSet(BodyColliderPlan plan, List<OldBodyCollider> chosen, PhysBoneInfo p, string region)
        {
            if (DefaultOn(plan, chosen, p, region))
                return true;
            List<BodyPart> parts;
            return plan.reach.TryGetValue(p, out parts) && parts.Exists(bp => BodyFit.RegionOf(bp) == region);
        }

        // The chains a region's header box works on: the editable ones (never an add-on) whose cell the user can change.
        internal static List<PhysBoneInfo> SettableChains(BodyColliderPlan plan, List<OldBodyCollider> chosen, IEnumerable<PhysBoneInfo> chains, string region)
        {
            var list = new List<PhysBoneInfo>();
            foreach (PhysBoneInfo p in chains)
                if (p.component != null && plan.editable.Contains(p.component) && CanSet(plan, chosen, p, region))
                    list.Add(p);
            return list;
        }

        // Sets one chain's cell of a region in plan.cells (the window's own cells); a cell set back to its default is
        // forgotten (the default follows the parts and old colliders).
        internal static void SetCell(BodyColliderPlan plan, List<OldBodyCollider> chosen, PhysBoneInfo p, string region, bool on)
        {
            if (p.component == null)
                return;
            Dictionary<string, bool> row;
            if (!plan.cells.TryGetValue(p.component, out row))
                plan.cells[p.component] = row = new Dictionary<string, bool>();
            if (on == DefaultOn(plan, chosen, p, region))
                row.Remove(region);
            else
                row[region] = on;
            if (row.Count == 0)
                plan.cells.Remove(p.component);
        }

        // A group box click of the chains pick list: every settable chain of the group, for this region only (add-ons
        // and chains out of reach are skipped). Returns how many chains it set.
        internal static int SetGroup(BodyColliderPlan plan, List<OldBodyCollider> chosen, IEnumerable<PhysBoneInfo> chains, string region, bool on)
        {
            List<PhysBoneInfo> settable = SettableChains(plan, chosen, chains, region);
            foreach (PhysBoneInfo p in settable)
                SetCell(plan, chosen, p, region, on);
            return settable.Count;
        }

        // A region button's count: how many settable chains get the region (on) of how many can (total).
        internal static void RegionCount(BodyColliderPlan plan, List<OldBodyCollider> chosen, IEnumerable<PhysBoneInfo> chains, string region,
            out int on, out int total)
        {
            List<PhysBoneInfo> settable = SettableChains(plan, chosen, chains, region);
            total = settable.Count;
            on = settable.FindAll(p => IsOn(plan, chosen, p, region)).Count;
        }

        private static bool IsLeft(BodyPart p)
        {
            return p == BodyPart.ShoulderL || p == BodyPart.UpperArmL || p == BodyPart.LowerArmL || p == BodyPart.HandL ||
                   p == BodyPart.UpperLegL || p == BodyPart.LowerLegL || p == BodyPart.FootL || p == BodyPart.BoobL || p == BodyPart.ButtL;
        }

        internal static bool Reaches(FitPart fp, Transform chainRoot, float reach, Dictionary<Transform, Transform> limbs)
        {
            Vector3 a, b;
            float r;
            BodyFit.Segment(fp, out a, out b, out r);
            bool limbMoves;
            // Hands and feet: in today's pose only (with a moving arm / leg every skirt and tail would reach the feet).
            return CleanFinder.Gap(a, b, r, fp.bone, chainRoot, BodyFit.IsEnd(fp.part) ? null : limbs, out limbMoves) <= reach;
        }

        // The editable PhysBones that will use the part's new collider: users of a replaced old collider there and plan.adds
        // (unless their cell for the region is unchecked), and chains whose default-off cell was checked and that reach it.
        internal static List<PhysBoneInfo> Users(BodyColliderPlan plan, List<OldBodyCollider> chosen, BodyPart part)
        {
            string region = BodyFit.RegionOf(part);
            var list = new List<PhysBoneInfo>();
            foreach (OldBodyCollider r in chosen)
                if (r.fit.part == part)
                    foreach (PhysBoneInfo u in r.col.users)
                        if (u.component != null && plan.editable.Contains(u.component) && !list.Contains(u) && Cell(plan, u, region) != false)
                            list.Add(u);
            List<PhysBoneInfo> adds;
            if (plan.adds.TryGetValue(part, out adds))
                foreach (PhysBoneInfo p in adds)
                    if (!list.Contains(p) && Cell(plan, p, region) != false)
                        list.Add(p);
            foreach (KeyValuePair<PhysBoneInfo, List<BodyPart>> kv in plan.reach)
                if (kv.Value.Contains(part) && !list.Contains(kv.Key) && Cell(plan, kv.Key, region) == true &&
                    !DefaultOn(plan, chosen, kv.Key, region))
                    list.Add(kv.Key);
            return list;
        }

        // The old collider is the same body shape: its centre lies inside the fitted shape and its radius is at most MaxRadius x
        // the fitted one. (Length is not compared: creators' limb capsules often reach past the joints.)
        internal static bool Matches(VRCPhysBoneColliderBase c, Transform bone, FitPart fp)
        {
            if (bone == null || CleanFinder.ZeroScale(bone))
                return false;
            Vector3 ia, ib, oa, ob;
            float ir, or;
            CleanFinder.Segment(c, bone, out ia, out ib, out ir);
            BodyFit.Segment(fp, out oa, out ob, out or);
            Vector3 centre = (ia + ib) * 0.5f;
            return ir <= or * MaxRadius && CleanFinder.Contains(oa, ob, or, centre, centre, 0f);
        }

        // The rows that are replaced: Replace rows unless unticked, Keep rows the user ticked. flipped: rows whose tick the user
        // changed from the default.
        internal static List<OldBodyCollider> Chosen(BodyColliderPlan plan, ICollection<VRCPhysBoneColliderBase> flipped)
        {
            var list = new List<OldBodyCollider>();
            foreach (OldBodyCollider r in plan.old)
                if (r.state != OldBodyState.Blocked && (r.state == OldBodyState.Replace) != (flipped != null && flipped.Contains(r.col.component)))
                    list.Add(r);
            return list;
        }

        // The parts that get a new collider: those an editable PhysBone will use (Users). A collider no PhysBone uses would
        // only be an unused collider.
        internal static List<FitPart> PartsToMake(BodyColliderPlan plan, List<OldBodyCollider> chosen)
        {
            var parts = new List<FitPart>();
            if (plan.fit == null || plan.fit.parts == null)
                return parts;
            foreach (FitPart fp in plan.fit.parts)
                if (fp.ok && Users(plan, chosen, fp.part).Count > 0)
                    parts.Add(fp);
            parts.Sort((x, y) => x.part.CompareTo(y.part));
            return parts;
        }

        private const float SameTolerance = 0.0005f;

        // The part's collider that already is what Make would give: an earlier Make's "COL <part>" (the only replaced one on
        // the part), the same bone and shape and size, and the same editable PhysBones list it. Then Make has nothing to do for
        // the part. Null when something would change. The floor plane: it already exists and every user lists it.
        internal static VRCPhysBoneColliderBase UpToDate(BodyColliderPlan plan, List<OldBodyCollider> chosen, FitPart fp)
        {
            VRCPhysBoneColliderBase c = Existing(plan, chosen, fp);
            if (c == null)
                return null;
            List<PhysBoneInfo> want = Users(plan, chosen, fp.part);
            if (fp.part != BodyPart.Floor)
                foreach (OldBodyCollider r in chosen)
                    if (r.fit.part == fp.part)
                        foreach (PhysBoneInfo u in r.col.users)
                            if (u.component != null && plan.editable.Contains(u.component) && !want.Contains(u))
                                return null;
            foreach (PhysBoneInfo w in want)
                if (w.component == null || w.component.colliders == null || !w.component.colliders.Contains(c))
                    return null;
            return c;
        }

        // The collider Make would keep for the part (same bone, shape and size, the only replaced one there, or the floor plane
        // that exists): then Make only changes PhysBone lists. Null: Make creates a new collider.
        internal static VRCPhysBoneColliderBase Existing(BodyColliderPlan plan, List<OldBodyCollider> chosen, FitPart fp)
        {
            if (fp.part == BodyPart.Floor)
                return plan.floor;
            OldBodyCollider only = null;
            foreach (OldBodyCollider r in chosen)
                if (r.fit.part == fp.part)
                {
                    if (only != null)
                        return null;
                    only = r;
                }
            VRCPhysBoneColliderBase c = only != null ? only.col.component : null;
            if (c == null || c.name != ColliderName(fp) || c.insideBounds || c.shapeType != fp.shape || c.GetRootTransform() != fp.bone)
                return null;
            if (Mathf.Abs(c.radius - fp.radius) > SameTolerance || (c.position - fp.position).magnitude > SameTolerance)
                return null;
            if (fp.shape == VRCPhysBoneColliderBase.ShapeType.Capsule &&
                (Mathf.Abs(c.height - fp.height) > SameTolerance || Quaternion.Angle(c.rotation, fp.rotation) > 0.1f))
                return null;
            return c;
        }

        // What Make would really change: the parts to make without those that are up to date. The window's button counts these.
        internal static List<FitPart> PartsToChange(BodyColliderPlan plan, List<OldBodyCollider> chosen)
        {
            return PartsToMake(plan, chosen).FindAll(fp => UpToDate(plan, chosen, fp) == null);
        }

        // The four stats (PhysBones, transforms, colliders, checks) after Make, with the rules of CleanFinder.Preview:
        // in every editable list a replaced collider becomes its part's new collider (only once per list, like Cleaner.Relink),
        // or leaves the list when the chain's cell for its region is unchecked. Old colliders left without users are removed,
        // so they no longer count.
        internal static int[] Preview(ScanResult scan, BodyColliderPlan plan, List<OldBodyCollider> chosen)
        {
            return Count(scan, plan, chosen, null);
        }

        // Each PhysBone's change in checks after Make (the chains table's "+N checks").
        internal static Dictionary<PhysBoneInfo, int> ChainChecks(ScanResult scan, BodyColliderPlan plan, List<OldBodyCollider> chosen)
        {
            var change = new Dictionary<PhysBoneInfo, int>();
            Count(scan, plan, chosen, change);
            return change;
        }

        private static int[] Count(ScanResult scan, BodyColliderPlan plan, List<OldBodyCollider> chosen, Dictionary<PhysBoneInfo, int> perChain)
        {
            var mapTo = new Dictionary<VRCPhysBoneColliderBase, BodyPart>();
            var chosenPart = new Dictionary<VRCPhysBoneColliderBase, BodyPart>();
            List<FitPart> madeList = PartsToMake(plan, chosen);
            var made = new HashSet<FitPart>(madeList);
            var usersOf = new Dictionary<BodyPart, List<PhysBoneInfo>>();
            foreach (FitPart fp in madeList)
                usersOf[fp.part] = Users(plan, chosen, fp.part);
            foreach (OldBodyCollider r in chosen)
            {
                if (r.col.component == null)
                    continue;
                chosenPart[r.col.component] = r.fit.part;
                if (made.Contains(r.fit))
                    mapTo[r.col.component] = r.fit.part;
            }

            int components = 0, transforms = 0, checks = 0;
            var used = new HashSet<object>();
            foreach (PhysBoneInfo p in scan.physBones)
            {
                if (p.component == null)
                    continue;
                components++;
                transforms += p.transforms;
                bool edit = plan.editable.Contains(p.component);
                int slots = 0, newSlots = 0;
                var seenNew = new HashSet<BodyPart>();
                if (p.component.colliders != null)
                    foreach (VRCPhysBoneColliderBase entry in p.component.colliders)
                    {
                        if (entry == null)
                            continue;
                        slots++;
                        BodyPart part;
                        if (edit && chosenPart.TryGetValue(entry, out part) && !IsOn(plan, chosen, p, BodyFit.RegionOf(part)))
                            continue; // leaves the list (chains table)
                        if (edit && mapTo.TryGetValue(entry, out part))
                        {
                            if (seenNew.Add(part))
                                newSlots++;
                            used.Add(part);
                        }
                        else
                        {
                            newSlots++;
                            used.Add(entry);
                        }
                    }
                if (edit)
                    foreach (KeyValuePair<BodyPart, List<PhysBoneInfo>> kv in usersOf)
                        if (kv.Value.Contains(p) && seenNew.Add(kv.Key))
                        {
                            newSlots++;
                            // The floor plane of an earlier run is used again: it counts once, as the collider it is.
                            if (kv.Key == BodyPart.Floor && plan.floor != null)
                                used.Add(plan.floor);
                            else
                                used.Add(kv.Key);
                        }
                int perSlot = slots > 0 ? p.checks / slots : p.segments;
                checks += perSlot * newSlots;
                if (perChain != null)
                    perChain[p] = perSlot * (newSlots - slots); // the same rounding on both sides: an unchanged list is 0
            }
            foreach (ColliderInfo ci in scan.colliders)
                if (ci.isGlobal && ci.component != null)
                    used.Add(ci.component);
            return new[] { components, transforms, used.Count, checks };
        }
    }
}

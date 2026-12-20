using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ComponentTweak.Editor
{
    // "Make body colliders" (plans/ct-body-colliders.md, never in git): measures the body mesh as it looks now (pose + blendshapes) and
    // fits one sphere or capsule per body part. Pure: it reads the avatar and changes nothing. The Humanoid bone map is
    // passed in, so the tests can build it by hand.
    internal enum BodyPart
    {
        // Order = the part list's order (dcain, 2026-11-16: Chest, Boobs, Spine, Hips, Butt). Never saved as numbers.
        Head, Neck, UpperChest, Chest, BoobL, BoobR, Spine, Hips, ButtL, ButtR, ShoulderL, ShoulderR, UpperArmL, UpperArmR,
        LowerArmL, LowerArmR, HandL, HandR, UpperLegL, UpperLegR, LowerLegL, LowerLegR, FootL, FootR, Floor
    }

    // One fitted body part. World values are for drawing; bone values are the collider's own (rootTransform = bone).
    internal sealed class FitPart
    {
        public BodyPart part;
        public string name;
        public bool defaultOn;
        public Transform bone;
        public bool ok;
        public VRCPhysBoneColliderBase.ShapeType shape;
        // World space, like CleanFinder.Segment: the segment ends (a = b for a sphere) and the radius.
        public Vector3 a, b;
        public float worldRadius;
        // Bone space: the values a VRCPhysBoneCollider on 'bone' needs (the exact inverse of CleanFinder.Segment).
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public float radius, height;
        public int vertices, twistMerged;
        public string meshName;
        public string note;      // why it is not measured, or null
        public string warning;   // measured, but check it
        public bool edited;      // the user's hand edit (BodyColliderEdit) is applied

        // "capsule 0.06 x 0.31 m" (radius x height, world metres).
        public string ShapeText
        {
            get
            {
                if (!ok)
                    return "-";
                if (shape == VRCPhysBoneColliderBase.ShapeType.Plane)
                    return "plane";
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                if (shape == VRCPhysBoneColliderBase.ShapeType.Sphere)
                    return string.Format(ci, "sphere {0:0.00} m", worldRadius);
                float h = Vector3.Distance(a, b) + 2f * worldRadius;
                return string.Format(ci, "capsule {0:0.00} x {1:0.00} m", worldRadius, h);
            }
        }
    }

    internal sealed class BodyFitResult
    {
        public string error;                 // nothing measured (not Humanoid, no body mesh)
        public SkinnedMeshRenderer mesh;     // the body mesh
        public List<SkinnedMeshRenderer> used = new List<SkinnedMeshRenderer>();   // every mesh a part was measured on
        public List<FitPart> parts = new List<FitPart>();
        public List<string> warnings = new List<string>();
        public bool shrinkOn;                // a measured mesh has a 'shrink' blendshape on (the window offers to ignore them)

        public FitPart Get(BodyPart p) { return parts.Find(x => x.part == p); }
    }

    internal static partial class BodyFit
    {
        public const float MinSize = 0.7f, MaxSize = 1.3f;
        // Fewer vertices than this: the part is not in that mesh.
        internal const int MinVertices = 12;
        private const float Percentile = 0.8f;
        private static readonly int PartCount = Enum.GetValues(typeof(BodyPart)).Length;

        // A hand or foot without finger / toe bones: the direction of the bone before it (lower arm -> hand), or forward.
        private static Vector3 EndAxis(BodyPart p, Transform bone, Dictionary<HumanBodyBones, Transform> byHuman, Transform root)
        {
            HumanBodyBones before = p == BodyPart.HandL ? HumanBodyBones.LeftLowerArm : p == BodyPart.HandR ? HumanBodyBones.RightLowerArm
                : p == BodyPart.FootL ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg;
            Transform b;
            if ((p == BodyPart.HandL || p == BodyPart.HandR) && byHuman.TryGetValue(before, out b) && b != null &&
                (bone.position - b.position).sqrMagnitude > 1e-8f)
                return (bone.position - b.position).normalized;
            return root.forward;
        }

        // The avatar's Humanoid bones, or null when it is not Humanoid.
        internal static Dictionary<Transform, HumanBodyBones> HumanBones(GameObject avatar)
        {
            Animator animator = avatar != null ? avatar.GetComponent<Animator>() : null;
            if (animator == null || !animator.isHuman)
                return null;
            var map = new Dictionary<Transform, HumanBodyBones>();
            foreach (HumanBodyBones b in Enum.GetValues(typeof(HumanBodyBones)))
            {
                if (b == HumanBodyBones.LastBone)
                    continue;
                Transform t = animator.GetBoneTransform(b);
                if (t != null && !map.ContainsKey(t))
                    map[t] = b;
            }
            return map;
        }

        // "Boob_L", "Breast.R", "Oppai_L", "Bust L" / "Butt_L", "Glute.R", "Oshiri_L" (not "Button", "Butterfly").
        private static readonly System.Text.RegularExpressions.Regex BoobName = new System.Text.RegularExpressions.Regex(
            @"boob|breast|oppai|bust", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        private static readonly System.Text.RegularExpressions.Regex ButtName = new System.Text.RegularExpressions.Regex(
            @"butt(?!on|erfl)|glute|oshiri", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // A boob / butt bone nearer than this to the avatar's middle (metres) is a shared root ("Breast_Root"), not a side.
        private const float SoftSideMin = 0.01f;

        // The bone of each boob / butt part: a bone outside the Humanoid rig with a boob / butt name whose nearest Humanoid
        // parent is in the torso (the butt: also an upper leg), clearly left or right of the middle (a middle "Breast_Root"
        // that a PhysBone uses as its root is skipped, its Boob_L / Boob_R children are taken). Per part the one nearest to
        // that Humanoid parent wins (Boob_L, not Boob_L_end).
        internal static Dictionary<BodyPart, Transform> SoftBones(Transform root, Dictionary<Transform, HumanBodyBones> human)
        {
            var found = new Dictionary<BodyPart, Transform>();
            if (root == null || human == null || human.Count == 0)
                return found;
            Transform middle = null, left = null;
            foreach (KeyValuePair<Transform, HumanBodyBones> kv in human)
            {
                if (kv.Value == HumanBodyBones.Hips)
                    middle = kv.Key;
                else if (kv.Value == HumanBodyBones.LeftUpperArm || (left == null && kv.Value == HumanBodyBones.LeftUpperLeg))
                    left = kv.Key;
            }
            Vector3 mid = middle != null ? middle.position : root.position;
            // The avatar's left is -right (it faces +forward) unless its left arm / leg says otherwise.
            float leftSign = -1f;
            if (left != null && Mathf.Abs(Vector3.Dot(left.position - mid, root.right)) > 1e-4f)
                leftSign = Mathf.Sign(Vector3.Dot(left.position - mid, root.right));
            var depthOf = new Dictionary<BodyPart, int>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (human.ContainsKey(t))
                    continue;
                bool boob = BoobName.IsMatch(t.name), butt = !boob && ButtName.IsMatch(t.name);
                if (!boob && !butt)
                    continue;
                int depth = 0;
                Transform up = t.parent;
                HumanBodyBones hb = HumanBodyBones.LastBone;
                bool hasHuman = false;
                for (; up != null && up != root.parent; up = up.parent, depth++)
                    if (human.TryGetValue(up, out hb))
                    {
                        hasHuman = true;
                        break;
                    }
                if (!hasHuman)
                    continue;
                bool torso = hb == HumanBodyBones.Hips || hb == HumanBodyBones.Spine || hb == HumanBodyBones.Chest || hb == HumanBodyBones.UpperChest;
                bool leg = hb == HumanBodyBones.LeftUpperLeg || hb == HumanBodyBones.RightUpperLeg;
                if (boob ? !torso || hb == HumanBodyBones.Hips : !torso && !leg)
                    continue;
                float side = Vector3.Dot(t.position - mid, root.right) * leftSign;
                if (Mathf.Abs(side) < SoftSideMin)
                    continue;
                BodyPart part = boob ? (side > 0f ? BodyPart.BoobL : BodyPart.BoobR) : (side > 0f ? BodyPart.ButtL : BodyPart.ButtR);
                int best;
                if (depthOf.TryGetValue(part, out best) && best <= depth)
                    continue;
                depthOf[part] = depth;
                found[part] = t;
            }
            return found;
        }

        // SoftBones by bone (for the vertex weights).
        private static Dictionary<Transform, int> SoftByBone(Transform root, Dictionary<Transform, HumanBodyBones> human)
        {
            var map = new Dictionary<Transform, int>();
            foreach (KeyValuePair<BodyPart, Transform> kv in SoftBones(root, human))
                map[kv.Value] = (int)kv.Key;
            return map;
        }

        // "Body", "Body_base", "Body.001", "Body (merged)" (not "Bodysuit").
        private static readonly System.Text.RegularExpressions.Regex BodyName = new System.Text.RegularExpressions.Regex(
            @"^body($|[ _.\-(])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // "Head", "Face", "Head.001", "Face 2" (not "Head_accessories").
        private static readonly System.Text.RegularExpressions.Regex HeadName = new System.Text.RegularExpressions.Regex(
            @"^(head|face)([ _.\-]?\d+)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        internal static bool IsBodyName(string name) { return name != null && BodyName.IsMatch(name.Trim()); }
        internal static bool IsHeadName(string name) { return name != null && HeadName.IsMatch(name.Trim()); }

        // The skinned meshes the Body mesh popup offers: a mesh with bones.
        internal static List<SkinnedMeshRenderer> Meshes(GameObject avatar)
        {
            var list = new List<SkinnedMeshRenderer>();
            if (avatar == null)
                return list;
            foreach (SkinnedMeshRenderer smr in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.sharedMesh != null && smr.bones != null && smr.bones.Length > 0)
                    list.Add(smr);
            return list;
        }

        // The bones PhysBones move (hair, breasts, skirt): their chain roots. A PhysBone on a Humanoid bone (hair chains under
        // the Head) moves that bone's other children instead.
        internal static HashSet<Transform> ChainRoots(GameObject avatar, Dictionary<Transform, HumanBodyBones> human)
        {
            var set = new HashSet<Transform>();
            if (avatar == null)
                return set;
            foreach (VRCPhysBoneBase pb in avatar.GetComponentsInChildren<VRCPhysBoneBase>(true))
            {
                Transform root = pb.rootTransform != null ? pb.rootTransform : pb.transform;
                if (human == null || !human.ContainsKey(root))
                {
                    set.Add(root);
                    continue;
                }
                var ignored = new HashSet<Transform>();
                if (pb.ignoreTransforms != null)
                    foreach (Transform t in pb.ignoreTransforms)
                        if (t != null)
                            ignored.Add(t);
                for (int i = 0; i < root.childCount; i++)
                {
                    Transform child = root.GetChild(i);
                    if (!human.ContainsKey(child) && !ignored.Contains(child))
                        set.Add(child);
                }
            }
            return set;
        }

        // Measures the avatar: the Humanoid map, its meshes and PhysBone chains from the scene. chosen = null or empty: auto
        // (see the pure Measure). size scales every radius (0.7 - 1.3). same: left and right get the same size. edits: the
        // user's hand edits per part (or null), applied on top.
        internal static BodyFitResult Measure(GameObject avatar, ICollection<SkinnedMeshRenderer> chosen, float size, bool same,
            bool ignoreShrink = false, IDictionary<BodyPart, BodyColliderEdit> edits = null)
        {
            Dictionary<Transform, HumanBodyBones> human = HumanBones(avatar);
            if (human == null)
                return new BodyFitResult { error = "Not Humanoid: body colliders need the Humanoid rig (Animator with a Humanoid avatar)." };
            var descriptor = avatar.GetComponent<VRCAvatarDescriptor>();
            SkinnedMeshRenderer face = descriptor != null ? descriptor.VisemeSkinnedMesh : null;
            return Measure(avatar.transform, human, Meshes(avatar), chosen, size, same, ChainRoots(avatar, human), face, ignoreShrink, edits);
        }

        // The pure part (the tests call this one). meshes: the candidates. chosen: the meshes the user picked (only those are
        // measured; the one with the most parts is the body mesh), or null / empty = auto: every visible mesh, the body mesh
        // = a "Body" mesh with nearly the most parts, else the one with the most. face: the face mesh (the descriptor's viseme
        // mesh) or null. The head is measured on it (or a "Head" / "Face" mesh) when it has more head vertices than the body
        // mesh (hair and accessories also sit on the head bone, so "the most" alone is not enough). ignoreShrink: the body is
        // measured as if its 'shrink' blendshapes were 0 (they are put back right after the bake; nothing is saved or dirty).
        internal static BodyFitResult Measure(Transform root, Dictionary<Transform, HumanBodyBones> human, IList<SkinnedMeshRenderer> meshes,
            ICollection<SkinnedMeshRenderer> chosen, float size, bool same, ICollection<Transform> chainRoots, SkinnedMeshRenderer face = null,
            bool ignoreShrink = false, IDictionary<BodyPart, BodyColliderEdit> edits = null)
        {
            bool picked = chosen != null && chosen.Count > 0;
            var result = new BodyFitResult();
            if (human == null || human.Count == 0)
            {
                result.error = "Not Humanoid: body colliders need the Humanoid rig (Animator with a Humanoid avatar).";
                return result;
            }
            size = Mathf.Clamp(size, MinSize, MaxSize);
            var byHuman = new Dictionary<HumanBodyBones, Transform>();
            foreach (KeyValuePair<Transform, HumanBodyBones> kv in human)
                if (!byHuman.ContainsKey(kv.Value))
                    byHuman[kv.Value] = kv.Key;

            Dictionary<BodyPart, Transform> softBones = SoftBones(root, human);
            var soft = new Dictionary<Transform, int>();
            foreach (KeyValuePair<BodyPart, Transform> kv in softBones)
                soft[kv.Value] = (int)kv.Key;

            List<MeshParts> all;
            MeshParts main = PickBodyMesh(meshes, chosen, picked, face, root, human, byHuman, chainRoots, soft, ignoreShrink, out all);
            if (main == null)
            {
                result.error = picked ? "The chosen mesh has no vertices on the body bones." : "No skinned mesh with vertices on the body bones.";
                return result;
            }
            result.mesh = main.smr;

            var fitted = new FitWorld[PartCount];
            var shrinkMeshes = new List<string>();
            for (int p = 0; p < PartCount; p++)
                MeasurePart(p, result, root, byHuman, softBones, main, all, face, fitted, shrinkMeshes, size);

            if (same)
                AverageSides(fitted);
            if (edits != null)
                ApplyHandEdits(fitted, edits, result, root);

            for (int p = 0; p < PartCount; p++)
                if (fitted[p].ok)
                    WriteBack(result.parts[p], fitted[p]);

            result.shrinkOn = shrinkMeshes.Count > 0;
            if (shrinkMeshes.Count > 0)
                result.warnings.Add("'Shrink' blendshapes are on (" + string.Join(", ", shrinkMeshes.ToArray()) +
                                    (ignoreShrink ? "): the body is measured without them (the full body)."
                                                  : "): the body is measured as it looks now, thinner where they shrink it."));
            return result;
        }

        // Which part every mesh vertex belongs to (weights only, cheap), then the body mesh = the most parts.
        private static MeshParts PickBodyMesh(IList<SkinnedMeshRenderer> meshes, ICollection<SkinnedMeshRenderer> chosen, bool picked,
            SkinnedMeshRenderer face, Transform root, Dictionary<Transform, HumanBodyBones> human, Dictionary<HumanBodyBones, Transform> byHuman,
            ICollection<Transform> chainRoots, Dictionary<Transform, int> soft, bool ignoreShrink, out List<MeshParts> allOut)
        {
            var boneParts = new Dictionary<Transform, int>();
            List<MeshParts> all = new List<MeshParts>();
            foreach (SkinnedMeshRenderer smr in meshes)
            {
                if (smr == null)
                    continue;
                bool usable = picked ? chosen.Contains(smr) : smr == face || (smr.enabled && smr.gameObject.activeInHierarchy);
                MeshParts mp = usable ? Weigh(smr, root, human, byHuman, chainRoots, soft, boneParts) : null;
                if (mp != null)
                {
                    mp.noShrink = ignoreShrink;
                    all.Add(mp);
                }
            }
            all.Sort((x, y) => x.found != y.found ? y.found.CompareTo(x.found) : y.total.CompareTo(x.total));
            // A mesh named "Body" (the common name; creators often merge the body into it) when it has nearly as many
            // parts as the best one. Not more: on some avatars "Body" is only the face (some creator avatars: body = "Body_base").
            MeshParts main = all.Count > 0 ? all.Find(m => m.found > 0 && m.found >= all[0].found - 1 && IsBodyName(m.smr.name)) : null;
            if (main == null && all.Count > 0 && all[0].found > 0)
                main = all[0];
            allOut = all;
            return main;
        }

        // One part of Measure: bone, vertices, the fitted shape into fitted[p] (a note on fp when it can not be measured).
        private static void MeasurePart(int p, BodyFitResult result, Transform root, Dictionary<HumanBodyBones, Transform> byHuman,
            Dictionary<BodyPart, Transform> softBones, MeshParts main, List<MeshParts> all, SkinnedMeshRenderer face, FitWorld[] fitted,
            List<string> shrinkMeshes, float size)
        {
            var part = (BodyPart)p;
            var fp = new FitPart { part = part, name = NameOf(part), defaultOn = IsDefaultOn(part) };
            result.parts.Add(fp);
            if (part == BodyPart.Floor)
            {
                fp.bone = root;
                fp.ok = true;
                fp.shape = VRCPhysBoneColliderBase.ShapeType.Plane;
                fp.a = fp.b = root.position;
                fp.note = "at the avatar's feet";
                return;
            }
            Transform bone;
            if (IsSoft(part))
                softBones.TryGetValue(part, out bone);
            else
                byHuman.TryGetValue(BoneOf(part), out bone);
            fp.bone = bone;
            if (bone == null)
            {
                fp.note = IsSoft(part) ? "no " + RegionOf(part).ToLowerInvariant() + " bone on this side" : "no bone in the rig";
                return;
            }
            if (CleanFinder.ZeroScale(bone))
            {
                fp.note = "bone scaled to 0 now";
                return;
            }
            // The body mesh, or the first other mesh that has this part. The head is often its own mesh: the face mesh,
            // never a hair mesh.
            MeshParts from = main.counts[p] >= MinVertices ? main
                : all.Find(m => m.counts[p] >= MinVertices && m.smr.name.IndexOf("hair", StringComparison.OrdinalIgnoreCase) < 0);
            if (part == BodyPart.Head)
            {
                // The face (viseme) mesh, then a mesh named "Head" / "Face": either one wins with more head vertices.
                MeshParts faceParts = face != null ? all.Find(m => m.smr == face) : null;
                MeshParts named = all.Find(m => m != faceParts && IsHeadName(m.smr.name) && m.counts[p] >= MinVertices);
                foreach (MeshParts h in new[] { faceParts, named })
                    if (h != null && h.counts[p] >= MinVertices && (from == null || h.counts[p] > from.counts[p]))
                        from = h;
            }
            if (from == null)
            {
                fp.note = "no vertices on this bone";
                return;
            }
            List<Vector3> verts = from.Vertices(p);
            fp.vertices = verts.Count;
            fp.twistMerged = from.twist[p];
            fp.meshName = from.smr.name;
            if (!result.used.Contains(from.smr))
                result.used.Add(from.smr);
            if (from.shrinkOn != null && !shrinkMeshes.Contains(from.shrinkOn))
                shrinkMeshes.Add(from.shrinkOn);
            Transform end = null;
            foreach (HumanBodyBones e in EndOf(part))
                if (byHuman.TryGetValue(e, out end) && end != null)
                    break;

            if (part == BodyPart.Head)
            {
                Transform neck;
                Vector3 up = byHuman.TryGetValue(HumanBodyBones.Neck, out neck) && neck != null &&
                             (bone.position - neck.position).sqrMagnitude > 1e-8f ? (bone.position - neck.position).normalized : root.up;
                fitted[p] = FitHead(verts, up);
            }
            else if (IsSoft(part))
                fitted[p] = FitSoft(verts, bone, part, root);
            else if (IsEnd(part))
            {
                // Along the hand / foot (towards the fingers / toes), its length from the vertices.
                Vector3 axis = end != null && (end.position - bone.position).sqrMagnitude > 1e-8f
                    ? (end.position - bone.position).normalized : EndAxis(part, bone, byHuman, root);
                fitted[p] = FitAxis(verts, Median(verts), axis);
            }
            else if (IsTorso(part))
                fitted[p] = FitTorso(verts, bone, end, root, part == BodyPart.Spine || part == BodyPart.Hips);
            else if (end != null && (end.position - bone.position).sqrMagnitude > 1e-8f)
                fitted[p] = part == BodyPart.Neck || part == BodyPart.ShoulderL || part == BodyPart.ShoulderR
                    ? FitAlong(verts, bone.position, end.position) : FitLimb(verts, bone.position, end.position);
            else
            {
                fp.note = "no next bone to measure along";
                return;
            }
            fitted[p].radius *= size;
            fitted[p].ok = true;
            if (NonUniform(bone))
                fp.warning = "the bone's scale is not even: check the shape";
        }

        // Same left and right: both sides get the average radius and length.
        private static void AverageSides(FitWorld[] fitted)
        {
            for (int p = 0; p < PartCount; p++)
            {
                int m = (int)Mirror((BodyPart)p);
                if (m <= p || !fitted[p].ok || !fitted[m].ok)
                    continue;
                float r = (fitted[p].radius + fitted[m].radius) * 0.5f, h = (fitted[p].length + fitted[m].length) * 0.5f;
                fitted[p].radius = fitted[m].radius = r;
                fitted[p].length = fitted[m].length = h;
            }
        }

        // The user's hand edits, on top of the measured shapes (so a new measure keeps them).
        private static void ApplyHandEdits(FitWorld[] fitted, IDictionary<BodyPart, BodyColliderEdit> edits, BodyFitResult result, Transform root)
        {
            for (int p = 0; p < PartCount; p++)
            {
                BodyColliderEdit e;
                if (fitted[p].ok && edits.TryGetValue((BodyPart)p, out e) && e != null)
                {
                    fitted[p] = ApplyEdit(fitted[p], e, root);
                    result.parts[p].edited = true;
                }
            }
        }

        // A fitted shape in world space: a capsule along 'axis' through 'center', 'length' long from cap to cap (a sphere when
        // that is not more than twice the radius).
        internal struct FitWorld
        {
            public bool ok, sphere;
            public Vector3 center, axis;
            public float radius, length;

            public float Half { get { return Mathf.Max(0f, length * 0.5f - radius); } }
        }

        // Hand edit limits (the window's sliders use the same).
        internal const float EditMaxOffset = 0.10f, EditMinScale = 0.5f, EditMaxScale = 2f;

        // A hand edit on a measured shape: moved along the avatar's axes, radius x size, a direction (up-down / left-right /
        // front-back) and the length x height. A sphere becomes a capsule (as long as it is wide) when it gets a direction
        // or another height.
        internal static FitWorld ApplyEdit(FitWorld f, BodyColliderEdit e, Transform root)
        {
            var o = new Vector3(Mathf.Clamp(e.offset.x, -EditMaxOffset, EditMaxOffset), Mathf.Clamp(e.offset.y, -EditMaxOffset, EditMaxOffset),
                Mathf.Clamp(e.offset.z, -EditMaxOffset, EditMaxOffset));
            f.center += root.rotation * o;
            f.radius *= Mathf.Clamp(e.size, EditMinScale, EditMaxScale);
            float height = Mathf.Clamp(e.height, EditMinScale, EditMaxScale);
            bool stretch = !Mathf.Approximately(height, 1f) || e.direction != 0;
            if (f.sphere || f.Half <= 0f)
            {
                if (!stretch)
                    return f;
                f.sphere = false;
                f.length = Mathf.Max(f.length, 2f * f.radius);
                if (e.direction == 0)
                    f.axis = root.up;
            }
            if (e.direction == 1)
                f.axis = root.up;
            else if (e.direction == 2)
                f.axis = root.right;
            else if (e.direction == 3)
                f.axis = root.forward;
            f.length *= height;
            return f;
        }

        // One mesh: the part of every vertex (from the weights) and the counts. The vertices themselves are baked only when
        // a part is taken from this mesh.
        private sealed class MeshParts
        {
            public SkinnedMeshRenderer smr;
            public int[] vertexPart;
            public int[] counts, twist;
            public int found, total;
            public string shrinkOn;   // the mesh name when a 'shrink' blendshape is on
            public bool noShrink;     // bake with the 'shrink' blendshapes at 0
            private Vector3[] world;

            public List<Vector3> Vertices(int part)
            {
                if (world == null)
                    world = Bake(smr, noShrink);
                var list = new List<Vector3>(counts[part]);
                for (int i = 0; i < vertexPart.Length && i < world.Length; i++)
                    if (vertexPart[i] == part)
                        list.Add(world[i]);
                return list;
            }
        }

        private static bool IsShrinkOn(SkinnedMeshRenderer smr, Mesh mesh, int i)
        {
            return smr.GetBlendShapeWeight(i) > 0.01f && mesh.GetBlendShapeName(i).IndexOf("shrink", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The mesh as it looks now (pose + blendshapes), in world space. noShrink: the 'shrink' blendshapes that are on count
        // as 0 for the bake only; their weights are put back before this returns (no Undo entry, nothing marked dirty).
        private static Vector3[] Bake(SkinnedMeshRenderer smr, bool noShrink)
        {
            var baked = new Mesh();
            var shrunk = new List<KeyValuePair<int, float>>();
            try
            {
                Mesh shared = smr.sharedMesh;
                if (noShrink && shared != null)
                    for (int i = 0; i < shared.blendShapeCount; i++)
                        if (IsShrinkOn(smr, shared, i))
                        {
                            shrunk.Add(new KeyValuePair<int, float>(i, smr.GetBlendShapeWeight(i)));
                            smr.SetBlendShapeWeight(i, 0f);
                        }
                // useScale = true: the vertices are in the renderer's local space (with its scale), so its matrix gives world space.
                smr.BakeMesh(baked, true);
                Vector3[] v = baked.vertices;
                Matrix4x4 m = smr.transform.localToWorldMatrix;
                for (int i = 0; i < v.Length; i++)
                    v[i] = m.MultiplyPoint3x4(v[i]);
                return v;
            }
            finally
            {
                foreach (KeyValuePair<int, float> kv in shrunk)
                    smr.SetBlendShapeWeight(kv.Key, kv.Value);
                UnityEngine.Object.DestroyImmediate(baked);
            }
        }

        private static MeshParts Weigh(SkinnedMeshRenderer smr, Transform root, Dictionary<Transform, HumanBodyBones> human,
            Dictionary<HumanBodyBones, Transform> byHuman, ICollection<Transform> chainRoots, Dictionary<Transform, int> soft,
            Dictionary<Transform, int> boneParts)
        {
            Mesh mesh = smr.sharedMesh;
            Transform[] bones = smr.bones;
            if (mesh == null || bones == null || bones.Length == 0)
                return null;
            var partOfBone = new int[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                partOfBone[i] = PartOfBone(bones[i], root, human, byHuman, chainRoots, soft, boneParts);

            var mp = new MeshParts { smr = smr, counts = new int[PartCount], twist = new int[PartCount] };
            try
            {
                var perVertex = mesh.GetBonesPerVertex();
                var weights = mesh.GetAllBoneWeights();
                mp.vertexPart = new int[perVertex.Length];
                var sum = new float[PartCount];
                var usedBone = new bool[bones.Length];
                int w = 0;
                for (int v = 0; v < perVertex.Length; v++)
                {
                    Array.Clear(sum, 0, sum.Length);
                    int n = perVertex[v];
                    for (int k = 0; k < n && w < weights.Length; k++, w++)
                    {
                        BoneWeight1 bw = weights[w];
                        if (bw.boneIndex < 0 || bw.boneIndex >= bones.Length)
                            continue;
                        int p = partOfBone[bw.boneIndex];
                        if (p >= 0)
                            sum[p] += bw.weight;
                    }
                    int best = -1;
                    for (int p = 0; p < PartCount; p++)
                        if (sum[p] >= 0.5f && (best < 0 || sum[p] > sum[best]))
                            best = p;
                    mp.vertexPart[v] = best;
                    if (best >= 0)
                        mp.counts[best]++;
                }
                // Merged bones: weighted bones that are not Humanoid themselves (twist bones) but count for a limb.
                for (int i = 0; i < weights.Length; i++)
                    if (weights[i].weight > 0f && weights[i].boneIndex >= 0 && weights[i].boneIndex < bones.Length)
                        usedBone[weights[i].boneIndex] = true;
                var seen = new HashSet<Transform>();
                for (int i = 0; i < bones.Length; i++)
                {
                    int p = partOfBone[i];
                    if (p < 0 || !usedBone[i] || bones[i] == null || human.ContainsKey(bones[i]) || !seen.Add(bones[i]))
                        continue;
                    var part = (BodyPart)p;
                    if (part != BodyPart.Head && part != BodyPart.Neck && !IsTorso(part) && !IsSoft(part))
                        mp.twist[p]++;
                }
            }
            catch (Exception)
            {
                return null;
            }
            for (int p = 0; p < PartCount; p++)
            {
                mp.total += mp.counts[p];
                if (mp.counts[p] >= MinVertices)
                    mp.found++;
            }
            for (int i = 0; i < mesh.blendShapeCount; i++)
                if (IsShrinkOn(smr, mesh, i))
                {
                    mp.shrinkOn = smr.name;
                    break;
                }
            return mp;
        }

        // The body part of any bone (an old collider's bone), or -1. Same rules as for mesh bones.
        internal static int PartOfBone(Transform bone, Transform root, Dictionary<Transform, HumanBodyBones> human, ICollection<Transform> chainRoots)
        {
            if (human == null)
                return -1;
            var byHuman = new Dictionary<HumanBodyBones, Transform>();
            foreach (KeyValuePair<Transform, HumanBodyBones> kv in human)
                if (!byHuman.ContainsKey(kv.Value))
                    byHuman[kv.Value] = kv.Key;
            return PartOfBone(bone, root, human, byHuman, chainRoots, SoftByBone(root, human), new Dictionary<Transform, int>());
        }

        // A mesh bone -> its part, or -1: a boob / butt bone (SoftBones) or the nearest Humanoid bone up the parents, unless a
        // PhysBone chain (hair, breasts, skirt) comes first. Child twist bones follow their limb; a twist bone beside the next
        // limb bone that lies on that limb's axis (a forearm twist under the upper arm) joins that limb.
        private static int PartOfBone(Transform bone, Transform root, Dictionary<Transform, HumanBodyBones> human,
            Dictionary<HumanBodyBones, Transform> byHuman, ICollection<Transform> chainRoots, Dictionary<Transform, int> soft,
            Dictionary<Transform, int> cache)
        {
            if (bone == null)
                return -1;
            int cached;
            if (cache.TryGetValue(bone, out cached))
                return cached;
            int part = -1;
            for (Transform p = bone; p != null && p != root.parent; p = p.parent)
            {
                int sp;
                if (soft != null && soft.TryGetValue(p, out sp))
                {
                    part = sp;
                    break;
                }
                HumanBodyBones hb;
                if (human.TryGetValue(p, out hb))
                {
                    part = PartOf(hb);
                    if (part >= 0 && p != bone)
                        part = SiblingTwist(bone, part, byHuman);
                    break;
                }
                if (chainRoots != null && chainRoots.Contains(p))
                    break;
            }
            cache[bone] = part;
            return part;
        }

        private static int SiblingTwist(Transform bone, int part, Dictionary<HumanBodyBones, Transform> byHuman)
        {
            int next = NextLimb(part);
            if (next < 0)
                return part;
            Transform s, e = null;
            if (!byHuman.TryGetValue(BoneOf((BodyPart)next), out s) || s == null)
                return part;
            foreach (HumanBodyBones eb in EndOf((BodyPart)next))
                if (byHuman.TryGetValue(eb, out e) && e != null)
                    break;
            if (e == null)
                return part;
            Vector3 axis = e.position - s.position;
            float len = axis.magnitude;
            if (len < 1e-5f)
                return part;
            axis /= len;
            Vector3 o = bone.position - s.position;
            float t = Vector3.Dot(o, axis);
            float off = (o - axis * t).magnitude;
            return t > 0.02f * len && t <= len && off < 0.2f * len ? next : part;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // The shape-fit part of BodyFit (moved out of BodyFit.cs, unchanged): FitSphere, FitLimb, FitAlong, FitAcross,
    // FitSphereLsq, FitHead, FitSoft, FitTorso, FitAxis, Volume, WriteBack, Segment and the median / quantile helpers.
    internal static partial class BodyFit
    {
        // Head: a sphere around the median point.
        private static FitWorld FitSphere(List<Vector3> verts)
        {
            Vector3 c = Median(verts);
            var d = new List<float>(verts.Count);
            foreach (Vector3 v in verts)
                d.Add(Vector3.Distance(v, c));
            return new FitWorld { sphere = true, center = c, axis = Vector3.up, radius = Percentile80(d) };
        }

        // Arms, legs, shoulders, neck: a capsule from the bone to the next bone. Radius = 80th percentile distance to that axis,
        // height = the bone length (the rounded caps end at the joints).
        private static FitWorld FitLimb(List<Vector3> verts, Vector3 from, Vector3 to)
        {
            Vector3 axis = (to - from).normalized;
            float length = Vector3.Distance(from, to);
            var d = new List<float>(verts.Count);
            foreach (Vector3 v in verts)
                d.Add(Vector3.Cross(v - from, axis).magnitude);
            float r = Percentile80(d);
            return new FitWorld { center = (from + to) * 0.5f, axis = axis, radius = r, length = length };
        }

        // Neck, shoulders: a capsule whose straight part runs joint to joint, so its round caps reach past the joints (the
        // way creators set them). Their bones are about as long as the part is thick: FitLimb's caps-end-at-the-joints rule
        // made them small spheres (dcain, 2026-11-16). It also covers the vertices past the joints (5th to 95th percentile).
        private static FitWorld FitAlong(List<Vector3> verts, Vector3 from, Vector3 to)
        {
            Vector3 axis = (to - from).normalized;
            float len = Vector3.Distance(from, to);
            var t = new List<float>(verts.Count);
            var d = new List<float>(verts.Count);
            foreach (Vector3 v in verts)
            {
                float along = Vector3.Dot(v - from, axis);
                t.Add(along);
                d.Add(Vector3.Cross(v - from, axis).magnitude);
            }
            float r = Percentile80(d);
            float lo = Mathf.Min(-r, Quantile(t, 0.05f)), hi = Mathf.Max(len + r, Quantile(t, 0.95f));
            return new FitWorld { center = from + axis * ((lo + hi) * 0.5f), axis = axis, radius = r, length = hi - lo };
        }

        // Spine, hips: a left-to-right capsule. Its radius is half the part's depth or height (5th to 95th percentile, the
        // larger one), centred between them: not the distance to the axis around the median point (a waist is deeper at the
        // front, so that gave a sphere). It reaches from side to side (2nd to 98th percentile). Neighbouring colliders cover
        // above and below.
        private static FitWorld FitAcross(List<Vector3> verts, Vector3 c, Vector3 side, Vector3 up)
        {
            Vector3 fwd = Vector3.Cross(side, up).normalized;
            Vector3 upOrtho = Vector3.Cross(fwd, side).normalized;
            var t = new List<float>(verts.Count);
            var depth = new List<float>(verts.Count);
            var height = new List<float>(verts.Count);
            foreach (Vector3 v in verts)
            {
                Vector3 o = v - c;
                t.Add(Vector3.Dot(o, side));
                depth.Add(Vector3.Dot(o, fwd));
                height.Add(Vector3.Dot(o, upOrtho));
            }
            float d0 = Quantile(depth, 0.05f), d1 = Quantile(depth, 0.95f);
            float h0 = Quantile(height, 0.05f), h1 = Quantile(height, 0.95f);
            float r = Mathf.Max(d1 - d0, h1 - h0) * 0.5f;
            float lo = Quantile(t, 0.02f), hi = Quantile(t, 0.98f);
            Vector3 center = c + side * ((lo + hi) * 0.5f) + fwd * ((d0 + d1) * 0.5f) + upOrtho * ((h0 + h1) * 0.5f);
            return new FitWorld { center = center, axis = side, radius = r, length = hi - lo };
        }

        // The sphere that best fits the vertices (least squares). The vertices are the skin, a shell: their median lies ON the
        // skin, so a shape around the median sits half outside the body; this sphere's centre lies inside, under the curve
        // (dcain's hand-made colliders on the test avatar, 2026-11-16: boob centre within 6 mm, radius 0.042 vs 0.039 m; head centre
        // within 5 mm). False when it can't be trusted (too few vertices, flat patch, or more than 0.75 x the vertices' own size).
        internal static bool FitSphereLsq(List<Vector3> verts, out Vector3 center, out float radius)
        {
            center = Vector3.zero;
            radius = 0f;
            if (verts == null || verts.Count < MinVertices)
                return false;
            // Around the median for precision: x^2 + y^2 + z^2 = 2ax + 2by + 2cz + d.
            Vector3 m = Median(verts);
            var A = new double[4, 5];
            Vector3 min = verts[0] - m, max = min;
            foreach (Vector3 w in verts)
            {
                Vector3 v = w - m;
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
                double[] row = { 2.0 * v.x, 2.0 * v.y, 2.0 * v.z, 1.0 };
                double f = (double)v.x * v.x + (double)v.y * v.y + (double)v.z * v.z;
                for (int i = 0; i < 4; i++)
                {
                    for (int j = 0; j < 4; j++)
                        A[i, j] += row[i] * row[j];
                    A[i, 4] += row[i] * f;
                }
            }
            for (int c = 0; c < 4; c++)
            {
                int piv = c;
                for (int r = c + 1; r < 4; r++)
                    if (Math.Abs(A[r, c]) > Math.Abs(A[piv, c]))
                        piv = r;
                if (Math.Abs(A[piv, c]) < 1e-12)
                    return false;
                for (int j = 0; j < 5; j++)
                {
                    double t = A[c, j];
                    A[c, j] = A[piv, j];
                    A[piv, j] = t;
                }
                for (int r = 0; r < 4; r++)
                {
                    if (r == c)
                        continue;
                    double k = A[r, c] / A[c, c];
                    for (int j = c; j < 5; j++)
                        A[r, j] -= k * A[c, j];
                }
            }
            double a = A[0, 4] / A[0, 0], b = A[1, 4] / A[1, 1], cz = A[2, 4] / A[2, 2], d = A[3, 4] / A[3, 3];
            double r2 = d + a * a + b * b + cz * cz;
            float size = (max - min).magnitude;
            // A shallow, nearly flat patch gives a huge sphere deep inside the body: not trusted above 0.75 x the patch's own
            // size (test avatar: boob 0.32, butt 0.64, a shallow cap).
            if (r2 <= 0 || double.IsNaN(r2) || double.IsInfinity(r2) || Math.Sqrt(r2) > 0.75 * size)
                return false;
            center = m + new Vector3((float)a, (float)b, (float)cz);
            radius = (float)Math.Sqrt(r2);
            return true;
        }

        // Head: a capsule along the neck -> head direction around the sphere fit's centre, its radius the 80th percentile
        // distance to that axis, its length the 2nd to 98th percentile along it (dcain's hand-made head: capsule 0.05 x
        // 0.12 m; this gives 0.05 x 0.12). Without a trusted sphere fit: the old sphere around the median point.
        private static FitWorld FitHead(List<Vector3> verts, Vector3 up)
        {
            Vector3 c;
            float sr;
            if (!FitSphereLsq(verts, out c, out sr))
                return FitSphere(verts);
            var t = new List<float>(verts.Count);
            var d = new List<float>(verts.Count);
            foreach (Vector3 v in verts)
            {
                t.Add(Vector3.Dot(v - c, up));
                d.Add(Vector3.Cross(v - c, up).magnitude);
            }
            float lo = Quantile(t, 0.02f), hi = Quantile(t, 0.98f);
            return new FitWorld { center = c + up * ((lo + hi) * 0.5f), axis = up, radius = Percentile80(d), length = hi - lo };
        }

        // Boob / butt: the sphere fit of the skin that bone moves (dcain: spheres). Without a trusted fit: around the
        // vertices along the bone towards its child (no child: a boob points forward, a butt backward).
        private static FitWorld FitSoft(List<Vector3> verts, Transform bone, BodyPart part, Transform root)
        {
            Vector3 sc;
            float sr;
            if (FitSphereLsq(verts, out sc, out sr))
                return new FitWorld { sphere = true, center = sc, axis = Vector3.up, radius = sr };
            Vector3 axis = Vector3.zero;
            for (int i = 0; i < bone.childCount && axis == Vector3.zero; i++)
            {
                Vector3 to = bone.GetChild(i).position - bone.position;
                if (to.sqrMagnitude > 1e-8f)
                    axis = to.normalized;
            }
            if (axis == Vector3.zero)
                axis = part == BodyPart.BoobL || part == BodyPart.BoobR ? root.forward : -root.forward;
            return FitAxis(verts, Median(verts), axis);
        }

        // Chest, spine, hips: a capsule along the spine and one left to right, around the median point; the smaller one wins.
        // preferCapsule (spine, hips): the left-to-right capsule of FitAcross when it is one (dcain, 2026-11-16).
        private static FitWorld FitTorso(List<Vector3> verts, Transform bone, Transform end, Transform root, bool preferCapsule = false)
        {
            Vector3 c = Median(verts);
            Vector3 up = end != null && (end.position - bone.position).sqrMagnitude > 1e-8f ? (end.position - bone.position).normalized : root.up;
            Vector3 side = Vector3.ProjectOnPlane(root.right, up);
            side = side.sqrMagnitude > 1e-8f ? side.normalized : Vector3.Cross(up, root.forward).normalized;
            if (preferCapsule)
            {
                FitWorld wide = FitAcross(verts, c, side, up);
                if (wide.Half > 0f)
                    return wide;
            }
            FitWorld along = FitAxis(verts, c, up), across = FitAxis(verts, c, side);
            return Volume(across) < Volume(along) ? across : along;
        }

        private static FitWorld FitAxis(List<Vector3> verts, Vector3 c, Vector3 axis)
        {
            var d = new List<float>(verts.Count);
            var t = new List<float>(verts.Count);
            foreach (Vector3 v in verts)
            {
                Vector3 o = v - c;
                float along = Vector3.Dot(o, axis);
                t.Add(along);
                d.Add((o - axis * along).magnitude);
            }
            float r = Percentile80(d);
            float lo = Quantile(t, 0.05f), hi = Quantile(t, 0.95f);
            // The capsule spans lo..hi with its caps (5th to 95th percentile along the axis).
            return new FitWorld { center = c + axis * ((lo + hi) * 0.5f), axis = axis, radius = r, length = hi - lo };
        }

        private static float Volume(FitWorld f)
        {
            return Mathf.PI * f.radius * f.radius * (2f * f.Half) + 4f / 3f * Mathf.PI * f.radius * f.radius * f.radius;
        }

        // World shape -> the collider's values on its bone: the exact inverse of CleanFinder.Segment (center = bone.TransformPoint
        // (position), radius and height x the bone's largest scale, axis = bone.rotation * rotation * up). Then the world
        // values are read back the same way, so the drawing is what the collider will be.
        private static void WriteBack(FitPart fp, FitWorld f)
        {
            Transform bone = fp.bone;
            float scale = CleanFinder.MaxScale(bone);
            fp.ok = true;
            fp.position = bone.InverseTransformPoint(f.center);
            fp.radius = f.radius / scale;
            if (f.sphere || f.Half <= 0f)
            {
                fp.shape = VRCPhysBoneColliderBase.ShapeType.Sphere;
                fp.rotation = Quaternion.identity;
                fp.height = 0f;
            }
            else
            {
                fp.shape = VRCPhysBoneColliderBase.ShapeType.Capsule;
                fp.rotation = Quaternion.Inverse(bone.rotation) * Quaternion.FromToRotation(Vector3.up, f.axis);
                fp.height = f.length / scale;
            }
            Segment(fp, out fp.a, out fp.b, out fp.worldRadius);
        }

        // CleanFinder.Segment for fitted values (no collider component yet).
        internal static void Segment(FitPart fp, out Vector3 a, out Vector3 b, out float r)
        {
            Transform bone = fp.bone;
            float scale = CleanFinder.MaxScale(bone);
            Vector3 center = bone.TransformPoint(fp.position);
            r = Mathf.Max(0f, fp.radius) * scale;
            if (fp.shape == VRCPhysBoneColliderBase.ShapeType.Capsule)
            {
                float half = Mathf.Max(0f, fp.height * scale * 0.5f - r);
                Vector3 axis = bone.rotation * fp.rotation * Vector3.up;
                a = center + axis * half;
                b = center - axis * half;
            }
            else
            {
                a = center;
                b = center;
            }
        }

        private static bool NonUniform(Transform t)
        {
            Vector3 s = t.lossyScale;
            float max = CleanFinder.MaxScale(t), min = Mathf.Min(Mathf.Abs(s.x), Mathf.Min(Mathf.Abs(s.y), Mathf.Abs(s.z)));
            return max > 0f && (max - min) / max > 0.01f;
        }

        private static Vector3 Median(List<Vector3> verts)
        {
            var x = new List<float>(verts.Count);
            var y = new List<float>(verts.Count);
            var z = new List<float>(verts.Count);
            foreach (Vector3 v in verts)
            {
                x.Add(v.x);
                y.Add(v.y);
                z.Add(v.z);
            }
            return new Vector3(Quantile(x, 0.5f), Quantile(y, 0.5f), Quantile(z, 0.5f));
        }

        private static float Percentile80(List<float> values) { return Quantile(values, Percentile); }

        private static float Quantile(List<float> values, float q)
        {
            if (values.Count == 0)
                return 0f;
            values.Sort();
            // Between the two nearest values (the median of an even count is the middle of the two middle ones).
            float pos = Mathf.Clamp01(q) * (values.Count - 1);
            int lo = Mathf.FloorToInt(pos), hi = Mathf.Min(lo + 1, values.Count - 1);
            return Mathf.Lerp(values[lo], values[hi], pos - lo);
        }
    }
}

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker focus: what the studio camera frames (the toggle's own parts, the full body, or a body region from the
    // humanoid bones: Head, Face, Eyes, Chest, Hips, Hands, Feet; a plain non-humanoid avatar uses parts of its height)
    // and what else stays visible (Isolate: Hide all / Keep body dimmed / Keep everything). Works on the studio copy only.
    internal static class IconFocus
    {
        // The objects a toggle changes (its action rows' targetPath), each once, in row order.
        public static List<string> PartsOf(ToggleConfiguration toggle)
        {
            var paths = new List<string>();
            if (toggle == null)
                return paths;
            foreach (ToggleAction a in toggle.actions)
                if (a != null && !string.IsNullOrEmpty(a.targetPath) && !paths.Contains(a.targetPath))
                    paths.Add(a.targetPath);
            return paths;
        }

        // The transforms under root at these paths (missing paths are skipped).
        public static List<Transform> Find(Transform root, IEnumerable<string> paths)
        {
            var found = new List<Transform>();
            if (root == null || paths == null)
                return found;
            foreach (string p in paths)
            {
                Transform t = string.IsNullOrEmpty(p) ? null : root.Find(p);
                if (t != null && !found.Contains(t))
                    found.Add(t);
            }
            return found;
        }

        // Every renderer at or under these parts.
        public static HashSet<Renderer> PartRenderers(IEnumerable<Transform> parts)
        {
            var set = new HashSet<Renderer>();
            foreach (Transform t in parts)
                foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
                    set.Add(r);
            return set;
        }

        // Shows the parts: their objects and every parent up to the root become active, their renderers enabled.
        // A toggle that is off by default has its parts hidden; the Part shot must still show them.
        public static void ShowParts(Transform root, IEnumerable<Transform> parts)
        {
            foreach (Transform t in parts)
            {
                for (Transform p = t; p != null && p != root; p = p.parent)
                    p.gameObject.SetActive(true);
                foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
                {
                    r.gameObject.SetActive(true);
                    r.enabled = true;
                }
            }
        }

        // Isolate: HideAll turns every other renderer off, DimBody gives them the dim material, KeepAll leaves them.
        // No parts (Full body, a bone region) = nothing is isolated.
        public static void Isolate(Transform root, HashSet<Renderer> partRenderers, IconIsolate mode, Material dim)
        {
            if (mode == IconIsolate.KeepAll || partRenderers == null || partRenderers.Count == 0)
                return;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (partRenderers.Contains(r))
                    continue;
                if (mode == IconIsolate.HideAll || dim == null)
                {
                    r.enabled = false;
                    continue;
                }
                var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int i = 0; i < mats.Length; i++)
                    mats[i] = dim;
                r.sharedMaterials = mats;
            }
        }

        // Bounds of the renderers that would draw (active object, enabled renderer). False when there are none.
        public static bool TryBounds(IEnumerable<Renderer> renderers, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Renderer r in renderers)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                Bounds rb;
                if (r is SkinnedMeshRenderer smr)
                {
                    if (smr.sharedMesh == null)
                        continue;
                    rb = PosedBounds(smr);
                }
                else
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (!(r is MeshRenderer) || mf == null || mf.sharedMesh == null)
                        continue;
                    rb = r.bounds;
                }
                if (!any)
                    bounds = rb;
                else
                    bounds.Encapsulate(rb);
                any = true;
            }
            return any;
        }

        static Mesh bakeBuffer;

        // Frees the shared bake mesh (IconStudio.Dispose), so no hidden mesh is left after a domain reload.
        public static void ReleaseBakeBuffer()
        {
            if (bakeBuffer != null)
                Object.DestroyImmediate(bakeBuffer);
            bakeBuffer = null;
        }

        // The real box of a skinned mesh in its current pose and blendshapes. renderer.bounds is no use here: VRChat
        // avatars often give every skinned mesh the same 2 m box (a test avatar: all 19 renderers, 2026-12-17).
        static Bounds PosedBounds(SkinnedMeshRenderer smr)
        {
            if (bakeBuffer == null)
                bakeBuffer = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            smr.BakeMesh(bakeBuffer, true);
            bakeBuffer.RecalculateBounds();
            Bounds local = bakeBuffer.bounds;
            // Baked vertices are in the renderer's space with its scale already applied: only position and rotation left.
            Matrix4x4 m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
            var world = new Bounds(m.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                world.Encapsulate(m.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return world;
        }

        // The box the camera frames for this focus, in the copy's world space. source = the scene avatar (its humanoid
        // bones are read there and found in the copy by path). Falls back to the full body when the focus has nothing.
        public static Bounds FocusBounds(Transform copyRoot, GameObject source, IconFocusKind focus, IList<Transform> parts)
        {
            TryBounds(copyRoot.GetComponentsInChildren<Renderer>(true), out Bounds full);
            if (full.size == Vector3.zero)
                full = new Bounds(copyRoot.position + Vector3.up, Vector3.one * 2f);
            if (focus == IconFocusKind.FullBody)
                return full;
            if (focus == IconFocusKind.ToggleParts)
                return parts != null && TryBounds(PartRenderers(parts), out Bounds b) ? b : full;

            float h = full.size.y;
            Animator anim = source != null ? source.GetComponent<Animator>() : null;
            bool human = anim != null && anim.isHuman && anim.avatar != null;
            if (!human)
                return HeightRegion(full, focus);

            Vector3? Bone(HumanBodyBones bone)
            {
                Transform t = anim.GetBoneTransform(bone);
                if (t == null)
                    return null;
                string path = AnimationUtility.CalculateTransformPath(t, source.transform);
                Transform c = string.IsNullOrEmpty(path) ? copyRoot : copyRoot.Find(path);
                return c != null ? c.position : (Vector3?)null;
            }

            Vector3? head = Bone(HumanBodyBones.Head);
            Vector3 fwd = copyRoot.forward;
            switch (focus)
            {
                case IconFocusKind.Head:
                    return head.HasValue ? Cube(head.Value + Vector3.up * 0.05f * h, 0.18f * h) : HeightRegion(full, focus);
                case IconFocusKind.Face:
                    return head.HasValue ? Cube(head.Value + Vector3.up * 0.04f * h + fwd * 0.03f * h, 0.12f * h) : HeightRegion(full, focus);
                case IconFocusKind.Eyes:
                {
                    Vector3? l = Bone(HumanBodyBones.LeftEye), r = Bone(HumanBodyBones.RightEye);
                    if (l.HasValue && r.HasValue)
                        return Cube((l.Value + r.Value) * 0.5f, 0.07f * h);
                    return head.HasValue ? Cube(head.Value + Vector3.up * 0.05f * h + fwd * 0.03f * h, 0.07f * h) : HeightRegion(full, focus);
                }
                case IconFocusKind.Chest:
                {
                    Vector3? c = Bone(HumanBodyBones.UpperChest) ?? Bone(HumanBodyBones.Chest);
                    return c.HasValue ? Cube(c.Value, 0.25f * h) : HeightRegion(full, focus);
                }
                case IconFocusKind.Hips:
                {
                    Vector3? c = Bone(HumanBodyBones.Hips);
                    return c.HasValue ? Cube(c.Value, 0.25f * h) : HeightRegion(full, focus);
                }
                case IconFocusKind.Hands:
                    return Pair(Bone(HumanBodyBones.LeftHand), Bone(HumanBodyBones.RightHand), 0.08f * h) ?? HeightRegion(full, focus);
                case IconFocusKind.Feet:
                    return Pair(Bone(HumanBodyBones.LeftFoot), Bone(HumanBodyBones.RightFoot), 0.08f * h) ?? HeightRegion(full, focus);
            }
            return full;
        }

        static Bounds Cube(Vector3 centre, float size)
        {
            return new Bounds(centre, Vector3.one * size);
        }

        static Bounds? Pair(Vector3? a, Vector3? b, float pad)
        {
            if (!a.HasValue && !b.HasValue)
                return null;
            var box = new Bounds(a ?? b.Value, Vector3.one * pad * 2f);
            if (a.HasValue && b.HasValue)
                box.Encapsulate(new Bounds(b.Value, Vector3.one * pad * 2f));
            return box;
        }

        // A region of a non-humanoid avatar, as a band of its height (0 = feet, 1 = top).
        static Bounds HeightRegion(Bounds full, IconFocusKind focus)
        {
            float lo, hi;
            bool narrow = true;
            switch (focus)
            {
                case IconFocusKind.Head: lo = 0.85f; hi = 1f; break;
                case IconFocusKind.Face: lo = 0.87f; hi = 0.98f; break;
                case IconFocusKind.Eyes: lo = 0.90f; hi = 0.95f; break;
                case IconFocusKind.Chest: lo = 0.62f; hi = 0.80f; break;
                case IconFocusKind.Hips: lo = 0.45f; hi = 0.60f; break;
                case IconFocusKind.Hands: lo = 0.40f; hi = 0.56f; narrow = false; break;
                case IconFocusKind.Feet: lo = 0f; hi = 0.10f; narrow = false; break;
                default: return full;
            }
            float h = full.size.y;
            float y0 = full.min.y + lo * h, y1 = full.min.y + hi * h;
            float w = narrow ? Mathf.Min(full.size.x, (y1 - y0) * 1.4f) : full.size.x;
            var c = new Vector3(full.center.x, (y0 + y1) * 0.5f, full.center.z);
            return new Bounds(c, new Vector3(w, y1 - y0, Mathf.Min(full.size.z, Mathf.Max(w, y1 - y0))));
        }
    }
}

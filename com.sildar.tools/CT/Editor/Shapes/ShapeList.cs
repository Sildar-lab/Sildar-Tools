using System;
using System.Collections.Generic;
using System.Linq;
using Sildar.ToggleTweak.Editor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Shapes tab data: the meshes of an avatar that have blendshapes (face mesh first), each split into name groups
    // (same grouping as Toggle Tweak's picker: BlendShapeGroups), the "vrc." viseme shapes left out, and the search match.
    // No UI here. The tab (ComponentTweakWindowShapes.cs) shows it; the sliders edit the scene weights.
    internal sealed class ShapeGroup
    {
        public string name;
        public List<int> indices = new List<int>();   // blendshape indices of the mesh, in mesh order
    }

    internal sealed class ShapeMesh
    {
        public SkinnedMeshRenderer renderer;
        public string path;     // object path below the avatar root
        public bool face;       // the descriptor's viseme mesh
        public int count;       // listed shapes
        public List<ShapeGroup> groups = new List<ShapeGroup>();
    }

    // The Filter popup of the Shapes tab.
    internal enum ShapeFilter { All, Hide0, Animated, Limited, Pinned, Changed, Differs }

    // What the FX layer says about one shape (for the "anim N clips" and "max N (limit)" notes and the Animated / Limited filters).
    internal sealed class ShapeFact
    {
        public int clips;       // FX clips that write the shape
        public int max = -1;    // the limit applied by Limit shapes (percent), -1 = none
    }

    internal sealed class ShapeFacts
    {
        private readonly Dictionary<string, ShapeFact> byKey = new Dictionary<string, ShapeFact>();

        internal static string Key(string meshPath, string shape) { return meshPath + "|" + shape; }

        internal ShapeFact Get(string meshPath, string shape)
        {
            ShapeFact f;
            return byKey.TryGetValue(Key(meshPath, shape), out f) ? f : null;
        }

        internal ShapeFact Add(string meshPath, string shape)
        {
            ShapeFact f;
            if (!byKey.TryGetValue(Key(meshPath, shape), out f))
                byKey[Key(meshPath, shape)] = f = new ShapeFact();
            return f;
        }

        // Read from the avatar's own FX controller with TT's ShapeLimit (no data asset needed; no TT data asset, so TT's own cards count as creator layers).
        internal static ShapeFacts Read(GameObject avatar, List<ShapeMesh> meshes)
        {
            var facts = new ShapeFacts();
            AnimatorController fx = FxOf(avatar);
            if (fx == null)
                return facts;
            foreach (ShapeMesh m in meshes)
            {
                foreach (ShapeUse use in ShapeLimit.Find(fx, null, m.path))
                    facts.Add(m.path, use.shape).clips = use.clips.Count;
                foreach (var applied in ShapeLimit.Applied(fx, null, m.path))
                    facts.Add(m.path, applied.Key).max = applied.Value.Key;
            }
            return facts;
        }

        private static AnimatorController FxOf(GameObject avatar)
        {
            var d = avatar == null ? null : avatar.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
            if (d == null || d.baseAnimationLayers == null)
                return null;
            foreach (var l in d.baseAnimationLayers)
                if (l.type == VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.AnimLayerType.FX && !l.isDefault)
                    return l.animatorController as AnimatorController;
            return null;
        }

        // "anim 1 clip" / "anim 3 clips", "max 80 (limit)", both with a gap; empty when the FX says nothing.
        internal string Note(string meshPath, string shape)
        {
            ShapeFact f = Get(meshPath, shape);
            if (f == null)
                return "";
            string anim = f.clips > 0 ? "anim " + f.clips + (f.clips == 1 ? " clip" : " clips") : "";
            string max = f.max >= 0 ? "max " + f.max + " (limit)" : "";
            return anim.Length > 0 && max.Length > 0 ? anim + "  " + max : anim + max;
        }
    }

    internal static class ShapeList
    {
        // Viseme shapes ("vrc.") are driven by VRChat, so they are never listed (same rule as the TT picker).
        internal static bool IsListed(string shapeName)
        {
            return shapeName != null && !shapeName.StartsWith("vrc.", StringComparison.OrdinalIgnoreCase);
        }

        // The meshes with at least one listed shape: the face mesh first, then the others in Hierarchy order.
        internal static List<ShapeMesh> Build(GameObject avatar)
        {
            var list = new List<ShapeMesh>();
            if (avatar == null)
                return list;
            SkinnedMeshRenderer faceMesh = null;
            var descriptor = avatar.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
            if (descriptor != null)
                faceMesh = descriptor.VisemeSkinnedMesh;
            foreach (SkinnedMeshRenderer r in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r == null || r.sharedMesh == null)
                    continue;
                List<ShapeGroup> groups = Group(r.sharedMesh);
                int count = groups.Sum(g => g.indices.Count);
                if (count == 0)
                    continue;
                var m = new ShapeMesh
                {
                    renderer = r, face = r == faceMesh, count = count, groups = groups,
                    path = AvatarDescriptorUtility.PathOf(r.transform, avatar)
                };
                if (m.face)
                    list.Insert(0, m);
                else
                    list.Add(m);
            }
            return list;
        }

        // The listed shapes of a mesh in name groups: alphabetical, a word used once goes to "Other" (last).
        internal static List<ShapeGroup> Group(Mesh mesh)
        {
            var result = new List<ShapeGroup>();
            var other = new ShapeGroup { name = BlendShapeGroups.OtherName };
            var byName = new Dictionary<string, ShapeGroup>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; mesh != null && i < mesh.blendShapeCount; i++)
            {
                string shape = mesh.GetBlendShapeName(i);
                if (!IsListed(shape))
                    continue;
                string key = BlendShapeGroups.Of(shape);
                ShapeGroup g;
                if (!byName.TryGetValue(key, out g))
                    byName[key] = g = new ShapeGroup { name = key };
                g.indices.Add(i);
            }
            foreach (ShapeGroup g in byName.Values.OrderBy(g => g.name, StringComparer.OrdinalIgnoreCase))
            {
                if (g.indices.Count > 1 && !g.name.Equals(BlendShapeGroups.OtherName, StringComparison.OrdinalIgnoreCase))
                    result.Add(g);
                else
                    other.indices.AddRange(g.indices);
            }
            if (other.indices.Count > 0)
            {
                other.indices.Sort();
                result.Add(other);
            }
            return result;
        }

        // The search of the list: empty matches everything; else the text is in the mesh name or path, or in the shape name.
        internal static bool MeshMatches(ShapeMesh m, string search)
        {
            return string.IsNullOrWhiteSpace(search) || Contains(m.path, search);
        }

        private static bool Contains(string text, string search)
        {
            return text != null && text.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // How many listed shapes the scene weight of the mesh sets above 0 (the "N ≠ 0" of the mesh line).
        internal static int NonZero(ShapeMesh m)
        {
            if (m.renderer == null)
                return 0;
            int n = 0;
            foreach (ShapeGroup g in m.groups)
                foreach (int i in g.indices)
                    if (Mathf.Abs(m.renderer.GetBlendShapeWeight(i)) > 0.0001f)
                        n++;
            return n;
        }

        // Does the shape pass the Filter popup? pinned holds ShapeFacts.Key values; facts may be null (no FX); baseline (ShapeFacts.Key ->
        // weight of the last Load or Save, null before one) is what "Changed since load" compares with.
        internal static bool Passes(ShapeMesh m, int index, ShapeFilter filter, ShapeFacts facts, HashSet<string> pinned, Dictionary<string, float> baseline = null, ShapeCompare compare = null)
        {
            if (filter == ShapeFilter.All)
                return true;
            if (Removed(m))
                return false;
            string shape = m.renderer.sharedMesh.GetBlendShapeName(index);
            ShapeFact f = facts == null ? null : facts.Get(m.path, shape);
            switch (filter)
            {
                case ShapeFilter.Hide0: return Mathf.Abs(m.renderer.GetBlendShapeWeight(index)) > 0.0001f;
                case ShapeFilter.Animated: return f != null && f.clips > 0;
                case ShapeFilter.Limited: return f != null && f.max >= 0;
                case ShapeFilter.Pinned: return pinned != null && pinned.Contains(ShapeFacts.Key(m.path, shape));
                case ShapeFilter.Differs: return compare != null && compare.Differs(m, index);
                case ShapeFilter.Changed:
                    float was;
                    return baseline != null && baseline.TryGetValue(ShapeFacts.Key(m.path, shape), out was)
                        && Mathf.Abs(m.renderer.GetBlendShapeWeight(index) - was) > CopyBlendShapes.WeightEps;
            }
            return true;
        }

        // Search and Filter together: the shapes of the group both let through.
        internal static List<int> Visible(ShapeMesh m, ShapeGroup g, string search, ShapeFilter filter, ShapeFacts facts, HashSet<string> pinned, Dictionary<string, float> baseline = null, ShapeCompare compare = null)
        {
            return Visible(m, g, search).Where(i => Passes(m, i, filter, facts, pinned, baseline, compare)).ToList();
        }

        // The shapes of the group the search shows (all of them without a search).
        internal static List<int> Visible(ShapeMesh m, ShapeGroup g, string search)
        {
            if (string.IsNullOrWhiteSpace(search) || MeshMatches(m, search))
                return g.indices;
            if (Removed(m))
                return new List<int>();
            return g.indices.Where(i => Contains(m.renderer.sharedMesh.GetBlendShapeName(i), search)).ToList();
        }

        // The mesh (or its renderer) was removed after the list was built: the tab shows it as "(removed)".
        private static bool Removed(ShapeMesh m)
        {
            return m.renderer == null || m.renderer.sharedMesh == null;
        }
    }
}

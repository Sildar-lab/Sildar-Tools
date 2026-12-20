using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Shapes tab, Compare: the blendshape weights of a 2nd avatar next to the first one's list. Shapes are matched by mesh path +
    // shape name (the same keys as ShapeFacts.Key). The 2nd weight is read live from the 2nd avatar's renderer, so an edit there
    // shows at the next poll. Nothing on the 2nd avatar is ever changed. No UI here; ComponentTweakWindowShapes.cs shows it.
    internal sealed class ShapeCompare
    {
        private struct Slot
        {
            public SkinnedMeshRenderer renderer;
            public int index;
        }

        private readonly Dictionary<string, Slot> second = new Dictionary<string, Slot>();
        public GameObject secondAvatar;
        // "mesh path / shape: only on <avatar>" and "mesh path: only on <avatar>" lines for what one avatar has and the other has not.
        public readonly List<string> onlyOne = new List<string>();

        internal static ShapeCompare Build(GameObject first, List<ShapeMesh> firstMeshes, GameObject secondAvatar)
        {
            var c = new ShapeCompare { secondAvatar = secondAvatar };
            if (first == null || secondAvatar == null)
                return c;
            List<ShapeMesh> secondMeshes = ShapeList.Build(secondAvatar);
            var firstPaths = new HashSet<string>();
            foreach (ShapeMesh m in firstMeshes)
                firstPaths.Add(m.path);
            var secondPaths = new HashSet<string>();
            foreach (ShapeMesh m in secondMeshes)
            {
                secondPaths.Add(m.path);
                foreach (ShapeGroup g in m.groups)
                    foreach (int i in g.indices)
                        c.second[ShapeFacts.Key(m.path, m.renderer.sharedMesh.GetBlendShapeName(i))] = new Slot { renderer = m.renderer, index = i };
            }
            foreach (ShapeMesh m in firstMeshes)
            {
                if (!secondPaths.Contains(m.path))
                {
                    c.onlyOne.Add(Label(m.path) + ": only on " + first.name);
                    continue;
                }
                foreach (ShapeGroup g in m.groups)
                    foreach (int i in g.indices)
                    {
                        string shape = m.renderer.sharedMesh.GetBlendShapeName(i);
                        if (!c.second.ContainsKey(ShapeFacts.Key(m.path, shape)))
                            c.onlyOne.Add(Label(m.path) + " / " + shape + ": only on " + first.name);
                    }
            }
            foreach (ShapeMesh m in secondMeshes)
            {
                if (!firstPaths.Contains(m.path))
                {
                    c.onlyOne.Add(Label(m.path) + ": only on " + secondAvatar.name);
                    continue;
                }
                ShapeMesh fm = firstMeshes.Find(x => x.path == m.path);
                foreach (ShapeGroup g in m.groups)
                    foreach (int i in g.indices)
                    {
                        string shape = m.renderer.sharedMesh.GetBlendShapeName(i);
                        if (fm.renderer.sharedMesh.GetBlendShapeIndex(shape) < 0)
                            c.onlyOne.Add(Label(m.path) + " / " + shape + ": only on " + secondAvatar.name);
                    }
            }
            return c;
        }

        private static string Label(string path)
        {
            return path.Length > 0 ? path : "(root)";
        }

        // The 2nd avatar's weight of the shape; false when it has no such mesh or shape.
        internal bool TryGet(string meshPath, string shape, out float weight)
        {
            weight = 0f;
            Slot s;
            if (!second.TryGetValue(ShapeFacts.Key(meshPath, shape), out s) || s.renderer == null || s.renderer.sharedMesh == null
                || s.index >= s.renderer.sharedMesh.blendShapeCount)
                return false;
            weight = s.renderer.GetBlendShapeWeight(s.index);
            return true;
        }

        // Both avatars have the shape and the weights differ.
        internal bool Differs(ShapeMesh m, int index)
        {
            float other;
            return m.renderer != null && TryGet(m.path, m.renderer.sharedMesh.GetBlendShapeName(index), out other)
                && Mathf.Abs(m.renderer.GetBlendShapeWeight(index) - other) > CopyBlendShapes.WeightEps;
        }

        // One entry per shown shape that differs from the 2nd avatar: source = null, `to` = the 2nd weight, so CopyBlendShapes.ApplyEntries
        // sets the first avatar's shape. `shown` gives the rows the search and filter list for a group; the 2nd avatar is never an entry target.
        internal List<CopyBlendEntry> Entries(List<ShapeMesh> meshes, System.Func<ShapeMesh, ShapeGroup, List<int>> shown)
        {
            var list = new List<CopyBlendEntry>();
            foreach (ShapeMesh m in meshes)
                foreach (ShapeGroup g in m.groups)
                    foreach (int i in shown(m, g))
                    {
                        float other;
                        string shape = m.renderer.sharedMesh.GetBlendShapeName(i);
                        if (Differs(m, i) && TryGet(m.path, shape, out other))
                            list.Add(new CopyBlendEntry { path = m.path, shape = shape, target = m.renderer, from = m.renderer.GetBlendShapeWeight(i), to = other });
                    }
            return list;
        }

        // How many listed shapes of the mesh differ (the "n differ" of the mesh line).
        internal int DiffCount(ShapeMesh m)
        {
            int n = 0;
            foreach (ShapeGroup g in m.groups)
                foreach (int i in g.indices)
                    if (Differs(m, i))
                        n++;
            return n;
        }
    }
}

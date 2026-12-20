#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Soften on mesh (Mask tab, plan te-mask-maker P4): smooths the vertex weights over the mesh neighbours. Vertices at the same
    // position (a UV seam splits them) are welded into one point, so the gradient stays continuous across the seam.
    internal static class MeshWeightSmoother
    {
        private const float WeldGrid = 10000f;   // positions are welded at 0.1 mm

        // How many smoothing passes really run: none for a Hard edge (the Soften slider is greyed there).
        internal static int EffectiveIterations(bool hardEdge, int iterations)
        {
            return hardEdge ? 0 : Mathf.Max(0, iterations);
        }

        // One weight per vertex in, one out. Each pass moves a point halfway to the mean of its neighbours (points that share a
        // triangle edge). Vertices no triangle uses keep their weight. Welded copies start at their largest weight and end equal.
        internal static float[] Smooth(Vector3[] positions, int[] triangles, float[] weights, int iterations)
        {
            var result = (float[])weights.Clone();
            if (iterations <= 0 || triangles.Length < 3) return result;
            var weld = new Dictionary<Vector3Int, int>();
            var point = new int[positions.Length];
            for (int v = 0; v < point.Length; v++) point[v] = -1;
            foreach (int v in triangles)
            {
                if (point[v] >= 0) continue;
                var key = new Vector3Int(Mathf.RoundToInt(positions[v].x * WeldGrid), Mathf.RoundToInt(positions[v].y * WeldGrid), Mathf.RoundToInt(positions[v].z * WeldGrid));
                int id;
                if (!weld.TryGetValue(key, out id)) { id = weld.Count; weld[key] = id; }
                point[v] = id;
            }
            int count = weld.Count;
            var value = new float[count];
            for (int v = 0; v < point.Length; v++)
                if (point[v] >= 0) value[point[v]] = Mathf.Max(value[point[v]], weights[v]);
            var neighbours = new HashSet<int>[count];
            for (int i = 0; i < count; i++) neighbours[i] = new HashSet<int>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int a = point[triangles[t]], b = point[triangles[t + 1]], c = point[triangles[t + 2]];
                Link(neighbours, a, b); Link(neighbours, b, c); Link(neighbours, c, a);
            }
            var next = new float[count];
            for (int pass = 0; pass < iterations; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    if (neighbours[i].Count == 0) { next[i] = value[i]; continue; }
                    float sum = 0f;
                    foreach (int n in neighbours[i]) sum += value[n];
                    next[i] = 0.5f * value[i] + 0.5f * sum / neighbours[i].Count;
                }
                float[] swap = value; value = next; next = swap;
            }
            for (int v = 0; v < point.Length; v++)
                if (point[v] >= 0) result[v] = Mathf.Clamp01(value[point[v]]);
            return result;
        }

        private static void Link(HashSet<int>[] neighbours, int a, int b)
        {
            if (a == b) return;
            neighbours[a].Add(b);
            neighbours[b].Add(a);
        }
    }
}
#endif

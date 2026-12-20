#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // One UV island: the triangles that touch each other in UV space (vertices at the same UV position count as one).
    internal sealed class MaskIsland
    {
        internal int Id;
        internal int Triangles;
        internal Vector2 Min, Max;
    }

    // The islands of a triangle list. TriangleIsland is per triangle (index = position in the list / 3), VertexIsland per mesh
    // vertex (-1 = no selected triangle uses it). Islands are numbered by size, biggest first.
    internal sealed class MaskIslands
    {
        internal List<MaskIsland> Islands = new List<MaskIsland>();
        internal int[] TriangleIsland = new int[0];
        internal int[] VertexIsland = new int[0];
    }

    // Weight sources of the Mask tab (P3 UV islands, P3b bone weights, P4 blendshape, P4b distance to another mesh). A source gives every mesh vertex a weight 0..1; the rasterizer draws it.
    internal static class MaskWeightSource
    {
        // Finds the UV islands of the triangles (flat list, 3 indices each). Pure function.
        internal static MaskIslands FindIslands(Vector2[] uv, int[] triangles)
        {
            var result = new MaskIslands { VertexIsland = new int[uv.Length], TriangleIsland = new int[triangles.Length / 3] };
            for (int i = 0; i < uv.Length; i++) result.VertexIsland[i] = -1;
            var parent = new int[uv.Length];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            var used = new bool[uv.Length];
            var byPosition = new Dictionary<long, int>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                for (int k = 0; k < 3; k++)
                {
                    int v = triangles[t + k];
                    used[v] = true;
                    long key = ((long)Mathf.RoundToInt(uv[v].x * 65536f) << 32) ^ (uint)Mathf.RoundToInt(uv[v].y * 65536f);
                    int other;
                    if (byPosition.TryGetValue(key, out other)) Union(parent, v, other); else byPosition[key] = v;
                }
                Union(parent, triangles[t], triangles[t + 1]);
                Union(parent, triangles[t + 1], triangles[t + 2]);
            }
            // Group by root; number the groups by triangle count (biggest first, ties by first appearance).
            var rootOrder = new List<int>();
            var count = new Dictionary<int, int>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int root = Find(parent, triangles[t]);
                int c;
                if (!count.TryGetValue(root, out c)) rootOrder.Add(root);
                count[root] = c + 1;
            }
            var sorted = new List<int>(rootOrder);
            var order = new Dictionary<int, int>();
            for (int i = 0; i < rootOrder.Count; i++) order[rootOrder[i]] = i;
            sorted.Sort((a, b) => count[a] != count[b] ? count[b].CompareTo(count[a]) : order[a].CompareTo(order[b]));
            var idOf = new Dictionary<int, int>();
            for (int i = 0; i < sorted.Count; i++)
            {
                idOf[sorted[i]] = i;
                result.Islands.Add(new MaskIsland { Id = i, Triangles = count[sorted[i]], Min = new Vector2(float.MaxValue, float.MaxValue), Max = new Vector2(float.MinValue, float.MinValue) });
            }
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int id = idOf[Find(parent, triangles[t])];
                result.TriangleIsland[t / 3] = id;
                MaskIsland island = result.Islands[id];
                for (int k = 0; k < 3; k++)
                {
                    int v = triangles[t + k];
                    result.VertexIsland[v] = id;
                    island.Min = Vector2.Min(island.Min, uv[v]);
                    island.Max = Vector2.Max(island.Max, uv[v]);
                }
            }
            return result;
        }

        private static int Find(int[] parent, int v)
        {
            while (parent[v] != v)
            {
                parent[v] = parent[parent[v]];
                v = parent[v];
            }
            return v;
        }

        private static void Union(int[] parent, int a, int b)
        {
            int ra = Find(parent, a), rb = Find(parent, b);
            if (ra != rb) parent[Mathf.Max(ra, rb)] = Mathf.Min(ra, rb);
        }

        // The bone weights of a skinned renderer's mesh (one entry per vertex) and its bone list, or null with a reason.
        internal static BoneWeight[] BonesOf(Renderer renderer, Mesh mesh, out Transform[] bones, out string problem)
        {
            bones = null;
            problem = null;
            var skinned = renderer as SkinnedMeshRenderer;
            if (skinned == null) { problem = "Bones need a skinned mesh renderer. This one is a plain mesh."; return null; }
            if (!mesh.isReadable)
            {
                problem = "The mesh " + mesh.name + " can not be read. Select its model file and turn on Read/Write in the Model import settings.";
                return null;
            }
            BoneWeight[] weights = mesh.boneWeights;
            bones = skinned.bones;
            if (weights.Length != mesh.vertexCount || bones == null || bones.Length == 0)
            {
                bones = null;
                problem = "The mesh " + mesh.name + " has no bone weights.";
                return null;
            }
            return weights;
        }

        // For each bone: how many of the vertices used by the triangles it moves (any weight above 0).
        internal static int[] BoneVertexCounts(BoneWeight[] weights, int[] triangles, int boneCount)
        {
            var counts = new int[boneCount];
            var seen = new bool[weights.Length];
            foreach (int v in triangles)
            {
                if (seen[v]) continue;
                seen[v] = true;
                BoneWeight w = weights[v];
                if (w.weight0 > 0f && w.boneIndex0 < boneCount) counts[w.boneIndex0]++;
                if (w.weight1 > 0f && w.boneIndex1 < boneCount && w.boneIndex1 != w.boneIndex0) counts[w.boneIndex1]++;
                if (w.weight2 > 0f && w.boneIndex2 < boneCount && w.boneIndex2 != w.boneIndex0 && w.boneIndex2 != w.boneIndex1) counts[w.boneIndex2]++;
                if (w.weight3 > 0f && w.boneIndex3 < boneCount && w.boneIndex3 != w.boneIndex0 && w.boneIndex3 != w.boneIndex1 && w.boneIndex3 != w.boneIndex2) counts[w.boneIndex3]++;
            }
            return counts;
        }

        // The picked bones plus, when asked, every bone of the list that sits below one of them in the hierarchy.
        internal static HashSet<int> ExpandBones(Transform[] bones, ICollection<int> picked, bool includeChildren)
        {
            var result = new HashSet<int>();
            foreach (int i in picked)
            {
                if (i < 0 || i >= bones.Length || bones[i] == null) continue;
                result.Add(i);
                if (!includeChildren) continue;
                for (int j = 0; j < bones.Length; j++)
                    if (bones[j] != null && bones[j].IsChildOf(bones[i])) result.Add(j);
            }
            return result;
        }

        // Vertex weights from bones: the sum of the weights of the chosen bones on each vertex (0..1).
        internal static float[] BoneWeights(BoneWeight[] weights, ICollection<int> bones)
        {
            var result = new float[weights.Length];
            for (int v = 0; v < result.Length; v++)
            {
                BoneWeight w = weights[v];
                float sum = 0f;
                if (bones.Contains(w.boneIndex0)) sum += w.weight0;
                if (bones.Contains(w.boneIndex1)) sum += w.weight1;
                if (bones.Contains(w.boneIndex2)) sum += w.weight2;
                if (bones.Contains(w.boneIndex3)) sum += w.weight3;
                result[v] = Mathf.Clamp01(sum);
            }
            return result;
        }

        // How far each vertex moves in a blendshape: the longest delta over all frames of the shape. One entry per mesh vertex.
        internal static float[] BlendShapeDeltas(Mesh mesh, int shape)
        {
            var result = new float[mesh.vertexCount];
            if (shape < 0 || shape >= mesh.blendShapeCount) return result;
            var delta = new Vector3[mesh.vertexCount];
            for (int f = 0; f < mesh.GetBlendShapeFrameCount(shape); f++)
            {
                mesh.GetBlendShapeFrameVertices(shape, f, delta, null, null);
                for (int v = 0; v < result.Length; v++) result[v] = Mathf.Max(result[v], delta[v].magnitude);
            }
            return result;
        }

        // Vertex weights from blendshape deltas: 1 where the vertex moves more than threshold (0..1) of the biggest move, else 0.
        // Nothing moves (all deltas 0) = all 0.
        internal static float[] BlendShapeWeights(float[] deltas, float threshold)
        {
            float max = 0f;
            foreach (float d in deltas) max = Mathf.Max(max, d);
            var result = new float[deltas.Length];
            if (max <= 0f) return result;
            for (int v = 0; v < result.Length; v++) result[v] = deltas[v] > 0f && deltas[v] > threshold * max ? 1f : 0f;
            return result;
        }

        // The weight of a point at distance d from the other mesh: 1 at the other mesh, 0 at maxDistance and beyond. Smooth is an ease curve (smoothstep).
        internal static float DistanceFalloff(float d, float maxDistance, bool smooth)
        {
            if (maxDistance <= 0f) return 0f;
            float t = Mathf.Clamp01(1f - d / maxDistance);
            return smooth ? t * t * (3f - 2f * t) : t;
        }

        // Vertex weights from the distance to another mesh (positions and distance in the same unit, e.g. metres in world space):
        // 1 on the other mesh's triangles, fading to 0 at maxDistance (Linear / Smooth). Nearest triangle through a grid. progress (0..1)
        // may return true to cancel: the result is then null. No triangle in the other mesh gives null too (refused by the caller).
        internal static float[] DistanceWeights(Vector3[] points, Vector3[] otherVertices, int[] otherTriangles, float maxDistance, bool smooth, Func<float, bool> progress = null)
        {
            if (otherTriangles == null || otherTriangles.Length < 3 || maxDistance <= 0f) return null;
            int triCount = otherTriangles.Length / 3;
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            foreach (int i in otherTriangles) { min = Vector3.Min(min, otherVertices[i]); max = Vector3.Max(max, otherVertices[i]); }
            Vector3 size = max - min;
            float cell = Mathf.Max(maxDistance, Mathf.Max(size.x, Mathf.Max(size.y, size.z)) / 64f);   // at most ~64 cells per axis
            if (cell <= 0f) cell = maxDistance;
            int reach = Mathf.Max(1, Mathf.CeilToInt(maxDistance / cell));
            var grid = new Dictionary<long, List<int>>();
            for (int t = 0; t < triCount; t++)
            {
                Vector3 a = otherVertices[otherTriangles[t * 3]], b = otherVertices[otherTriangles[t * 3 + 1]], c = otherVertices[otherTriangles[t * 3 + 2]];
                Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
                int x0 = CellOf(lo.x, min.x, cell), x1 = CellOf(hi.x, min.x, cell), y0 = CellOf(lo.y, min.y, cell), y1 = CellOf(hi.y, min.y, cell), z0 = CellOf(lo.z, min.z, cell), z1 = CellOf(hi.z, min.z, cell);
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                        for (int z = z0; z <= z1; z++)
                        {
                            List<int> list;
                            long key = CellKey(x, y, z);
                            if (!grid.TryGetValue(key, out list)) { list = new List<int>(); grid[key] = list; }
                            list.Add(t);
                        }
            }
            var result = new float[points.Length];
            var stamp = new int[triCount];
            float maxSq = maxDistance * maxDistance;
            for (int p = 0; p < points.Length; p++)
            {
                if (progress != null && (p & 255) == 0 && progress(p / (float)points.Length)) return null;
                Vector3 pt = points[p];
                int cx = CellOf(pt.x, min.x, cell), cy = CellOf(pt.y, min.y, cell), cz = CellOf(pt.z, min.z, cell);
                float best = maxSq;
                bool found = false;
                for (int x = cx - reach; x <= cx + reach; x++)
                    for (int y = cy - reach; y <= cy + reach; y++)
                        for (int z = cz - reach; z <= cz + reach; z++)
                        {
                            List<int> list;
                            if (!grid.TryGetValue(CellKey(x, y, z), out list)) continue;
                            foreach (int t in list)
                            {
                                if (stamp[t] == p + 1) continue;
                                stamp[t] = p + 1;
                                float sq = (ClosestPointOnTriangle(pt, otherVertices[otherTriangles[t * 3]], otherVertices[otherTriangles[t * 3 + 1]], otherVertices[otherTriangles[t * 3 + 2]]) - pt).sqrMagnitude;
                                if (sq <= best) { best = sq; found = true; }
                            }
                        }
                result[p] = found ? DistanceFalloff(Mathf.Sqrt(best), maxDistance, smooth) : 0f;
            }
            return result;
        }

        private static int CellOf(float v, float origin, float cell) { return Mathf.FloorToInt((v - origin) / cell); }

        private static long CellKey(int x, int y, int z) { return ((long)(x + 1048576) << 42) ^ ((long)(y + 1048576) << 21) ^ (long)(z + 1048576); }

        // The point of the triangle abc that is nearest to p (the usual region test, no square roots).
        internal static Vector3 ClosestPointOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float denom = 1f / (va + vb + vc);
            return a + ab * (vb * denom) + ac * (vc * denom);
        }

        // The vertices of a renderer in world space (a skinned mesh as it is posed now, blend shapes included) and its triangles (every
        // triangle submesh), or null with a reason. Metres.
        internal static Vector3[] WorldVertices(Renderer renderer, out int[] triangles, out string problem)
        {
            triangles = null;
            problem = null;
            if (renderer == null) { problem = "No renderer."; return null; }
            Mesh mesh;
            Matrix4x4 toWorld;
            var skinned = renderer as SkinnedMeshRenderer;
            if (skinned != null)
            {
                if (skinned.sharedMesh == null) { problem = "This renderer has no mesh."; return null; }
                mesh = new Mesh();
                skinned.BakeMesh(mesh, true);
                toWorld = skinned.transform.localToWorldMatrix;
            }
            else
            {
                mesh = MeshOf(renderer, out problem);
                if (mesh == null) return null;
                toWorld = renderer.transform.localToWorldMatrix;
            }
            var all = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
                if (mesh.GetTopology(s) == MeshTopology.Triangles) all.AddRange(mesh.GetTriangles(s));
            Vector3[] vertices = mesh.vertices;
            if (skinned != null) UnityEngine.Object.DestroyImmediate(mesh);
            for (int i = 0; i < vertices.Length; i++) vertices[i] = toWorld.MultiplyPoint3x4(vertices[i]);
            triangles = all.ToArray();
            if (triangles.Length == 0) { problem = "The other mesh has no triangles."; return null; }
            return vertices;
        }

        // ---- Facing (plan te-facing-fade): the white fades by how much the surface faces one side of the avatar ----

        // 1 when the angle is at or below white, 0 at or above black, a smooth step between. black <= white is a hard step at white.
        internal static float FacingWeight(float angleDeg, float whiteDeg, float blackDeg)
        {
            if (angleDeg <= whiteDeg) return 1f;
            if (blackDeg <= whiteDeg || angleDeg >= blackDeg) return 0f;
            float x = (angleDeg - whiteDeg) / (blackDeg - whiteDeg);
            return 1f - x * x * (3f - 2f * x);
        }

        // One facing weight per vertex: the angle between the vertex normal (mesh space -> world with the inverse transpose, right for a
        // non-uniform or mirrored scale) and a world direction. Null without normals or without a direction. A zero normal gets 0.
        internal static float[] FacingWeights(Vector3[] normals, Matrix4x4 meshToWorld, Vector3 worldDirection, float whiteDeg, float blackDeg)
        {
            if (normals == null || normals.Length == 0 || worldDirection.sqrMagnitude < 1e-12f) return null;
            Vector3 dir = worldDirection.normalized;
            Matrix4x4 normalMatrix = meshToWorld.inverse.transpose;
            var weights = new float[normals.Length];
            for (int i = 0; i < normals.Length; i++)
            {
                Vector3 n = normalMatrix.MultiplyVector(normals[i]);
                if (n.sqrMagnitude < 1e-12f) continue;
                float angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(n.normalized, dir), -1f, 1f)) * Mathf.Rad2Deg;
                weights[i] = FacingWeight(angle, whiteDeg, blackDeg);
            }
            return weights;
        }

        // How many UV seam edges (an edge whose two ends have a twin at the same position, one per island) have white (both ends 0.5 or more)
        // on one side and black (both ends below 0.5) on the other: there the mask edge is hard on the mesh. Positions are welded at 0.1 mm.
        internal static int HardSeamEdges(Vector3[] positions, int[] triangles, float[] weights)
        {
            const float grid = 10000f;
            var point = new Dictionary<Vector3Int, int>();
            var pointOf = new int[positions.Length];
            for (int v = 0; v < pointOf.Length; v++) pointOf[v] = -1;
            foreach (int v in triangles)
            {
                if (pointOf[v] >= 0) continue;
                var key = new Vector3Int(Mathf.RoundToInt(positions[v].x * grid), Mathf.RoundToInt(positions[v].y * grid), Mathf.RoundToInt(positions[v].z * grid));
                int id;
                if (!point.TryGetValue(key, out id)) { id = point.Count; point[key] = id; }
                pointOf[v] = id;
            }
            // For every welded edge: the distinct vertex pairs that form it (one per island side).
            var sides = new Dictionary<long, List<int[]>>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = triangles[t + k], b = triangles[t + (k + 1) % 3];
                    int pa = pointOf[a], pb = pointOf[b];
                    if (pa == pb) continue;
                    long key = pa < pb ? ((long)pa << 32) | (uint)pb : ((long)pb << 32) | (uint)pa;
                    List<int[]> list;
                    if (!sides.TryGetValue(key, out list)) { list = new List<int[]>(); sides[key] = list; }
                    int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
                    bool known = false;
                    foreach (int[] s in list) if (s[0] == lo && s[1] == hi) { known = true; break; }
                    if (!known) list.Add(new[] { lo, hi });
                }
            int count = 0;
            foreach (KeyValuePair<long, List<int[]>> pair in sides)
            {
                List<int[]> list = pair.Value;
                if (list.Count < 2) continue;   // a border or an inner edge: no twin
                bool white = false, black = false;
                foreach (int[] s in list)
                {
                    float low = Mathf.Min(weights[s[0]], weights[s[1]]), high = Mathf.Max(weights[s[0]], weights[s[1]]);
                    if (low >= 0.5f) white = true;
                    if (high < 0.5f) black = true;
                }
                if (white && black) count++;
            }
            return count;
        }

        // ---- Axis gradient (plan te-axis-curvature): the weight runs from 0 to 1 along a world direction ----

        // One weight per vertex: the vertex (mesh space -> world with meshToWorld) projected on the world axis, in metres. 0 at or before
        // `from`, 1 at or after `to`, a line (or a smoothstep) between. to < from runs the gradient the other way. to == from is a hard
        // step at that position (white from there on). Null without vertices or an axis.
        internal static float[] AxisGradientWeights(Vector3[] vertices, Matrix4x4 meshToWorld, Vector3 worldAxis, float from, float to, bool smooth)
        {
            if (vertices == null || vertices.Length == 0 || worldAxis.sqrMagnitude < 1e-12f) return null;
            Vector3 axis = worldAxis.normalized;
            var weights = new float[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                float d = Vector3.Dot(meshToWorld.MultiplyPoint3x4(vertices[i]), axis);
                float t;
                if (Mathf.Approximately(from, to)) t = (to >= from ? d >= from : d <= from) ? 1f : 0f;
                else t = Mathf.Clamp01((d - from) / (to - from));
                weights[i] = smooth ? t * t * (3f - 2f * t) : t;
            }
            return weights;
        }

        // ---- Curvature (plan te-axis-curvature): white on convex edges, concave creases, or both ----

        internal enum CurvatureMode { Convex, Concave, Both }

        // One weight per mesh vertex. Vertices at the same position (a UV seam splits them) are welded (MaskMeshGraph) and share one
        // value; their normals are averaged. The curvature of a point is the mean over its neighbours of (n_j - n_i) . (p_j - p_i) / |p_j - p_i|^2
        // times the mean edge length: about the turn in radians from one edge to the next, so it does not depend on the mesh size.
        // Positive = convex (normals spread out), negative = concave. weight = clamp01(curvature * strength) for the wanted kind
        // (Both uses the size of the curvature). A flat surface and a vertex no triangle uses get 0. Null without normals.
        internal static float[] CurvatureWeights(Vector3[] positions, Vector3[] normals, int[] triangles, CurvatureMode mode, float strength)
        {
            if (positions == null || normals == null || normals.Length != positions.Length || triangles == null) return null;
            var weights = new float[positions.Length];
            if (triangles.Length < 3) return weights;
            MaskMeshGraph graph = MaskMeshGraph.Build(positions, triangles);
            int count = graph.Members.Length;
            var point = new Vector3[count];
            var normal = new Vector3[count];
            for (int p = 0; p < count; p++)
            {
                Vector3 sum = Vector3.zero, n = Vector3.zero;
                foreach (int v in graph.Members[p]) { sum += positions[v]; n += normals[v]; }
                point[p] = sum / graph.Members[p].Count;
                normal[p] = n.sqrMagnitude < 1e-12f ? Vector3.zero : n.normalized;
            }
            float edgeSum = 0f; int edges = 0;
            for (int p = 0; p < count; p++)
                foreach (int q in graph.Neighbours[p]) if (q > p) { edgeSum += (point[q] - point[p]).magnitude; edges++; }
            float meanEdge = edges > 0 ? edgeSum / edges : 0f;
            var value = new float[count];
            for (int p = 0; p < count; p++)
            {
                float sum = 0f; int used = 0;
                foreach (int q in graph.Neighbours[p])
                {
                    Vector3 d = point[q] - point[p];
                    float sq = d.sqrMagnitude;
                    if (sq < 1e-12f) continue;
                    sum += Vector3.Dot(normal[q] - normal[p], d) / sq;
                    used++;
                }
                float curvature = used > 0 ? sum / used * meanEdge : 0f;
                float wanted = mode == CurvatureMode.Convex ? curvature : mode == CurvatureMode.Concave ? -curvature : Mathf.Abs(curvature);
                value[p] = Mathf.Clamp01(wanted * strength);
            }
            for (int v = 0; v < weights.Length; v++)
                if (graph.Point[v] >= 0) weights[v] = value[graph.Point[v]];
            return weights;
        }

        // True when no vertex has a weight: the mask will be all black.
        internal static bool IsEmpty(float[] weights)
        {
            foreach (float w in weights) if (w > 0f) return false;
            return true;
        }

        // The mesh of a renderer (skinned or plain), or null with a reason. A mesh without Read/Write can not be read.
        internal static Mesh MeshOf(Renderer renderer, out string problem)
        {
            problem = null;
            Mesh mesh = null;
            var skinned = renderer as SkinnedMeshRenderer;
            if (skinned != null) mesh = skinned.sharedMesh;
            else
            {
                var filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
                if (filter != null) mesh = filter.sharedMesh;
            }
            if (mesh == null) { problem = "This renderer has no mesh."; return null; }
            if (!mesh.isReadable)
            {
                problem = "The mesh " + mesh.name + " can not be read. Select its model file and turn on Read/Write in the Model import settings.";
                return null;
            }
            return mesh;
        }

        // The triangles of the chosen submeshes as one flat list (indices into the mesh vertices).
        internal static int[] Triangles(Mesh mesh, ICollection<int> submeshes)
        {
            var list = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (!submeshes.Contains(s)) continue;
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                list.AddRange(mesh.GetTriangles(s));
            }
            return list.ToArray();
        }

        // The UVs of a channel (0..3) or null when the mesh has none there.
        internal static Vector2[] Uvs(Mesh mesh, int channel)
        {
            var uv = new List<Vector2>();
            mesh.GetUVs(channel, uv);
            return uv.Count == mesh.vertexCount ? uv.ToArray() : null;
        }
    }
}
#endif

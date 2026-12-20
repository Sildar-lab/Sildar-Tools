#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // How a new pick combines with the vertices already selected (UV select window, Mode dropdown).
    internal enum MaskSelectMode { Replace, Add, Remove }

    // Mesh neighbours for Grow / Shrink. Vertices at the same position (a UV seam splits them) are welded into one point, so a
    // grow or shrink goes across a seam. Vertices no triangle uses have point -1.
    internal sealed class MaskMeshGraph
    {
        private const float WeldGrid = 10000f;   // positions are welded at 0.1 mm (as MeshWeightSmoother)
        internal int[] Point = new int[0];                      // per mesh vertex: its welded point or -1
        internal List<int>[] Members = new List<int>[0];         // per point: the mesh vertices at that position
        internal HashSet<int>[] Neighbours = new HashSet<int>[0]; // per point: the points that share a triangle edge

        internal static MaskMeshGraph Build(Vector3[] positions, int[] triangles)
        {
            var g = new MaskMeshGraph { Point = new int[positions.Length] };
            for (int v = 0; v < g.Point.Length; v++) g.Point[v] = -1;
            var weld = new Dictionary<Vector3Int, int>();
            var members = new List<List<int>>();
            foreach (int v in triangles)
            {
                if (g.Point[v] >= 0) continue;
                var key = new Vector3Int(Mathf.RoundToInt(positions[v].x * WeldGrid), Mathf.RoundToInt(positions[v].y * WeldGrid), Mathf.RoundToInt(positions[v].z * WeldGrid));
                int id;
                if (!weld.TryGetValue(key, out id)) { id = members.Count; weld[key] = id; members.Add(new List<int>()); }
                g.Point[v] = id;
                members[id].Add(v);
            }
            g.Members = members.ToArray();
            g.Neighbours = new HashSet<int>[g.Members.Length];
            for (int i = 0; i < g.Neighbours.Length; i++) g.Neighbours[i] = new HashSet<int>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int a = g.Point[triangles[t]], b = g.Point[triangles[t + 1]], c = g.Point[triangles[t + 2]];
                Link(g, a, b); Link(g, b, c); Link(g, c, a);
            }
            return g;
        }

        private static void Link(MaskMeshGraph g, int a, int b)
        {
            if (a == b) return;
            g.Neighbours[a].Add(b);
            g.Neighbours[b].Add(a);
        }
    }

    // The vertices picked in the UV select window (Mask tab, source "Selection"; plan te-mask-maker P5). A ScriptableObject so Undo
    // works; the window owns one, bound to the mesh it was made for. The vertex list is also written to SessionState (key below), so
    // it survives a compile and comes back when the same mesh is bound again. The static functions are pure and tested.
    internal sealed class MaskSelection : ScriptableObject, ISerializationCallbackReceiver
    {
        internal const string SessionKey = "TextureExtractor.MaskSelection";

        [SerializeField] private List<int> _vertices = new List<int>();
        [SerializeField] private List<float> _amounts = new List<float>();   // one per vertex, 0..1 (1 = fully white; the brush can leave less)
        [SerializeField] private Mesh _mesh;
        [NonSerialized] private Dictionary<int, float> _map;
        internal event Action Changed;

        internal static MaskSelection Create()
        {
            var selection = CreateInstance<MaskSelection>();
            selection.hideFlags = HideFlags.HideAndDontSave;
            return selection;
        }

        internal Mesh Mesh { get { return _mesh; } }
        internal int Count { get { return Map().Count; } }
        internal bool Contains(int vertex) { return Map().ContainsKey(vertex); }

        // How white a vertex is (0 = not selected).
        internal float Amount(int vertex)
        {
            float a;
            return Map().TryGetValue(vertex, out a) ? a : 0f;
        }

        // A copy of the selected vertices.
        internal HashSet<int> ToSet() { return new HashSet<int>(Map().Keys); }

        // A copy of the vertices with their amounts.
        internal Dictionary<int, float> ToAmounts() { return new Dictionary<int, float>(Map()); }

        private Dictionary<int, float> Map()
        {
            if (_map == null)
            {
                _map = new Dictionary<int, float>();
                for (int i = 0; i < _vertices.Count; i++) _map[_vertices[i]] = i < _amounts.Count ? _amounts[i] : 1f;
            }
            return _map;
        }

        public void OnBeforeSerialize() { }
        public void OnAfterDeserialize() { _map = null; }

        // Replaces the selection as one Undo step. A vertex that was selected keeps its amount, a new one gets 1.
        internal void Assign(ICollection<int> vertices, string undoName)
        {
            Dictionary<int, float> old = Map();
            var next = new Dictionary<int, float>();
            foreach (int v in vertices)
            {
                float a;
                next[v] = old.TryGetValue(v, out a) ? a : 1f;
            }
            AssignAmounts(next, undoName);
        }

        // Mirror: partner vertex per mesh vertex (-1 = none) across a plane of the mesh, or null = off. Set by the UV select window while it is open;
        // while set, every change of the selection is repeated on the partners (so Brush, Box, Border, Scene paint, Grow ... stay symmetric).
        [NonSerialized] internal int[] MirrorMap;

        // Replaces the selection with these vertices and amounts (an amount of 0.001 or less leaves the vertex out), one Undo step.
        internal void AssignAmounts(Dictionary<int, float> amounts, string undoName)
        {
            if (MirrorMap != null) amounts = MirrorChange(Map(), amounts, MirrorMap);
            Undo.RecordObject(this, undoName);
            _vertices = new List<int>();
            foreach (KeyValuePair<int, float> pair in amounts) if (pair.Value > 0.001f) _vertices.Add(pair.Key);
            _vertices.Sort();
            _amounts = new List<float>();
            foreach (int v in _vertices) _amounts.Add(Mathf.Clamp01(amounts[v]));
            _map = null;
            AfterChange();
        }

        // Ties the selection to a mesh. A different mesh empties it (or brings back the kept list of that mesh).
        internal void Bind(Mesh mesh)
        {
            if (mesh == _mesh) return;
            Undo.ClearUndo(this);   // an older Undo step would bring back the old mesh's vertex numbers
            _mesh = mesh;
            _vertices = new List<int>();
            _amounts = new List<float>();
            _map = null;
            if (mesh != null)
            {
                List<int> kept;
                List<float> keptAmounts;
                if (TryFromSessionString(SessionState.GetString(SessionKey, ""), MeshId(mesh), mesh.vertexCount, out kept, out keptAmounts)) { _vertices = kept; _amounts = keptAmounts; }
            }
            if (Changed != null) Changed();
        }

        // Ctrl+Z / Ctrl+Y changed the list behind our back: drop the cache and keep the new list.
        internal void AfterUndo()
        {
            _map = null;
            AfterChange();
        }

        // While true (a brush stroke runs) the kept copy in SessionState is not written on every change; it is written once when set back to false.
        [NonSerialized] private bool _holdSave;
        internal bool HoldSave
        {
            get { return _holdSave; }
            set { bool was = _holdSave; _holdSave = value; if (was && !value) SaveToSession(); }
        }

        private void AfterChange()
        {
            if (!_holdSave) SaveToSession();
            if (Changed != null) Changed();
        }

        private void SaveToSession()
        {
            if (_mesh != null) SessionState.SetString(SessionKey, ToSessionString(MeshId(_mesh), _mesh.vertexCount, _vertices, _amounts));
        }

        private static string MeshId(Mesh mesh)
        {
            return TextureExtractorWindow.IdOf(mesh);
        }

        // Weights for the rasterizer: the amount of a selected vertex (1 unless painted softer), 0 elsewhere.
        internal float[] Weights(int vertexCount)
        {
            var weights = new float[vertexCount];
            foreach (KeyValuePair<int, float> pair in Map()) if (pair.Key >= 0 && pair.Key < vertexCount) weights[pair.Key] = pair.Value;
            return weights;
        }

        // ---- Pure functions (no editor state) ----

        // The vertices used by a flat triangle list, each once.
        internal static int[] UsedVertices(int[] triangles)
        {
            var seen = new HashSet<int>(triangles);
            var list = new List<int>(seen);
            list.Sort();
            return list.ToArray();
        }

        // The vertices under a click: the nearest used vertex within radius (UV units) and every vertex at the same UV position. Empty = a miss.
        internal static List<int> HitVertices(Vector2[] uv, int[] used, Vector2 point, float radius)
        {
            int best = -1;
            float bestSq = radius * radius;
            foreach (int v in used)
            {
                float sq = (uv[v] - point).sqrMagnitude;
                if (sq <= bestSq) { bestSq = sq; best = v; }
            }
            var result = new List<int>();
            if (best < 0) return result;
            foreach (int v in used)
                if ((uv[v] - uv[best]).sqrMagnitude <= 1e-10f) result.Add(v);
            return result;
        }

        // The used vertices whose UV lies inside the rectangle.
        internal static List<int> VerticesInRect(Vector2[] uv, int[] used, Rect rect)
        {
            var result = new List<int>();
            foreach (int v in used) if (rect.Contains(uv[v])) result.Add(v);
            return result;
        }

        // The amounts to put into the selection from the weights of a source (Bones, Blend shape, Distance): every used vertex with a weight
        // above 0.001. add = keep the current selection and take the larger amount per vertex; otherwise the result replaces it.
        internal static Dictionary<int, float> AmountsFromWeights(float[] weights, int[] used, Dictionary<int, float> current, bool add)
        {
            var next = add ? new Dictionary<int, float>(current) : new Dictionary<int, float>();
            foreach (int v in used)
            {
                if (v < 0 || v >= weights.Length || weights[v] <= 0.001f) continue;
                float w = weights[v], old;
                if (add && next.TryGetValue(v, out old)) w = Mathf.Max(old, w);
                next[v] = Mathf.Clamp01(w);
            }
            return next;
        }

        // True when two amount maps hold the same vertices with the same amounts (a brush dab that changed nothing is not an Undo record).
        internal static bool SameAmounts(Dictionary<int, float> a, Dictionary<int, float> b)
        {
            if (a.Count != b.Count) return false;
            foreach (KeyValuePair<int, float> pair in a)
            {
                float other;
                if (!b.TryGetValue(pair.Key, out other) || Mathf.Abs(other - pair.Value) > 1e-5f) return false;
            }
            return true;
        }

        // For every mesh vertex of `used`, the vertex nearest to its mirror image (axis 0 = X, 1 = Y, 2 = Z; the plane through the origin of the mesh)
        // within tolerance, or -1. A vertex on the plane maps to itself.
        internal static int[] BuildMirrorMap(Vector3[] positions, int[] used, int axis, float tolerance)
        {
            var map = new int[positions.Length];
            for (int i = 0; i < map.Length; i++) map[i] = -1;
            float cell = Mathf.Max(tolerance, 1e-6f);
            var grid = new Dictionary<Vector3Int, List<int>>();
            foreach (int v in used)
            {
                Vector3Int key = Cell(positions[v], cell);
                List<int> list;
                if (!grid.TryGetValue(key, out list)) { list = new List<int>(); grid[key] = list; }
                list.Add(v);
            }
            float limitSq = tolerance * tolerance;
            foreach (int v in used)
            {
                Vector3 q = positions[v];
                q[axis] = -q[axis];
                Vector3Int c = Cell(q, cell);
                int best = -1;
                float bestSq = limitSq;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            List<int> list;
                            if (!grid.TryGetValue(new Vector3Int(c.x + dx, c.y + dy, c.z + dz), out list)) continue;
                            foreach (int w in list)
                            {
                                float sq = (positions[w] - q).sqrMagnitude;
                                if (sq <= bestSq) { bestSq = sq; best = w; }
                            }
                        }
                map[v] = best;
            }
            return map;
        }

        private static Vector3Int Cell(Vector3 p, float cell)
        {
            return new Vector3Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
        }

        // The amounts after a change, with the change repeated on the partners: a vertex whose amount differs from `current` (or that left the set)
        // sets (or removes) its partner. Pure.
        internal static Dictionary<int, float> MirrorChange(Dictionary<int, float> current, Dictionary<int, float> next, int[] map)
        {
            var result = new Dictionary<int, float>(next);
            foreach (KeyValuePair<int, float> pair in next)
            {
                float old;
                if (current.TryGetValue(pair.Key, out old) && Mathf.Abs(old - pair.Value) < 1e-5f) continue;
                int m = pair.Key < map.Length ? map[pair.Key] : -1;
                if (m >= 0 && m != pair.Key) result[m] = pair.Value;
            }
            foreach (KeyValuePair<int, float> pair in current)
            {
                if (next.ContainsKey(pair.Key)) continue;
                int m = pair.Key < map.Length ? map[pair.Key] : -1;
                if (m >= 0 && m != pair.Key) result.Remove(m);
            }
            return result;
        }

        // The used vertices whose UV lies inside the circle (UV units; the edge counts as inside). The UV select window's brush.
        internal static List<int> VerticesInCircle(Vector2[] uv, int[] used, Vector2 center, float radius)
        {
            var result = new List<int>();
            float sq = radius * radius;
            foreach (int v in used) if ((uv[v] - center).sqrMagnitude <= sq) result.Add(v);
            return result;
        }

        // The outline of the islands with these ids: the vertices on an edge that only one triangle of the list uses (a UV seam
        // has different vertices on each side, so it counts as an outline too).
        internal static List<int> BorderVertices(int[] triangles, MaskIslands islands, ICollection<int> ids)
        {
            var uses = new Dictionary<long, int>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = triangles[t + k], b = triangles[t + (k + 1) % 3];
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    int n;
                    uses.TryGetValue(key, out n);
                    uses[key] = n + 1;
                }
            var result = new HashSet<int>();
            foreach (KeyValuePair<long, int> pair in uses)
            {
                if (pair.Value != 1) continue;
                int a = (int)(pair.Key >> 32), b = (int)(pair.Key & 0xFFFFFFFF);
                if (a < islands.VertexIsland.Length && ids.Contains(islands.VertexIsland[a])) result.Add(a);
                if (b < islands.VertexIsland.Length && ids.Contains(islands.VertexIsland[b])) result.Add(b);
            }
            var list = new List<int>(result);
            list.Sort();
            return list;
        }

        // The index (position in the list / 3) of the triangle that holds the point; where several hold it (islands that overlap in
        // UV space) the smallest one, so a click picks the detail and not a big shape behind it. Returns -1 for a miss.
        internal static int SmallestTriangleAt(Vector2[] uv, int[] triangles, Vector2 point)
        {
            int best = -1;
            float bestArea = float.MaxValue;
            for (int t = triangles.Length / 3 - 1; t >= 0; t--)
            {
                Vector2 a = uv[triangles[t * 3]], b = uv[triangles[t * 3 + 1]], c = uv[triangles[t * 3 + 2]];
                float d1 = Cross(point, a, b), d2 = Cross(point, b, c), d3 = Cross(point, c, a);
                if ((d1 < 0f || d2 < 0f || d3 < 0f) && (d1 > 0f || d2 > 0f || d3 > 0f)) continue;
                float area = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
                if (area < bestArea) { bestArea = area; best = t; }
            }
            return best;
        }

        private static float Cross(Vector2 p, Vector2 a, Vector2 b)
        {
            return (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        }

        // Every vertex of the islands with these ids.
        internal static List<int> IslandVertices(MaskIslands islands, ICollection<int> ids)
        {
            var result = new List<int>();
            for (int v = 0; v < islands.VertexIsland.Length; v++)
                if (islands.VertexIsland[v] >= 0 && ids.Contains(islands.VertexIsland[v])) result.Add(v);
            return result;
        }

        // The island ids that hold at least one of the vertices.
        internal static HashSet<int> IslandsOf(MaskIslands islands, ICollection<int> vertices)
        {
            var ids = new HashSet<int>();
            foreach (int v in vertices) if (v >= 0 && v < islands.VertexIsland.Length && islands.VertexIsland[v] >= 0) ids.Add(islands.VertexIsland[v]);
            return ids;
        }

        // The current selection combined with a pick.
        internal static HashSet<int> Combine(ICollection<int> current, ICollection<int> pick, MaskSelectMode mode)
        {
            var result = mode == MaskSelectMode.Replace ? new HashSet<int>() : new HashSet<int>(current);
            foreach (int v in pick) { if (mode == MaskSelectMode.Remove) result.Remove(v); else result.Add(v); }
            return result;
        }

        // Every used vertex that is not selected.
        internal static HashSet<int> Invert(ICollection<int> selected, int[] used)
        {
            var result = new HashSet<int>();
            foreach (int v in used) if (!selected.Contains(v)) result.Add(v);
            return result;
        }

        // A point counts as selected when any of its vertices is. Result: every vertex of the selected points (seam copies too).
        private static bool[] SelectedPoints(MaskMeshGraph g, ICollection<int> selected)
        {
            var on = new bool[g.Members.Length];
            foreach (int v in selected) if (v >= 0 && v < g.Point.Length && g.Point[v] >= 0) on[g.Point[v]] = true;
            return on;
        }

        private static HashSet<int> VerticesOfPoints(MaskMeshGraph g, bool[] on, ICollection<int> selected)
        {
            var result = new HashSet<int>();
            for (int p = 0; p < on.Length; p++)
                if (on[p]) foreach (int v in g.Members[p]) result.Add(v);
            foreach (int v in selected) if (v < 0 || v >= g.Point.Length || g.Point[v] < 0) result.Add(v);   // unused vertices keep their state
            return result;
        }

        // The selection plus every point next to it.
        internal static HashSet<int> Grow(MaskMeshGraph g, ICollection<int> selected)
        {
            bool[] on = SelectedPoints(g, selected);
            var next = (bool[])on.Clone();
            for (int p = 0; p < on.Length; p++)
                if (on[p]) foreach (int n in g.Neighbours[p]) next[n] = true;
            return VerticesOfPoints(g, next, selected);
        }

        // The selection without every point that has an unselected neighbour (the border).
        internal static HashSet<int> Shrink(MaskMeshGraph g, ICollection<int> selected)
        {
            bool[] on = SelectedPoints(g, selected);
            var next = (bool[])on.Clone();
            for (int p = 0; p < on.Length; p++)
            {
                if (!on[p]) continue;
                foreach (int n in g.Neighbours[p]) if (!on[n]) { next[p] = false; break; }
            }
            return VerticesOfPoints(g, next, selected);
        }

        // "<mesh id>|<vertex count>|v,v:0.35,v" for SessionState (a vertex without ":amount" has amount 1).
        internal static string ToSessionString(string meshId, int vertexCount, ICollection<int> vertices, IList<float> amounts = null)
        {
            var sb = new StringBuilder();
            sb.Append(meshId).Append('|').Append(vertexCount).Append('|');
            bool first = true;
            int i = 0;
            foreach (int v in vertices)
            {
                if (!first) sb.Append(',');
                sb.Append(v);
                if (amounts != null && i < amounts.Count && amounts[i] < 0.995f) sb.Append(':').Append(amounts[i].ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                first = false;
                i++;
            }
            return sb.ToString();
        }

        internal static bool TryFromSessionString(string text, string meshId, int vertexCount, out List<int> vertices)
        {
            List<float> unused;
            return TryFromSessionString(text, meshId, vertexCount, out vertices, out unused);
        }

        // The kept list when the string is for this mesh (same id and vertex count), else false.
        internal static bool TryFromSessionString(string text, string meshId, int vertexCount, out List<int> vertices, out List<float> amounts)
        {
            vertices = null;
            amounts = null;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(meshId)) return false;
            string[] parts = text.Split('|');
            int count;
            if (parts.Length != 3 || parts[0] != meshId || !int.TryParse(parts[1], out count) || count != vertexCount) return false;
            var list = new List<int>();
            var amountList = new List<float>();
            if (parts[2].Length > 0)
                foreach (string s in parts[2].Split(','))
                {
                    string[] pair = s.Split(':');
                    int v;
                    float a = 1f;
                    if (pair.Length > 2 || !int.TryParse(pair[0], out v) || v < 0 || v >= vertexCount) return false;
                    if (pair.Length == 2 && !float.TryParse(pair[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out a)) return false;
                    list.Add(v);
                    amountList.Add(Mathf.Clamp01(a));
                }
            vertices = list;
            amounts = amountList;
            return true;
        }
    }
}
#endif

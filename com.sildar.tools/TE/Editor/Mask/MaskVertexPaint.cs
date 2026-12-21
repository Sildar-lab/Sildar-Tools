#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The Scene view brush of the Mask tab (plan te-mask-maker P5b): paint vertices into the MaskSelection of source "Selection" on the avatar
    // itself. Add / Remove, brush size in cm, falloff (how much of the radius fades out). The renderer is baked with BakeMesh(true) and moved
    // to world space, and the brush finds the surface with its own ray-triangle test (HandleUtility.IntersectRayMesh is internal). One drag
    // is one Undo step. The static functions are pure and tested; the instance holds the Scene view part (events, cursor, painted dots).
    internal sealed class MaskVertexPaint
    {
        private const string UndoName = "Paint vertices";

        // ---- Pure functions ----

        // Moller-Trumbore ray / triangle test (both sides count). t = distance along the ray (direction need not be normalized).
        internal static bool RayTriangle(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a;
            Vector3 p = Vector3.Cross(direction, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-12f) return false;
            float inv = 1f / det;
            Vector3 s = origin - a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(direction, q) * inv;
            if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, q) * inv;
            return t > 0f;
        }

        // The nearest triangle (index = position in the list / 3) a ray hits, or false.
        internal static bool Raycast(Vector3 origin, Vector3 direction, Vector3[] vertices, int[] triangles, out int triangle, out float distance)
        {
            triangle = -1;
            distance = float.MaxValue;
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                float d;
                if (RayTriangle(origin, direction, vertices[triangles[t]], vertices[triangles[t + 1]], vertices[triangles[t + 2]], out d) && d < distance)
                {
                    distance = d;
                    triangle = t / 3;
                }
            }
            return triangle >= 0;
        }

        // Every triangle a ray crosses (front and back surfaces alike), as distances along the ray, nearest first.
        internal static List<float> RaycastAll(Vector3 origin, Vector3 direction, Vector3[] vertices, int[] triangles)
        {
            var hits = new List<float>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                float d;
                if (RayTriangle(origin, direction, vertices[triangles[t]], vertices[triangles[t + 1]], vertices[triangles[t + 2]], out d)) hits.Add(d);
            }
            hits.Sort();
            return hits;
        }

        // How strongly the brush paints a vertex at this distance from its center: 1 inside the hard core, fading smoothly to 0 at the radius.
        // falloff 0..1 = the part of the radius that fades (0 = hard edge, 1 = fades from the center).
        internal static float BrushAmount(float distance, float radius, float falloff)
        {
            if (radius <= 0f || distance >= radius) return 0f;
            float inner = radius * (1f - Mathf.Clamp01(falloff));
            if (distance <= inner) return 1f;
            float t = 1f - (distance - inner) / (radius - inner);
            return t * t * (3f - 2f * t);
        }

        // One dab: the amounts after the brush at center. Add raises a vertex to at least the brush amount, Remove lowers it by it.
        // Only vertices in `used` are touched. The input is not changed.
        internal static Dictionary<int, float> Paint(Vector3[] vertices, int[] used, Vector3 center, float radius, float falloff, bool add, Dictionary<int, float> current)
        {
            var result = new Dictionary<int, float>(current);
            float radiusSq = radius * radius;
            foreach (int v in used)
            {
                if ((vertices[v] - center).sqrMagnitude >= radiusSq) continue;
                float b = BrushAmount((vertices[v] - center).magnitude, radius, falloff);
                if (b <= 0f) continue;
                float old;
                result.TryGetValue(v, out old);
                float next = add ? Mathf.Max(old, b) : Mathf.Max(0f, old - b);
                if (next > 0f) result[v] = next; else result.Remove(v);
            }
            return result;
        }

        // Where to dab between two mouse events: points after `from` up to and including `to`, at most `step` apart (a fast drag
        // leaves no gaps). At most 64 points, so a very long jump with a tiny brush cannot stall the editor. Used by both brushes.
        internal static List<Vector2> StrokePoints(Vector2 from, Vector2 to, float step)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt((to - from).magnitude / Mathf.Max(1f, step)), 1, 64);
            var points = new List<Vector2>(n);
            for (int i = 1; i <= n; i++) points.Add(Vector2.Lerp(from, to, i / (float)n));
            return points;
        }

        // ---- The Scene view part ----

        private Renderer _renderer;
        private MaskSelection _selection;
        private int[] _triangles = new int[0];
        private int[] _used = new int[0];
        private Vector3[] _world;
        private Func<float> _radiusMetres = () => 0.02f;
        private Func<float> _falloff = () => 0.5f;
        private Func<bool> _adding = () => true;
        private Func<bool> _replacing;      // true = a stroke starts a new selection
        private Func<bool> _projected = () => false; // true = a dab goes through every surface the ray crosses (like Blender X-ray)
        private Ray _hitRay;                // the ray of the last Hit (Projected walks it again at a dab)
        private bool _active;
        private bool _stroking;
        private bool _hasHit;
        private Vector3 _hitPoint, _hitNormal;
        private int _undoGroup;
        private Vector2 _lastMouse;         // where the running stroke last was (the drag fills the way from here)

        internal bool Active { get { return _active; } }
        internal bool Stroking { get { return _stroking; } } // a Scene view stroke is running

        // Starts painting on the renderer's ticked triangles into the selection. Settings are read at every dab (the sliders may change).
        internal void Start(Renderer renderer, MaskSelection selection, int[] triangles, Func<float> radiusMetres, Func<float> falloff01, Func<bool> adding, Func<bool> replacing = null, Func<bool> projected = null)
        {
            Stop();
            _projected = projected ?? (() => false);
            _replacing = replacing;
            _renderer = renderer;
            _selection = selection;
            _triangles = triangles;
            _used = MaskSelection.UsedVertices(triangles);
            _radiusMetres = radiusMetres;
            _falloff = falloff01;
            _adding = adding;
            if (!Bake()) return;
            _active = true;
            SceneView.duringSceneGui += OnScene;
            SceneView.RepaintAll();
        }

        internal void Stop()
        {
            if (_stroking)
            {
                if (GUIUtility.hotControl != 0) GUIUtility.hotControl = 0;
                Undo.CollapseUndoOperations(_undoGroup);
                if (_selection != null) _selection.HoldSave = false; // the stroke's result is kept once
            }
            _active = false;
            _stroking = false;
            _hasHit = false;
            SceneView.duringSceneGui -= OnScene;
            SceneView.RepaintAll();
        }

        // The posed mesh in world space (a skinned mesh as it stands now). False when the renderer is gone or its vertices do not match.
        private bool Bake()
        {
            _world = null;
            if (_renderer == null || _selection == null || _selection.Mesh == null) return false;
            int[] all;
            string problem;
            Vector3[] world = MaskWeightSource.WorldVertices(_renderer, out all, out problem);
            if (world == null || world.Length != _selection.Mesh.vertexCount) return false;
            _world = world;
            return true;
        }

        private bool Hit(Vector2 mouse)
        {
            _hasHit = false;
            if (_world == null) return false;
            Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
            int tri;
            float d;
            if (!Raycast(ray.origin, ray.direction, _world, _triangles, out tri, out d)) return false;
            _hitPoint = ray.origin + ray.direction * d;
            Vector3 a = _world[_triangles[tri * 3]], b = _world[_triangles[tri * 3 + 1]], c = _world[_triangles[tri * 3 + 2]];
            _hitNormal = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(_hitNormal, ray.direction) > 0f) _hitNormal = -_hitNormal;
            _hasHit = true;
            _hitRay = ray;
            return true;
        }

        // The dab places of the last Hit. Projected: every surface the ray crosses (the list is made only for a dab, not for the cursor).
        private void AddDabPoints(List<Vector3> points)
        {
            int before = points.Count;
            if (_projected())
                foreach (float hit in RaycastAll(_hitRay.origin, _hitRay.direction, _world, _triangles)) points.Add(_hitRay.origin + _hitRay.direction * hit);
            if (points.Count == before) points.Add(_hitPoint);
        }

        private void Dab(List<Vector3> points)
        {
            if (points.Count == 0) return;
            float radius = _radiusMetres(), falloff = _falloff();
            bool add = _adding();
            Dictionary<int, float> next = _selection.ToAmounts();
            foreach (Vector3 point in points) next = Paint(_world, _used, point, radius, falloff, add, next);
            _selection.AssignAmounts(next, UndoName);
        }

        // Half the brush radius as it looks on screen at the last hit (a few pixels when the stroke has not hit the mesh yet).
        private float StepPixels(SceneView view)
        {
            if (!_hasHit) return 4f;
            Vector3 edge = _hitPoint + view.camera.transform.right * _radiusMetres();
            return Mathf.Max(3f, (HandleUtility.WorldToGUIPoint(edge) - HandleUtility.WorldToGUIPoint(_hitPoint)).magnitude * 0.5f);
        }

        // Dabs along the way from the last mouse event to this one, written into the selection once.
        private void DabAlong(Vector2 mouse, float step)
        {
            var points = new List<Vector3>();
            foreach (Vector2 p in StrokePoints(_lastMouse, mouse, step))
                if (Hit(p)) AddDabPoints(points);
            _lastMouse = mouse;
            Dab(points);
        }

        private void OnScene(SceneView view)
        {
            if (!_active) return;
            if (_renderer == null || _selection == null) { Stop(); return; }
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            // Alt = camera orbit: it does not start a stroke, but a stroke that is running always gets its mouse-up.
            EventType type = e.GetTypeForControl(id);
            if (!e.alt || (_stroking && (type == EventType.MouseUp || type == EventType.MouseDrag)))
            {
                switch (type)
                {
                    case EventType.Layout:
                        HandleUtility.AddDefaultControl(id);
                        break;
                    case EventType.MouseDown:
                        if (e.button != 0) break;
                        if (!Bake()) { Stop(); break; }
                        _stroking = true;
                        GUIUtility.hotControl = id;
                        Undo.IncrementCurrentGroup();
                        _undoGroup = Undo.GetCurrentGroup();
                        Undo.SetCurrentGroupName(UndoName);
                        _selection.HoldSave = true; // no SessionState write per dab: once on mouse-up
                        if (_replacing != null && _replacing() && _selection.Count > 0) _selection.Assign(new HashSet<int>(), UndoName); // Replace: start again
                        _lastMouse = e.mousePosition;
                        if (Hit(e.mousePosition)) { var first = new List<Vector3>(); AddDabPoints(first); Dab(first); }
                        e.Use();
                        break;
                    case EventType.MouseDrag:
                        if (!_stroking) break;
                        DabAlong(e.mousePosition, StepPixels(view));
                        e.Use();
                        view.Repaint();
                        break;
                    case EventType.MouseUp:
                        if (!_stroking) break;
                        _stroking = false;
                        if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                        Undo.CollapseUndoOperations(_undoGroup);
                        _selection.HoldSave = false;
                        e.Use();
                        break;
                    case EventType.MouseMove:
                        Hit(e.mousePosition);
                        view.Repaint();
                        break;
                }
            }
            if (e.type == EventType.Repaint) Draw(view);
        }

        private void Draw(SceneView view)
        {
            Color old = Handles.color;
            // The painted vertices as small crosses facing the camera: full white = lime green, partly painted = deep blue (easy to see on skin and cloth).
            Vector3 camPos = view.camera.transform.position, right = view.camera.transform.right, up = view.camera.transform.up;
            var full = new List<Vector3>();
            var partial = new List<Vector3>();
            foreach (int v in _used)
            {
                float amount = _selection.Amount(v);
                if (amount <= 0f) continue;
                Vector3 p = _world[v];
                p += (camPos - p).normalized * 0.002f;   // a little toward the camera, so the surface does not hide it
                float size = HandleUtility.GetHandleSize(p) * 0.02f;
                List<Vector3> list = amount >= 0.995f ? full : partial;
                list.Add(p - right * size);
                list.Add(p + right * size);
                list.Add(p - up * size);
                list.Add(p + up * size);
            }
            Handles.color = new Color(0.2f, 1f, 0.2f);
            if (full.Count > 0) Handles.DrawLines(full.ToArray());
            Handles.color = new Color(0.1f, 0.25f, 1f);
            if (partial.Count > 0) Handles.DrawLines(partial.ToArray());
            // The brush: outer circle = radius, inner circle = the hard core.
            if (_hasHit)
            {
                float radius = _radiusMetres();
                Handles.color = _adding() ? ToggleTweakStyle.Green : ToggleTweakStyle.Red;
                Handles.DrawWireDisc(_hitPoint, _hitNormal, radius);
                Handles.DrawWireDisc(_hitPoint, _hitNormal, radius * (1f - Mathf.Clamp01(_falloff())));
            }
            Handles.color = old;
        }
    }
}
#endif

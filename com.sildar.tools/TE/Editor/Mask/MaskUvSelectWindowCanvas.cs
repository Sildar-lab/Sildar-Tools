#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The UV select window, canvas part: drawing the wire and overlay, view fit, picking (Box / Border), the brush stroke and the
    // selection overlay pixels. State and Open / Setup are in MaskUvSelectWindow.cs, the controls in MaskUvSelectWindowGui.cs.
    internal sealed partial class MaskUvSelectWindow
    {
        // ---- the canvas ----

        private Vector2 ToScreen(Vector2 uv, Rect r)
        {
            return new Vector2(r.center.x + (uv.x - _center.x) * _scale, r.center.y - (uv.y - _center.y) * _scale);
        }

        private Vector2 ToUv(Vector2 screen, Rect r)
        {
            return new Vector2(_center.x + (screen.x - r.center.x) / _scale, _center.y - (screen.y - r.center.y) / _scale);
        }

        private void DrawCanvas()
        {
            if (_selection == null || _uv == null || _mesh == null) return;
            Rect r = new Rect(0f, 0f, _canvas.contentRect.width, _canvas.contentRect.height);
            if (!(r.width >= 10f) || !(r.height >= 10f)) return; // also a NaN size (the first layout pass): a fit with it would leave the scale NaN
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (_fitPending)
            {
                _fitPending = false;
                FitView(r);
            }
            switch (e.type)
            {
                case EventType.ScrollWheel:
                    if (r.Contains(e.mousePosition))
                    {
                        Vector2 before = ToUv(e.mousePosition, r);
                        _scale = Mathf.Clamp(_scale * Mathf.Pow(1.1f, -e.delta.y), 20f, 200000f);
                        Vector2 after = ToUv(e.mousePosition, r);
                        _center += before - after;
                        e.Use();
                        _canvas.MarkDirtyRepaint();
                    }
                    break;
                case EventType.MouseDown:
                    if (!r.Contains(e.mousePosition)) break;
                    _mouse = e.mousePosition;
                    if (e.button == 2 || (e.button == 0 && e.alt)) { _panning = true; _dragStart = e.mousePosition; GUIUtility.hotControl = id; e.Use(); }
                    else if (e.button == 0 || e.button == 1)
                    {
                        bool remove = e.button == 1;
                        if (_tool == Tool.Brush) StartStroke(e.mousePosition, r, remove);
                        else { _boxing = true; _boxRemove = remove; _dragStart = _dragNow = e.mousePosition; }
                        GUIUtility.hotControl = id;
                        e.Use();
                        _canvas.MarkDirtyRepaint();
                    }
                    break;
                case EventType.MouseDrag:
                    _mouse = e.mousePosition;
                    if (_panning)
                    {
                        _center -= new Vector2((e.mousePosition.x - _dragStart.x) / _scale, -(e.mousePosition.y - _dragStart.y) / _scale);
                        _dragStart = e.mousePosition;
                        e.Use();
                        _canvas.MarkDirtyRepaint();
                    }
                    else if (_stroking)
                    {
                        StrokeTo(e.mousePosition, r);
                        e.Use();
                        _canvas.MarkDirtyRepaint();
                    }
                    else if (_boxing)
                    {
                        _dragNow = e.mousePosition;
                        e.Use();
                        _canvas.MarkDirtyRepaint();
                    }
                    break;
                case EventType.MouseUp:
                    if (_panning) { _panning = false; if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0; e.Use(); }
                    else if (_stroking)
                    {
                        EndStroke();
                        if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                        e.Use();
                        _canvas.MarkDirtyRepaint();
                    }
                    else if (_boxing)
                    {
                        _boxing = false;
                        if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                        Pick(_dragStart, e.mousePosition, r, _boxRemove);
                        e.Use();
                        _canvas.MarkDirtyRepaint();
                    }
                    break;
                case EventType.Repaint:
                    Paint(r);
                    break;
            }
        }

        // Splits the edges once into plain and picked UV point pairs; a pan / zoom only transforms them (no selection lookup per edge).
        private void RebuildEdgeCache()
        {
            _edgeCacheDirty = false;
            SplitEdges(_edges, _uv, _selection.Contains, out _edgePlain, out _edgePicked);
        }

        // The edges as UV point pairs: both ends picked go to `picked`, the rest to `plain`.
        internal static void SplitEdges(int[][] edges, Vector2[] uv, Func<int, bool> isPicked, out Vector2[] plain, out Vector2[] picked)
        {
            var plainList = new List<Vector2>();
            var pickedList = new List<Vector2>();
            foreach (int[] edge in edges)
            {
                List<Vector2> list = isPicked(edge[0]) && isPicked(edge[1]) ? pickedList : plainList;
                list.Add(uv[edge[0]]);
                list.Add(uv[edge[1]]);
            }
            plain = plainList.ToArray();
            picked = pickedList.ToArray();
        }

        // Draws UV point pairs as lines in screen space, skipping the pairs fully outside the canvas.
        private void DrawEdgePairs(Vector2[] pairs, Rect r)
        {
            var lines = new List<Vector3>();
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                Vector2 a = ToScreen(pairs[i], r), b = ToScreen(pairs[i + 1], r);
                if ((a.x < 0f && b.x < 0f) || (a.y < 0f && b.y < 0f) || (a.x > r.width && b.x > r.width) || (a.y > r.height && b.y > r.height)) continue;
                lines.Add(new Vector3(a.x, a.y));
                lines.Add(new Vector3(b.x, b.y));
            }
            if (lines.Count > 0) Handles.DrawLines(lines.ToArray());
        }

        // The tile grid (Tiles X / Y of the status bar): a frame and a small "x, y" name for every tile, like the shaders' UV tile grids.
        private void DrawTileGrid(Rect r)
        {
            Handles.color = new Color(TeStyle.Grey.r, TeStyle.Grey.g, TeStyle.Grey.b, 0.7f);
            for (int x = 0; x <= _tilesX; x++) Handles.DrawLine(ToScreen(new Vector2(x, 0f), r), ToScreen(new Vector2(x, _tilesY), r));
            for (int y = 0; y <= _tilesY; y++) Handles.DrawLine(ToScreen(new Vector2(0f, y), r), ToScreen(new Vector2(_tilesX, y), r));
            if (_scale < 60f) return; // the names would crowd each other
            for (int x = 0; x < _tilesX; x++)
                for (int y = 0; y < _tilesY; y++)
                {
                    Vector2 corner = ToScreen(new Vector2(x, y + 1), r); // top left of the tile
                    GUI.Label(new Rect(corner.x + 4f, corner.y + 2f, 60f, 16f), x + ", " + y, EditorStyles.miniLabel);
                }
        }

        private void FitView(Rect r)
        {
            Vector2 min = new Vector2(0f, 0f), max = new Vector2(_tilesX, _tilesY);
            if (_used.Length > 0)
            {
                min = new Vector2(float.MaxValue, float.MaxValue);
                max = new Vector2(float.MinValue, float.MinValue);
                foreach (int v in _used) { min = Vector2.Min(min, _uv[v]); max = Vector2.Max(max, _uv[v]); }
                min = Vector2.Min(min, Vector2.zero);
                max = Vector2.Max(max, new Vector2(_tilesX, _tilesY));
            }
            _center = (min + max) * 0.5f;
            _scale = Mathf.Max(20f, Mathf.Min(r.width / (max.x - min.x), r.height / (max.y - min.y)) * 0.92f);
        }

        // ---- the brush: one Undo step per stroke, the kept copy in SessionState written once at the end ----

        // A brush stroke: the first dab, then dabs along the way to every new mouse position (a fast drag leaves no gaps).
        internal void StartStroke(Vector2 screen, Rect r, bool remove)
        {
            BeginStroke(remove);
            _lastDab = screen;
            Dab(screen, r);
        }

        internal void StrokeTo(Vector2 screen, Rect r)
        {
            // A quarter of the radius: a soft brush shows no scallops.
            foreach (Vector2 p in MaskVertexPaint.StrokePoints(_lastDab, screen, Mathf.Max(2f, _brushPx * 0.25f))) Dab(p, r);
            _lastDab = screen;
        }

        private void BeginStroke(bool remove)
        {
            _stroking = true;
            _strokeRemove = remove || _mode == MaskSelectMode.Remove;   // the Remove mode removes with the left button too
            _pixelStroke = _pixelPaint && _info.Pixels != null;
            if (_pixelStroke) { _info.Pixels.BeginStroke(!remove && _mode == MaskSelectMode.Replace); return; }
            Undo.IncrementCurrentGroup();
            _undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Select vertices");
            _selection.HoldSave = true;
            if (!remove && _mode == MaskSelectMode.Replace && _selection.Count > 0) _selection.Assign(new HashSet<int>(), "Select vertices"); // Replace: the stroke starts a new selection
        }

        private void EndStroke()
        {
            _stroking = false;
            if (_pixelStroke) { _pixelStroke = false; if (_info.Pixels != null) _info.Pixels.EndStroke(); return; }
            Undo.CollapseUndoOperations(_undoGroup);
            if (_selection != null) _selection.HoldSave = false;
        }

        private void Dab(Vector2 screen, Rect r)
        {
            Vector2 center = ToUv(screen, r);
            float radius = _brushPx / _scale;
            if (_pixelStroke) { _info.Pixels.Dab(center, radius, _brushFalloff / 100f, !_strokeRemove); return; }
            if (_wholeIslands)
            {
                // Whole islands: every island the circle touches, at full amount.
                List<int> hit = MaskSelection.VerticesInCircle(_uv, _used, center, radius);
                if (hit.Count == 0) return;
                hit = MaskSelection.IslandVertices(_islands, MaskSelection.IslandsOf(_islands, hit));
                int before = _selection.Count;
                HashSet<int> set = MaskSelection.Combine(_selection.ToSet(), hit, _strokeRemove ? MaskSelectMode.Remove : MaskSelectMode.Add);
                if (set.Count != before) _selection.Assign(set, "Select vertices");
                return;
            }
            // The brush with a falloff: the same dab as the Scene view brush, in UV space (partial amounts at the edge).
            Dictionary<int, float> current = _selection.ToAmounts();
            Dictionary<int, float> next = MaskVertexPaint.Paint(_uv3, _used, new Vector3(center.x, center.y, 0f), radius, _brushFalloff / 100f, !_strokeRemove, current);
            if (!MaskSelection.SameAmounts(current, next)) _selection.AssignAmounts(next, "Select vertices");
        }

        // A click (a tiny box) picks vertices or an island; a box picks what is inside / touched. remove = the right button.
        private void Pick(Vector2 from, Vector2 to, Rect r, bool remove)
        {
            List<int> hit;
            if (_tool == Tool.Border) hit = SurfaceHits(from, to, r);
            else if ((to - from).magnitude < DragPixels)
            {
                // Whole islands: the island of the smallest triangle under the click (a vertex near it if none): the pick the old Region tool made.
                hit = _wholeIslands ? SurfaceHits(from, to, r) : MaskSelection.HitVertices(_uv, _used, ToUv(to, r), HitPixels / _scale);
            }
            else
            {
                Vector2 a = ToUv(from, r), b = ToUv(to, r);
                var rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                hit = MaskSelection.VerticesInRect(_uv, _used, rect);
                if (_wholeIslands) hit = MaskSelection.IslandVertices(_islands, MaskSelection.IslandsOf(_islands, hit));
            }
            Change(MaskSelection.Combine(_selection.ToSet(), hit, remove ? MaskSelectMode.Remove : _mode), "Select vertices");
        }

        // Border, and Box with Whole islands: the outline of the islands, or the whole islands, that a click (the triangle under it) or a box touches.
        private List<int> SurfaceHits(Vector2 from, Vector2 to, Rect r)
        {
            var seeds = new List<int>();
            if ((to - from).magnitude < DragPixels)
            {
                int t = MaskSelection.SmallestTriangleAt(_uv, _tris, ToUv(to, r));
                if (t >= 0) { seeds.Add(_tris[t * 3]); seeds.Add(_tris[t * 3 + 1]); seeds.Add(_tris[t * 3 + 2]); }
                else seeds = MaskSelection.HitVertices(_uv, _used, ToUv(to, r), HitPixels / _scale);
            }
            else
            {
                Vector2 a = ToUv(from, r), b = ToUv(to, r);
                seeds = MaskSelection.VerticesInRect(_uv, _used, Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            }
            if (seeds.Count == 0) return seeds;
            HashSet<int> ids = MaskSelection.IslandsOf(_islands, seeds);
            return _tool == Tool.Border ? MaskSelection.BorderVertices(_tris, _islands, ids) : MaskSelection.IslandVertices(_islands, ids);
        }

        // The selection as a violet picture in UV space: alpha = the amount of the vertex (interpolated over the triangles), at most 70%.
        internal static Color32[] OverlayPixels(MaskRaster raster, Color32 tint, float maxAlpha)
        {
            var pixels = new Color32[raster.Value.Length];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(tint.r, tint.g, tint.b, (byte)Mathf.RoundToInt(raster.Value[i] * Mathf.Clamp01(maxAlpha)));
            return pixels;
        }

        private void RebuildOverlay()
        {
            _overlayDirty = false;
            _lastMaskBuild = EditorApplication.timeSinceStartup;
            MaskRaster raster = _showMask && _info.BuildMask != null ? _info.BuildMask() : null; // null: no selection or another source: the raw selection
            if (raster == null)
            {
                raster = MaskRasterizer.Rasterize(OverlaySize, _uv, _selection.Weights(_mesh.vertexCount), _tris, _islands.TriangleIsland);
                if (_info.Pixels != null) _info.Pixels.ApplyTo(raster);
            }
            if (_overlay != null && _overlay.width != raster.Size) { DestroyImmediate(_overlay); _overlay = null; }
            if (_overlay == null)
                _overlay = new Texture2D(raster.Size, raster.Size, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _overlay.SetPixels32(OverlayPixels(raster, TeStyle.SelectionFill, 0.7f));
            _overlay.Apply(false);
        }

        private void Paint(Rect r)
        {
            if (_overlayDirty && (!_showMask || !(_stroking || _boxing) || EditorApplication.timeSinceStartup - _lastMaskBuild > 0.15)) RebuildOverlay();
            GUI.BeginClip(r);
            EditorGUI.DrawRect(r, ToggleTweakStyle.Shade);
            Color old = Handles.color;
            Vector2 p0 = ToScreen(Vector2.zero, r), p1 = ToScreen(Vector2.one, r);
            var square = new Rect(p0.x, p1.y, p1.x - p0.x, p0.y - p1.y);
            // The texture (top row = V 1) and the selection fill, both over the UV square 0..1.
            if (_texture != null) GUI.DrawTexture(square, _texture, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, _opacity), 0f, 0f);
            if (_overlay != null) GUI.DrawTexture(square, _overlay, ScaleMode.StretchToFill, true, 0f, Color.white, 0f, 0f);
            Handles.color = TeStyle.Grey;
            Handles.DrawPolyLine(new Vector3(p0.x, p0.y), new Vector3(p1.x, p0.y), new Vector3(p1.x, p1.y), new Vector3(p0.x, p1.y), new Vector3(p0.x, p0.y));
            if (_tilesX > 1 || _tilesY > 1) DrawTileGrid(r);
            // Edges: both ends selected = violet, others grey.
            if (_edgeCacheDirty) RebuildEdgeCache();
            Handles.color = ToggleTweakStyle.LightGrey;
            DrawEdgePairs(_edgePlain, r);
            Handles.color = TeStyle.Selection;   // the picked vertices: violet
            DrawEdgePairs(_edgePicked, r);
            // Selected vertices: a small cross (only when zoomed in; the violet fill shows the set at a distance).
            if (_scale >= CrossScale)
            {
                var crosses = new List<Vector3>();
                foreach (int v in _used)
                {
                    if (!_selection.Contains(v)) continue;
                    Vector2 s = ToScreen(_uv[v], r);
                    if (s.x < -4f || s.y < -4f || s.x > r.width + 4f || s.y > r.height + 4f) continue;
                    crosses.Add(new Vector3(s.x - 3f, s.y)); crosses.Add(new Vector3(s.x + 3f, s.y));
                    crosses.Add(new Vector3(s.x, s.y - 3f)); crosses.Add(new Vector3(s.x, s.y + 3f));
                }
                Handles.color = ToggleTweakStyle.Yellow;
                if (crosses.Count > 0) Handles.DrawLines(crosses.ToArray());
            }
            Handles.color = ToggleTweakStyle.Yellow;
            if (_boxing)
            {
                var box = Rect.MinMaxRect(Mathf.Min(_dragStart.x, _dragNow.x), Mathf.Min(_dragStart.y, _dragNow.y), Mathf.Max(_dragStart.x, _dragNow.x), Mathf.Max(_dragStart.y, _dragNow.y));
                Handles.DrawPolyLine(new Vector3(box.xMin, box.yMin), new Vector3(box.xMax, box.yMin), new Vector3(box.xMax, box.yMax), new Vector3(box.xMin, box.yMax), new Vector3(box.xMin, box.yMin));
            }
            if (_tool == Tool.Brush && _mouseIn && !_panning && r.Contains(_mouse))
            {
                Handles.DrawWireDisc(new Vector3(_mouse.x, _mouse.y), Vector3.forward, _brushPx);
                if (_brushFalloff > 0)
                {
                    Handles.color = new Color(ToggleTweakStyle.Yellow.r, ToggleTweakStyle.Yellow.g, ToggleTweakStyle.Yellow.b, 0.5f); // the hard core inside the fading edge
                    Handles.DrawWireDisc(new Vector3(_mouse.x, _mouse.y), Vector3.forward, _brushPx * (1f - _brushFalloff / 100f));
                }
            }
            Handles.color = old;
            GUI.EndClip();
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.TextureExtractor
{
    // The UV select window of the Mask tab (plan te-mask-maker P5): the UV wire of the shown material(s), flat, over the material's
    // texture (so you see where you work; pick another texture or set it to None; Opacity fades it) with the selection filled in violet.
    // Tools: Brush (drag to select, size in pixels, Falloff for partial amounts at the edge), Box (click a vertex or drag a box), Border (the outline of an island).
    // Mode (Replace / Add / Remove) applies to Box and Border; "Whole islands" widens a Box or Brush pick to the whole UV island.
    // Left button selects, right button deselects. Invert / Grow / Shrink / Clear change the set. The material dropdown and the UV
    // channel dropdown are the tab's choices. The set is a MaskSelection (Undo, one step per stroke, kept in SessionState); the source
    // "Selection" of the tab draws it. Mouse wheel zooms; the middle mouse button (or Alt + left) drags the view. The data is a
    // snapshot given by Setup: after a compile the window closes.
    internal sealed partial class MaskUvSelectWindow : EditorWindow
    {
        private const float HitPixels = 8f;
        private const float DragPixels = 4f;
        private const int OverlaySize = 512;
        private const float CrossScale = 1500f; // the small crosses on selected vertices show from this zoom on

        private enum Tool { Brush, Box, Border }

        private MaskSelection _selection;
        private Mesh _mesh;
        private Vector2[] _uv;
        private List<int> _ticked = new List<int>();     // the ticked submesh numbers of the tab
        private int _submeshSel = -1;                    // -1 = all ticked submeshes, else the one submesh shown
        private int[] _tris = new int[0];
        private int[] _used = new int[0];
        private MaskIslands _islands = new MaskIslands();
        private MaskMeshGraph _graph;
        private int[][] _edges = new int[0][];           // unique triangle edges as vertex pairs
        private Vector2[] _edgePlain = new Vector2[0], _edgePicked = new Vector2[0]; // the edges as UV point pairs, split by "both ends selected" (kept until the mesh, the shown triangles or the selection change)
        private bool _edgeCacheDirty = true;
        private MaskSelectMode _mode = MaskSelectMode.Replace;
        private Tool _tool = Tool.Brush;
        private int _brushPx = 30;
        private int _brushFalloff;                        // percent of the radius that fades (0 = a hard edge)
        private Vector3[] _uv3 = new Vector3[0];         // the UV as positions (z 0), for MaskVertexPaint
        private bool _wholeIslands;
        private bool _pixelPaint;                        // the Brush paints pixels into the layer (also where the mesh has no vertex) instead of vertices
        private Vector2 _lastDab;                        // screen position of the running stroke's last mouse event
        private bool _pixelStroke;                       // the stroke that runs paints the layer
        private Button _clearPixelsButton;
        private int _mirrorAxis = -1;                    // -1 = off, 0 = X, 1 = Y, 2 = Z (the plane through the mesh origin)
        private Label _mirrorNote;
        private Texture2D _texture;                      // the picture under the wire (null = none)
        private float _opacity = 0.6f;
        private Texture2D _overlay;                      // the selection drawn into UV space (violet, alpha = amount)
        private bool _overlayDirty = true;
        private bool _showMask;                          // draw the finished mask (the card's edge, soften, blur, padding, invert) instead of the raw selection
        private double _lastMaskBuild;
        private Vector2 _center = new Vector2(0.5f, 0.5f);
        private float _scale = 300f;
        private int _tilesX = 1, _tilesY = 1;   // the tile grid drawn behind the wire (1..4, like the shader UV tile grids); display only, 1 x 1 at every open
        private bool _fitPending = true;
        private bool _panning, _boxing, _boxRemove, _stroking, _strokeRemove, _mouseIn;
        private Vector2 _dragStart, _dragNow, _mouse;
        private int _undoGroup;
        private bool _built;
        [System.NonSerialized] private bool _repaintQueued; // a Repaint waits in delayCall (OnSelectionChanged); not kept through a reload, the delayCall is gone then
        private MaskUvWindowInfo _info = new MaskUvWindowInfo();
        private int _lastUv = -1;
        private VisualElement _matRow;
        private DropdownField _submeshField;
        private ObjectField _textureField;
        private VisualElement _toolHost, _modeHost, _brushRow, _paintRow, _paintSliders;
        private Toggle _paintToggle;
        private Toggle _projectedToggle;
        private Slider _paintSize;
        private SliderInt _paintFalloff;
        private Label _countLabel;
        private IMGUIContainer _canvas;

        // Opens the window (or reuses it) for a mesh and its ticked submeshes; background = the texture shown under the wire.
        internal static MaskUvSelectWindow Open(MaskSelection selection, Mesh mesh, Vector2[] uv, List<int> ticked, MaskUvWindowInfo info = null)
        {
            bool fresh = !HasOpenInstances<MaskUvSelectWindow>();
            var window = GetWindow<MaskUvSelectWindow>(true, "Select vertices", true);
            window.minSize = new Vector2(500f, 480f);
            if (fresh) // opens about 200 px taller than before: the UV picture gets the room
            {
                Rect at = window.position;
                window.position = new Rect(at.x, Mathf.Max(20f, at.y - 100f), Mathf.Max(at.width, 660f), Mathf.Max(at.height, 720f));
            }
            window.Setup(selection, mesh, uv, ticked, info);
            window.Show();
            return window;
        }

        // The data of the tab changed (renderer, ticked submeshes, UV channel): show the new snapshot, if the window is open.
        internal static void RefreshIfOpen(MaskSelection selection, Mesh mesh, Vector2[] uv, List<int> ticked, MaskUvWindowInfo info = null)
        {
            if (!HasOpenInstances<MaskUvSelectWindow>()) return;
            var window = GetWindow<MaskUvSelectWindow>(false, "Select vertices", false);
            if (mesh == null || uv == null) { window.Close(); return; }
            window.Setup(selection, mesh, uv, ticked, info);
        }

        // True while the user drags in the window (a brush stroke or a box): the card waits with its live preview.
        internal static bool Busy
        {
            get
            {
                if (!HasOpenInstances<MaskUvSelectWindow>()) return false;
                MaskUvSelectWindow w = GetWindow<MaskUvSelectWindow>(false, "Select vertices", false);
                return w._stroking || w._boxing;
            }
        }

        internal static void CloseIfOpen()
        {
            if (HasOpenInstances<MaskUvSelectWindow>()) GetWindow<MaskUvSelectWindow>(false, "Select vertices", false).Close();
        }

        private void Setup(MaskSelection selection, Mesh mesh, Vector2[] uv, List<int> ticked, MaskUvWindowInfo info)
        {
            if (_info.Pixels != null) _info.Pixels.Changed -= OnSelectionChanged;
            if (info != null) _info = info;
            if (_info.Pixels != null) _info.Pixels.Changed += OnSelectionChanged;
            bool uvChanged = _info.UvChannel != _lastUv;
            _lastUv = _info.UvChannel;
            if (_selection != null) _selection.Changed -= OnSelectionChanged;
            bool newMesh = mesh != _mesh;
            _selection = selection;
            _edgeCacheDirty = true;
            _mesh = mesh;
            _uv = uv;
            _uv3 = new Vector3[uv.Length];
            for (int i = 0; i < uv.Length; i++) _uv3[i] = new Vector3(uv[i].x, uv[i].y, 0f);
            _ticked = new List<int>(ticked);
            if (newMesh || _submeshSel >= _info.AllSubmeshNames.Count) _submeshSel = -1;
            if (newMesh) _texture = BackgroundOfChoice(); // another mesh: its own texture (the user's pick is kept while the mesh stays)
            _selection.Changed += OnSelectionChanged;
            RebuildGeometry();
            if (newMesh || uvChanged) _fitPending = true;
            RefreshControls();
        }

        private void OnDisable()
        {
            if (_selection != null) { _selection.Changed -= OnSelectionChanged; _selection.MirrorMap = null; } // the mirror belongs to this window
            if (_info.Pixels != null) _info.Pixels.Changed -= OnSelectionChanged;
            if (_stroking) EndStroke();
            // The Scene brush belongs to this window now: closing the window stops it.
            if (_info.Paint != null && _info.Paint.On) { _info.Paint.On = false; if (_info.Paint.Changed != null) _info.Paint.Changed(); ShowPaintSliders(); }
            if (_overlay != null) { DestroyImmediate(_overlay); _overlay = null; }
        }

        private void OnSelectionChanged()
        {
            _overlayDirty = true;
            _edgeCacheDirty = true;
            if (_countLabel != null) _countLabel.text = CountText();
            if (_clearPixelsButton != null) _clearPixelsButton.SetEnabled(_info.Pixels != null && _info.Pixels.Any);
            if (_canvas != null) _canvas.MarkDirtyRepaint();
            // After a Ctrl+Z (no mouse event in the window) redraw once the Undo step is over, so the new count shows at once,
            // not on the next mouse move (a Repaint inside the Undo callback was not enough).
            // One waiting Repaint at a time: a brush stroke changes the selection on every mouse event.
            if (_repaintQueued) return;
            _repaintQueued = true;
            EditorApplication.delayCall += () => { _repaintQueued = false; if (this != null) Repaint(); };
        }

        // The triangles shown (the chosen submesh or all ticked), their islands, the unique edges.
        private void RebuildGeometry()
        {
            var subs = new HashSet<int>();
            if (_submeshSel < 0) foreach (int s in _ticked) subs.Add(s);
            else subs.Add(_submeshSel);
            _tris = MaskWeightSource.Triangles(_mesh, subs);
            _used = MaskSelection.UsedVertices(_tris);
            _islands = MaskWeightSource.FindIslands(_uv, _tris);
            _graph = null;
            _overlayDirty = true;
            _edgeCacheDirty = true;
            var seen = new HashSet<long>();
            var edges = new List<int[]>();
            for (int t = 0; t + 2 < _tris.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = _tris[t + k], b = _tris[t + (k + 1) % 3];
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (seen.Add(key)) edges.Add(new[] { a, b });
                }
            _edges = edges.ToArray();
            ApplyMirror();
        }

        // Builds (or drops) the mirror map of the selection for the vertices shown, and says how many have a partner.
        private void ApplyMirror()
        {
            if (_selection == null) return;
            if (_mirrorAxis < 0 || _mesh == null)
            {
                _selection.MirrorMap = null;
                if (_mirrorNote != null) _mirrorNote.text = "";
                return;
            }
            Vector3[] positions = _mesh.vertices;
            float tolerance = Mathf.Max(1e-5f, _mesh.bounds.size.magnitude * 0.005f);
            int[] map = MaskSelection.BuildMirrorMap(positions, _used, _mirrorAxis, tolerance);
            int partners = 0;
            foreach (int v in _used) if (map[v] >= 0) partners++;
            _selection.MirrorMap = map;
            if (_mirrorNote != null)
            {
                int pct = _used.Length == 0 ? 0 : Mathf.RoundToInt(100f * partners / _used.Length);
                _mirrorNote.text = pct + "% have a partner";
                _mirrorNote.tooltip = "Vertices whose mirror image across the " + "XYZ"[_mirrorAxis] + " plane of the mesh has a vertex close by.";
            }
        }

        // The main texture of the chosen submesh (All ticked: the first ticked one); null when it has none.
        private Texture2D BackgroundOfChoice()
        {
            int s = _submeshSel >= 0 ? _submeshSel : (_ticked.Count > 0 ? _ticked[0] : 0);
            return s < _info.Backgrounds.Count ? _info.Backgrounds[s] : null;
        }

        private string CountText()
        {
            if (_selection == null) return "";
            int shown = 0; // selected among the vertices shown (the set also holds vertices of the other submeshes)
            foreach (int v in _used) if (_selection.Contains(v)) shown++;
            return shown + " / " + _used.Length + " vertices selected" + (_info.Pixels != null && _info.Pixels.Any ? " + painted pixels" : "");
        }

        // A card setting that changes the finished mask changed: draw the overlay again (only matters while "Show mask" is on).
        internal static void RefreshMaskIfOpen()
        {
            if (!HasOpenInstances<MaskUvSelectWindow>()) return;
            MaskUvSelectWindow window = GetWindow<MaskUvSelectWindow>(false, "Select vertices", false);
            if (!window._showMask) return;
            window._overlayDirty = true;
            if (window._canvas != null) window._canvas.MarkDirtyRepaint();
        }

        // The tab turned the Scene brush off (folded the card, left the tab): show it.
        internal static void RefreshPaintIfOpen()
        {
            if (HasOpenInstances<MaskUvSelectWindow>()) GetWindow<MaskUvSelectWindow>(false, "Select vertices", false).SyncPaintControls();
        }

        private MaskMeshGraph Graph()
        {
            if (_graph == null) _graph = MaskMeshGraph.Build(_mesh.vertices, _tris);
            return _graph;
        }

        private void Change(HashSet<int> set, string undoName)
        {
            if (_selection == null) return;
            _selection.Assign(set, undoName);
        }
    }

    // What the tab tells the window about the mesh, and how the window asks the tab to change materials / UV channel.
    internal sealed class MaskUvWindowInfo
    {
        internal List<string> AllSubmeshNames = new List<string>(); // "number: material" of every submesh of the mesh
        internal int UvChannel;                                     // the channel in use
        internal List<int> UvChannels = new List<int>();            // the channels the mesh has
        internal List<Texture2D> Backgrounds = new List<Texture2D>(); // the main texture of every submesh (null = none)
        internal Action<int, bool> OnSubmesh;                       // a material tick changed in the window
        internal Action<int> OnUv;                                  // another UV channel was picked in the window
        internal Func<MaskRaster> BuildMask;                        // the finished mask at 512 px for "Show mask" (null when it can not be made)
        internal MaskPaintSettings Paint;                           // the Scene view brush settings (owned by the tab; null = no Scene paint)
        internal MaskPaintLayer Pixels;                             // the "Paint on texture" layer (owned by the tab; null = not available)
    }

    // The Scene view brush settings. The tab owns one; the window edits it and calls Changed (the tab starts or stops the brush).
    internal sealed class MaskPaintSettings
    {
        internal bool On;
        internal bool Remove;            // true = the brush takes the selection away (the window's Remove button)
        internal bool Replace;           // true = a stroke starts a new selection (the window's Replace button)
        internal bool Projected;         // true = a Scene dab paints every surface of the renderer along the ray, not only the nearest
        internal float SizeCm = 2f;
        internal int Falloff = 50;       // percent of the radius that fades out
        internal Action Changed;
    }
}
#endif

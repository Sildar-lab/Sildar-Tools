#if UNITY_EDITOR
using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // The "Paint on texture" layer of the From mesh card (plan te-pixel-paint): white pixels painted with the UV select window's Brush
    // straight into UV space, also where the mesh has no vertex (a big triangle, a gap). One byte per pixel (0 = nothing, 255 = white) at 1024 px;
    // the finished mask takes the larger of the layer and the vertex mask. A ScriptableObject so Ctrl+Z works (one step per stroke); it is tied
    // to the mesh and UV channel it was painted for and is empty again for another one. The bytes are also kept in SessionState (deflated, one slot,
    // keyed by mesh + channel) so a compile or Play mode does not lose the paint; closing the window erases it (EraseSession). The static functions are pure and tested.
    internal sealed class MaskPaintLayer : ScriptableObject
    {
        internal const int Size = 1024;
        internal const string SessionKey = "TextureExtractor.MaskPaint";

        // The id a mesh is kept under (tests replace it). A mesh that is not an asset has no stable id: its paint is not kept.
        internal static Func<Mesh, string> MeshKey = DefaultMeshKey;

        [SerializeField] private byte[] _data;     // null = nothing painted
        [SerializeField] private Mesh _mesh;
        [SerializeField] private int _uvChannel;   // the UV channel the pixels were painted in
        [NonSerialized] private string _key = "";    // the SessionState id of the bound mesh ("" = not kept)
        [NonSerialized] private int _any = -1;     // cached: 1 = some pixel is above 0, 0 = none, -1 = not counted
        internal event Action Changed;

        internal static MaskPaintLayer Create()
        {
            var layer = CreateInstance<MaskPaintLayer>();
            layer.hideFlags = HideFlags.HideAndDontSave;
            return layer;
        }

        // The Undo hook lives with the object, so it is back after a script reload (a hook added only in Create was lost).
        private void OnEnable() { Undo.undoRedoPerformed -= AfterUndo; Undo.undoRedoPerformed += AfterUndo; }
        private void OnDisable() { Undo.undoRedoPerformed -= AfterUndo; }

        // Ends the layer (window closed): unsubscribes and destroys it.
        internal void Release()
        {
            Undo.undoRedoPerformed -= AfterUndo;
            Changed = null;
            DestroyImmediate(this);
        }

        internal bool Any
        {
            get
            {
                if (_any < 0) _any = _data != null && Array.FindIndex(_data, b => b > 0) >= 0 ? 1 : 0;
                return _any == 1;
            }
        }

        // Ties the layer to a mesh and a UV channel; another mesh or another channel empties it (and its Undo history):
        // pixels painted in UV0 mean nothing in UV1.
        internal void Bind(Mesh mesh, int uvChannel)
        {
            if (mesh == _mesh && uvChannel == _uvChannel) return;
            Undo.ClearUndo(this);
            _mesh = mesh;
            _uvChannel = uvChannel;
            _key = mesh != null ? MeshKey(mesh) ?? "" : "";
            _data = null;
            _any = -1;
            byte[] kept;
            // The kept pixels come back (after a compile / Play mode, or when the user returns to the mesh and channel they were painted for).
            // Another mesh or channel starts empty but leaves the kept slot alone: the next stroke there replaces it.
            if (TryFromSession(SessionState.GetString(SessionKey, ""), _key, uvChannel, out kept)) _data = kept;
            if (Changed != null) Changed();
        }

        // Start of a brush stroke: the Undo step of the whole stroke is recorded here, once (the dabs only change the bytes).
        internal void BeginStroke(bool clearFirst)
        {
            NewUndoStep("Paint on texture");
            if (_data == null) _data = new byte[Size * Size];
            if (clearFirst) { Array.Clear(_data, 0, _data.Length); _any = -1; }
        }

        internal void Dab(Vector2 uv, float radiusUv, float falloff01, bool add)
        {
            if (_data == null) _data = new byte[Size * Size];
            if (!Dab(_data, Size, uv, radiusUv, falloff01, add)) return;
            _any = add ? 1 : -1;   // painting white is known to leave something; only an erase needs a new count
            if (Changed != null) Changed();
        }

        internal void EndStroke()
        {
            EditorUtility.SetDirty(this);
            _any = -1;
            Persist();
            if (Changed != null) Changed();
        }

        internal void Clear(string undoName)
        {
            if (!Any) return;
            NewUndoStep(undoName);
            Array.Clear(_data, 0, _data.Length);
            _any = -1;
            EditorUtility.SetDirty(this);
            Persist();
            if (Changed != null) Changed();
        }

        // Replaces every pixel as one Undo step (null = nothing painted). The bytes are copied. No step when nothing was and is painted.
        internal void SetAll(byte[] data, string undoName)
        {
            if (data != null && data.Length != Size * Size) throw new ArgumentException("The layer needs " + Size * Size + " bytes.");
            if (data == null && !Any) return;
            NewUndoStep(undoName);
            _data = data != null ? (byte[])data.Clone() : new byte[Size * Size];
            _any = -1;
            EditorUtility.SetDirty(this);
            Persist();
            if (Changed != null) Changed();
        }

        // Every stroke and every Clear is its own Undo step with a full copy of the layer: the window's canvas and buttons do not
        // start a new Undo group by themselves, and a diff of the big byte array against an older state brought back the wrong
        // pixels (Ctrl+Z of Clear painted emptied the layer).
        private void NewUndoStep(string undoName)
        {
            Undo.IncrementCurrentGroup();
            Undo.RegisterCompleteObjectUndo(this, undoName);
            Undo.SetCurrentGroupName(undoName);
        }

        private void AfterUndo()
        {
            if (this == null) return;
            _any = -1;
            Persist();
            if (Changed != null) Changed();
        }

        // Writes the layer to SessionState (nothing painted or no stable mesh id = the slot is erased).
        private void Persist()
        {
            string text = ToSession(_key, _uvChannel, Any ? _data : null);
            if (text.Length == 0) SessionState.EraseString(SessionKey); else SessionState.SetString(SessionKey, text);
        }

        // The window was closed: nothing is kept for the next one.
        internal static void EraseSession() { SessionState.EraseString(SessionKey); }

        private static string DefaultMeshKey(Mesh mesh)
        {
            string id = TextureExtractorWindow.IdOf(mesh);
            return id.Contains("-00000000000000000000000000000000-") ? "" : id;   // an all-zero asset id = not an asset
        }

        // The painted bytes for MaskRasterizer.Make (null when nothing is painted).
        internal byte[] PaintedData { get { return Any ? _data : null; } }

        // Puts the layer into a finished mask (the larger value wins). No-op when nothing is painted.
        internal void ApplyTo(MaskRaster raster)
        {
            if (_data != null && Any) Combine(raster, _data, Size);
        }

        // ---- Pure functions ----

        // "<mesh id>|<uv channel>|<base64 of the deflated bytes>"; "" when there is nothing to keep (no id, nothing painted).
        internal static string ToSession(string meshId, int uvChannel, byte[] data)
        {
            if (string.IsNullOrEmpty(meshId) || data == null) return "";
            using (var stream = new MemoryStream())
            {
                using (var zip = new DeflateStream(stream, System.IO.Compression.CompressionLevel.Fastest, true)) zip.Write(data, 0, data.Length);
                return meshId + "|" + uvChannel + "|" + Convert.ToBase64String(stream.ToArray());
            }
        }

        // The bytes kept for this mesh and channel; false for another mesh / channel, no id or text that can not be read.
        internal static bool TryFromSession(string text, string meshId, int uvChannel, out byte[] data)
        {
            data = null;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(meshId)) return false;
            string[] parts = text.Split(new[] { '|' }, 3);
            int channel;
            if (parts.Length != 3 || parts[0] != meshId || !int.TryParse(parts[1], out channel) || channel != uvChannel) return false;
            try
            {
                var bytes = new byte[Size * Size];
                using (var zip = new DeflateStream(new MemoryStream(Convert.FromBase64String(parts[2])), CompressionMode.Decompress))
                {
                    int read = 0, n;
                    while (read < bytes.Length && (n = zip.Read(bytes, read, bytes.Length - read)) > 0) read += n;
                    if (read != bytes.Length) return false;
                }
                data = bytes;
                return true;
            }
            catch (Exception ex)   // an unreadable state: start empty
            {
                UnityEngine.Debug.LogWarning("Texture Extractor: the saved mask paint could not be read, starting empty. " + ex.Message);
                return false;
            }
        }

        // One round dab at a UV position: add = pixels go up to white, else down to black. The strength is the brush falloff (full inside the
        // hard core, fading to 0 at the radius; same curve as the Scene brush). Returns true when a pixel changed.
        internal static bool Dab(byte[] data, int size, Vector2 centerUv, float radiusUv, float falloff01, bool add)
        {
            if (data == null || radiusUv <= 0f) return false;
            float cx = centerUv.x * size, cy = centerUv.y * size, radius = radiusUv * size;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - radius)), x1 = Mathf.Min(size - 1, Mathf.CeilToInt(cx + radius));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - radius)), y1 = Mathf.Min(size - 1, Mathf.CeilToInt(cy + radius));
            bool changed = false;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                    float amount = MaskVertexPaint.BrushAmount(Mathf.Sqrt(dx * dx + dy * dy), radius, falloff01);
                    if (amount <= 0f) continue;
                    int i = y * size + x;
                    int target = Mathf.RoundToInt(amount * 255f);
                    int old = data[i];
                    int now = add ? Mathf.Max(old, target) : Mathf.Max(0, old - target);
                    if (now == old) continue;
                    data[i] = (byte)now;
                    changed = true;
                }
            return changed;
        }

        // The larger of the mask pixel and the layer (sampled bilinearly at the pixel centre, so a bigger mask does not show blocks).
        internal static void Combine(MaskRaster raster, byte[] layer, int layerSize)
        {
            int n = raster.Size;
            for (int y = 0; y < n; y++)
            {
                float fy = (y + 0.5f) / n * layerSize - 0.5f;
                int y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, layerSize - 1), y1 = Mathf.Min(y0 + 1, layerSize - 1);
                float ty = Mathf.Clamp01(fy - y0);
                for (int x = 0; x < n; x++)
                {
                    float fx = (x + 0.5f) / n * layerSize - 0.5f;
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, layerSize - 1), x1 = Mathf.Min(x0 + 1, layerSize - 1);
                    float tx = Mathf.Clamp01(fx - x0);
                    float top = layer[y0 * layerSize + x0] * (1f - tx) + layer[y0 * layerSize + x1] * tx;
                    float bottom = layer[y1 * layerSize + x0] * (1f - tx) + layer[y1 * layerSize + x1] * tx;
                    byte v = (byte)Mathf.RoundToInt(top * (1f - ty) + bottom * ty);
                    int i = y * n + x;
                    if (v > raster.Value[i]) raster.Value[i] = v;
                }
            }
        }
    }
}
#endif

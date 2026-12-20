#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // The mask of the From mesh card shown on the avatar in the Scene view (plan te-scene-preview), like Poiyomi's Texture preview. An overlay copy
    // of the picked renderer's ticked submeshes is drawn in the Scene view camera only: world-space vertices (MaskWeightSource.WorldVertices, the
    // same as the Scene brush) pushed 1 mm along their normals, the picked UV channel, and an alpha-blended Unlit/Transparent material whose
    // texture is a copy of the card's mask picture (tint colour, alpha = mask x opacity). Nothing is saved; every object is HideAndDontSave and
    // Stop() (also before an assembly reload) destroys them. The static BuildMesh is pure and tested.
    internal sealed class MaskScenePreview
    {
        internal const float PushMetres = 0.001f;
        internal const float DefaultOpacity = 0.6f;
        private static readonly Color32 Tint = new Color32(210, 70, 255, 255);

        private Renderer _renderer;
        private Mesh _mesh;
        private Material _material;
        private Texture2D _tex;
        private byte[] _mask;        // the mask picture (its red channel), kept so the opacity can change without a new picture
        private int _width, _height;
        private float _opacity = DefaultOpacity;
        private bool _subscribed;

        internal bool Active { get { return _mesh != null; } }
        internal bool CanDraw { get { return _renderer != null && _mesh != null && _material != null && _tex != null; } }
        internal Mesh OverlayMesh { get { return _mesh; } }
        internal Texture2D TextureCopy { get { return _tex; } }
        internal Material OverlayMaterial { get { return _material; } }

        // ---- Pure ----

        // The overlay mesh: the world-space vertices of the ticked submeshes of `source`, each moved `push` metres (world units) along its
        // area-weighted normal, with the given UVs, one submesh. Null when the arrays do not match the mesh or nothing is ticked.
        internal static Mesh BuildMesh(Vector3[] world, Vector2[] uvs, Mesh source, ICollection<int> ticked, float push)
        {
            if (world == null || uvs == null || source == null || ticked == null) return null;
            if (world.Length != source.vertexCount || uvs.Length != world.Length) return null;
            int[] tris = MaskWeightSource.Triangles(source, ticked);
            if (tris.Length == 0) return null;
            var normals = new Vector3[world.Length];
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 n = Vector3.Cross(world[tris[t + 1]] - world[tris[t]], world[tris[t + 2]] - world[tris[t]]); // length = twice the area
                normals[tris[t]] += n; normals[tris[t + 1]] += n; normals[tris[t + 2]] += n;
            }
            var moved = new Vector3[world.Length];
            for (int i = 0; i < world.Length; i++) moved[i] = world[i] + normals[i].normalized * push;
            var mesh = new Mesh { name = "TE mask scene preview", hideFlags = HideFlags.HideAndDontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = moved;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---- Instance ----

        // Builds the overlay mesh for this renderer (as posed now). False with a reason when it can not (no shader, vertex count mismatch).
        internal bool Refresh(Renderer renderer, ICollection<int> ticked, Vector2[] uvs, out string problem)
        {
            problem = null;
            DestroyMesh();
            _renderer = renderer;
            if (renderer == null || uvs == null || ticked == null) { problem = "No mesh to show."; Stop(); return false; }
            if (_material == null)
            {
                Shader shader = Shader.Find("Unlit/Transparent");
                if (shader == null) { problem = "The Unlit/Transparent shader was not found."; Stop(); return false; }
                _material = new Material(shader) { name = "TE mask scene preview", hideFlags = HideFlags.HideAndDontSave };
                if (_tex != null) _material.mainTexture = _tex;
            }
            int[] all;
            string why;
            Vector3[] world = MaskWeightSource.WorldVertices(renderer, out all, out why);
            Mesh source = MaskWeightSource.MeshOf(renderer, out why);
            _mesh = world != null && source != null ? BuildMesh(world, uvs, source, ticked, PushMetres) : null;
            if (_mesh == null) { problem = "The posed mesh does not match the mesh, or no material is checked."; Stop(); return false; }
            Subscribe();
            SceneView.RepaintAll();
            return true;
        }

        // Takes a new mask picture (a copy is kept). A null picture changes nothing: the last one stays while the card waits for the next.
        internal void SetMask(Texture2D src, float opacity)
        {
            if (src == null) return;
            Color32[] pixels = src.GetPixels32();
            _width = src.width; _height = src.height;
            _mask = new byte[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) _mask[i] = pixels[i].r;
            _opacity = Mathf.Clamp01(opacity);
            ApplyTexture();
        }

        // No mask to show any more (nothing selected, mesh changed): the overlay draws nothing until the next picture.
        internal void ClearMask()
        {
            _mask = null;
            if (_material != null) _material.mainTexture = null;
            if (_tex != null) UnityEngine.Object.DestroyImmediate(_tex);
            _tex = null;
            SceneView.RepaintAll();
        }

        internal void SetOpacity(float opacity)
        {
            _opacity = Mathf.Clamp01(opacity);
            ApplyTexture();
        }

        private void ApplyTexture()
        {
            if (_mask == null || _width <= 0 || _height <= 0) return;
            if (_tex == null || _tex.width != _width || _tex.height != _height)
            {
                if (_tex != null) UnityEngine.Object.DestroyImmediate(_tex);
                _tex = new Texture2D(_width, _height, TextureFormat.RGBA32, false, false) { name = "TE mask scene preview", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            }
            var pixels = new Color32[_mask.Length];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(Tint.r, Tint.g, Tint.b, (byte)Mathf.RoundToInt(_mask[i] * _opacity));
            _tex.SetPixels32(pixels);
            _tex.Apply(false);
            if (_material != null) _material.mainTexture = _tex;
            SceneView.RepaintAll();
        }

        // Destroys the mesh, material and texture and unsubscribes. Safe to call twice.
        internal void Stop()
        {
            if (_subscribed)
            {
                SceneView.beforeSceneGui -= OnBeforeSceneGui;
                AssemblyReloadEvents.beforeAssemblyReload -= Stop;
                _subscribed = false;
            }
            DestroyMesh();
            if (_material != null) UnityEngine.Object.DestroyImmediate(_material);
            if (_tex != null) UnityEngine.Object.DestroyImmediate(_tex);
            _material = null; _tex = null; _mask = null; _renderer = null;
            SceneView.RepaintAll();
        }

        private void DestroyMesh()
        {
            if (_mesh != null) UnityEngine.Object.DestroyImmediate(_mesh);
            _mesh = null;
        }

        private void Subscribe()
        {
            if (_subscribed) return;
            SceneView.beforeSceneGui += OnBeforeSceneGui;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            _subscribed = true;
        }

        private void OnBeforeSceneGui(SceneView view)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            if (_renderer == null) { Stop(); return; }   // the avatar is gone
            if (!CanDraw) return;
            Graphics.DrawMesh(_mesh, Matrix4x4.identity, _material, 0, view.camera, 0);
        }
    }
}
#endif

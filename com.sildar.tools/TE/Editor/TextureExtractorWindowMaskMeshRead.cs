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
    // The Mask tab, Mesh part, read and weights: reads the picked renderer's mesh (submeshes, islands, bones, UV layout wire) and works out
    // the weight of every vertex for the chosen source (UV islands, Bones, Distance, Selection, Axis, Curvature, Facing) and the mask raster.
    // The card UI is in TextureExtractorWindowMaskMesh.cs, the preview in TextureExtractorWindowMaskMeshPreview.cs.
    public partial class TextureExtractorWindow
    {
        // Reads the renderer list of the avatar and, when something changed, the mesh, its submesh triangles and islands.
        private void RefreshMaskMesh()
        {
            _maskMeshRenderers = new List<Renderer>();
            if (_maskMeshRoot != null)
                foreach (Renderer r in _maskMeshRoot.GetComponentsInChildren<Renderer>(true))
                    if (r is SkinnedMeshRenderer || r is MeshRenderer) _maskMeshRenderers.Add(r);
            // The picked renderer is kept by reference: a renderer added or removed before it only moves its place in the list,
            // a deleted one (or another avatar) starts over at the first renderer, and a swapped mesh is read again.
            int at = _maskMeshRendererRef != null ? _maskMeshRenderers.IndexOf(_maskMeshRendererRef) : -1;
            if (at >= 0) _maskMeshRendererIndex = at;
            else if (!ReferenceEquals(_maskMeshRendererRef, null)) { _maskMeshRendererIndex = 0; _maskMeshResetSubs = true; _maskMeshDirty = true; }
            if (_maskMeshRendererIndex >= _maskMeshRenderers.Count) { _maskMeshRendererIndex = 0; _maskMeshResetSubs = true; _maskMeshDirty = true; }
            Renderer now = _maskMeshRenderers.Count > 0 ? _maskMeshRenderers[_maskMeshRendererIndex] : null;
            if (now != _maskMeshRendererRef) _maskMeshDirty = true;
            else if (MaskSourceMesh(now) != _maskMeshReadFrom) { _maskMeshDirty = true; _maskMeshResetSubs = true; _maskMeshBonePicked.Clear(); } // same renderer, new mesh: its submesh and bone numbers mean something else
            _maskMeshRendererRef = now;
            if (!_maskMeshDirty) return;
            _maskMeshDirty = false;
            ReadMaskMesh();
            SyncMaskUvWindow();
            ApplyMaskScene();
        }

        // The mesh asset a renderer draws (what the read state was made from), or null.
        internal static Mesh MaskSourceMesh(Renderer r)
        {
            if (r == null) return null;
            var skinned = r as SkinnedMeshRenderer;
            if (skinned != null) return skinned.sharedMesh;
            MeshFilter filter = r.GetComponent<MeshFilter>();
            return filter != null ? filter.sharedMesh : null;
        }

        // True when the renderer list or the picked renderer's mesh changed since the mesh was read (a renderer deleted or added,
        // a mesh swapped): Preview / Create mask then read again instead of drawing from old data.
        private bool MaskMeshChangedSinceRead()
        {
            if (_maskMeshRendererIndex >= _maskMeshRenderers.Count) return _maskMeshMesh != null;
            Renderer r = _maskMeshRenderers[_maskMeshRendererIndex];
            return r == null || r != _maskMeshRendererRef || MaskSourceMesh(r) != _maskMeshReadFrom;
        }

        // Reads the mesh, its submesh triangles, islands and bones of the picked renderer.
        private void ReadMaskMesh()
        {
            _maskMeshProblem = "";
            _maskMeshReadFrom = null;
            _maskMeshMesh = null; _maskMeshUvs = null; _maskMeshTris = new int[0]; _maskMeshIslands = new MaskIslands();
            _maskMeshBones = null; _maskMeshBoneWeights = null; _maskMeshBoneList = new List<int>(); _maskMeshBoneCounts = new int[0]; _maskMeshBoneProblem = "";
            _maskMeshUvChannels = new List<int>();
            DestroyMaskWire();
            if (_maskMeshRenderers.Count == 0)
            {
                _maskMeshProblem = _maskMeshRoot == null ? "" : "No mesh renderer found under this object.";
                return;
            }
            Renderer renderer = _maskMeshRenderers[_maskMeshRendererIndex];
            _maskMeshReadFrom = MaskSourceMesh(renderer);
            string problem;
            Mesh mesh = MaskWeightSource.MeshOf(renderer, out problem);
            if (mesh == null) { _maskMeshProblem = problem; return; }
            if (_maskMeshResetSubs)
            {
                _maskMeshResetSubs = false;
                _maskMeshSubs.Clear();
                // Several materials usually share one UV square: start with the first only (tick more on purpose), so the mask is not white where layouts overlap.
                for (int s = 0; s < (mesh.subMeshCount > 1 ? 1 : mesh.subMeshCount); s++) _maskMeshSubs.Add(s);
            }
            for (int c = 0; c < MaskUvNames.Length; c++)
                if (MaskWeightSource.Uvs(mesh, c) != null) _maskMeshUvChannels.Add(c);
            if (_maskMeshUvChannels.Count == 0) { _maskMeshProblem = "The mesh has no UV layout."; return; }
            if (!_maskMeshUvChannels.Contains(_maskMeshUv)) _maskMeshUv = _maskMeshUvChannels[0]; // the channel is not on this mesh: the first one it has
            Vector2[] uv = MaskWeightSource.Uvs(mesh, _maskMeshUv);
            _maskMeshMesh = mesh;
            _maskMeshUvs = uv;
            MaskMeshSelection().Bind(mesh);
            MaskPixelLayer().Bind(mesh, _maskMeshUv);
            _maskMeshTris = MaskWeightSource.Triangles(mesh, _maskMeshSubs);
            _maskMeshIslands = MaskWeightSource.FindIslands(uv, _maskMeshTris);
            if (_maskMeshTris.Length == 0) _maskMeshProblem = "No material is checked.";
            RebuildMaskWire();
            _maskMeshBoneWeights = MaskWeightSource.BonesOf(renderer, mesh, out _maskMeshBones, out _maskMeshBoneProblem);
            if (_maskMeshBoneWeights != null)
            {
                _maskMeshBoneCounts = MaskWeightSource.BoneVertexCounts(_maskMeshBoneWeights, _maskMeshTris, _maskMeshBones.Length);
                for (int b = 0; b < _maskMeshBones.Length; b++)
                    if (_maskMeshBones[b] != null && _maskMeshBoneCounts[b] > 0) _maskMeshBoneList.Add(b);
                _maskMeshBonePicked.RemoveWhere(b => !_maskMeshBoneList.Contains(b));
                if (_maskMeshBoneList.Count == 0) _maskMeshBoneProblem = "No bone moves a vertex of the checked submeshes.";
            }
        }

        // The UV layout of the ticked materials as thin blue lines on a transparent picture (shown over the preview box).
        private void RebuildMaskWire()
        {
            DestroyMaskWire();
            if (_maskMeshMesh == null || _maskMeshUvs == null || _maskMeshTris.Length == 0) return;
            const int size = 512;
            _maskMeshWireTex = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _maskMeshWireTex.SetPixels32(MaskRasterizer.WirePixels(_maskMeshUvs, _maskMeshTris, size, TeStyle.Wire));
            _maskMeshWireTex.Apply(false);
        }

        private void DestroyMaskWire()
        {
            if (_maskMeshWireTex != null) UnityEngine.Object.DestroyImmediate(_maskMeshWireTex);
            _maskMeshWireTex = null;
        }

        internal void MaskMeshChanged(bool resetSubs = false)
        {
            _maskMeshDirty = true;
            if (resetSubs) { _maskMeshResetSubs = true; _maskMeshBonePicked.Clear(); }
            _message = "";
            ClearMaskMeshPreview(); // another material or UV channel: the picture, its note and the UV window's "Show mask" are old
            RebuildAfterPick();
        }

        // The axis gradient weight of every vertex (null when there is no renderer).
        private float[] MaskAxisWeights()
        {
            if (_maskMeshMesh == null || _maskMeshRendererIndex >= _maskMeshRenderers.Count) return null;
            Transform t = _maskMeshRenderers[_maskMeshRendererIndex].transform;
            Vector3 axis = _maskMeshAxis == 0 ? Vector3.right : _maskMeshAxis == 1 ? Vector3.up : Vector3.forward;
            if (!_maskMeshAxisWorld) axis = t.TransformDirection(axis);
            return MaskWeightSource.AxisGradientWeights(_maskMeshMesh.vertices, t.localToWorldMatrix, axis, _maskMeshAxisFromCm / 100f, _maskMeshAxisToCm / 100f, _maskMeshAxisSmooth);
        }

        // The curvature weight of every vertex; kept while the mesh, kind and strength stay the same (the preview asks again on every redraw).
        private float[] MaskCurvatureWeights()
        {
            if (!MaskMeshHasNormals()) return null;
            if (_maskMeshCurveCache == null || _maskMeshCurveMesh != _maskMeshMesh || !ReferenceEquals(_maskMeshCurveTris, _maskMeshTris)
                || _maskMeshCurveCacheMode != _maskMeshCurveMode || !Mathf.Approximately(_maskMeshCurveCacheStrength, _maskMeshCurveStrength))
            {
                _maskMeshCurveCache = MaskWeightSource.CurvatureWeights(_maskMeshMesh.vertices, _maskMeshMesh.normals, _maskMeshTris, _maskMeshCurveMode, _maskMeshCurveStrength);
                _maskMeshCurveMesh = _maskMeshMesh; _maskMeshCurveTris = _maskMeshTris;
                _maskMeshCurveCacheMode = _maskMeshCurveMode; _maskMeshCurveCacheStrength = _maskMeshCurveStrength;
            }
            return _maskMeshCurveCache;
        }

        // The weight of every vertex from the picked source (before softening); null when the source was cancelled.
        private float[] MaskSourceWeights()
        {
            return _maskMeshSource == MaskSource.Distance ? MaskDistanceWeights()
                : _maskMeshSource == MaskSource.AxisGradient ? MaskAxisWeights()
                : _maskMeshSource == MaskSource.Curvature ? MaskCurvatureWeights()
                : _maskMeshSource == MaskSource.BlendShape
                ? MaskWeightSource.BlendShapeWeights(MaskWeightSource.BlendShapeDeltas(_maskMeshMesh, _maskMeshShape), _maskMeshShapeThreshold / 100f)
                : _maskMeshSource == MaskSource.Bones
                ? MaskWeightSource.BoneWeights(_maskMeshBoneWeights, MaskWeightSource.ExpandBones(_maskMeshBones, _maskMeshBonePicked, _maskMeshChildren))
                : MaskMeshSelection().Weights(_maskMeshMesh.vertexCount);
        }

        // The world direction Facing looks at: relative to the avatar root (the picked renderer when there is none). Left is the avatar's own left.
        private Vector3 MaskFacingDirection()
        {
            Transform basis = _maskMeshRoot != null ? _maskMeshRoot.transform : _maskMeshRenderers[_maskMeshRendererIndex].transform;
            switch (_maskMeshFacing)
            {
                case MaskFacing.Front: return basis.forward;
                case MaskFacing.Back: return -basis.forward;
                case MaskFacing.Left: return -basis.right;
                case MaskFacing.Right: return basis.right;
                case MaskFacing.Up: return basis.up;
                case MaskFacing.Down: return -basis.up;
            }
            return Vector3.zero;
        }

        // The facing weight of every vertex, or null (Facing is Off, or the mesh has no normals: _maskMeshFacingMissing says which).
        // Mesh normals (bind pose, the same data as the UVs) go to world with the renderer's transform.
        private float[] MaskFacingWeights()
        {
            _maskMeshFacingMissing = false;
            if (_maskMeshFacing == MaskFacing.Off || _maskMeshMesh == null || _maskMeshRendererIndex >= _maskMeshRenderers.Count) return null;
            Vector3[] normals = _maskMeshMesh.normals;
            if (normals.Length != _maskMeshMesh.vertexCount) { _maskMeshFacingMissing = true; return null; }
            return MaskWeightSource.FacingWeights(normals, _maskMeshRenderers[_maskMeshRendererIndex].transform.localToWorldMatrix, MaskFacingDirection(), _maskMeshFacingWhite, _maskMeshFacingBlack);
        }

        // Draws the mask of the current settings at a size; the blur and padding (set for 512 px) scale with the picture.
        private MaskRaster BuildMaskRaster(int size)
        {
            float scale = size / (float)MaskPreviewSize;
            float[] weights = MaskSourceWeights();
            if (weights == null) return null;
            float[] facing = MaskFacingWeights();
            if (facing != null) { weights = (float[])weights.Clone(); for (int i = 0; i < weights.Length; i++) weights[i] *= facing[i]; }
            _maskMeshEmpty = MaskWeightSource.IsEmpty(weights) && !MaskHasPixels();
            int passes = MeshWeightSmoother.EffectiveIterations(_maskMeshHard, _maskMeshSoften);
            if (passes > 0) weights = MeshWeightSmoother.Smooth(_maskMeshMesh.vertices, _maskMeshTris, weights, passes);
            _maskMeshHardSeams = MaskWeightSource.HardSeamEdges(_maskMeshMesh.vertices, _maskMeshTris, weights);
            MaskRaster raster = MaskRasterizer.Make(size, _maskMeshUvs, weights, _maskMeshTris, _maskMeshIslands.TriangleIsland,
                _maskMeshHard, Mathf.RoundToInt(_maskMeshBlur * scale), _maskMeshInvert, Mathf.RoundToInt(_maskMeshPadding * scale),
                _maskPaintLayer != null ? _maskPaintLayer.PaintedData : null, MaskPaintLayer.Size);   // the pixels painted on the texture count as white, and Invert flips them too
            return raster;
        }

        // Distance source: this renderer's vertices (world space, as posed now) against the other mesh. Null when cancelled or refused (the reason goes to the message).
        private float[] MaskDistanceWeights()
        {
            int[] otherTris, ownTris;
            string problem;
            Vector3[] other = MaskWeightSource.WorldVertices(_maskMeshOther, out otherTris, out problem);
            if (other == null) { SetMessage(problem, ToggleTweakStyle.WarningText); return null; }
            Vector3[] own = MaskWeightSource.WorldVertices(_maskMeshRenderers[_maskMeshRendererIndex], out ownTris, out problem);
            if (own == null || own.Length != _maskMeshMesh.vertexCount) { SetMessage(problem ?? "The posed mesh does not match the mesh vertices.", ToggleTweakStyle.WarningText); return null; }
            float meters = _maskMeshDistanceCm / 100f;
            float[] cached = _maskMeshDistanceCache.TryGet(_maskMeshMesh, own, other, otherTris, meters, _maskMeshFalloffSmooth);
            if (cached != null) return cached; // same mesh, distance, falloff and pose as the last measure (Create after Measure distance)
            var timer = System.Diagnostics.Stopwatch.StartNew();
            float[] weights = null;
            try
            {
                weights = MaskWeightSource.DistanceWeights(own, other, otherTris, meters, _maskMeshFalloffSmooth,
                    f => EditorUtility.DisplayCancelableProgressBar("Mask: distance to the other mesh", Mathf.RoundToInt(f * 100f) + "%", f));
            }
            finally { EditorUtility.ClearProgressBar(); }
            if (weights == null) SetMessage("Distance to the other mesh was cancelled.", ToggleTweakStyle.WarningText);
            else
            {
                _maskMeshDistanceSeconds = timer.ElapsedMilliseconds / 1000f;
                _maskMeshDistanceCache.Put(_maskMeshMesh, own, other, otherTris, meters, _maskMeshFalloffSmooth, weights);
            }
            return weights;
        }

        // The renderer list or the mesh changed since it was read: read again and ask for a new click (nothing is drawn from old data).
        private bool MaskMeshRereadIfChanged()
        {
            if (!MaskMeshChangedSinceRead()) return false;
            _maskMeshDirty = true;
            ClearMaskMeshPreview();
            BuildShell();
            SetMessage("The renderers or the mesh changed, so the mesh was read again. Check the settings and press again.", ToggleTweakStyle.WarningText);
            return true;
        }
    }
}
#endif

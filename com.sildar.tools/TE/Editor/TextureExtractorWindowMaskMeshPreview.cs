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
    // The Mask tab, Mesh part, preview: the live preview job (waits a moment after the last change), the Scene view overlay and the Scene
    // view brush glue. The card UI is in TextureExtractorWindowMaskMesh.cs, the mesh read and weights in TextureExtractorWindowMaskMeshRead.cs.
    public partial class TextureExtractorWindow
    {
        // The Paint toggle of the UV select window changed: painting writes the selection, so the source becomes Selection; then start or stop the brush.
        private void MaskPaintSettingsChanged()
        {
            if (MaskPaintCfg.On && _maskMeshSource != MaskSource.Selection)
            {
                _maskMeshSource = MaskSource.Selection;
                ClearMaskMeshPreview();
                BuildShell();
            }
            ApplyMaskPaint();
        }

        // Starts or stops the Scene view brush to match the Paint toggle, the source and the mesh.
        private void ApplyMaskPaint()
        {
            MaskPaintSettings cfg = MaskPaintCfg;
            bool can = cfg.On && _maskMeshSource == MaskSource.Selection && _maskMeshMesh != null && _maskMeshRendererIndex < _maskMeshRenderers.Count;
            if (!can)
            {
                if (_maskPaint != null) _maskPaint.Stop();
                if (cfg.On && (_maskMeshMesh == null || _maskMeshSource != MaskSource.Selection))
                {
                    cfg.On = false;
                    MaskUvSelectWindow.RefreshPaintIfOpen(); // the UV window's Paint box unticks too
                }
                return;
            }
            if (_maskPaint == null) _maskPaint = new MaskVertexPaint();
            _maskPaint.Start(_maskMeshRenderers[_maskMeshRendererIndex], MaskMeshSelection(), _maskMeshTris,
                () => cfg.SizeCm / 100f, () => cfg.Falloff / 100f, () => !cfg.Remove, () => cfg.Replace, () => cfg.Projected);
            if (!_maskPaint.Active)
            {
                cfg.On = false;
                MaskUvSelectWindow.RefreshPaintIfOpen();
                SetMessage("Paint can not use this renderer: its posed mesh does not match the mesh.", ToggleTweakStyle.WarningText);
            }
        }

        // Turns Paint off and stops the Scene view brush (leaving the Mask tab, folding From mesh); the UV select window shows it.
        internal void StopMaskPaint()
        {
            if (_maskPaint != null) _maskPaint.Stop();
            MaskPaintCfg.On = false;
            MaskUvSelectWindow.RefreshPaintIfOpen();
            StopMaskScene();
        }

        // Turns the Scene view overlay off (tab left, card folded, window closed).
        private void StopMaskScene()
        {
            _maskMeshScene = false;
            if (_maskScene != null) _maskScene.Stop();
        }

        // Makes the Scene view overlay match the toggle, the mesh, the ticked materials and the UV channel (the last mask picture stays until a new one comes).
        private void ApplyMaskScene()
        {
            if (!_maskMeshScene || _maskMeshMesh == null || _maskMeshUvs == null || _maskMeshRendererIndex >= _maskMeshRenderers.Count)
            {
                if (_maskScene != null) _maskScene.Stop();
                return;
            }
            if (_maskScene == null) _maskScene = new MaskScenePreview();
            List<int> ticked;
            MaskTickedSubmeshes(out ticked);
            string problem;
            if (!_maskScene.Refresh(_maskMeshRenderers[_maskMeshRendererIndex], ticked, _maskMeshUvs, out problem))
            {
                _maskMeshScene = false;
                SetMessage("Show in Scene: " + problem, ToggleTweakStyle.WarningText);
                return;
            }
            if (_maskMeshPreviewTex != null) _maskScene.SetMask(_maskMeshPreviewTex, _maskMeshSceneOpacity / 100f);
        }

        // A setting changed, so the shown preview is no longer true: drop it and draw the new one in a moment (live preview).
        internal void ClearMaskMeshPreview()
        {
            DropMaskPreview();
            MaskUvSelectWindow.RefreshMaskIfOpen(); // the UV window's "Show mask" is out of date too
            ScheduleMaskPreview();
        }

        // Drops the preview picture and its line only (also used when the window goes away).
        private void DropMaskPreview()
        {
            if (_maskMeshPreviewImage != null) _maskMeshPreviewImage.image = null; // clear first: a destroyed texture equals null and would stay drawn
            if (_maskMeshPreviewTex != null) UnityEngine.Object.DestroyImmediate(_maskMeshPreviewTex);
            _maskMeshPreviewTex = null;
            _maskMeshPreviewText = "";
            if (_maskMeshPreviewNote != null) _maskMeshPreviewNote.text = "";
            UpdateMaskPreviewPlaceholder();
        }

        // Live preview: 250 ms after the last change the mask of the current settings is drawn into the box (512 px). Every new change moves the
        // time. Not for Distance (it is measured on demand: slow, with its own progress bar), not while the UV window is being dragged.
        private void ScheduleMaskPreview()
        {
            if (this == null) return;
            if (_maskPreviewJob != null) _maskPreviewJob.Pause();
            _maskPreviewJob = rootVisualElement.schedule.Execute(RunScheduledMaskPreview);
            _maskPreviewJob.ExecuteLater(250);
        }

        private void StopMaskPreviewJob()
        {
            if (_maskPreviewJob != null) _maskPreviewJob.Pause();
            _maskPreviewJob = null;
        }

        private void RunScheduledMaskPreview()
        {
            _maskPreviewJob = null;
            if (this == null || _tab != MaskTab || _maskMeshSource == MaskSource.Distance) return;
            if (MaskUvSelectWindow.Busy || (_maskPaint != null && _maskPaint.Stroking)) { ScheduleMaskPreview(); return; } // wait until the drag / stroke ends
            RenderMaskPreview(false);
        }

        // Draws the mask of the current settings into the preview box. announce = also say it in the message line (the Measure distance button).
        // Returns false when nothing was drawn (not ready, the mesh changed, cancelled).
        private bool RenderMaskPreview(bool announce)
        {
            if (MaskMeshChangedSinceRead() || !MaskMeshReady()) { DropMaskPreview(); if (_maskScene != null) _maskScene.ClearMask(); return false; } // nothing to show: no old picture stays
            MaskRaster raster = BuildMaskRaster(MaskPreviewSize);
            if (raster == null) return false;
            MaskPixels pixels = MaskRasterizer.ToPixels(raster);
            DropMaskPreview();
            _maskMeshPreviewTex = new Texture2D(pixels.Width, pixels.Height, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
            _maskMeshPreviewTex.SetPixels32(pixels.Data);
            _maskMeshPreviewTex.Apply();
            string warn = MaskRasterWarning(raster) + MaskEmptyWarning() + MaskFacingNote();
            _maskMeshPreviewText = "Preview at " + MaskPreviewSize + " px" + (_maskMeshFacing != MaskFacing.Off && !_maskMeshFacingMissing ? ", facing " + _maskMeshFacing.ToString().ToLowerInvariant() + " (" + _maskMeshFacingWhite + " to " + _maskMeshFacingBlack + " degrees)" : "") + ", " + (_maskMeshSource == MaskSource.Distance ? "distance to " + _maskMeshOther.name + " (" + _maskMeshDistanceSeconds.ToString("0.0") + " s)."
                : _maskMeshSource == MaskSource.AxisGradient ? "axis gradient."
                : _maskMeshSource == MaskSource.Curvature ? "curvature (" + _maskMeshCurveMode.ToString().ToLowerInvariant() + ")."
                : _maskMeshSource == MaskSource.BlendShape ? "blend shape " + _maskMeshMesh.GetBlendShapeName(_maskMeshShape) + "."
                : _maskMeshSource == MaskSource.Bones ? CountText.Of(_maskMeshBonePicked.Count, "bone") + " picked."
                : "selection (" + _maskMeshSelection.Count + " vertices" + (MaskHasPixels() ? " + painted pixels" : "") + ").") + warn;
            if (_maskMeshPreviewImage != null) _maskMeshPreviewImage.image = _maskMeshPreviewTex;
            if (_maskMeshPreviewNote != null) _maskMeshPreviewNote.text = _maskMeshPreviewText;
            UpdateMaskPreviewPlaceholder();
            if (announce) SetMessage(_maskMeshPreviewText, warn.Length > 0 ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText);
            if (_maskMeshScene && _maskScene != null) _maskScene.SetMask(_maskMeshPreviewTex, _maskMeshSceneOpacity / 100f);
            return true;
        }

        // What the empty picture box says (nothing once a mask is shown).
        private void UpdateMaskPreviewPlaceholder()
        {
            if (_maskMeshPlaceholder == null) return;
            string hint = MaskPreviewHint();
            _maskMeshPlaceholder.text = hint;
            bool steps = hint == MaskPreviewSteps; // numbered lines read better left-aligned, inset into the box
            _maskMeshPlaceholder.style.unityTextAlign = steps ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            _maskMeshPlaceholder.style.left = steps ? 48 : 12;
            _maskMeshPlaceholder.style.display = _maskMeshPreviewTex == null && hint.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private const string MaskPreviewSteps = "1. Select vertices (button above)\n2. Check the mask here\n3. Create mask";

        // The empty picture box text: the three steps while Selection has nothing picked yet, else the Create tip.
        private string MaskPreviewHint()
        {
            string tip = MaskMeshTip();
            bool selectionEmpty = _maskMeshSource == MaskSource.Selection && _maskMeshRoot != null && _maskMeshMesh != null
                && _maskMeshTris.Length > 0 && !MaskMeshReady();
            if (selectionEmpty) return MaskPreviewSteps;
            return tip ?? (_maskMeshSource == MaskSource.Distance ? "Press Measure distance to see the mask." : "");
        }
    }
}
#endif

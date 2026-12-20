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
    // The Mask tab, Mesh part: the weight-source blocks (Distance, Axis gradient, Curvature, Facing) and the glue to the UV select window,
    // moved out of TextureExtractorWindowMaskMesh.cs unchanged (the Facing block became AddMaskFacing). Logic: Mask/MaskWeightSource.cs.
    public partial class TextureExtractorWindow
    {
        internal Renderer _maskMeshOther;             // Distance: the other mesh
        internal readonly MaskDistanceCache _maskMeshDistanceCache = new MaskDistanceCache(); // Distance: the last weights (Create after Measure distance does not measure again)
        private float _maskMeshDistanceCm = 3f;       // Distance: weight is 0 at this distance from the other mesh
        private float _maskMeshDistanceSeconds;      // how long the last distance search took
        private bool _maskMeshFalloffSmooth;          // Distance: false = Linear, true = Smooth
        private int _maskMeshAxis = 1;                // Axis gradient: 0 = X, 1 = Y, 2 = Z
        private bool _maskMeshAxisWorld = true;       // Axis gradient: world axis (true) or the mesh's own (local) axis
        private float _maskMeshAxisFromCm;            // Axis gradient: weight 0 at this position along the axis (cm)
        private float _maskMeshAxisToCm = 100f;       // Axis gradient: weight 1 at this position (cm); below From runs it the other way
        private bool _maskMeshAxisSmooth;             // Axis gradient: false = Linear, true = Smooth
        private MaskWeightSource.CurvatureMode _maskMeshCurveMode = MaskWeightSource.CurvatureMode.Both;
        private float _maskMeshCurveStrength = 1f;    // Curvature: how fast the weight rises with the curvature
        private float[] _maskMeshCurveCache;          // Curvature: the last result, kept while the mesh, kind and strength stay the same
        private Mesh _maskMeshCurveMesh;
        private int[] _maskMeshCurveTris;
        private MaskWeightSource.CurvatureMode _maskMeshCurveCacheMode;
        private float _maskMeshCurveCacheStrength;

        // The finished mask at 512 px for the UV window's "Show mask": only for the Selection source with something selected.
        private MaskRaster MaskUvMaskRaster()
        {
            if (_maskMeshMesh == null || _maskMeshSource != MaskSource.Selection || _maskMeshSelection == null || (_maskMeshSelection.Count == 0 && !MaskHasPixels()) || _maskMeshTris.Length == 0) return null;
            return BuildMaskRaster(MaskPreviewSize);
        }

        // The mesh facts the UV select window shows (all materials, the UV channels the mesh has) and the calls that change the tab's
        // material ticks and UV channel from the window.
        private MaskUvWindowInfo MaskUvInfo()
        {
            var info = new MaskUvWindowInfo { UvChannel = _maskMeshUv, Paint = MaskPaintCfg, BuildMask = MaskUvMaskRaster, Pixels = MaskPixelLayer() };
            if (_maskMeshMesh == null || _maskMeshRendererIndex >= _maskMeshRenderers.Count) return info;
            Material[] mats = _maskMeshRenderers[_maskMeshRendererIndex].sharedMaterials;
            for (int s = 0; s < _maskMeshMesh.subMeshCount; s++)
            {
                info.AllSubmeshNames.Add(s + ": " + (s < mats.Length && mats[s] != null ? mats[s].name : "(none)"));
                info.Backgrounds.Add(s < mats.Length && mats[s] != null ? mats[s].mainTexture as Texture2D : null);
            }
            for (int c = 0; c < MaskUvNames.Length; c++)
                if (MaskWeightSource.Uvs(_maskMeshMesh, c) != null) info.UvChannels.Add(c);
            info.OnSubmesh = (sub, on) => { if (on) _maskMeshSubs.Add(sub); else _maskMeshSubs.Remove(sub); MaskMeshChanged(); };
            info.OnUv = channel => { _maskMeshUv = channel; MaskMeshChanged(); };
            return info;
        }

        // Gives the open UV select window the new mesh / submeshes / UV channel (or closes it when there is no mesh).
        private void SyncMaskUvWindow()
        {
            List<int> ticked;
            MaskTickedSubmeshes(out ticked);
            MaskUvSelectWindow.RefreshIfOpen(_maskMeshMesh != null ? MaskMeshSelection() : null, _maskMeshMesh, _maskMeshUvs, ticked, MaskUvInfo());
            ApplyMaskPaint();   // the brush follows the new mesh / submeshes (or stops when there is no mesh)
        }

        private void MaskSelectVerticesClicked()
        {
            if (_maskMeshMesh == null || _maskMeshUvs == null) return;
            List<int> ticked;
            MaskTickedSubmeshes(out ticked);
            if (ticked.Count == 0) { SetMessage("Check a material first.", ToggleTweakStyle.WarningText); return; }
            MaskUvSelectWindow.Open(MaskMeshSelection(), _maskMeshMesh, _maskMeshUvs, ticked, MaskUvInfo());
        }

        // Distance source: the other renderer, the distance where the weight reaches 0 (cm) and the falloff curve.
        private VisualElement MakeMaskDistancePick()
        {
            var box = new VisualElement { name = "te-mask-mesh-distance" };
            box.style.marginTop = 4;
            var other = new ObjectField("Other mesh") { name = "te-mask-mesh-other", objectType = typeof(Renderer), allowSceneObjects = true, value = _maskMeshOther };
            other.tooltip = "The mesh whose surface is white, such as the body next to a head.";
            other.RegisterValueChangedCallback(evt =>
            {
                _maskMeshOther = evt.newValue as Renderer;
                ClearMaskMeshPreview();
                RebuildAfterPick();
            });
            box.Add(other);
            string otherProblem = MaskDistanceProblem();
            if (otherProblem != null && _maskMeshOther != null)
            {
                Label problem = ToggleTweakUi.MakeLabel(otherProblem, ToggleTweakStyle.WarningText, null, true);
                problem.name = "te-mask-mesh-other-problem";
                box.Add(problem);
            }
            var distance = new FloatField("Max distance (cm)") { name = "te-mask-mesh-distance-cm", value = _maskMeshDistanceCm };
            distance.tooltip = "White on the other mesh, fading to black at this distance (cm).";
            distance.RegisterValueChangedCallback(evt => { _maskMeshDistanceCm = Mathf.Max(0.01f, evt.newValue); ClearMaskMeshPreview(); UpdateMaskMeshButtons(); });
            distance.RegisterCallback<FocusOutEvent>(evt => { if (distance.value != _maskMeshDistanceCm) distance.SetValueWithoutNotify(_maskMeshDistanceCm); });
            box.Add(distance);
            var falloff = new DropdownField("Falloff", new List<string> { "Linear", "Smooth" }, _maskMeshFalloffSmooth ? 1 : 0) { name = "te-mask-mesh-falloff" };
            falloff.tooltip = "Linear: straight fade. Smooth: eased fade (flat at both ends).";
            falloff.RegisterValueChangedCallback(evt => { _maskMeshFalloffSmooth = falloff.index == 1; ClearMaskMeshPreview(); });
            box.Add(falloff);
            box.Add(MaskToSelectionRow());
            return box;
        }

        // Axis gradient source: an axis (X / Y / Z, world or the mesh's own), the two positions along it (cm) and the curve.
        private VisualElement MakeMaskAxisPick()
        {
            var box = new VisualElement { name = "te-mask-mesh-axis" };
            box.style.marginTop = 4;
            var axis = new DropdownField("Axis", new List<string> { "X", "Y", "Z" }, _maskMeshAxis) { name = "te-mask-mesh-axis-dir" };
            axis.tooltip = "The direction the white fades along.";
            axis.RegisterValueChangedCallback(evt => { _maskMeshAxis = Mathf.Max(0, axis.index); ClearMaskMeshPreview(); });
            box.Add(axis);
            var space = new DropdownField("Space", new List<string> { "World", "Local" }, _maskMeshAxisWorld ? 0 : 1) { name = "te-mask-mesh-axis-space" };
            space.tooltip = "World uses the scene axes, Local the mesh's own axes.";
            space.RegisterValueChangedCallback(evt => { _maskMeshAxisWorld = space.index == 0; ClearMaskMeshPreview(); });
            box.Add(space);
            var from = new FloatField("From (cm)") { name = "te-mask-mesh-axis-from", value = _maskMeshAxisFromCm };
            from.tooltip = "Black at this position along the axis, in cm (above To flips it).";
            from.RegisterValueChangedCallback(evt => { _maskMeshAxisFromCm = evt.newValue; ClearMaskMeshPreview(); });
            from.RegisterCallback<FocusOutEvent>(evt => { if (from.value != _maskMeshAxisFromCm) from.SetValueWithoutNotify(_maskMeshAxisFromCm); });
            box.Add(from);
            var to = new FloatField("To (cm)") { name = "te-mask-mesh-axis-to", value = _maskMeshAxisToCm };
            to.tooltip = "White at this position along the axis, in cm (equal to From: hard step).";
            to.RegisterValueChangedCallback(evt => { _maskMeshAxisToCm = evt.newValue; ClearMaskMeshPreview(); });
            to.RegisterCallback<FocusOutEvent>(evt => { if (to.value != _maskMeshAxisToCm) to.SetValueWithoutNotify(_maskMeshAxisToCm); });
            box.Add(to);
            var smooth = new Toggle("Smooth") { name = "te-mask-mesh-axis-smooth", value = _maskMeshAxisSmooth };
            smooth.tooltip = "Off: straight fade. On: eased fade (flat at both ends).";
            smooth.RegisterValueChangedCallback(evt => { _maskMeshAxisSmooth = evt.newValue; ClearMaskMeshPreview(); });
            box.Add(smooth);
            box.Add(MaskToSelectionRow());
            return box;
        }

        // Curvature source: which kind of curve is white and how strongly.
        private VisualElement MakeMaskCurvaturePick()
        {
            var box = new VisualElement { name = "te-mask-mesh-curvature" };
            box.style.marginTop = 4;
            var mode = new DropdownField("Kind", new List<string> { "Convex", "Concave", "Both" }, (int)_maskMeshCurveMode) { name = "te-mask-mesh-curve-mode" };
            mode.tooltip = "Which curves turn white: edges that stick out, creases that go in, or both.";
            mode.RegisterValueChangedCallback(evt => { _maskMeshCurveMode = (MaskWeightSource.CurvatureMode)Mathf.Max(0, mode.index); ClearMaskMeshPreview(); });
            box.Add(mode);
            var strength = new Slider("Strength", 0.1f, 5f) { name = "te-mask-mesh-curve-strength", value = _maskMeshCurveStrength, showInputField = true };
            strength.tooltip = "Higher values turn gentler curves white too.";
            strength.RegisterValueChangedCallback(evt => { _maskMeshCurveStrength = Mathf.Max(0.01f, evt.newValue); ClearMaskMeshPreview(); });
            box.Add(strength);
            box.Add(MaskToSelectionRow());
            return box;
        }

        // Facing: the white of any source fades by how much the surface faces one side of the avatar.
        private void AddMaskFacing(VisualElement section)
        {
            if (_maskMeshMesh != null)
            {
                var facingField = new DropdownField("Facing", new List<string> { "Off", "Front", "Back", "Left", "Right", "Up", "Down" }, (int)_maskMeshFacing) { name = "te-mask-mesh-facing" };
                facingField.tooltip = "Fades the white by how much the surface faces this side of the avatar.";
                facingField.RegisterValueChangedCallback(evt => { _maskMeshFacing = (MaskFacing)Mathf.Max(0, facingField.index); ClearMaskMeshPreview(); BuildShell(); });
                section.Add(facingField);
                if (_maskMeshFacing != MaskFacing.Off)
                {
                    var whiteSlider = new SliderInt("White up to (°)", 0, 180) { name = "te-mask-mesh-facing-white", value = _maskMeshFacingWhite, showInputField = true };
                    whiteSlider.tooltip = "Surfaces turned less than this from that side stay fully white.";
                    whiteSlider.RegisterValueChangedCallback(evt => { _maskMeshFacingWhite = evt.newValue; ClearMaskMeshPreview(); });
                    section.Add(whiteSlider);
                    var blackSlider = new SliderInt("Black from (°)", 0, 180) { name = "te-mask-mesh-facing-black", value = _maskMeshFacingBlack, showInputField = true };
                    blackSlider.tooltip = "Surfaces turned more than this from that side are black.";
                    blackSlider.RegisterValueChangedCallback(evt => { _maskMeshFacingBlack = evt.newValue; ClearMaskMeshPreview(); });
                    section.Add(blackSlider);
                }
            }
        }
    }
}
#endif

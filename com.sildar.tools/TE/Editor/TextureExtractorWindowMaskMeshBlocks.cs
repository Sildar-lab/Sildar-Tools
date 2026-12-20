#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The Mask tab, Mesh part: the blocks of the From mesh card (Mesh, White where, Edges / Preview / Save), moved out of TextureExtractorWindowMaskMesh.cs unchanged.
    public partial class TextureExtractorWindow
    {
        // Block "Mesh": avatar, renderer, materials, UV channel and the problem line.
        private void AddMaskMeshBlock(VisualElement section)
        {
            section.Add(MakeMaskBlockTitle("Mesh", "te-mask-mesh-block-mesh", "The avatar, renderer, materials and UV set to use."));
            var rootField = new ObjectField("Avatar") { name = "te-mask-mesh-root", objectType = typeof(GameObject), allowSceneObjects = true, value = _maskMeshRoot };
            rootField.tooltip = "The avatar (or any object with meshes). Its mesh renderers are listed below.";
            rootField.RegisterValueChangedCallback(evt =>
            {
                _maskMeshRoot = evt.newValue as GameObject;
                _maskMeshOther = null;
                _maskMeshRendererIndex = 0;
                _maskMeshRendererRef = null; // a new avatar: start at its first renderer
                ClearMaskMeshPreview();
                MaskMeshChanged(true);
            });
            section.Add(rootField);

            if (_maskMeshRenderers.Count > 0)
            {
                var names = new List<string>();
                foreach (Renderer r in _maskMeshRenderers) names.Add(MaskRendererName(r));
                var rendererField = new DropdownField("Renderer", names, Mathf.Clamp(_maskMeshRendererIndex, 0, names.Count - 1)) { name = "te-mask-mesh-renderer" };
                rendererField.tooltip = "The mesh renderer whose UV layout is drawn.";
                rendererField.RegisterValueChangedCallback(evt =>
                {
                    _maskMeshRendererIndex = rendererField.index;
                    _maskMeshRendererRef = _maskMeshRenderers[_maskMeshRendererIndex];
                    ClearMaskMeshPreview();
                    MaskMeshChanged(true);
                });
                section.Add(rendererField);
            }

            if (_maskMeshMesh != null)
            {
                var subRow = new VisualElement { name = "te-mask-mesh-subs" };
                ToggleTweakUi.Row(subRow);
                subRow.style.flexWrap = Wrap.Wrap;
                subRow.Add(ToggleTweakUi.MakeLabel("Materials", null, null, false, 0f, MaskLabelWidth, null, 3f));
                Material[] mats = _maskMeshRenderers[_maskMeshRendererIndex].sharedMaterials;
                for (int s = 0; s < _maskMeshMesh.subMeshCount; s++)
                {
                    int k = s;
                    string matName = s < mats.Length && mats[s] != null ? mats[s].name : "(none)";
                    var toggle = new Toggle(s + ": " + matName) { name = "te-mask-mesh-sub-" + s, value = _maskMeshSubs.Contains(s) };
                    CompactMaskToggle(toggle);
                    toggle.tooltip = "Draw submesh " + s + "; where submeshes overlap, the larger weight wins. Materials often share one UV square: tick more only on purpose.";
                    toggle.style.marginRight = 8;
                    toggle.RegisterValueChangedCallback(evt =>
                    {
                        if (evt.newValue) _maskMeshSubs.Add(k); else _maskMeshSubs.Remove(k);
                        MaskMeshChanged();
                    });
                    subRow.Add(toggle);
                }
                var uvNames = new List<string>();
                foreach (int c in _maskMeshUvChannels) uvNames.Add(MaskUvNames[c]);
                var uvField = new DropdownField("UV", uvNames, Mathf.Max(0, _maskMeshUvChannels.IndexOf(_maskMeshUv))) { name = "te-mask-mesh-uv" };
                uvField.tooltip = "The UV set that is the layout of the mask; UV0 is the usual one.";
                uvField.RegisterValueChangedCallback(evt =>
                {
                    if (uvField.index < 0 || uvField.index >= _maskMeshUvChannels.Count) return;
                    _maskMeshUv = _maskMeshUvChannels[uvField.index];
                    MaskMeshChanged();
                });
                uvField.AddToClassList("te-short-label");
                uvField.labelElement.style.minWidth = 0;
                uvField.labelElement.style.width = 22;
                uvField.style.width = 120;
                uvField.style.flexShrink = 0;
                uvField.style.marginLeft = 4;
                subRow.Add(uvField);
                section.Add(subRow);
            }

            if (!string.IsNullOrEmpty(_maskMeshProblem))
            {
                Label problem = ToggleTweakUi.MakeLabel(_maskMeshProblem, ToggleTweakStyle.WarningText, null, true, null, null, null, null, null, 4f);
                problem.name = "te-mask-mesh-problem";
                section.Add(problem);
            }
        }

        // Block "White where": the source dropdown and the picker of the chosen source.
        private void AddMaskWhereBlock(VisualElement section)
        {
            if (_maskMeshMesh != null)
            {
                section.Add(MakeMaskBlockTitle("White where", "te-mask-mesh-block-white", "What makes the mask white, and the Facing fade."));
                var sourceField = new DropdownField("From", new List<string> { "Selection", "Bones", "Blend shape", "Distance", "Axis gradient", "Curvature" }, (int)_maskMeshSource) { name = "te-mask-mesh-source" };
                sourceField.tooltip = "Which source decides where the mask is white.";
                sourceField.RegisterValueChangedCallback(evt => { _maskMeshSource = (MaskSource)Mathf.Max(0, sourceField.index); ApplyMaskPaint(); ClearMaskMeshPreview(); BuildShell(); });
                section.Add(sourceField);
                if (_maskMeshSource == MaskSource.Bones) section.Add(MakeMaskBoneList());
                else if (_maskMeshSource == MaskSource.BlendShape) section.Add(MakeMaskShapePick());
                else if (_maskMeshSource == MaskSource.Distance) section.Add(MakeMaskDistancePick());
                else if (_maskMeshSource == MaskSource.AxisGradient) section.Add(MakeMaskAxisPick());
                else if (_maskMeshSource == MaskSource.Curvature) section.Add(MakeMaskCurvaturePick());
                else section.Add(MakeMaskSelectionPick());
            }
        }

        // Blocks "Edges", "Preview" and "Save": size, edge options, the picture box, Scene overlay and the file name.
        private void AddMaskOutputBlocks(VisualElement section)
        {
            AddMaskEdgeOptions(section);
            AddMaskPreview(section);
            AddMaskSaveBlock(section);
            // The picture follows the settings: draw it now when it is missing and can be made (Distance is measured on demand).
            if (_maskMeshPreviewTex == null && _maskMeshSource != MaskSource.Distance && MaskMeshReady()) ScheduleMaskPreview();
        }

        // Block "Edges": picture size and edge options.
        private void AddMaskEdgeOptions(VisualElement section)
        {
            section.Add(MakeMaskBlockTitle("Shape", "te-mask-mesh-block-edges", "How the edge of the white looks."));
            var edge = new DropdownField("Edge", new List<string> { "Soft", "Hard" }, _maskMeshHard ? 1 : 0) { name = "te-mask-mesh-edge" };
            edge.tooltip = "Soft: smooth gradients (blur below). Hard: only black and white, cut at 50%.";
            edge.RegisterValueChangedCallback(evt =>
            {
                _maskMeshHard = edge.index == 1;
                ClearMaskMeshPreview();
                if (_maskMeshBlurRow != null) _maskMeshBlurRow.SetEnabled(!_maskMeshHard);
                if (_maskMeshSoftenRow != null) _maskMeshSoftenRow.SetEnabled(!_maskMeshHard);
            });
            edge.style.flexGrow = 1; edge.style.flexShrink = 1; edge.style.flexBasis = 0; edge.style.minWidth = 0;
            var invert = new Toggle("Invert") { name = "te-mask-mesh-invert", value = _maskMeshInvert };
            CompactMaskToggle(invert);
            invert.tooltip = "Flips the finished picture: white becomes black and black white.";
            invert.RegisterValueChangedCallback(evt => { _maskMeshInvert = evt.newValue; ClearMaskMeshPreview(); });
            var edgeRow = new VisualElement();
            ToggleTweakUi.Row(edgeRow);
            invert.style.flexShrink = 0;
            edgeRow.Add(edge);
            edgeRow.Add(invert);
            section.Add(edgeRow);

            var blur = new SliderInt("UV blur (px)", 0, 32) { name = "te-mask-mesh-blur", value = _maskMeshBlur, showInputField = true };
            blur.tooltip = "Soft only: smooths the weights inside each island.";
            blur.RegisterValueChangedCallback(evt => { _maskMeshBlur = evt.newValue; ClearMaskMeshPreview(); });
            blur.SetEnabled(!_maskMeshHard);
            _maskMeshBlurRow = blur;
            section.Add(blur);

            var soften = new SliderInt("Soften on mesh", 0, 50) { name = "te-mask-mesh-soften", value = _maskMeshSoften, showInputField = true };
            soften.tooltip = "Soft only: smooths the weights over mesh neighbours, so the white edge fades.";
            soften.RegisterValueChangedCallback(evt => { _maskMeshSoften = evt.newValue; ClearMaskMeshPreview(); });
            soften.SetEnabled(!_maskMeshHard);
            _maskMeshSoftenRow = soften;
            section.Add(soften);

            AddMaskFacing(section);
        }

        // Block "Preview": the picture, its note and the UV lines toggle.
        private void AddMaskPreview(VisualElement section)
        {
            var wireToggle = new Toggle("UV lines") { name = "te-mask-mesh-wire-toggle", value = _maskMeshWire };
            CompactMaskToggle(wireToggle);
            wireToggle.tooltip = "Draw the UV layout of the checked materials over the mask.";
            wireToggle.style.marginRight = 8;
            var previewImage = new Image { name = "te-mask-mesh-preview", scaleMode = ScaleMode.ScaleToFit, tooltip = "Preview at 512 px. Nothing is saved." };
            ToggleTweakUi.Size(previewImage, MaskPreviewShown, MaskPreviewShown);
            previewImage.style.backgroundColor = ToggleTweakStyle.Shade;
            previewImage.style.marginTop = 4;
            previewImage.style.flexShrink = 0;
            previewImage.style.alignSelf = Align.Center;
            previewImage.image = _maskMeshPreviewTex;
            var wireImage = new Image { name = "te-mask-mesh-wire", scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore, image = _maskMeshWire ? _maskMeshWireTex : null };
            wireImage.style.position = Position.Absolute;
            wireImage.style.left = 0; wireImage.style.top = 0; wireImage.style.right = 0; wireImage.style.bottom = 0;
            previewImage.Add(wireImage);
            _maskMeshPlaceholder = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.LightGrey, null, true);
            _maskMeshPlaceholder.name = "te-mask-mesh-placeholder";
            _maskMeshPlaceholder.pickingMode = PickingMode.Ignore;
            _maskMeshPlaceholder.style.position = Position.Absolute;
            _maskMeshPlaceholder.style.left = 12; _maskMeshPlaceholder.style.right = 12; _maskMeshPlaceholder.style.top = 0; _maskMeshPlaceholder.style.bottom = 0;
            _maskMeshPlaceholder.style.unityTextAlign = TextAnchor.MiddleCenter;
            previewImage.Add(_maskMeshPlaceholder);
            UpdateMaskPreviewPlaceholder();
            wireToggle.RegisterValueChangedCallback(evt => { _maskMeshWire = evt.newValue; wireImage.image = _maskMeshWire ? _maskMeshWireTex : null; });
            _maskMeshPreviewImage = previewImage;
            section.Add(MakeMaskBlockTitle("Preview", "te-mask-mesh-block-preview", "A look at the mask before it is saved."));
            section.Add(previewImage);
            Label previewText = ToggleTweakUi.MakeLabel(_maskMeshPreviewText, ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 2f);
            previewText.name = "te-mask-mesh-note";
            previewText.style.alignSelf = Align.Center;
            _maskMeshPreviewNote = previewText;
            section.Add(previewText);
            section.Add(AddMaskSceneOverlay(wireToggle));
        }

        // Scene overlay: show the mask on the avatar and its opacity.
        private VisualElement AddMaskSceneOverlay(Toggle wireToggle)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.marginTop = 2;
            wireToggle.style.flexShrink = 0;
            row.Add(wireToggle);
            var sceneToggle = new Toggle("Show in Scene") { name = "te-mask-mesh-scene-toggle", value = _maskMeshScene };
            CompactMaskToggle(sceneToggle);
            sceneToggle.tooltip = "Shows the mask on the avatar in the Scene view.";
            sceneToggle.SetEnabled(_maskMeshMesh != null);
            sceneToggle.style.marginRight = 8;
            sceneToggle.style.flexShrink = 0;
            row.Add(sceneToggle);
            var sceneOpacity = new SliderInt("Opacity", 0, 100) { name = "te-mask-mesh-scene-opacity", value = _maskMeshSceneOpacity, showInputField = true };
            sceneOpacity.tooltip = "How strongly the mask covers the avatar.";
            sceneOpacity.SetEnabled(_maskMeshMesh != null);
            sceneOpacity.RegisterValueChangedCallback(evt =>
            {
                _maskMeshSceneOpacity = evt.newValue;
                if (_maskMeshScene && _maskScene != null) _maskScene.SetOpacity(_maskMeshSceneOpacity / 100f);
            });
            sceneOpacity.style.flexGrow = 1; sceneOpacity.style.flexShrink = 1; sceneOpacity.style.flexBasis = 0; sceneOpacity.style.minWidth = 0;
            row.Add(sceneOpacity);
            sceneToggle.RegisterValueChangedCallback(evt =>
            {
                _maskMeshScene = evt.newValue;
                ApplyMaskScene();
                sceneToggle.SetValueWithoutNotify(_maskMeshScene); // off again when the overlay could not start
            });
            return row;
        }

        // Block "Save": the file name and the save note.
        private void AddMaskSaveBlock(VisualElement section)
        {
            section.Add(MakeMaskBlockTitle("Save", "te-mask-mesh-block-save", "Size, padding and the name of the saved file."));
            var resField = new DropdownField("Resolution", new List<string> { "512", "1024", "2048", "4096", "8192" }, _maskMeshResolution) { name = "te-mask-mesh-res" };
            resField.tooltip = "Size of the saved picture in pixels (square).";
            resField.RegisterValueChangedCallback(evt => { _maskMeshResolution = resField.index; UpdateMaskMeshButtons(); });
            resField.style.width = 170;
            resField.style.flexShrink = 0;

            var padSlider = new SliderInt("Padding (px)", 0, 64) { name = "te-mask-mesh-padding", value = _maskMeshPadding, showInputField = true };
            padSlider.tooltip = "Spreads each island's edge pixels outward, so mip-maps show no seams.";
            padSlider.RegisterValueChangedCallback(evt => { _maskMeshPadding = evt.newValue; ClearMaskMeshPreview(); });
            padSlider.style.flexGrow = 1; padSlider.style.flexShrink = 1; padSlider.style.flexBasis = 0; padSlider.style.minWidth = 0;
            padSlider.style.marginLeft = 8;
            var sizeRow = new VisualElement();
            ToggleTweakUi.Row(sizeRow);
            sizeRow.style.marginTop = 4;
            sizeRow.Add(resField);
            sizeRow.Add(padSlider);
            section.Add(sizeRow);

            var fileNameField = new TextField("File name") { name = "te-mask-mesh-filename", value = _maskMeshFileName };
            fileNameField.tooltip = "The name of the saved mask (without .png).";
            fileNameField.RegisterValueChangedCallback(evt => { _maskMeshFileName = evt.newValue; UpdateMaskMeshButtons(); });
            section.Add(fileNameField);
            _maskMeshSaveLabel = ToggleTweakUi.MakeLabel(MaskSaveText(), ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 2f);
            _maskMeshSaveLabel.name = "te-mask-mesh-save";
            _maskMeshSaveLabel.style.alignSelf = Align.Center;
            section.Add(_maskMeshSaveLabel);
        }
    }
}
#endif

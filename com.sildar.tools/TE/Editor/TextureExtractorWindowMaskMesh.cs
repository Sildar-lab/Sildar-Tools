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
    // The Mask tab, Mesh part (UI Toolkit): make a grayscale mask from a renderer's UV layout. P3 / P3b: the weight source is "UV islands"
    // (pick islands from a list) or "Bones" (bone weights, a gradient), the Edge option is Soft (blur inside an island) or Hard (0 / 1), with padding and invert.
    // Preview (512 px, nothing saved) and Create mask sit at the bottom of the card. Logic: Mask/MaskRasterizer.cs, Mask/MaskWeightSource.cs.
    public partial class TextureExtractorWindow
    {
        private const int MaskPreviewSize = 512;
        private const int MaskPreviewShown = 256; // shown in the middle of the card
        private static readonly int[] MaskResolutions = { 512, 1024, 2048, 4096, 8192 };
        private static readonly string[] MaskUvNames = { "UV0", "UV1", "UV2", "UV3" };

        internal GameObject _maskMeshRoot;
        internal int _maskMeshRendererIndex;
        private bool _maskMeshFolded;                 // the From mesh card is folded to its title bar
        private readonly HashSet<int> _maskMeshSubs = new HashSet<int>();
        private int _maskMeshUv;
        private List<int> _maskMeshUvChannels = new List<int>(); // the UV channels the picked mesh has
        private Texture2D _maskMeshWireTex;           // the UV layout of the ticked materials, drawn over the preview box
        private bool _maskMeshWire;                   // the UV lines over the picture (off at first: the picture is the mask)
        private IVisualElementScheduledItem _maskPreviewJob; // the live preview waits a moment after the last change
        private Label _maskMeshPlaceholder;           // the text in the empty picture box
        private Label _maskMeshSaveLabel;             // "Will save: name.png (size) in folder"
        private int _maskMeshResolution = 2;          // index into MaskResolutions
        private int _maskMeshPadding = 8;
        private bool _maskMeshHard;
        private int _maskMeshBlur = 2;
        private bool _maskMeshInvert;
        // Facing: the white of any source fades by how much the surface faces one side of the avatar (Off = no fade).
        private enum MaskFacing { Off, Front, Back, Left, Right, Up, Down }
        private MaskFacing _maskMeshFacing = MaskFacing.Off;
        private int _maskMeshFacingWhite = 35;        // degrees: less turned than this stays white
        private int _maskMeshFacingBlack = 75;        // degrees: more turned than this is black
        private bool _maskMeshFacingMissing;          // Facing is on but the mesh has no normals (ignored)
        private int _maskMeshHardSeams;               // UV seam edges where the mask goes white to black (the edge is hard on the mesh)
        private string _maskMeshFileName = "";        // the saved file name without .png (blank = <renderer>_mask)
        // Where the white of the mask comes from. The order is the order of the "White where" dropdown.
        private enum MaskSource { Selection, Bones, BlendShape, Distance, AxisGradient, Curvature }
        private MaskSource _maskMeshSource = MaskSource.Selection;
        private MaskSelection _maskMeshSelection;     // Selection: the vertices picked in the UV select window (made when first needed)
        private Label _maskMeshSelectionLabel;
        private MaskVertexPaint _maskPaint;           // the Scene view brush (P5b)
        private MaskPaintLayer _maskPaintLayer;       // "Paint on texture": pixels painted in the UV select window (made when first needed)
        private MaskScenePreview _maskScene;          // the mask drawn on the avatar in the Scene view (off after a compile)
        private bool _maskMeshScene;                  // the "Show in Scene" toggle
        private int _maskMeshSceneOpacity = 60;       // percent
        private MaskPaintSettings _maskPaintCfg;        // the Scene brush settings, edited in the UV select window
        private int _maskMeshShape;                   // blendshape index of the mesh
        private int _maskMeshShapeThreshold = 10;     // percent of the biggest move; a vertex above it is white
        private int _maskMeshSoften;                  // Soften on mesh: smoothing passes over the neighbours (Soft edge only)
        private VisualElement _maskMeshSoftenRow;
        private bool _maskMeshEmpty;                  // the last raster had no white vertex: the mask is all black
        private readonly HashSet<int> _maskMeshBonePicked = new HashSet<int>();   // indexes into the renderer's bone list
        private bool _maskMeshChildren = true;
        private Transform[] _maskMeshBones;
        private BoneWeight[] _maskMeshBoneWeights;
        private List<int> _maskMeshBoneList = new List<int>();   // bones that move a vertex of the ticked submeshes
        private int[] _maskMeshBoneCounts = new int[0];
        private string _maskMeshBoneProblem = "";
        private Label _maskMeshPickHead;              // the "N of M white" title of the island / bone list

        internal List<Renderer> _maskMeshRenderers = new List<Renderer>();
        private Mesh _maskMeshMesh;
        private Vector2[] _maskMeshUvs;
        private int[] _maskMeshTris = new int[0];
        private MaskIslands _maskMeshIslands = new MaskIslands();
        private string _maskMeshProblem = "";
        internal bool _maskMeshDirty = true;          // the renderer / submeshes / UV channel changed: read the islands again
        internal Renderer _maskMeshRendererRef;       // the picked renderer itself (the index follows it when the list changes)
        private Mesh _maskMeshReadFrom;               // the mesh asset the read state above was made from
        private bool _maskMeshResetSubs = true;       // a new renderer: submesh 0 only when it has several, else all
        private Texture2D _maskMeshPreviewTex;
        private string _maskMeshPreviewText = "";
        private Button _maskMeshPreviewButton, _maskMeshCreateButton;
        private Image _maskMeshPreviewImage;
        private Label _maskMeshPreviewNote;
        private VisualElement _maskMeshBlurRow;

        // The selection of the Selection source, made on first use and tied to the current mesh.
        private MaskSelection MaskMeshSelection()
        {
            if (_maskMeshSelection == null)
            {
                _maskMeshSelection = MaskSelection.Create();
                _maskMeshSelection.Changed += OnMaskSelectionChanged;
            }
            return _maskMeshSelection;
        }

        // The pixel layer of the UV select window, made on first use; a change of it redraws the live preview and the buttons.
        private MaskPaintLayer MaskPixelLayer()
        {
            if (_maskPaintLayer == null)
            {
                _maskPaintLayer = MaskPaintLayer.Create();
                _maskPaintLayer.Changed += OnMaskPixelsChanged;
            }
            return _maskPaintLayer;
        }

        private void OnMaskPixelsChanged()
        {
            UpdateMaskMeshButtons();
            ScheduleMaskPreview();
        }

        private bool MaskHasPixels() { return _maskPaintLayer != null && _maskPaintLayer.Any; }

        private void OnMaskSelectionChanged()
        {
            if (_maskMeshSelectionLabel != null) _maskMeshSelectionLabel.text = MaskSelectionText();
            UpdateMaskMeshButtons();
            if (_maskMeshSource == MaskSource.Selection) ScheduleMaskPreview(); // the picture follows the selection (and never shows an old one)
        }

        private string MaskSelectionText()
        {
            int count = _maskMeshSelection != null ? _maskMeshSelection.Count : 0;
            return count == 0 ? "No vertex selected." : count + " vertices selected.";
        }

        private MaskPaintSettings MaskPaintCfg
        {
            get
            {
                if (_maskPaintCfg == null) _maskPaintCfg = new MaskPaintSettings { Changed = MaskPaintSettingsChanged };
                return _maskPaintCfg;
            }
        }

        // Closes the UV select window and drops the selection object (window closed or disabled; the kept list stays in SessionState).
        private void ClearMaskMeshSelection()
        {
            MaskUvSelectWindow.CloseIfOpen();
            DestroyMaskWire();
            if (_maskPaint != null) _maskPaint.Stop();
            StopMaskScene();
            if (_maskPaintLayer != null) { _maskPaintLayer.Release(); _maskPaintLayer = null; }
            if (_maskMeshSelection == null) return;
            _maskMeshSelection.Changed -= OnMaskSelectionChanged;
            UnityEngine.Object.DestroyImmediate(_maskMeshSelection);
            _maskMeshSelection = null;
        }

        // The ticked submesh numbers, for the UV select window.
        private void MaskTickedSubmeshes(out List<int> ticked)
        {
            ticked = new List<int>();
            if (_maskMeshMesh == null || _maskMeshRendererIndex >= _maskMeshRenderers.Count) return;
            for (int s = 0; s < _maskMeshMesh.subMeshCount; s++)
                if (_maskMeshSubs.Contains(s)) ticked.Add(s);
        }

        private string MaskRendererName(Renderer r)
        {
            string path = r.name;
            Transform t = r.transform.parent;
            while (t != null && _maskMeshRoot != null && t != _maskMeshRoot.transform.parent) { path = t.name + "/" + path; t = t.parent; }
            return path;
        }

        // The title of one block of the From mesh card (Mesh, White where, Edges, Preview, Save).
        private static Label MakeMaskBlockTitle(string text, string elementName, string tooltip)
        {
            Label title = TeUi.MakeSubTitle(text, tooltip);
            title.name = elementName;
            return title;
        }

        private VisualElement MakeMaskMeshSection()
        {
            if (_maskMeshRoot == null && _lastPickedAvatar != null && _lastPickedAvatar.scene.IsValid()) _maskMeshRoot = _lastPickedAvatar; // the Add section's avatar (this tab hides it)
            RefreshMaskMesh();
            VisualElement section = TeUi.MakeSection("Mask from Mesh", null);
            section.name = "te-mask-mesh";

            AddMaskMeshBlock(section);
            AddMaskWhereBlock(section);
            AddMaskOutputBlocks(section);
            AddCardFold(section, "te-mask-mesh-fold", _maskMeshFolded, () => { _maskMeshFolded = !_maskMeshFolded; if (_maskMeshFolded) StopMaskPaint(); BuildShell(); });
            return section;
        }

        private VisualElement MakeMaskBoneList()
        {
            var box = new VisualElement { name = "te-mask-mesh-bones" };
            box.style.marginTop = 4;
            if (_maskMeshBoneWeights == null || _maskMeshBoneList.Count == 0)
            {
                Label problem = ToggleTweakUi.MakeLabel(_maskMeshBoneProblem, ToggleTweakStyle.WarningText, null, true);
                problem.name = "te-mask-mesh-bone-problem";
                box.Add(problem);
                return box;
            }
            var head = new VisualElement();
            ToggleTweakUi.Row(head);
            _maskMeshPickHead = ToggleTweakUi.MakeLabel(MaskPickHeadText(), null, FontStyle.Bold, false, 1f);
            head.Add(_maskMeshPickHead);
            head.Add(ToggleTweakUi.MakeSmallButton("All", null, () => { foreach (int b in _maskMeshBoneList) _maskMeshBonePicked.Add(b); ClearMaskMeshPreview(); BuildShell(); }, 4f));
            head.Add(ToggleTweakUi.MakeSmallButton("None", null, () => { _maskMeshBonePicked.Clear(); ClearMaskMeshPreview(); BuildShell(); }, 4f));
            box.Add(head);
            var children = new Toggle("Include children") { name = "te-mask-mesh-bone-children", value = _maskMeshChildren };
            CompactMaskToggle(children);
            children.tooltip = "A picked bone also counts the bones below it.";
            children.RegisterValueChangedCallback(evt => { _maskMeshChildren = evt.newValue; ClearMaskMeshPreview(); UpdateMaskMeshButtons(); });
            List<int> bones = _maskMeshBoneList;
            Func<VisualElement> makeItem = () =>
            {
                // Pick list (STYLE.md): box, then the name as its own label (a click on the name ticks too).
                ToggleTweakUi.PickRow pick = ToggleTweakUi.MakePickRow(0, false);
                Toggle toggle = pick.Box;
                toggle.name = "te-mask-mesh-bone-box";
                toggle.RegisterValueChangedCallback(evt =>
                {
                    if (!(toggle.userData is int)) return;
                    int id = (int)toggle.userData;
                    if (evt.newValue) _maskMeshBonePicked.Add(id); else _maskMeshBonePicked.Remove(id);
                    ClearMaskMeshPreview();
                    UpdateMaskMeshButtons();
                });
                pick.Name.RegisterCallback<ClickEvent>(evt => { if (toggle.enabledSelf) toggle.value = !toggle.value; });
                pick.Root.userData = pick;
                return pick.Root;
            };
            Action<VisualElement, int> bindItem = (element, index) =>
            {
                var pick = (ToggleTweakUi.PickRow)element.userData;
                int b = bones[index];
                pick.Box.userData = b;
                pick.Box.SetValueWithoutNotify(_maskMeshBonePicked.Contains(b));
                bool gone = _maskMeshBones[b] == null; // deleted since the read: the next read drops it
                pick.Name.text = (gone ? "(deleted bone)" : _maskMeshBones[b].name) + " (" + _maskMeshBoneCounts[b] + " vertices)";
                element.tooltip = gone ? "" : MaskBonePath(_maskMeshBones[b]);
            };
            var list = new ListView(bones, 18, makeItem, bindItem) { name = "te-mask-mesh-bone-list", selectionType = SelectionType.None };
            list.fixedItemHeight = 18;
            list.style.height = 130;
            box.Add(list);
            box.Add(MakeMaskOptionsBar(children)); // settings under the pick list, never a pick row (D2)
            box.Add(MaskToSelectionRow());
            return box;
        }

        // The "Options" sub-bar under a pick list or a block of sliders: a grey "Options" label, then the settings (text before box).
        private static VisualElement MakeMaskOptionsBar(VisualElement first)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.marginTop = 2;
            row.Add(ToggleTweakUi.MakeLabel("Options", TeStyle.Grey, null, false, 0f, null, null, null, 8f));
            if (first != null) row.Add(first);
            return row;
        }

        private VisualElement MakeMaskShapePick()
        {
            var box = new VisualElement { name = "te-mask-mesh-shape" };
            box.style.marginTop = 4;
            int count = _maskMeshMesh.blendShapeCount;
            if (count == 0)
            {
                Label none = ToggleTweakUi.MakeLabel("This mesh has no blend shapes.", ToggleTweakStyle.WarningText, null, true);
                none.name = "te-mask-mesh-shape-problem";
                box.Add(none);
                return box;
            }
            var names = new List<string>();
            for (int i = 0; i < count; i++) names.Add(_maskMeshMesh.GetBlendShapeName(i));
            _maskMeshShape = Mathf.Clamp(_maskMeshShape, 0, count - 1);
            var shape = new DropdownField("Blend shape", names, _maskMeshShape) { name = "te-mask-mesh-shape-dropdown" };
            shape.RegisterValueChangedCallback(evt => { _maskMeshShape = shape.index; ClearMaskMeshPreview(); UpdateMaskMeshButtons(); });
            box.Add(shape);
            var threshold = new SliderInt("Threshold (%)", 0, 100) { name = "te-mask-mesh-shape-threshold", value = _maskMeshShapeThreshold, showInputField = true };
            threshold.tooltip = "A vertex is white when it moves more than this share of the biggest move.";
            threshold.RegisterValueChangedCallback(evt => { _maskMeshShapeThreshold = evt.newValue; ClearMaskMeshPreview(); });
            box.Add(threshold);
            box.Add(MaskToSelectionRow());
            return box;
        }

        // Selection source: the count and the button that opens the UV select window (it holds the tools, including the Scene brush).
        private VisualElement MakeMaskSelectionPick()
        {
            var box = new VisualElement { name = "te-mask-mesh-selection" };
            box.style.marginTop = 4;
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            _maskMeshSelectionLabel = ToggleTweakUi.MakeLabel(MaskSelectionText(), null, FontStyle.Bold, false, 1f);
            _maskMeshSelectionLabel.name = "te-mask-mesh-selection-count";
            _maskMeshSelectionLabel.style.flexGrow = 1;
            row.Add(_maskMeshSelectionLabel);
            Button open = TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Select vertices", null, MaskSelectVerticesClicked, 4f), "crosshair", "Select vertices...");
            open.name = "te-mask-mesh-select-button";
            row.Add(open);
            box.Add(row);
            return box;
        }

        private bool MaskMeshHasNormals() { return _maskMeshMesh != null && _maskMeshMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal); }

        // Why the Distance source can not run (null = it can): no other mesh, the same renderer, or an unreadable mesh.
        private string MaskDistanceProblem()
        {
            if (_maskMeshOther == null) return "Pick the other mesh.";
            if (_maskMeshRendererIndex < _maskMeshRenderers.Count && _maskMeshOther == _maskMeshRenderers[_maskMeshRendererIndex]) return "The other mesh must be a different renderer than the one the mask is made for.";
            var skinned = _maskMeshOther as SkinnedMeshRenderer;
            if (skinned != null) return skinned.sharedMesh != null ? null : "This renderer has no mesh.";
            if (!(_maskMeshOther is MeshRenderer)) return "The other mesh must be a mesh renderer.";
            string problem;
            return MaskWeightSource.MeshOf(_maskMeshOther, out problem) != null ? null : problem;
        }

        private string MaskBonePath(Transform bone)
        {
            string path = bone.name;
            for (Transform t = bone.parent; t != null && _maskMeshRoot != null && t != _maskMeshRoot.transform.parent; t = t.parent) path = t.name + "/" + path;
            return path;
        }

        private string MaskPickHeadText()
        {
            return "Bones (" + _maskMeshBonePicked.Count + " of " + _maskMeshBoneList.Count + " picked)";
        }

        private bool MaskMeshBonesUsable() { return _maskMeshBoneWeights != null && _maskMeshBoneList.Count > 0; }

        private bool MaskMeshShapeUsable() { return _maskMeshMesh != null && _maskMeshMesh.blendShapeCount > 0; }

        private bool MaskMeshDistanceUsable() { return MaskDistanceProblem() == null; }

        private bool MaskMeshReady()
        {
            if (_maskMeshMesh == null || _maskMeshTris.Length == 0) return false;
            if (_maskMeshSource == MaskSource.BlendShape) return MaskMeshShapeUsable();
            if (_maskMeshSource == MaskSource.Distance) return MaskMeshDistanceUsable();
            if (_maskMeshSource == MaskSource.AxisGradient) return true;
            if (_maskMeshSource == MaskSource.Curvature) return MaskMeshHasNormals();
            if (_maskMeshSource == MaskSource.Bones) return MaskMeshBonesUsable() && _maskMeshBonePicked.Count > 0;
            return (_maskMeshSelection != null && _maskMeshSelection.Count > 0) || MaskHasPixels();
        }

        // Why the mask can not be made yet (null = it can).
        private string MaskMeshTip()
        {
            return _maskMeshRoot == null ? "Pick an avatar first." : _maskMeshMesh == null ? "Fix the problem above first." : _maskMeshTris.Length == 0 ? "Check a material."
                : _maskMeshSource == MaskSource.BlendShape ? (!MaskMeshShapeUsable() ? "This mesh has no blend shapes." : null)
                : _maskMeshSource == MaskSource.Distance ? MaskDistanceProblem()
                : _maskMeshSource == MaskSource.AxisGradient ? null
                : _maskMeshSource == MaskSource.Curvature ? (MaskMeshHasNormals() ? null : "This mesh has no normals.")
                : _maskMeshSource == MaskSource.Bones ? (!MaskMeshBonesUsable() ? "Bones are not available for this renderer." : _maskMeshBonePicked.Count == 0 ? "Check at least one bone." : null)
                : (MaskMeshReady() ? null : "Pick vertices to see the mask.");
        }

        // Where Create mask writes: the Output folder, else the folder of the mesh; null with the reason when neither is inside Assets.
        private string MaskMeshSaveFolder(out string problem)
        {
            string folderChoice = _maskFolder;
            if (string.IsNullOrEmpty(folderChoice))
            {
                string meshPath = AssetDatabase.GetAssetPath(_maskMeshMesh);
                if (!string.IsNullOrEmpty(meshPath) && meshPath.StartsWith("Assets/")) folderChoice = System.IO.Path.GetDirectoryName(meshPath).Replace('\\', '/');
            }
            string folder = MaskChannels.ResolveFolder(folderChoice, null, out problem);
            if (folder == null && string.IsNullOrEmpty(_maskFolder)) problem = "The mesh is not inside Assets: pick an Output folder. " + problem;
            return folder;
        }

        // The line under the picture box: what Create mask will write.
        private string MaskSaveText()
        {
            if (_maskMeshMesh == null || _maskMeshRendererIndex >= _maskMeshRenderers.Count) return "";
            string problem;
            string folder = MaskMeshSaveFolder(out problem);
            if (folder == null) return "Will not save: " + problem;
            string unique = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + MaskMeshFileName() + ".png");
            string file = string.IsNullOrEmpty(unique) ? MaskMeshFileName() + ".png" : System.IO.Path.GetFileName(unique);
            return "Will save: " + file + " (" + MaskResolutions[_maskMeshResolution] + " px) in " + folder + ".";
        }

        private void UpdateMaskMeshButtons()
        {
            if (_maskMeshPickHead != null) _maskMeshPickHead.text = MaskPickHeadText();
            string tip = MaskMeshTip();
            UpdateMaskPreviewPlaceholder();
            if (_maskMeshSaveLabel != null) _maskMeshSaveLabel.text = MaskSaveText();
            if (_maskMeshPreviewButton != null)
            {
                _maskMeshPreviewButton.SetEnabled(MaskMeshReady());
                _maskMeshPreviewButton.tooltip = tip ?? "";
            }
            if (_maskMeshCreateButton != null)
            {
                _maskMeshCreateButton.SetEnabled(MaskMeshReady());
                _maskMeshCreateButton.tooltip = tip ?? "";
            }
            UpdateMaskReplaceButton(tip);
        }

        private void AddMaskMeshCardButtons(VisualElement into)
        {
            // The picture box is live now; the button stays only for Distance (measured on demand).
            _maskMeshPreviewButton = ToggleTweakUi.MakeSmallButton("Measure distance", null, MaskMeshPreviewClicked, 4f);
            _maskMeshPreviewButton.name = "te-mask-mesh-preview-button";
            _maskMeshPreviewButton.style.display = _maskMeshSource == MaskSource.Distance ? DisplayStyle.Flex : DisplayStyle.None;
            _maskMeshCreateButton = TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Create mask", null, MaskMeshCreateClicked, 4f), "save", "Create mask");
            _maskMeshCreateButton.name = "te-mask-mesh-create-button";
            ToggleTweakUi.StyleApplyButton(_maskMeshCreateButton);
            into.Add(_maskMeshPreviewButton);
            AddMaskReplaceButton(into);
            into.Add(_maskMeshCreateButton);
            UpdateMaskMeshButtons();
        }

        // "To selection" / "Add to selection" under Bones, Blend shape and Distance: the vertices that source makes white become the selection
        // (one Undo step), and the source switches to Selection so the UV view can fix it.
        private VisualElement MaskToSelectionRow()
        {
            var row = new VisualElement { name = "te-mask-mesh-toselection" };
            ToggleTweakUi.Row(row);
            row.style.marginTop = 4;
            row.Add(ToggleTweakUi.MakeLabel("Start a selection from this", ToggleTweakStyle.LightGrey, null, false, 1f));
            Button replace = ToggleTweakUi.MakeSmallButton("To selection", "Replace the selection with what this source makes white.", () => MaskToSelectionClicked(false), 4f);
            replace.name = "te-mask-mesh-to-selection";
            Button add = ToggleTweakUi.MakeSmallButton("Add to selection", "Add what this source makes white to the selection.", () => MaskToSelectionClicked(true), 4f);
            add.name = "te-mask-mesh-add-to-selection";
            row.Add(replace);
            row.Add(add);
            return row;
        }

        private void MaskToSelectionClicked(bool add)
        {
            if (MaskMeshRereadIfChanged() || !MaskMeshReady() || _maskMeshSource == MaskSource.Selection) return;
            float[] weights = MaskSourceWeights();
            if (weights == null) return;
            MaskSelection selection = MaskMeshSelection();
            Dictionary<int, float> next = MaskSelection.AmountsFromWeights(weights, MaskSelection.UsedVertices(_maskMeshTris), selection.ToAmounts(), add);
            selection.AssignAmounts(next, add ? "Add to selection" : "To selection");
            _maskMeshSource = MaskSource.Selection;
            ApplyMaskPaint();
            ClearMaskMeshPreview();
            BuildShell();
            SetMessage(next.Count + " vertices are in the selection. Fix them with Select vertices (Brush, Box, Border).", next.Count > 0 ? ToggleTweakStyle.OkText : ToggleTweakStyle.WarningText);
        }

        // What the facing and the seams add to the note under the picture.
        private string MaskFacingNote()
        {
            string note = "";
            if (_maskMeshFacingMissing) note += " This mesh has no normals: Facing is ignored.";
            else if (_maskMeshHardSeams > 0) note += " The white ends at a UV seam, so the edge is hard on the mesh (try Facing or Soften on mesh).";
            return note;
        }

        // The name Create mask will write (without .png): the typed one, else <renderer>_mask.
        private string MaskMeshFileName()
        {
            Renderer r = _maskMeshRendererIndex < _maskMeshRenderers.Count ? _maskMeshRenderers[_maskMeshRendererIndex] : null;
            return MaskChannels.CleanFileName(_maskMeshFileName, (r != null ? r.name : "mesh") + "_mask"); // a deleted renderer has no name
        }

        private string MaskEmptyWarning()
        {
            return _maskMeshEmpty ? " Nothing is white (no vertex has a weight above the threshold): the mask is all black." : "";
        }

        private static string MaskRasterWarning(MaskRaster r)
        {
            string warn = "";
            if (r.SkippedTriangles > 0) warn += " " + r.SkippedTriangles + " triangles have a UV outside 0..1 and were skipped.";
            if (r.Overlap) warn += " UV overlaps: the mask is shared where islands overlap.";
            return warn;
        }

        private void MaskMeshPreviewClicked()
        {
            if (MaskMeshRereadIfChanged() || !MaskMeshReady()) return;
            RenderMaskPreview(true);
        }

        private void MaskMeshCreateClicked()
        {
            if (MaskMeshRereadIfChanged() || !MaskMeshReady()) return;
            string problem;
            string folder = MaskMeshSaveFolder(out problem);
            if (folder == null)
            {
                SetMessage(problem, ToggleTweakStyle.WarningText);
                return;
            }
            string note;
            string path = DrawMaskFile((pixels, userData) => MaskChannels.Save(pixels, folder, MaskMeshFileName(), false, userData), out note);
            if (path == null) return;
            FinishMaskSave("Mask from mesh", new List<string> { path }, folder, note);
            RememberMaskMade(path);
        }

        // Draws the mask of the card at its Resolution and hands the picture and the recipe text to write, which saves it and returns the
        // path (Create mask and Replace this file). Null when nothing was drawn (cancelled). note = the warnings for the message.
        private string DrawMaskFile(Func<MaskPixels, string, string> write, out string note)
        {
            note = "";
            int size = MaskResolutions[_maskMeshResolution];
            // A large picture takes seconds: show a bar so the editor does not look frozen (Distance shows its own bar with Cancel).
            bool showBar = size >= 2048 && _maskMeshSource != MaskSource.Distance;
            if (showBar) EditorUtility.DisplayProgressBar("Mask from mesh", "Drawing and saving the mask at " + size + " px. This can take a while.", 0.5f);
            try
            {
                MaskRaster raster = BuildMaskRaster(size);
                if (raster == null) return null;
                MaskMeshRecipe recipe = BuildMaskRecipe();
                string handWork = AddMaskHandWork(recipe);
                string path = write(MaskRasterizer.ToPixels(raster), recipe.ToUserData());
                note = MaskRasterWarning(raster) + MaskEmptyWarning() + MaskFacingNote() + handWork;
                return path;
            }
            finally
            {
                if (showBar) EditorUtility.ClearProgressBar();
            }
        }
    }
}
#endif

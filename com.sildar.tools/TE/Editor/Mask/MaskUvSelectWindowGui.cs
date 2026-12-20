#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The UV select window, controls part: CreateGUI (row 1 tools / modes / Islands / Mirror / Scene, brush row, Scene row, view row, picture,
    // status bar), the small control helpers (Outline .. MakeSegments; rows and labeled blocks are TeUi.MakeWrapRow / MakeLabeledBlock), tool / mode
    // switching and the control sync. State and Open / Setup are in MaskUvSelectWindow.cs, the canvas drawing and picking in MaskUvSelectWindowCanvas.cs.
    internal sealed partial class MaskUvSelectWindow
    {
        // ---- the controls, top to bottom: row 1 (Brush / Box / Border, Replace / Add / Remove, Islands / Mirror / Scene), the Brush row (Brush tool only),
        // the Scene row (Scene on only), the view row (material, UV, texture, opacity, mask, Reset view), the picture, the status bar. Every row wraps ----

        // A 1 px outline for the buttons of the window (lighter while chosen).
        private static void Outline(VisualElement e, bool active)
        {
            Color c = active ? ToggleTweakStyle.LightGrey : TeStyle.Grey;
            e.style.borderTopWidth = 1; e.style.borderBottomWidth = 1; e.style.borderLeftWidth = 1; e.style.borderRightWidth = 1;
            e.style.borderTopColor = c; e.style.borderBottomColor = c; e.style.borderLeftColor = c; e.style.borderRightColor = c;
        }

        // A text with its check box on the right of it. The returned toggle is the check box.
        private static VisualElement MakeCheck(string text, string tooltip, bool value, Action<bool> onChange, out Toggle toggle)
        {
            var row = new VisualElement { tooltip = tooltip };
            ToggleTweakUi.Row(row);
            row.style.flexShrink = 0;
            row.style.marginRight = 8;
            row.Add(ToggleTweakUi.MakeLabel(text, null, null, false, 0f, null, null, null, 2f));
            var box = new Toggle { value = value };
            box.RegisterValueChangedCallback(evt => onChange(evt.newValue));
            row.Add(box);
            toggle = box;
            return row;
        }

        // An outlined button that stays pressed (highlighted) while it is on.
        private static Button MakeToggleButton(string text, string icon, string tooltip, bool value, Action<bool> onChange)
        {
            bool on = value;
            Button b = null;
            Action paint = () =>
            {
                b.style.backgroundColor = on ? ToggleTweakStyle.TabSelected : ToggleTweakStyle.Transparent;
                b.style.color = on ? ToggleTweakStyle.TabTextSelected : ToggleTweakStyle.TabText;
                b.style.unityFontStyleAndWeight = on ? FontStyle.Bold : FontStyle.Normal;
                Outline(b, on);
            };
            b = new Button(() => { on = !on; paint(); onChange(on); }) { text = text, tooltip = tooltip };
            b.style.marginLeft = 0; b.style.marginRight = 0; b.style.marginTop = 0; b.style.marginBottom = 0;
            ToggleTweakUi.Pad(b, 4, 10, 4, 10);
            ToggleTweakStyle.Round(b, 3);
            paint();
            return TeUi.WithLucide(b, icon, text);
        }

        // A Toggle that looks like a lit button (icon + word, filled while on). It stays a real Toggle: value, change events and
        // SetValueWithoutNotify work as for a check box; the look follows every value change.
        private sealed class LitToggle : Toggle
        {
            internal Action<bool> OnPaint;

            public override void SetValueWithoutNotify(bool newValue)
            {
                base.SetValueWithoutNotify(newValue);
                if (OnPaint != null) OnPaint(newValue);
            }
        }

        private static Toggle MakeLitToggle(string name, string icon, string word, string tooltip, bool value, Action<bool> onChange)
        {
            var t = new LitToggle { name = name, tooltip = tooltip };
            VisualElement input = t.Q(className: "unity-toggle__input");
            if (input != null) input.style.display = DisplayStyle.None; // the button look replaces the check mark
            ToggleTweakUi.Row(t);
            t.style.alignItems = Align.Center;
            t.style.flexShrink = 0;
            t.style.marginLeft = 0; t.style.marginRight = 0; t.style.marginTop = 0; t.style.marginBottom = 0;
            ToggleTweakUi.Pad(t, 4, 10, 4, 10);
            ToggleTweakStyle.Round(t, 3);
            VisualElement iconView = LucideIcons.Make(icon, 14f, () => t.value ? Color.white : LucideIcons.ThemeColor());
            iconView.pickingMode = PickingMode.Ignore;
            iconView.style.flexShrink = 0;
            t.Add(iconView);
            var label = new Label(word) { pickingMode = PickingMode.Ignore };
            label.style.marginLeft = 4; label.style.marginRight = 0; label.style.paddingLeft = 0; label.style.paddingRight = 0;
            t.Add(label);
            t.OnPaint = on =>
            {
                t.style.backgroundColor = on ? ToggleTweakStyle.TabSelected : ToggleTweakStyle.Transparent;
                label.style.color = on ? ToggleTweakStyle.TabTextSelected : ToggleTweakStyle.TabText;
                label.style.unityFontStyleAndWeight = on ? FontStyle.Bold : FontStyle.Normal;
                Outline(t, on);
                iconView.MarkDirtyRepaint();
            };
            t.SetValueWithoutNotify(value);
            // A click anywhere on the button flips it once: if Unity's own Toggle click already flipped it during this press, ours does not flip again.
            bool pressed = false, valueAtPress = value;
            t.RegisterValueChangedCallback(evt => { if (!pressed) valueAtPress = evt.newValue; onChange(evt.newValue); });
            t.RegisterCallback<PointerDownEvent>(evt => { pressed = true; valueAtPress = t.value; }, TrickleDown.TrickleDown);
            t.RegisterCallback<ClickEvent>(evt =>
            {
                if (t.enabledInHierarchy && !(pressed && t.value != valueAtPress)) t.value = !t.value;
                pressed = false;
                valueAtPress = t.value;
                evt.StopPropagation();
            });
            return t;
        }

        // One choice out of several as buttons side by side (the chosen one is highlighted). bar.userData holds the refresh action.
        private static VisualElement MakeSegments(string[] labels, string[] icons, string[] tooltips, Func<int> get, Action<int> set, bool small = false)
        {
            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            bar.style.flexShrink = 0;
            Action fill = null;
            fill = () =>
            {
                bar.Clear();
                for (int i = 0; i < labels.Length; i++)
                {
                    int k = i;
                    var b = new Button(() => { set(k); fill(); }) { text = labels[i], tooltip = tooltips[i] };
                    bool active = get() == i;
                    b.style.backgroundColor = active ? ToggleTweakStyle.TabSelected : ToggleTweakStyle.Transparent;
                    b.style.color = active ? ToggleTweakStyle.TabTextSelected : ToggleTweakStyle.TabText;
                    b.style.unityFontStyleAndWeight = active ? FontStyle.Bold : FontStyle.Normal;
                    Outline(b, active);
                    b.style.marginLeft = i == 0 ? 0 : 2; b.style.marginRight = 0; b.style.marginTop = 0; b.style.marginBottom = 0;
                    if (small) { ToggleTweakUi.Pad(b, 2, 7, 2, 7); b.style.fontSize = 11; } else ToggleTweakUi.Pad(b, 4, 10, 4, 10);
                    ToggleTweakStyle.Round(b, 3);
                    bar.Add(TeUi.WithLucide(b, icons[i], labels[i]));
                }
            };
            fill();
            bar.userData = fill;
            return bar;
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.style.backgroundColor = ToggleTweakStyle.TabSelected;
            ToggleTweakUi.Pad(root, 4, 4, 4, 4);
            BuildToolBlock(root);
            BuildBrushBlock(root);
            BuildSceneBrushBlock(root);
            BuildViewBlock(root);
            BuildPictureGroup(root);
            BuildCanvas(root);
            BuildSelectionBlock(root);
            BuildHint(root);

            BuildToolTabs(); // the brush row and the mode buttons exist now: set their state
            _built = true;
            RefreshControls();
            // After a compile the snapshot is gone: close instead of showing an empty window.
            EditorApplication.delayCall += () => { if (this != null && _selection == null) Close(); };
        }

        private void BuildViewBlock(VisualElement root)
        {
            // The view row (no block title): the material shown and the UV channel, then the picture group (texture, opacity, mask switch, Reset view).
            VisualElement header = TeUi.MakeWrapRow(root, 4f);
            header.style.flexWrap = Wrap.NoWrap; // the UV channel stays beside the material
            _submeshField = new DropdownField(new List<string> { "All checked" }, 0) { name = "te-uvsel-submesh" };
            _submeshField.tooltip = "The material shown; picking an unchecked one checks it.";
            _submeshField.style.flexGrow = 1;
            _submeshField.style.flexShrink = 1;
            _submeshField.style.flexBasis = 0; // shares the row with the UV channel dropdown
            _submeshField.style.minWidth = 100;
            _submeshField.RegisterValueChangedCallback(evt =>
            {
                int sel = _submeshField.index - 1; // 0 = All ticked
                if (_submeshField.index < 0 || sel == _submeshSel) return;
                _submeshSel = sel;
                if (sel >= 0 && !_ticked.Contains(sel))
                    rootVisualElement.schedule.Execute(() => { if (_info.OnSubmesh != null) _info.OnSubmesh(sel, true); });
                _texture = BackgroundOfChoice(); // the picture follows the material (its main texture)
                _textureField.SetValueWithoutNotify(_texture);
                RebuildGeometry();
                _fitPending = true;
                OnSelectionChanged();
            });
            header.Add(_submeshField);
            _matRow = new VisualElement { name = "te-uvsel-mats" }; // holds the UV channel dropdown
            ToggleTweakUi.Row(_matRow);
            _matRow.style.flexShrink = 0;
            _matRow.style.marginLeft = 6;
            header.Add(_matRow);
        }

        private void BuildPictureGroup(VisualElement root)
        {
            // Picture group: the texture under the wire, its opacity, the mask switch and Reset view on one line (wraps when narrow).
            VisualElement picture = TeUi.MakeWrapRow(root, 4f);
            _textureField = new ObjectField { name = "te-uvsel-texture", objectType = typeof(Texture2D), allowSceneObjects = false, value = _texture };
            _textureField.tooltip = "The picture under the UV wire.";
            _textureField.RegisterValueChangedCallback(evt => { _texture = evt.newValue as Texture2D; _canvas.MarkDirtyRepaint(); });
            VisualElement textureBlock = TeUi.MakeLabeledBlock("Texture", _textureField, 200, 46f);
            textureBlock.style.flexBasis = 0;
            textureBlock.style.flexGrow = 3; // the texture field gets the larger share
            picture.Add(textureBlock);
            var opacity = new Slider(0f, 1f) { name = "te-uvsel-opacity", value = _opacity };
            opacity.tooltip = "How strong the picture shows.";
            opacity.RegisterValueChangedCallback(evt => { _opacity = evt.newValue; _canvas.MarkDirtyRepaint(); });
            VisualElement opacityBlock = TeUi.MakeLabeledBlock("Opacity", opacity, 130, 46f);
            opacityBlock.style.flexBasis = 0; // shares the row with the texture and Show mask
            opacityBlock.style.flexGrow = 2;
            picture.Add(opacityBlock);
            Toggle showMaskBox;
            VisualElement showMask = MakeCheck("Show mask", "Draw the finished mask, not the raw selection (Selection source).", _showMask,
                on => { _showMask = on; _overlayDirty = true; _canvas.MarkDirtyRepaint(); }, out showMaskBox);
            showMaskBox.name = "te-uvsel-show-mask";
            showMask.style.marginRight = 0;
            picture.Add(showMask);
            Button reset = TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Reset view", "Show the whole UV square.", () => { _fitPending = true; _canvas.MarkDirtyRepaint(); }, 0f), "scan-search", "Reset view");
            reset.name = "te-uvsel-fit";
            reset.style.marginLeft = 6;
            reset.style.marginRight = 0;
            picture.Add(reset);
        }

        private void BuildToolBlock(VisualElement root)
        {
            // Row 1 (no block title): the tools, how a pick combines with the selection, then Islands, Mirror and Scene (lit while on).
            VisualElement tools = TeUi.MakeWrapRow(root, 0f);
            _toolHost = ToolWindowChrome.MakeTabBar();
            _toolHost.style.marginBottom = 0;
            _toolHost.style.marginRight = 8;
            tools.Add(_toolHost);
            BuildToolTabs();
            _modeHost = MakeSegments(new[] { "Replace", "Add", "Remove" }, new[] { "replace", "circle-plus", "circle-minus" },
                new[] { "A pick becomes the selection.", "A pick joins the selection.", "A pick leaves the selection." },
                () => (int)_mode, i => { _mode = (MaskSelectMode)i; SyncPaintMode(); }, true);
            _modeHost.name = "te-uvsel-mode";
            _modeHost.style.marginRight = 8;
            tools.Add(_modeHost);

            var options = new VisualElement();
            ToggleTweakUi.Row(options);
            options.style.flexShrink = 0;
            tools.Add(options);
            Button islands = MakeToggleButton("Islands", "layers", "A pick takes the islands it touches.", _wholeIslands, on => _wholeIslands = on);
            islands.name = "te-uvsel-islands";
            options.Add(islands);
            Button mirror = MakeToggleButton("Mirror", "mirror-round", "Repeat every change on the mirror partner across the X plane of the mesh.", _mirrorAxis >= 0, on => { _mirrorAxis = on ? 0 : -1; ApplyMirror(); });
            mirror.name = "te-uvsel-mirror";
            mirror.style.marginLeft = 4;
            options.Add(mirror);
            _paintToggle = MakeLitToggle("te-uvsel-paint-toggle", "eye", "Scene", "Paint vertices on the avatar in the Scene view with the Replace / Add / Remove buttons (Alt moves the camera).", _info.Paint != null && _info.Paint.On, on =>
            {
                if (_info.Paint == null) return;
                _info.Paint.On = on;
                if (_info.Paint.Changed != null) _info.Paint.Changed();
                _paintToggle.SetValueWithoutNotify(_info.Paint.On); // the tab turns it off when the renderer can not be painted
                ShowPaintSliders();
            });
            _paintToggle.style.marginLeft = 4;
            options.Add(_paintToggle);
            _projectedToggle = MakeLitToggle("te-uvsel-projected", "scan-eye", "Projected", "The Scene brush paints through the whole mesh, every surface along the view ray (like Blender X-ray), not only the nearest one.", _info.Paint != null && _info.Paint.Projected, on =>
            {
                if (_info.Paint != null) _info.Paint.Projected = on; // read at every dab: the brush needs no restart
            });
            _projectedToggle.style.marginLeft = 4;
            options.Add(_projectedToggle);
            _mirrorNote = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.LightGrey, null, false, 1f, null, null, 8f);
            _mirrorNote.name = "te-uvsel-mirror-note";
            options.Add(_mirrorNote);
        }

        private void BuildBrushBlock(VisualElement root)
        {
            // Row 2 (only while the Brush tool is chosen): size, falloff, and the texture paint (Paint pixels lit while on, Clear painted).
            _brushRow = TeUi.MakeWrapRow(root, 4f);
            var size = new SliderInt(5, 120) { name = "te-uvsel-size", value = _brushPx, showInputField = true };
            size.tooltip = "Brush size in pixels.";
            size.RegisterValueChangedCallback(evt => { _brushPx = evt.newValue; _canvas.MarkDirtyRepaint(); });
            VisualElement sizeBlock = TeUi.MakeLabeledBlock("Size", size, 170, 34f);
            sizeBlock.style.flexBasis = 0;
            _brushRow.Add(sizeBlock);
            var falloff = new SliderInt(0, 100) { name = "te-uvsel-falloff", value = _brushFalloff, showInputField = true };
            falloff.tooltip = "How much of the brush radius fades out (0 = hard edge).";
            falloff.RegisterValueChangedCallback(evt => { _brushFalloff = evt.newValue; _canvas.MarkDirtyRepaint(); });
            VisualElement falloffBlock = TeUi.MakeLabeledBlock("Falloff", falloff, 170, 44f);
            falloffBlock.style.flexBasis = 0;
            _brushRow.Add(falloffBlock);
            Toggle pixelToggle = MakeLitToggle("te-uvsel-pixel", "palette", "Paint pixels", "The Brush paints white pixels into the picture, also where the mesh has no vertex.", _pixelPaint, on => _pixelPaint = on);
            _brushRow.Add(pixelToggle);
            _clearPixelsButton = TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Clear painted", "Erase everything painted on the texture (the vertex selection stays).", () => { if (_info.Pixels != null) _info.Pixels.Clear("Clear painted pixels"); }, 0f), "eraser", "Clear painted");
            _clearPixelsButton.name = "te-uvsel-pixel-clear";
            TeUi.Margin(_clearPixelsButton, 0f, 0f, 0f, 4f);
            _clearPixelsButton.SetEnabled(_info.Pixels != null && _info.Pixels.Any);
            _brushRow.Add(_clearPixelsButton);
        }

        private void BuildSelectionBlock(VisualElement root)
        {
            // The status bar under the picture: the count on the left, what changes the whole set on the right (wraps as one block).
            VisualElement actions = TeUi.MakeWrapRow(root, 3f);
            _countLabel = ToggleTweakUi.MakeLabel(CountText(), ToggleTweakStyle.LightGrey, null, false, 1f);
            _countLabel.name = "te-uvsel-count";
            _countLabel.style.flexGrow = 1;
            _countLabel.style.marginRight = 6;
            actions.Add(_countLabel);
            actions.Add(MakeTilesBlock());
            var actionButtons = new VisualElement();
            ToggleTweakUi.Row(actionButtons);
            actionButtons.style.flexShrink = 0;
            actionButtons.style.marginLeft = StyleKeyword.Auto; // stays right-aligned when it wraps under the count
            actions.Add(actionButtons);
            Button grow = TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Grow", "Add the vertices next to the selection.", () => Change(MaskSelection.Grow(Graph(), _selection.ToSet()), "Grow selection"), 0f), "expand", "Grow");
            grow.name = "te-uvsel-grow";
            actionButtons.Add(grow);
            Button shrink = TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Shrink", "Remove the border vertices of the selection.", () => Change(MaskSelection.Shrink(Graph(), _selection.ToSet()), "Shrink selection"), 2f), "shrink", "Shrink");
            shrink.name = "te-uvsel-shrink";
            actionButtons.Add(shrink);
            Button invert = TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Invert", "Select what is not selected (among the vertices shown).", () => Change(MaskSelection.Invert(_selection.ToSet(), _used), "Invert selection"), 2f), "arrow-left-right", "Invert");
            invert.name = "te-uvsel-invert";
            actionButtons.Add(invert);
            Button clear = TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Clear", "Select nothing.", () => Change(new HashSet<int>(), "Clear selection"), 2f), "eraser", "Clear");
            clear.name = "te-uvsel-clear";
            actionButtons.Add(clear);
            foreach (VisualElement b in actionButtons.Children()) b.style.marginRight = 0; // the last one ends at the row's right edge
        }

        // Tiles X / Y (1..4): the tile grid drawn behind the wire; display only. It sits at the left of Grow.
        private VisualElement MakeTilesBlock()
        {
            var block = new VisualElement { name = "te-uvsel-tiles" };
            ToggleTweakUi.Row(block);
            block.style.flexShrink = 0;
            block.style.marginRight = 8;
            block.tooltip = "UV tiles drawn behind the wire (1 to 4 each way, like the shader tile grids). Display only.";
            block.Add(LucideIcons.Make("grid-3x3", 14f, () => LucideIcons.ThemeColor()));
            Label word = ToggleTweakUi.MakeLabel("Tiles X", ToggleTweakStyle.LightGrey, null, false, 1f);
            word.style.marginLeft = 4; word.style.marginRight = 4;
            block.Add(word);
            block.Add(MakeTilesField("te-uvsel-tiles-x", _tilesX, v => _tilesX = v));
            Label y = ToggleTweakUi.MakeLabel("Y", ToggleTweakStyle.LightGrey, null, false, 1f);
            y.style.marginLeft = 6; y.style.marginRight = 4;
            block.Add(y);
            block.Add(MakeTilesField("te-uvsel-tiles-y", _tilesY, v => _tilesY = v));
            return block;
        }

        private IntegerField MakeTilesField(string name, int value, Action<int> set)
        {
            var field = new IntegerField { name = name, value = value };
            field.style.width = 34;
            field.RegisterValueChangedCallback(evt =>
            {
                int v = Mathf.Clamp(evt.newValue, 1, 4);
                if (v != evt.newValue) field.SetValueWithoutNotify(v);
                set(v);
                _fitPending = true; // show the whole grid
                _canvas.MarkDirtyRepaint();
            });
            return field;
        }

        private void BuildSceneBrushBlock(VisualElement root)
        {
            // Row 3 (only while Scene is lit): the Scene brush size and falloff; the switch itself is the Scene button of row 1.
            _paintRow = TeUi.MakeWrapRow(root, 4f);
            _paintRow.name = "te-uvsel-paint";
            _paintSliders = _paintRow;
            _paintSize = new Slider(0.2f, 10f) { name = "te-uvsel-paint-size", showInputField = true };
            _paintSize.tooltip = "The radius of the Scene brush on the mesh, in centimetres.";
            _paintSize.RegisterValueChangedCallback(evt => { if (_info.Paint != null) _info.Paint.SizeCm = Mathf.Max(0.1f, evt.newValue); });
            VisualElement sizeBlock = TeUi.MakeLabeledBlock("Scene size", _paintSize, 170, 66f);
            sizeBlock.style.flexBasis = 0;
            _paintRow.Add(sizeBlock);
            _paintFalloff = new SliderInt(0, 100) { name = "te-uvsel-paint-falloff", showInputField = true };
            _paintFalloff.tooltip = "How much of the Scene brush radius fades out (0 = hard edge).";
            _paintFalloff.RegisterValueChangedCallback(evt => { if (_info.Paint != null) _info.Paint.Falloff = evt.newValue; });
            VisualElement falloffBlock = TeUi.MakeLabeledBlock("Scene falloff", _paintFalloff, 170, 74f);
            falloffBlock.style.flexBasis = 0;
            _paintRow.Add(falloffBlock);
            ShowPaintSliders();
        }

        // The Scene row shows only while Scene is on (the values stay in MaskPaintSettings); the Scene button shows only with paint settings.
        private void ShowPaintSliders()
        {
            if (_paintSliders == null) return;
            bool on = _info.Paint != null && _info.Paint.On;
            _paintSliders.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (_projectedToggle != null) _projectedToggle.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void BuildCanvas(VisualElement root)
        {
            _canvas = new IMGUIContainer(DrawCanvas) { name = "te-uvsel-canvas" };
            _canvas.style.flexGrow = 1;
            _canvas.style.marginTop = 3;
            _canvas.RegisterCallback<MouseMoveEvent>(evt => { _mouse = evt.localMousePosition; _mouseIn = true; _canvas.MarkDirtyRepaint(); });
            _canvas.RegisterCallback<MouseLeaveEvent>(evt => { _mouseIn = false; _canvas.MarkDirtyRepaint(); });
            root.Add(_canvas);
        }

        private void BuildHint(VisualElement root)
        {
            Label hint = ToggleTweakUi.MakeLabel("Left: select · Right: deselect · Wheel: zoom · Middle drag / Alt + drag: pan", ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 3f);
            root.Add(hint);
        }

        private void BuildToolTabs()
        {
            _toolHost.Clear();
            _toolHost.Add(TeUi.MakeTab("Brush", "d_Grid.PaintTool", _tool == Tool.Brush, "Drag over vertices to select them (size in pixels).", () => SetTool(Tool.Brush)));
            _toolHost.Add(TeUi.MakeTab("Box", "d_RectTool", _tool == Tool.Box, "Click a vertex or drag a box.", () => SetTool(Tool.Box)));
            _toolHost.Add(TeUi.MakeTab("Border", "d_Grid.BoxTool", _tool == Tool.Border, "Click an island (or drag a box over some) to select its outline.", () => SetTool(Tool.Border)));
            _toolHost.style.backgroundColor = ToggleTweakStyle.Transparent;
            int tabIndex = 0;
            foreach (VisualElement tab in _toolHost.Children())
            {
                Outline(tab, tabIndex++ == (int)_tool); // the chosen tab also has the lighter outline
                tab.style.marginRight = 2;
            }
            if (_brushRow != null) _brushRow.style.display = _tool == Tool.Brush ? DisplayStyle.Flex : DisplayStyle.None;
            if (_modeHost != null)
            {
                _modeHost.SetEnabled(true);
                _modeHost.style.opacity = 1f;
                _modeHost.tooltip = "How a pick or brush stroke combines with the selection.";
            }
        }

        private void SetTool(Tool tool)
        {
            if (_tool == tool) return;
            _tool = tool;
            BuildToolTabs();
            _canvas.MarkDirtyRepaint();
        }

        private void RefreshControls()
        {
            if (!_built) return;
            var choices = new List<string> { "All checked" };
            choices.AddRange(_info.AllSubmeshNames);
            _submeshField.choices = choices;
            _submeshField.SetValueWithoutNotify(choices[Mathf.Clamp(_submeshSel + 1, 0, choices.Count - 1)]);
            _textureField.SetValueWithoutNotify(_texture);
            RebuildUvRow();
            SyncPaintControls();
            _countLabel.text = CountText();
            _canvas.MarkDirtyRepaint();
        }

        // The Scene paint row shows the tab's settings (the tab owns them); hidden when there is no tab.
        private void SyncPaintControls()
        {
            if (!_built) return;
            MaskPaintSettings paint = _info.Paint;
            _paintToggle.style.display = paint != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (paint == null) { _projectedToggle.style.display = DisplayStyle.None; ShowPaintSliders(); return; }
            _paintToggle.SetValueWithoutNotify(paint.On);
            _projectedToggle.SetValueWithoutNotify(paint.Projected);
            _projectedToggle.style.display = paint.On ? DisplayStyle.Flex : DisplayStyle.None; // only while Scene is on
            _paintSize.SetValueWithoutNotify(paint.SizeCm);
            _paintFalloff.SetValueWithoutNotify(paint.Falloff);
            ShowPaintSliders();
            SyncPaintMode();
        }

        // The Scene brush follows the Replace / Add / Remove buttons (Remove takes away, Replace starts a new selection at each stroke).
        private void SyncPaintMode()
        {
            if (_info.Paint == null) return;
            _info.Paint.Remove = _mode == MaskSelectMode.Remove;
            _info.Paint.Replace = _mode == MaskSelectMode.Replace;
        }

        // The UV channel dropdown (hidden when the mesh has one channel). A change goes to the tab (which reads the mesh again and sends the
        // new data back through RefreshIfOpen); the call is deferred because that rebuilds this row.
        private void RebuildUvRow()
        {
            _matRow.Clear();
            _matRow.style.display = _info.UvChannels.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_info.UvChannels.Count > 1)
            {
                var names = new List<string>();
                foreach (int c in _info.UvChannels) names.Add("UV" + c);
                int index = Mathf.Max(0, _info.UvChannels.IndexOf(_info.UvChannel));
                var uvField = new DropdownField(names, index) { name = "te-uvsel-uv" };
                uvField.tooltip = "The UV channel shown (the tab uses the same one).";
                uvField.style.minWidth = 70;
                uvField.RegisterValueChangedCallback(evt =>
                {
                    int at = uvField.index;
                    if (at < 0 || at >= _info.UvChannels.Count || _info.UvChannels[at] == _info.UvChannel) return;
                    int channel = _info.UvChannels[at];
                    rootVisualElement.schedule.Execute(() => { if (_info.OnUv != null) _info.OnUv(channel); });
                });
                _matRow.Add(uvField);
            }
        }
    }
}
#endif

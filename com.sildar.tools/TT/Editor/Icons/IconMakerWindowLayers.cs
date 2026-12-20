using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker window, layer panel (tt-icon-maker P4b): the layer list (tick, select, up / down, remove, add), the settings
    // of the selected layer, drag / scale / turn of that layer in the preview, and the "Off copy" button. Picture math for
    // layers (hit test, move, scale, turn, the pixels of an Image layer) is IconLayerEdit, so tests reach it without a window.
    internal partial class IconMakerWindow
    {
        VisualElement layersFold;
        VisualElement layerList, layerSettings;
        Label layerSettingsTitle;
        // One refresher per reset button of the shown settings (grey while the value is the default); cleared with the rows.
        readonly List<Action> resetRefreshers = new List<Action>();
        ScrollView layerScroll;
        IconLayer selectedLayer;
        Slider scaleSlider, angleSlider;
        readonly Dictionary<IconLayer, Label> layerNames = new Dictionary<IconLayer, Label>();

        // The Photo rows greyed while their switch is off (GreyPhotoRows); null when another layer is selected.
        VisualElement tintRow, silhouetteColorRow, outlineColorRow, outlineSoftRow;

        public IconLayer SelectedLayer => selectedLayer;

        void BuildLayers(VisualElement root)
        {
            Button add = ToggleTweakUi.MakeSmallButton("Add layer", "Add a ring, disc, arrow, symbol, text or badge.", ShowAddMenu, 4f, 18f, 1f);
            add.name = "tt-iconmaker-add-layer";
            layersFold = MakeCard("tt-iconmaker-layers", "Layers", "The picture is the photo with these layers over it. The first in the list is the top.", true, add,
                out _, out VisualElement body);
            layersFold.style.flexGrow = 0;
            layersFold.style.flexShrink = 1;
            body.style.flexGrow = 1;
            body.style.flexShrink = 1;
            layerList = new VisualElement();
            layerList.style.marginTop = 2;
            body.Add(layerList);
            layerSettings = new VisualElement();
            layerSettings.name = "tt-iconmaker-layer-settings";
            layerSettings.style.marginTop = 4;
            ToggleTweakStyle.StyleBox(layerSettings);
            ToggleTweakUi.Pad(layerSettings, 3, 4, 3, 4);
            // Its 90 px minimum is set only while a layer's settings show (BuildLayerSettings): with just the hint
            // line the preview gets that height.
            layerScroll = new ScrollView { name = "tt-iconmaker-layer-scroll" };
            layerScroll.style.flexGrow = 1;
            layerScroll.contentContainer.style.paddingRight = 10; // the scroll bar stays clear of the number fields
            layerScroll.Add(layerSettings);
            body.Add(layerScroll);
            root.Add(layersFold);
            RebuildLayerList();
        }

        void ShowAddMenu()
        {
            var menu = new GenericMenu();
            AddItem(menu, "Ring", IconLayerKind.Ring, IconOverlayKind.Symbol);
            AddItem(menu, "Disc", IconLayerKind.Disc, IconOverlayKind.Symbol);
            AddItem(menu, "Arrow", IconLayerKind.Image, IconOverlayKind.ArrowPicture);
            AddItem(menu, "Movement lines", IconLayerKind.Image, IconOverlayKind.MovementLines);
            AddItem(menu, "Symbol", IconLayerKind.Image, IconOverlayKind.Symbol);
            AddItem(menu, "Text", IconLayerKind.Image, IconOverlayKind.Text);
            AddItem(menu, "Off slash", IconLayerKind.Image, IconOverlayKind.OffSlash);
            AddItem(menu, "Color wheel", IconLayerKind.Image, IconOverlayKind.ColorWheel);
            AddItem(menu, "Picture (corner)", IconLayerKind.Image, IconOverlayKind.CornerPicture);
            menu.ShowAsContext();
        }

        void AddItem(GenericMenu menu, string text, IconLayerKind kind, IconOverlayKind overlay)
        {
            menu.AddItem(new GUIContent(text), false, () => AddLayer(kind, overlay));
        }

        // A new layer on top (a Disc goes just under the photo, as a backdrop); it becomes the selected one.
        internal IconLayer AddLayer(IconLayerKind kind, IconOverlayKind overlay)
        {
            IconLayer l = IconLayerEdit.NewLayer(kind, overlay);
            int photoAt = recipe.layers.FindIndex(x => x.kind == IconLayerKind.Photo);
            if (kind == IconLayerKind.Disc && photoAt >= 0)
                recipe.layers.Insert(photoAt, l);
            else
                recipe.layers.Add(l);
            selectedLayer = l;
            RebuildLayerList();
            Recompose();
            return l;
        }

        void RebuildLayerList()
        {
            layerList.Clear();
            layerNames.Clear();
            for (int i = recipe.layers.Count - 1; i >= 0; i--)
                layerList.Add(MakeLayerRow(recipe.layers[i]));
            BuildLayerSettings();
        }

        VisualElement MakeLayerRow(IconLayer l)
        {
            var row = new VisualElement();
            row.name = "tt-iconmaker-layer";
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            if (l == selectedLayer)
                row.style.backgroundColor = ToggleTweakStyle.BoxTint;
            var tick = new Toggle { value = l.enabled };
            tick.tooltip = l.kind == IconLayerKind.Photo ? "Show the photo. Off: only the other layers are drawn." : "Show this layer.";
            tick.style.marginLeft = 0;
            tick.style.marginRight = 0;
            tick.RegisterValueChangedCallback(e => { l.enabled = e.newValue; Recompose(); });
            row.Add(tick);
            Label name = ToggleTweakUi.MakeLabel(IconLayerEdit.Name(l), null, null, false, 0f);
            layerNames[l] = name;
            name.style.flexGrow = 1;
            name.style.flexShrink = 1;
            name.tooltip = "Select this layer to change it.";
            name.RegisterCallback<ClickEvent>(e => { selectedLayer = l; RebuildLayerList(); });
            row.Add(name);
            int at = recipe.layers.IndexOf(l);
            Button up = ToggleTweakUi.MakeSmallButton("Up", "Move the layer one step towards the top.", () => MoveLayer(l, 1), 2f);
            up.name = "tt-iconmaker-layer-up";
            up.SetEnabled(at < recipe.layers.Count - 1);
            row.Add(up);
            Button down = ToggleTweakUi.MakeSmallButton("Down", "Move the layer one step towards the bottom.", () => MoveLayer(l, -1), 2f);
            down.name = "tt-iconmaker-layer-down";
            down.SetEnabled(at > 0);
            row.Add(down);
            if (l.kind != IconLayerKind.Photo)
                row.Add(ToggleTweakUi.MakeRedTrashButton("Remove layer", "Take this layer out of the picture.", () => RemoveLayer(l), 2f, "tt-iconmaker"));
            else
            {
                var slot = new VisualElement();
                ToggleTweakUi.SizeFixed(slot, ToggleTweakUi.DeleteWidth + 2f);
                row.Add(slot);
            }
            return row;
        }

        void MoveLayer(IconLayer l, int by)
        {
            int at = recipe.layers.IndexOf(l), to = at + by;
            if (at < 0 || to < 0 || to >= recipe.layers.Count) return;
            recipe.layers.RemoveAt(at);
            recipe.layers.Insert(to, l);
            RebuildLayerList();
            Recompose();
        }

        void RemoveLayer(IconLayer l)
        {
            if (l.kind == IconLayerKind.Photo) return;
            recipe.layers.Remove(l);
            if (selectedLayer == l) selectedLayer = null;
            RebuildLayerList();
            Recompose();
        }

        // ---- settings of the selected layer ----

        // The defaults of the shown layer (IconLayerEdit.Defaults): what each reset button goes back to.
        IconLayer d;

        void BuildLayerSettings()
        {
            layerSettings.Clear();
            scaleSlider = null;
            angleSlider = null;
            tintRow = silhouetteColorRow = outlineColorRow = outlineSoftRow = null;
            resetRefreshers.Clear();
            layerSettingsTitle = null;
            IconLayer l = selectedLayer;
            layerScroll.style.minHeight = l == null ? 0 : 90;
            if (l == null)
            {
                layerSettings.Add(ToggleTweakUi.MakeLabel("Select a layer to change it.", ToggleTweakStyle.Grey, null, true, 0f));
                return;
            }
            layerSettingsTitle = ToggleTweakUi.MakeLabel(IconLayerEdit.Name(l) + " settings", null, null, false, 0f);
            layerSettingsTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            layerSettingsTitle.style.marginBottom = 2;
            layerSettings.Add(layerSettingsTitle);
            d = IconLayerEdit.Defaults(l);
            switch (l.kind)
            {
                case IconLayerKind.Photo:
                    AddSlider("Brightness", "Lighter or darker.", -0.5f, 0.5f, l.brightness, d.brightness, v => l.brightness = v);
                    AddSlider("Contrast", "Flatter or harder.", 0.3f, 2f, l.contrast, d.contrast, v => l.contrast = v);
                    AddSlider("Hue", "Turn the colors around the color wheel, in degrees.", -180f, 180f, l.hue, d.hue, v => l.hue = v);
                    AddSlider("Saturation", "0 is grey, 1 is as shot.", 0f, 2f, l.saturation, d.saturation, v => l.saturation = v);
                    // Each switch comes before the rows it feeds; those rows are greyed while it is off (GreyPhotoRows).
                    AddSlider("Tint amount", "How much of the tint. 0 is none, so Tint is greyed.", 0f, 1f, l.tintAmount, d.tintAmount, v => { l.tintAmount = v; GreyPhotoRows(l); });
                    tintRow = AddColor("Tint", "The color the picture is tinted with. Greyed while Tint amount is 0.", l.tint, d.tint, true, c => l.tint = c);
                    AddCheck("Black and white", "Grey picture.", l.blackWhite, d.blackWhite, b => l.blackWhite = b);
                    AddCheck("Silhouette", "One flat color in the shape of the part.", l.silhouette, d.silhouette, b => { l.silhouette = b; GreyPhotoRows(l); });
                    silhouetteColorRow = AddColor("Silhouette color", "The color of the silhouette. Greyed while Silhouette is off.", l.color, d.color, true, c => l.color = c);
                    AddInt("Outline", "Width of the outline or glow around the part, in pixels. 0 is none, so its color and softness are greyed.", 0, 16, l.outlinePixels, d.outlinePixels, v => { l.outlinePixels = v; GreyPhotoRows(l); });
                    outlineColorRow = AddColor("Outline color", "The color of the outline or glow. Greyed while Outline is 0.", l.outlineColor, d.outlineColor, true, c => l.outlineColor = c);
                    outlineSoftRow = AddSlider("Outline soft", "0 is a hard edge, 1 fades out. Greyed while Outline is 0.", 0f, 1f, l.outlineSoftness, d.outlineSoftness, v => l.outlineSoftness = v).parent;
                    GreyPhotoRows(l);
                    AddShapePick(l);
                    AddCheck("Shadow under", "A soft dark shadow under the photo, down and to the right. Looks best with a Shape: without one the photo fills the square and the shadow is cut off at the edges.", l.shadowUnder, d.shadowUnder, b => l.shadowUnder = b);
                    break;
                case IconLayerKind.Ring:
                    AddColor("Color", "The color of the ring.", l.color, d.color, true, c => l.color = c);
                    scaleSlider = AddSlider("Radius", "Size of the ring. The wheel over the ring does the same.", 0.05f, 0.7f, l.radius, d.radius, v => l.radius = v);
                    AddSlider("Width", "Thickness of the ring.", 0.01f, 0.15f, l.width, d.width, v => l.width = v);
                    break;
                case IconLayerKind.Disc:
                    AddColor("Color", "The color of the disc.", l.color, d.color, true, c => l.color = c);
                    scaleSlider = AddSlider("Radius", "Size of the disc. The wheel over the disc does the same.", 0.05f, 0.7f, l.radius, d.radius, v => l.radius = v);
                    break;
                case IconLayerKind.Image:
                    BuildImageSettings(l);
                    break;
            }
        }

        void BuildImageSettings(IconLayer l)
        {
            if (l.overlay != IconOverlayKind.ColorWheel && l.overlay != IconOverlayKind.CornerPicture)
                AddColor("Color", "The color of the layer.", l.color, d.color, true, c => l.color = c);
            scaleSlider = AddSlider("Size", "How big the layer is. The wheel over the layer does the same.", 0.1f, 4f, l.scale, d.scale, v => IconLayerEdit.SetScale(l, v));
            if (IconLayerEdit.CanTurn(l))
                angleSlider = AddSlider("Angle", "Direction in degrees, 0 points right. Right-drag in the picture turns it.", 0f, 360f, l.angle, d.angle, v => l.angle = v);
            if (l.overlay == IconOverlayKind.ArrowPicture)
                AddCheck("Both ways", "A head at each end.", l.bothWays, d.bothWays, b => l.bothWays = b);
            if (l.overlay == IconOverlayKind.Symbol)
                AddSymbolPick(l);
            if (l.overlay == IconOverlayKind.CornerPicture)
                AddCornerPicture(l);
            if (l.overlay == IconOverlayKind.Text)
            {
                AddText("Text", "The words on the icon.", l.text, d.text, s => l.text = s);
                AddCheck("Bold", "Heavier letters.", l.bold, d.bold, b => l.bold = b);
            }
        }

        // A changed setting: an Image layer builds its pixels again, then the picture is put together again.
        void Touched(Action set)
        {
            set();
            if (selectedLayer != null && selectedLayer.kind == IconLayerKind.Image)
                selectedLayer.pixels = null;
            if (selectedLayer != null && layerNames.TryGetValue(selectedLayer, out Label row))
                row.text = IconLayerEdit.Name(selectedLayer);
            if (selectedLayer != null && layerSettingsTitle != null)
                layerSettingsTitle.text = IconLayerEdit.Name(selectedLayer) + " settings";
            RefreshResets();
            Recompose();
        }

        // A settings row: the label (LabelWidth), the control, then at the right edge the reset button (grey while the
        // value is the default; a click puts the default into the control, so it runs the same Touched path).
        VisualElement SettingRow<T>(string label, BaseField<T> field, T def)
        {
            VisualElement row = PlainRow(label, field);
            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            row.Add(spacer);
            var reset = new Button(() => field.value = def) { name = "tt-iconmaker-reset" };
            ToggleTweakUi.SizeFixed(reset, 18f);
            reset.style.height = 18;
            reset.style.marginLeft = 4;
            reset.style.marginRight = 0;
            reset.style.paddingLeft = 0;
            reset.style.paddingRight = 0;
            ToggleTweakUi.SetLucideButtonIcon(reset, "rotate-ccw", null, null, 12f, null, "tt-iconmaker");
            row.Add(reset);
            Action refresh = () =>
            {
                bool atDefault = IconLayerEdit.IsDefault(field.value, def);
                reset.SetEnabled(!atDefault);
                reset.tooltip = "Back to the default (" + IconLayerEdit.Describe(def) + ")";
            };
            refresh();
            resetRefreshers.Add(refresh);
            return row;
        }

        static VisualElement PlainRow(string label, VisualElement control)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 1;
            Label text = ToggleTweakUi.MakeSmallLabel(label, 0f);
            ToggleTweakUi.SizeFixed(text, LabelWidth);
            row.Add(text);
            row.Add(control);
            return row;
        }

        void RefreshResets()
        {
            foreach (Action refresh in resetRefreshers) refresh();
        }

        static void FixedField(VisualElement f, float width)
        {
            f.style.width = width;
            f.style.flexGrow = 0;
            f.style.flexShrink = 0;
            f.style.marginLeft = 0;
        }

        Slider AddSlider(string label, string tip, float min, float max, float value, float def, Action<float> set)
        {
            var s = new Slider(min, max) { value = value, showInputField = true };
            s.tooltip = tip;
            FixedField(s, 250);
            s.style.marginRight = 0;
            s.RegisterValueChangedCallback(e => Touched(() => set(e.newValue)));
            layerSettings.Add(SettingRow(label, s, def));
            return s;
        }

        void AddInt(string label, string tip, int min, int max, int value, int def, Action<int> set)
        {
            var s = new SliderInt(min, max) { value = value, showInputField = true };
            s.tooltip = tip;
            FixedField(s, 250);
            s.style.marginRight = 0;
            s.RegisterValueChangedCallback(e => Touched(() => set(e.newValue)));
            layerSettings.Add(SettingRow(label, s, def));
        }

        // Returns the row (label and field), so a caller can grey it.
        VisualElement AddColor(string label, string tip, Color value, Color def, bool alpha, Action<Color> set)
        {
            var f = new ColorField { value = value, showAlpha = alpha };
            f.tooltip = tip;
            FixedField(f, 110);
            f.RegisterValueChangedCallback(e => Touched(() => set(e.newValue)));
            VisualElement row = SettingRow(label, f, def);
            layerSettings.Add(row);
            return row;
        }

        // The Photo rows that do nothing now are greyed: Tint while Tint amount is 0, Silhouette color while Silhouette is
        // off, Outline color and Outline soft while Outline is 0 (IconLayerEdit.PhotoRowsInUse, the compositor's rules).
        void GreyPhotoRows(IconLayer l)
        {
            IconLayerEdit.PhotoRowsInUse(l, out bool tint, out bool silhouetteColor, out bool outlineLook);
            tintRow?.SetEnabled(tint);
            silhouetteColorRow?.SetEnabled(silhouetteColor);
            outlineColorRow?.SetEnabled(outlineLook);
            outlineSoftRow?.SetEnabled(outlineLook);
        }

        void AddText(string label, string tip, string value, string def, Action<string> set)
        {
            var f = new TextField { value = value };
            f.tooltip = tip;
            FixedField(f, 160);
            f.RegisterValueChangedCallback(e => Touched(() => set(e.newValue)));
            layerSettings.Add(SettingRow(label, f, def));
        }

        // The symbol list: every Lucide icon in the data (names have no "/", so no sub-menus).
        void AddSymbolPick(IconLayer l)
        {
            var names = new List<string>(LucideIcons.Names);
            names.Sort(StringComparer.Ordinal);
            if (!names.Contains(l.symbol)) names.Insert(0, l.symbol);
            if (!names.Contains(d.symbol)) names.Insert(0, d.symbol);
            var f = new PopupField<string>(names, l.symbol);
            f.name = "tt-iconmaker-symbol";
            f.tooltip = "Which symbol to draw.";
            FixedField(f, 160);
            f.RegisterValueChangedCallback(e => Touched(() => l.symbol = e.newValue));
            layerSettings.Add(SettingRow("Symbol", f, d.symbol));
        }

        // The corner names in IconCorner order.
        static readonly string[] CornerNames = { "Bottom right", "Bottom left", "Top right", "Top left" };

        // Corner picture: the texture (only read, never changed) and the corner it sits in. Picking a corner moves the
        // layer there at its size; it can still be dragged.
        void AddCornerPicture(IconLayer l)
        {
            var pick = new ObjectField { objectType = typeof(Texture2D), allowSceneObjects = false, value = l.picture };
            pick.name = "tt-iconmaker-cornerpicture";
            pick.tooltip = "Any picture, such as a logo or another icon. It is not changed.";
            FixedField(pick, 250);
            pick.RegisterValueChangedCallback(e => Touched(() => l.picture = e.newValue as Texture2D));
            layerSettings.Add(SettingRow<UnityEngine.Object>("Picture", pick, null));
            var corner = new PopupField<string>(new List<string>(CornerNames), (int)l.corner);
            corner.name = "tt-iconmaker-corner";
            corner.tooltip = "The corner the picture sits in.";
            FixedField(corner, 160);
            corner.RegisterValueChangedCallback(e => Touched(() =>
            {
                l.corner = (IconCorner)Mathf.Max(0, Array.IndexOf(CornerNames, e.newValue));
                l.center = IconLayerEdit.CornerCenter(l.corner, l.scale);
            }));
            layerSettings.Add(SettingRow("Corner", corner, CornerNames[(int)d.corner]));
        }

        // The Photo shape: None keeps the photo as shot; the others cut it to that shape.
        void AddShapePick(IconLayer l)
        {
            var f = new EnumField(l.shape);
            f.name = "tt-iconmaker-shape";
            f.tooltip = "Cut the photo to a shape: None (as shot), Circle, Rounded (square with round corners) or Square.";
            FixedField(f, 160);
            f.RegisterValueChangedCallback(e => Touched(() => l.shape = (IconPhotoShape)e.newValue));
            layerSettings.Add(SettingRow<Enum>("Shape", f, d.shape));
        }

        // Text first, then the box (STYLE.md "Text [x]"), the box in the same column as the sliders and color fields.
        // A click on the text flips the box too.
        void AddCheck(string label, string tip, bool value, bool def, Action<bool> set)
        {
            var t = new Toggle { value = value };
            t.name = "tt-iconmaker-check";
            t.tooltip = tip;
            t.style.marginLeft = 0;
            t.style.marginRight = 0;
            t.RegisterValueChangedCallback(e => Touched(() => set(e.newValue)));
            VisualElement row = SettingRow(label, t, def);
            Label text = row.Q<Label>();
            text.tooltip = tip;
            text.RegisterCallback<ClickEvent>(e => t.value = !t.value);
            layerSettings.Add(row);
        }

        // ---- drag / scale / turn in the preview ----

        // A point in the preview element (top left origin) as 0..1 of the picture (bottom left origin).
        Vector2 ToPicture(Vector2 local)
        {
            float side = ViewSize;
            Vector2 offset = new Vector2((big.layout.width - side) * 0.5f, (big.layout.height - side) * 0.5f);
            return new Vector2((local.x - offset.x) / side, 1f - (local.y - offset.y) / side);
        }

        // The side in pixels of the square picture as the window shows it now.
        float ViewSize
        {
            get
            {
                float side = Mathf.Min(big.layout.width, big.layout.height);
                return side > 32f ? side : PreviewSize;
            }
        }

        bool HitSelectedLayer(Vector2 local)
        {
            return selectedLayer != null && selectedLayer.enabled && IconLayerEdit.Hit(selectedLayer, ToPicture(local));
        }

        void DragSelectedLayer(Vector2 deltaPixels, bool turn)
        {
            IconLayer l = selectedLayer;
            if (l == null) return;
            if (turn)
            {
                if (!IconLayerEdit.Turn(l, deltaPixels.x * 0.7f)) return;
                if (angleSlider != null) angleSlider.SetValueWithoutNotify(l.angle);
                RefreshResets();
            }
            else
                IconLayerEdit.Move(l, new Vector2(deltaPixels.x / ViewSize, -deltaPixels.y / ViewSize));
            Recompose();
        }

        void ScaleSelectedLayer(float factor)
        {
            IconLayer l = selectedLayer;
            if (l == null) return;
            IconLayerEdit.Scale(l, factor);
            if (scaleSlider != null) scaleSlider.SetValueWithoutNotify(l.kind == IconLayerKind.Image ? l.scale : l.radius);
            RefreshResets();
            Recompose();
        }

        // ---- Off copy ----

        Button MakeOffCopyButton()
        {
            Button b = ToggleTweakUi.MakeSmallButton("Off copy", "Save the same picture with a red slash as \"" + target.Name + " Off\" next to the icon.", SaveOffCopy);
            b.name = "tt-iconmaker-offcopy";
            b.style.marginRight = 4;
            return b;
        }

        void SaveOffCopy()
        {
            try
            {
                string folder = IconRecipes.IconsFolder(projectFolder);
                IconRecipes recipes = IconRecipes.Load(projectFolder, true);
                if (folder == null || recipes == null)
                {
                    SetMessage("Make the Avatar Data first: there is no folder to save the icon in.");
                    return;
                }
                Texture2D saved = IconSaver.Save(folder, target.Name + " Off", FinalPixels(true), OutputSize, recipe.offOutput);
                if (saved == null)
                {
                    SetMessage("The off copy was not saved.");
                    return;
                }
                recipe.offOutput = saved;
                IconRecipe own = recipes.Find(target.Key);
                if (own != null)
                {
                    own.offOutput = saved;
                    EditorUtility.SetDirty(recipes);
                    AssetDatabase.SaveAssets();
                }
                SetMessage("Saved " + AssetDatabase.GetAssetPath(saved) + (own == null ? ". Save the icon to keep its recipe." : "."));
            }
            catch (Exception ex)
            {
                SetMessage("The off copy failed: " + ex.Message);
            }
        }
    }

    // Layer picture math, no window needed: names, new layers, the pixels of an Image layer, hit test, move, scale, turn.
    // Positions are 0..1 of the picture (bottom left origin), sizes are fractions of its width (see IconLayer).
    internal static class IconLayerEdit
    {
        const int OverlaySize = 256;
        static readonly Color OffRed = new Color(0.9f, 0.15f, 0.15f, 1f);

        public static string Name(IconLayer l)
        {
            switch (l.kind)
            {
                case IconLayerKind.Photo: return "Photo";
                case IconLayerKind.Ring: return "Ring";
                case IconLayerKind.Disc: return "Disc";
                case IconLayerKind.Arrow: return "Arrow line";
            }
            switch (l.overlay)
            {
                case IconOverlayKind.Symbol: return "Symbol: " + l.symbol;
                case IconOverlayKind.ArrowPicture: return "Arrow";
                case IconOverlayKind.MovementLines: return "Movement lines";
                case IconOverlayKind.Text: return "Text: " + (l.text != null && l.text.Length > 14 ? l.text.Substring(0, 14) + "..." : l.text);
                case IconOverlayKind.OffSlash: return "Off slash";
                case IconOverlayKind.CornerPicture: return "Picture: " + (l.picture != null ? l.picture.name : "none");
                default: return "Color wheel";
            }
        }

        // What a layer starts as: the settings a reset button goes back to.
        public static IconLayer Defaults(IconLayer l)
        {
            return NewLayer(l.kind, l.overlay);
        }

        // Is `value` the default? Floats and colors compare with a tolerance (a slider's value round-trips through its field);
        // pictures by identity; everything else by Equals.
        public static bool IsDefault<T>(T value, T def)
        {
            object a = value, b = def;
            if (a is float fa && b is float fb) return Mathf.Approximately(fa, fb);
            if (a is Color ca && b is Color cb)
                return Mathf.Approximately(ca.r, cb.r) && Mathf.Approximately(ca.g, cb.g) && Mathf.Approximately(ca.b, cb.b) && Mathf.Approximately(ca.a, cb.a);
            if (a is UnityEngine.Object || b is UnityEngine.Object || a == null || b == null)
                return (a as UnityEngine.Object) == (b as UnityEngine.Object) && (a == null) == (b == null);
            return a.Equals(b);
        }

        // The default as the reset button's tooltip says it.
        public static string Describe(object def)
        {
            if (def == null) return "empty";
            if (def is float f) return f.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            if (def is bool b) return b ? "on" : "off";
            if (def is Color c) return "#" + ColorUtility.ToHtmlStringRGBA(c);
            return def.ToString();
        }

        public static IconLayer NewLayer(IconLayerKind kind, IconOverlayKind overlay)
        {
            var l = new IconLayer { kind = kind, overlay = overlay, color = Color.white };
            if (kind == IconLayerKind.Disc)
            {
                l.color = new Color(0.16f, 0.17f, 0.22f, 1f);
                l.radius = 0.46f;
            }
            if (kind != IconLayerKind.Image)
                return l;
            l.center = new Vector2(0.5f, 0.5f);
            switch (overlay)
            {
                case IconOverlayKind.Symbol: l.scale = 0.45f; break;
                case IconOverlayKind.ArrowPicture: l.scale = 0.6f; l.angle = 90f; break;
                case IconOverlayKind.MovementLines: l.scale = 0.6f; l.angle = 0f; break;
                case IconOverlayKind.Text: l.scale = 0.8f; break;
                case IconOverlayKind.OffSlash: l.scale = 0.4f; l.color = OffRed; l.center = new Vector2(0.78f, 0.22f); break;
                case IconOverlayKind.ColorWheel: l.scale = 0.4f; l.center = new Vector2(0.78f, 0.22f); break;
                case IconOverlayKind.CornerPicture: l.scale = 0.4f; l.center = CornerCenter(l.corner, l.scale); break;
            }
            return l;
        }

        // The centre that puts a layer `scale` wide (a fraction of the picture) in `corner`, 2 % in from both edges.
        public static Vector2 CornerCenter(IconCorner corner, float scale)
        {
            float half = Mathf.Clamp(scale, 0.1f, 1f) * 0.5f, near = 0.02f + half, far = 1f - near;
            bool right = corner == IconCorner.BottomRight || corner == IconCorner.TopRight;
            bool top = corner == IconCorner.TopRight || corner == IconCorner.TopLeft;
            return new Vector2(right ? far : near, top ? far : near);
        }

        // A copy of the list with the big red "off" slash on top (the Off copy picture). The layers themselves are not touched.
        public static List<IconLayer> WithOffSlash(IList<IconLayer> layers)
        {
            var copy = new List<IconLayer>();
            if (layers != null)
                foreach (IconLayer l in layers)
                    if (l != null) copy.Add(l);
            IconLayer slash = NewLayer(IconLayerKind.Image, IconOverlayKind.OffSlash);
            slash.scale = 1f;
            slash.center = new Vector2(0.5f, 0.5f);
            copy.Add(slash);
            return copy;
        }

        // Builds the pixels of every Image layer that has none (they are not saved with the recipe).
        public static void Prepare(IList<IconLayer> layers)
        {
            if (layers == null) return;
            foreach (IconLayer l in layers)
                if (l != null && l.kind == IconLayerKind.Image && l.pixels == null)
                    Rasterize(l);
        }

        public static void Rasterize(IconLayer l)
        {
            Color32 c = l.color;
            l.pixelsWidth = OverlaySize;
            l.pixelsHeight = OverlaySize;
            switch (l.overlay)
            {
                case IconOverlayKind.Symbol: l.pixels = IconOverlays.Symbol(l.symbol, OverlaySize, c); break;
                case IconOverlayKind.ArrowPicture: l.pixels = IconOverlays.Arrow(OverlaySize, c, l.angle, l.bothWays); break;
                case IconOverlayKind.MovementLines: l.pixels = IconOverlays.MovementLines(OverlaySize, c, l.angle); break;
                case IconOverlayKind.OffSlash: l.pixels = IconOverlays.OffSlash(OverlaySize, c); break;
                case IconOverlayKind.ColorWheel: l.pixels = IconOverlays.ColorWheel(OverlaySize); break;
                case IconOverlayKind.CornerPicture: l.pixels = IconBatch.PicturePixels(l.picture, OverlaySize); break;
                default:
                    l.pixelsHeight = OverlaySize / 2;
                    l.pixels = IconOverlays.Text(l.text, OverlaySize, OverlaySize / 2, c, l.bold);
                    break;
            }
        }

        // Does a click at p (0..1 of the picture) grab this layer? A ring only by its band, so the inside still turns the camera.
        public static bool Hit(IconLayer l, Vector2 p)
        {
            switch (l.kind)
            {
                case IconLayerKind.Ring:
                    return Mathf.Abs(Vector2.Distance(p, l.center) - l.radius) <= l.width + 0.02f;
                case IconLayerKind.Disc:
                    return Vector2.Distance(p, l.center) <= l.radius;
                case IconLayerKind.Image:
                    float w = (l.pixelsWidth > 0 ? l.pixelsWidth : OverlaySize) * l.scale / OverlaySize * 0.5f;
                    float h = (l.pixelsHeight > 0 ? l.pixelsHeight : OverlaySize) * l.scale / OverlaySize * 0.5f;
                    return Mathf.Abs(p.x - l.center.x) <= w && Mathf.Abs(p.y - l.center.y) <= h;
                default:
                    return false;
            }
        }

        public static void Move(IconLayer l, Vector2 delta)
        {
            if (l.kind == IconLayerKind.Photo) return;
            l.center = new Vector2(Mathf.Clamp01(l.center.x + delta.x), Mathf.Clamp01(l.center.y + delta.y));
        }

        public static void Scale(IconLayer l, float factor)
        {
            if (l.kind == IconLayerKind.Image)
                SetScale(l, Mathf.Clamp(l.scale * factor, 0.1f, 4f));
            else if (l.kind == IconLayerKind.Ring || l.kind == IconLayerKind.Disc)
                l.radius = Mathf.Clamp(l.radius * factor, 0.05f, 0.7f);
        }

        // A new Size for an Image layer (the Size slider and the wheel). A corner picture keeps its outer corner where it
        // is, so it grows and shrinks into the picture and stays in its corner (also after a drag: it keeps the place the
        // user gave it). Same half size as CornerCenter, so a seated picture stays seated.
        public static void SetScale(IconLayer l, float scale)
        {
            if (l.overlay == IconOverlayKind.CornerPicture)
            {
                float oldHalf = Mathf.Clamp(l.scale, 0.1f, 1f) * 0.5f, newHalf = Mathf.Clamp(scale, 0.1f, 1f) * 0.5f;
                bool right = l.corner == IconCorner.BottomRight || l.corner == IconCorner.TopRight;
                bool top = l.corner == IconCorner.TopRight || l.corner == IconCorner.TopLeft;
                Vector2 toCorner = new Vector2(right ? 1f : -1f, top ? 1f : -1f);
                Vector2 c = l.center + toCorner * (oldHalf - newHalf);
                l.center = new Vector2(Mathf.Clamp01(c.x), Mathf.Clamp01(c.y));
            }
            l.scale = scale;
        }

        // Which Photo rows change the picture now (the rules IconCompositor uses): Tint only with a Tint amount above 0,
        // Silhouette color only with Silhouette on, Outline color and softness only with an Outline above 0.
        public static void PhotoRowsInUse(IconLayer l, out bool tint, out bool silhouetteColor, out bool outlineLook)
        {
            tint = l.tintAmount > 0f;
            silhouetteColor = l.silhouette;
            outlineLook = l.outlinePixels > 0;
        }

        public static bool CanTurn(IconLayer l)
        {
            return l.kind == IconLayerKind.Image && (l.overlay == IconOverlayKind.ArrowPicture || l.overlay == IconOverlayKind.MovementLines);
        }

        // Turns an arrow or movement lines by `degrees`; false for a layer that has no direction.
        public static bool Turn(IconLayer l, float degrees)
        {
            if (!CanTurn(l)) return false;
            l.angle = Mathf.Repeat(l.angle + degrees, 360f);
            l.pixels = null;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker window: photographs the toggle's parts on a copy of the avatar (IconStudio), with Focus / Angle / Light /
    // Isolate pickers, drag = orbit, wheel = zoom, a 64 px look of the result, and Save: the PNG goes into the avatar's
    // Icons folder, the recipe is kept, and the caller sets the icon field (one Undo step there). One window at a time.
    // The layer panel (list, settings of the selected layer, drag in the preview, Off copy) is in IconMakerWindowLayers.cs.
    internal partial class IconMakerWindow : EditorWindow
    {
        // The picture is rendered at the size the window shows it (ShownSize), between these two; PreviewSize before
        // the first layout.
        const int PreviewSize = 384;
        const int MinPreview = 256;
        const int MaxPreview = 640;
        // While a drag or the wheel is going the picture is shot at half the shown size (at least this); the full size
        // follows when it stops.
        const int FastSize = 192;
        // One label width for the top bar and the layer settings rows (the longest label is "Silhouette color").
        const int LabelWidth = 96;
        const int OutputSize = IconStudio.DefaultSize;

        static readonly IconKind[] Kinds = { IconKind.Part, IconKind.Setting, IconKind.Range };
        internal static readonly string[] KindNames = { "Part", "Setting", "Range" };
        static readonly IconFocusKind[] Focuses = { IconFocusKind.ToggleParts, IconFocusKind.FullBody, IconFocusKind.Head, IconFocusKind.Face, IconFocusKind.Eyes, IconFocusKind.Chest, IconFocusKind.Hips, IconFocusKind.Hands, IconFocusKind.Feet };
        internal static readonly string[] FocusNames = { "Toggle parts", "Full body", "Head", "Face", "Eyes", "Chest", "Hips", "Hands", "Feet", "Custom" };
        // "Custom" (the last name) is only shown while the camera is panned; picking any Focus clears the pan.
        const int CustomIndex = 9;
        static readonly IconAngle[] Angles = { IconAngle.Front, IconAngle.ThreeQuarter, IconAngle.Side, IconAngle.Back };
        // No "/" in any dropdown text: Unity reads it as a sub-menu ("3/4" showed as "3 > 4"). STYLE.md "Dropdown texts".
        internal static readonly string[] AngleNames = { "Front", "Three-quarter", "Side", "Back" };
        static readonly IconLight[] Lights = { IconLight.SoftFront, IconLight.Rim, IconLight.Top, IconLight.Flat };
        internal static readonly string[] LightNames = { "Soft", "Rim", "Top", "Flat" };
        static readonly IconIsolate[] Isolates = { IconIsolate.HideAll, IconIsolate.DimBody, IconIsolate.KeepAll };
        internal static readonly string[] IsolateNames = { "Hide all", "Keep body dimmed", "Keep everything" };

        static readonly IconPose[] Poses = { IconPose.AsIs, IconPose.TPose, IconPose.APose, IconPose.Idle };
        internal static readonly string[] PoseNames = { "As is", "T-pose", "A-pose", "Idle" };
        const float PanPerPixel = 0.0056f;

        static IconMakerWindow current;

        IconTarget target;
        GameObject avatar;
        string projectFolder;
        Action<Texture2D> onSaved;
        IconStudio studio;
        IconRecipe recipe;
        Image big, small;
        Texture2D bigTex, smallTex;
        Label message;
        bool dragging;
        bool layerDrag;
        int dragButton;
        Color32[] photoPx;
        PopupField<string> focusField;
        VisualElement partsFold;
        Label partsTitle;
        // The shot settings (Kind ... Isolate): greyed while Source is Picture.
        readonly List<VisualElement> shotControls = new List<VisualElement>();
        ObjectField pictureField;
        Texture2D currentIcon;
        static readonly IconSource[] Sources = { IconSource.Shot, IconSource.Picture };
        static readonly string[] SourceNames = { "Shot", "Picture" };
        VisualElement partsList;
        Button partsReset;
        int photoSize = PreviewSize;
        bool shotQueued;
        // When the last quick drag shot ran (EditorApplication.timeSinceStartup); see RenderSoon.
        double lastFastShot = double.MinValue;
        const double FastShotGap = 1.0 / 60.0;
        // The live view's target while the camera is dragged (ShowLive); released when the window closes.
        RenderTexture liveTex;
        IVisualElementScheduledItem settleShot;

        public static IconMakerWindow Current => current;
        public IconRecipe Recipe => recipe;

        // Opens the maker for one icon. onSaved gets the saved texture (the caller puts it in the icon field).
        // currentIcon: the picture in the icon field now; Source Picture starts from it unless the maker made it.
        public static IconMakerWindow Open(IconTarget target, GameObject avatar, string projectFolder, Action<Texture2D> onSaved,
            Texture2D currentIcon = null)
        {
            if (target == null || avatar == null)
                return null;
            if (current != null)
                current.Close();
            var window = CreateInstance<IconMakerWindow>();
            current = window;
            window.titleContent = new GUIContent("Icon Maker: " + target.Name);
            window.target = target;
            window.avatar = avatar;
            window.projectFolder = projectFolder;
            window.onSaved = onSaved;
            // Small minimum: the preview grows and shrinks with the window (min 160 px high), so it fits a short screen.
            window.minSize = new Vector2(420, 560);
            IconRecipes saved = IconRecipes.Load(projectFolder, false);
            IconRecipe old = saved != null ? saved.Find(target.Key) : null;
            window.recipe = old != null ? old.Clone() : new IconRecipe
            {
                targetId = target.Key,
                focus = target.Parts.Count > 0 ? IconFocusKind.ToggleParts : IconFocusKind.FullBody
            };
            window.recipe.EnsurePhoto();
            window.currentIcon = currentIcon;
            if (window.recipe.partsPicked)
                target.SetParts(window.recipe.parts);
            window.Build();
            window.Show();
            window.Render();
            return window;
        }

        // After a script reload Unity reopens the window without its target: close it.
        void OnEnable()
        {
            EditorApplication.delayCall += () =>
            {
                if (this != null && target == null)
                    Close();
            };
        }

        void OnDestroy()
        {
            if (current == this)
                current = null;
        }

        // OnDisable also runs before a script reload (OnDestroy does not): the studio scene must be cleaned up there.
        void OnDisable()
        {
            if (studio != null)
                studio.Dispose();
            studio = null;
            ReleaseLive();
            Release(ref bigTex);
            Release(ref smallTex);
        }

        static void Release(ref Texture2D tex)
        {
            if (tex != null)
                DestroyImmediate(tex);
            tex = null;
        }

        void Build()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.style.paddingLeft = 8;
            root.style.paddingRight = 8;
            root.style.paddingTop = 6;
            root.style.paddingBottom = 6;

            // Two columns, every label LabelWidth wide and every dropdown filling the rest of its column.
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.marginBottom = 4;
            var left = BarColumn(0f);
            var right = BarColumn(8f);
            bar.Add(left);
            bar.Add(right);
            IconKind[] kinds = KindsFor(target, out string[] kindNames);
            if (Array.IndexOf(kinds, recipe.kind) < 0) recipe.kind = IconKind.Part;
            left.Add(Pick("Kind", "Part: the parts as they are. Setting: the toggle switched on (a slider at a value). Range: two values in one picture.", kinds, kindNames, recipe.kind, v => { recipe.kind = v; ShowStateRow(); }));
            right.Add(Pick("Focus", "What the camera frames. Custom: you moved the camera.", Focuses, FocusNames, recipe.focus, v => { recipe.focus = v; recipe.panX = 0f; recipe.panY = 0f; }));
            focusField = bar.Q<PopupField<string>>("tt-iconmaker-focus");
            focusField.RegisterValueChangedCallback(evt =>
            {
                // "Custom" is a read-out of the pan, not a pick: put the real Focus back.
                if (focusField.index == CustomIndex)
                    ShowFocus();
            });
            ShowFocus();
            left.Add(Pick("Pose", "Arm pose of the copy. Idle uses the avatar's standing idle clip.", Poses, PoseNames, recipe.pose, v => recipe.pose = v));
            right.Add(Pick("Angle", "Where the camera stands. Drag the picture to turn it.", Angles, AngleNames, recipe.angle, v => { recipe.angle = v; recipe.orbitYaw = 0f; recipe.orbitPitch = 0f; }));
            left.Add(Pick("Light", "The studio light.", Lights, LightNames, recipe.light, v => recipe.light = v));
            right.Add(Pick("Isolate", "What stays visible next to the toggle's parts.", Isolates, IsolateNames, recipe.isolate, v => recipe.isolate = v));
            shotControls.Clear();
            shotControls.AddRange(left.Children());
            shotControls.AddRange(right.Children());
            left.Add(Pick("Source", "Shot: a photo of the avatar. Picture: the layers go over a picture, such as the icon the creator made (the first time, the icon in the field now; a picture you picked stays).", Sources, SourceNames, recipe.source, v =>
            {
                recipe.source = v;
                // A picture picked earlier stays (the user's choice); an empty field takes the icon there now.
                if (v == IconSource.Picture && recipe.sourcePicture == null && CanUseAsPicture(recipe, currentIcon))
                {
                    recipe.sourcePicture = currentIcon;
                    pictureField.SetValueWithoutNotify(currentIcon);
                }
                ShowSource();
            }));
            right.Add(PicturePick());
            root.Add(bar);
            stateRow = new VisualElement();
            stateRow.name = "tt-iconmaker-staterow";
            root.Add(stateRow);
            effectsHint = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.DimText, null, true, 0f);
            effectsHint.name = "tt-iconmaker-effectshint";
            effectsHint.style.marginLeft = 8;
            effectsHint.style.marginBottom = 2;
            root.Add(effectsHint);
            ShowStateRow();
            BuildPresetRow(root);

            big = new Image { scaleMode = ScaleMode.ScaleToFit };
            big.name = "tt-iconmaker-preview";
            big.tooltip = "Drag to turn the camera. Middle-drag to move it. Mouse wheel to zoom. On the selected layer: drag moves, right-drag turns, wheel scales.";
            // The square picture fills all the free height (ScaleToFit centres it), so a taller or shorter window grows
            // or shrinks it; the pointer maths use ViewSize. A new size renders the picture again at that size.
            // Only the picture grows: the Layers fold takes the height its rows need (no empty gap) and shrinks into
            // its scroll view when the window is short.
            big.style.flexGrow = 1;
            big.style.flexShrink = 1;
            // Basis 0: the texture's own size must not push the Save row out of the window (it did by ~15 px).
            big.style.flexBasis = 0;
            big.style.minHeight = 160;
            big.style.backgroundColor = ToggleTweakStyle.BoxTint;
            big.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (photoPx != null && !dragging && ShownSize() != photoSize)
                    RenderSettled();
            });
            big.RegisterCallback<PointerDownEvent>(e =>
            {
                dragging = true;
                dragButton = e.button;
                layerDrag = e.button != 2 && HitSelectedLayer(e.localPosition);
                big.CapturePointer(e.pointerId);
            });
            big.RegisterCallback<PointerUpEvent>(e => { dragging = false; layerDrag = false; if (big.HasPointerCapture(e.pointerId)) big.ReleasePointer(e.pointerId); });
            big.RegisterCallback<PointerCaptureOutEvent>(e => { dragging = false; layerDrag = false; });
            big.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!dragging) return;
                if (layerDrag)
                {
                    DragSelectedLayer(e.deltaPosition, dragButton == 1);
                    return;
                }
                if (dragButton == 2)
                {
                    // Like the Scene view's hand: the camera moves opposite to the mouse.
                    recipe.panX -= e.deltaPosition.x * PanPerPixel;
                    recipe.panY += e.deltaPosition.y * PanPerPixel;
                    ShowFocus();
                }
                else
                {
                    recipe.orbitYaw = DragYaw(recipe.orbitYaw, e.deltaPosition.x);
                    recipe.orbitPitch = Mathf.Clamp(recipe.orbitPitch + e.deltaPosition.y * 0.4f, -60f, 60f);
                }
                RenderSoon();
            });
            big.RegisterCallback<WheelEvent>(e =>
            {
                if (HitSelectedLayer(e.localMousePosition))
                {
                    ScaleSelectedLayer(1f - e.delta.y * 0.04f);
                    e.StopPropagation();
                    return;
                }
                recipe.zoom = Mathf.Clamp(recipe.zoom * (1f - e.delta.y * 0.04f), 0.3f, 4f);
                RenderSoon();
                e.StopPropagation();
            });
            BuildSquareOverlay();
            root.Add(big);

            BuildParts(root);
            BuildLayers(root);

            var low = new VisualElement();
            low.style.flexDirection = FlexDirection.Row;
            low.style.alignItems = Align.Center;
            low.style.marginTop = 6;
            small = new Image { scaleMode = ScaleMode.ScaleToFit };
            small.name = "tt-iconmaker-small";
            small.tooltip = "How the icon looks at 64 px in the VRChat menu.";
            small.style.width = 64;
            small.style.height = 64;
            small.style.flexShrink = 0;
            small.style.backgroundColor = ToggleTweakStyle.BoxTint;
            var smallColumn = new VisualElement();
            smallColumn.style.alignItems = Align.Center;
            smallColumn.style.flexShrink = 0;
            smallColumn.Add(small);
            Label smallLabel = ToggleTweakUi.MakeLabel("64 px", ToggleTweakStyle.DimText, null, false, 0f);
            smallLabel.style.fontSize = 10;
            smallLabel.pickingMode = PickingMode.Ignore;
            smallColumn.Add(smallLabel);
            low.Add(smallColumn);
            message = ToggleTweakUi.MakeLabel("", null, null, true, 0f);
            message.style.marginLeft = 8;
            message.style.flexGrow = 1;
            message.style.flexShrink = 1;
            low.Add(message);
            root.Add(low);

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.justifyContent = Justify.FlexEnd;
            buttons.style.marginTop = 8;
            Button save = ToggleTweakUi.MakeSmallButton("Save to " + target.Name,
                "Save the picture as a PNG in the avatar's Icons folder and set it as the icon.", Save);
            save.name = "tt-iconmaker-save";
            ToggleTweakUi.StyleApplyButton(save);
            buttons.Add(MakeOffCopyButton());
            buttons.Add(save);
            root.Add(buttons);
            ShowSource();
        }

        // The saved square on the big preview: a thin light frame round the picture area and a dark veil outside it, so the
        // window's free room does not look like part of the icon. Not pickable, so drag and wheel reach `big`.
        void BuildSquareOverlay()
        {
            var overlay = new VisualElement { name = "tt-iconmaker-squareframe", pickingMode = PickingMode.Ignore };
            overlay.style.position = Position.Absolute;
            overlay.style.left = 0;
            overlay.style.top = 0;
            overlay.style.right = 0;
            overlay.style.bottom = 0;
            var veil = new Color(0f, 0f, 0f, 0.45f);
            var bars = new VisualElement[4];
            for (int i = 0; i < 4; i++)
            {
                bars[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                bars[i].style.position = Position.Absolute;
                bars[i].style.backgroundColor = veil;
                overlay.Add(bars[i]);
            }
            var frame = new VisualElement { pickingMode = PickingMode.Ignore };
            frame.style.position = Position.Absolute;
            frame.style.borderLeftWidth = frame.style.borderRightWidth = frame.style.borderTopWidth = frame.style.borderBottomWidth = 1;
            Color line = new Color(1f, 1f, 1f, 0.55f);
            frame.style.borderLeftColor = frame.style.borderRightColor = frame.style.borderTopColor = frame.style.borderBottomColor = line;
            overlay.Add(frame);
            big.Add(overlay);
            big.RegisterCallback<GeometryChangedEvent>(e =>
            {
                float w = big.layout.width, h = big.layout.height;
                float side = Mathf.Min(w, h);
                if (float.IsNaN(side) || side < 1f) return;
                float x = (w - side) * 0.5f, y = (h - side) * 0.5f;
                Place(bars[0], 0, 0, x, h);                // left
                Place(bars[1], x + side, 0, x, h);         // right
                Place(bars[2], x, 0, side, y);             // top
                Place(bars[3], x, y + side, side, y);      // bottom
                Place(frame, x, y, side, side);
            });
        }

        static void Place(VisualElement e, float x, float y, float w, float h)
        {
            e.style.left = x;
            e.style.top = y;
            e.style.width = Mathf.Max(0f, w);
            e.style.height = Mathf.Max(0f, h);
        }

        // Source Picture: the shot settings, the toggle state row and the Parts do nothing, so they are greyed; the Picture
        // field only works then.
        void ShowSource()
        {
            bool shot = recipe.source == IconSource.Shot;
            foreach (VisualElement c in shotControls) c.SetEnabled(shot);
            if (stateRow != null) stateRow.SetEnabled(shot);
            ShowEffectsHint();
            if (partsFold != null) partsFold.SetEnabled(shot && target.Candidates.Count > 0);
            if (pictureField != null) pictureField.SetEnabled(!shot);
        }

        // A picture Source Picture may start from: any texture but the PNGs this recipe saved (restyling its own output
        // would stack the layers again on every Remake).
        internal static bool CanUseAsPicture(IconRecipe recipe, Texture2D tex)
        {
            return tex != null && tex != recipe.output && tex != recipe.offOutput;
        }

        // The Picture field (right of Source): any texture; a new one renders at once.
        VisualElement PicturePick()
        {
            pictureField = new ObjectField { objectType = typeof(Texture2D), allowSceneObjects = false, value = recipe.sourcePicture };
            pictureField.name = "tt-iconmaker-picture";
            pictureField.tooltip = "The picture the layers go over (Source Picture). It is not changed; the icon is saved as a new PNG.";
            pictureField.style.flexGrow = 1;
            pictureField.style.flexShrink = 1;
            pictureField.style.marginLeft = 0;
            pictureField.style.marginRight = 0;
            pictureField.RegisterValueChangedCallback(evt =>
            {
                var picked = evt.newValue as Texture2D;
                if (picked != null && !CanUseAsPicture(recipe, picked))
                {
                    pictureField.SetValueWithoutNotify(evt.previousValue);
                    SetMessage("That is the icon this maker saved: pick the original picture.");
                    return;
                }
                recipe.sourcePicture = picked;
                Render();
            });
            var pair = new VisualElement();
            pair.style.flexDirection = FlexDirection.Row;
            pair.style.alignItems = Align.Center;
            pair.style.marginBottom = 2;
            Label text = ToggleTweakUi.MakeSmallLabel("Picture", 0f);
            text.style.width = LabelWidth;
            text.style.flexShrink = 0;
            pair.Add(text);
            pair.Add(pictureField);
            return pair;
        }

        // The Focus dropdown reads "Custom" while the camera is panned, else the recipe's Focus.
        void ShowFocus()
        {
            if (focusField == null) return;
            bool panned = Mathf.Abs(recipe.panX) > 0.0001f || Mathf.Abs(recipe.panY) > 0.0001f;
            focusField.SetValueWithoutNotify(FocusNames[panned ? CustomIndex : Mathf.Max(0, Array.IndexOf(Focuses, recipe.focus))]);
        }

        // Card "Parts (n of m)" (ADR 2026-11-23: name at the left, controls at the right edge): a fold arrow and the title,
        // "Reset to option" / "Reset parts" at the right edge, the ticks in the body (box left of the name).
        void BuildParts(VisualElement root)
        {
            partsReset = ToggleTweakUi.MakeSmallButton(target.Kind == IconTargetKind.Option ? "Reset to option" : "Reset parts",
                "Go back to the parts this icon shows by itself.", () => { target.ResetParts(); KeepParts(); RebuildParts(); Render(); }, 4f, 18f, 1f);
            partsReset.name = "tt-iconmaker-parts-reset";
            partsFold = MakeCard("tt-iconmaker-parts", "Parts", "The objects the picture shows. Tick or untick to change them.", false, partsReset,
                out partsTitle, out VisualElement body);
            partsList = new VisualElement();
            body.Add(partsList);
            root.Add(partsFold);
            RebuildParts();
        }

        // A TT card: a header row (fold arrow and title at the left, `right` at the right edge) over a body. The card is
        // folded or open by `open`; a folded card gets the folded look. Only the arrow and the title fold it, so a click
        // on the control at the right never does.
        VisualElement MakeCard(string cardName, string title, string tip, bool open, VisualElement right, out Label titleLabel, out VisualElement body)
        {
            var box = new VisualElement { name = cardName };
            ToggleTweakStyle.StyleBox(box);
            ToggleTweakUi.StyleCardBoxSpacing(box);
            box.style.marginTop = 4;
            VisualElement header = ToggleTweakUi.MakeCardHeader(Color.clear);
            header.style.alignItems = Align.Center;
            var content = new VisualElement();
            Button arrow = null;
            bool isOpen = open;
            Action show = () =>
            {
                ToggleTweakStyle.StyleBox(box);
                if (!isOpen) ToggleTweakStyle.StyleFoldedBox(box);
                content.style.display = isOpen ? DisplayStyle.Flex : DisplayStyle.None;
                ToggleTweakUi.SetFoldState(arrow, !isOpen, "tt-iconmaker");
            };
            Action flip = () => { isOpen = !isOpen; show(); };
            arrow = ToggleTweakUi.MakeFoldButton(!open, flip, "tt-iconmaker");
            header.Add(arrow);
            Label name = ToggleTweakUi.MakeLabel(title, null, null, false, 0f);
            name.tooltip = tip;
            name.style.flexGrow = 1;
            name.style.flexShrink = 1;
            name.style.unityFontStyleAndWeight = FontStyle.Bold;
            name.RegisterCallback<ClickEvent>(e => flip());
            header.Add(name);
            if (right != null) header.Add(right);
            box.Add(header);
            box.Add(content);
            show();
            titleLabel = name;
            body = content;
            return box;
        }

        // The Parts pick goes into the recipe, so a save and "Remake all" use it.
        void KeepParts()
        {
            recipe.partsPicked = target.PartsChanged;
            recipe.parts = new List<string>(target.Parts);
        }

        void RebuildParts()
        {
            partsList.Clear();
            foreach (string path in target.Candidates)
            {
                string captured = path;
                // Box left of the name (STYLE.md pick list): a bare box, then the name as its own label.
                var tick = new Toggle { value = target.Parts.Contains(captured) };
                tick.tooltip = captured;
                tick.style.marginLeft = 0;
                tick.style.marginRight = 0;
                tick.RegisterValueChangedCallback(evt =>
                {
                    var now = new List<string>();
                    foreach (string c in target.Candidates)
                        if (c == captured ? evt.newValue : target.Parts.Contains(c))
                            now.Add(c);
                    target.SetParts(now);
                    KeepParts();
                    UpdatePartsHeader();
                    Render();
                });
                Label name = ToggleTweakUi.MakeLabel(captured.Substring(captured.LastIndexOf('/') + 1), null, null, false, 0f);
                name.tooltip = captured;
                name.RegisterCallback<ClickEvent>(e => tick.value = !tick.value);
                var line = new VisualElement();
                line.style.flexDirection = FlexDirection.Row;
                line.style.alignItems = Align.Center;
                line.Add(tick);
                line.Add(name);
                partsList.Add(line);
            }
            UpdatePartsHeader();
        }

        void UpdatePartsHeader()
        {
            partsTitle.text = "Parts (" + target.Parts.Count + " of " + target.Candidates.Count + ")";
            partsReset.SetEnabled(target.PartsChanged);
            partsFold.SetEnabled(target.Candidates.Count > 0 && recipe.source == IconSource.Shot);
        }

        static VisualElement BarColumn(float marginLeft)
        {
            var col = new VisualElement();
            col.style.flexGrow = 1;
            col.style.flexShrink = 1;
            col.style.flexBasis = 0;
            col.style.marginLeft = marginLeft;
            return col;
        }

        // Dragging the picture to the right turns the front of the avatar to the right (Sildar, 2026-12-17).
        internal static float DragYaw(float yaw, float deltaX)
        {
            return yaw + deltaX * 0.5f;
        }

        VisualElement Pick<T>(string label, string tooltip, T[] values, string[] names, T current, Action<T> set)
        {
            var field = new PopupField<string>(new List<string>(names), Mathf.Max(0, Array.IndexOf(values, current)));
            field.tooltip = tooltip;
            field.name = "tt-iconmaker-" + label.ToLowerInvariant();
            field.style.flexGrow = 1;
            field.style.flexShrink = 1;
            field.style.marginLeft = 0;
            field.style.marginRight = 0;
            field.RegisterValueChangedCallback(evt =>
            {
                if (field.index >= values.Length) return; // a read-out entry such as Focus "Custom"
                set(values[Mathf.Clamp(field.index, 0, values.Length - 1)]);
                Render();
            });
            var pair = new VisualElement();
            pair.style.flexDirection = FlexDirection.Row;
            pair.style.alignItems = Align.Center;
            pair.style.marginBottom = 2;
            Label text = ToggleTweakUi.MakeSmallLabel(label, 0f);
            text.style.width = LabelWidth;
            text.style.flexShrink = 0;
            pair.Add(text);
            pair.Add(field);
            return pair;
        }

        // The big picture and the 64 px look, from the current recipe.
        // While the pointer is moving: the live view right away, in the pointer event itself, at most one per
        // FastShotGap; then the full picture with its layers when it rests. The window's scheduler only ticks about every
        // 100 ms while nothing repaints, so a shot that waited for it ran at ~10 a second and trailed the mouse.
        // A move inside the gap queues one trailing shot, so the last position is always drawn.
        void RenderSoon()
        {
            double now = EditorApplication.timeSinceStartup;
            if (FastShotDue(now, lastFastShot))
            {
                lastFastShot = now;
                QuickShot();
            }
            else if (!shotQueued)
            {
                shotQueued = true;
                big.schedule.Execute(() =>
                {
                    shotQueued = false;
                    lastFastShot = EditorApplication.timeSinceStartup;
                    QuickShot();
                });
            }
            RenderSettled();
        }

        // The drag picture: the live view when there is one, else (Source Picture) a half-size picture.
        void QuickShot()
        {
            if (!ShowLive())
                Render(Mathf.Max(FastSize, ShownSize() / 2));
        }

        // The live view (IconBatch.Live): the studio camera drawn into liveTex on the graphics card and shown as it is,
        // with no read back and no layers, so a drag keeps up with the mouse (the full shot comes back 300 ms after the
        // last move). False when there is none (Source Picture) or it failed.
        bool ShowLive()
        {
            try
            {
                if (studio == null)
                    studio = new IconStudio(avatar);
                int size = ShownSize();
                if (liveTex != null && liveTex.width != size)
                    ReleaseLive();
                if (liveTex == null)
                {
                    liveTex = new RenderTexture(new RenderTextureDescriptor(size, size, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
                    liveTex.Create();
                }
                if (!IconBatch.Live(studio, recipe, target, liveTex))
                    return false;
                big.image = liveTex;
                big.MarkDirtyRepaint();
                return true;
            }
            catch (Exception ex)
            {
                SetMessage("The shot failed: " + ex.Message);
                return false;
            }
        }

        void ReleaseLive()
        {
            if (liveTex == null) return;
            if (big != null && big.image == liveTex)
                big.image = bigTex;
            liveTex.Release();
            DestroyImmediate(liveTex);
            liveTex = null;
        }

        // A quick shot is due when FastShotGap seconds passed since the last one (about 60 a second).
        internal static bool FastShotDue(double now, double lastShot)
        {
            return now - lastShot >= FastShotGap;
        }

        // The full-size shot 300 ms from now (a later call moves it on).
        void RenderSettled()
        {
            if (settleShot == null)
                // The finished picture is back, so the live view's GPU buffer is freed (a new drag makes a new one).
                settleShot = big.schedule.Execute(() => { Render(); ReleaseLive(); }).StartingIn(300);
            else
                settleShot.ExecuteLater(300);
        }

        // The pixel size of the square picture as the window shows it, rounded up to 64, MinPreview..MaxPreview.
        int ShownSize()
        {
            float side = big != null ? Mathf.Min(big.layout.width, big.layout.height) : float.NaN;
            if (float.IsNaN(side) || side < 32f)
                return PreviewSize;
            int px = Mathf.CeilToInt(side * EditorGUIUtility.pixelsPerPoint / 64f) * 64;
            return Mathf.Clamp(px, MinPreview, MaxPreview);
        }

        void Render(int size = 0)
        {
            if (size <= 0)
                size = ShownSize();
            try
            {
                if (studio == null)
                    studio = new IconStudio(avatar);
                photoPx = ShootPixels(size, out List<string> notes);
                photoSize = size;
                Recompose();
                SetMessage(string.Join("\n", notes));
            }
            catch (Exception ex)
            {
                SetMessage("The shot failed: " + ex.Message);
            }
        }

        void SetMessage(string text)
        {
            if (message != null)
                message.text = text;
        }

        // The photo (from the last shot) with the layers over it: the big picture and the 64 px look. A layer change
        // only does this, it does not shoot again. It composes at the photo's own size: a quick drag shot is not scaled
        // up first (that cost ~29 ms a frame on a test avatar, 2026-12-17); the Image scales the texture on the GPU.
        void Recompose()
        {
            if (photoPx == null || big == null) return;
            IconLayerEdit.Prepare(recipe.layers);
            int size = photoSize;
            Color32[] result = IconCompositor.Compose(photoPx, photoSize, recipe.layers, size);
            if (bigTex != null && bigTex.width != size)
                Release(ref bigTex);
            if (bigTex == null)
                bigTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            bigTex.SetPixels32(result);
            bigTex.Apply();
            big.image = bigTex;
            Color32[] tiny = IconImageOps.Resize(result, size, size, 64, 64);
            if (smallTex == null)
                smallTex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            smallTex.SetPixels32(tiny);
            smallTex.Apply();
            small.image = smallTex;
        }

        // The finished 256 picture: a fresh shot at 256 with the layers over it (withOffSlash: the red slash on top).
        Color32[] FinalPixels(bool withOffSlash = false)
        {
            if (studio == null)
                studio = new IconStudio(avatar);
            return IconBatch.Final(studio, recipe, target, withOffSlash, out List<string> unused);
        }

        void Save()
        {
            try
            {
                if (studio == null)
                    studio = new IconStudio(avatar);
                string folder = IconRecipes.IconsFolder(projectFolder);
                IconRecipes recipes = IconRecipes.Load(projectFolder, true);
                if (folder == null || recipes == null)
                {
                    SetMessage("Make the Avatar Data first: there is no folder to save the icon in.");
                    return;
                }
                IconRecipe own = recipes.Find(target.Key);
                Texture2D saved = IconSaver.Save(folder, target.Name, FinalPixels(), OutputSize, own != null ? own.output : null);
                if (saved == null)
                {
                    SetMessage("The icon was not saved.");
                    return;
                }
                IconRecipe keep = recipe.Clone();
                keep.targetId = target.Key;
                keep.output = saved;
                recipe.output = saved;
                recipes.Put(keep);
                EditorUtility.SetDirty(recipes);
                AssetDatabase.SaveAssets();
                onSaved?.Invoke(saved);
                SetMessage("Saved " + AssetDatabase.GetAssetPath(saved) + ".");
            }
            catch (Exception ex)
            {
                SetMessage("The save failed: " + ex.Message);
            }
        }
    }
}

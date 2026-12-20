using System;
using System.Collections.Generic;
using System.Linq;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Shapes tab: every blendshape of the work avatar's meshes (face mesh first), a foldout per mesh, then name groups, then one
    // slider per shape. A slider edits the scene weight (the Scene view is the preview). Works with no data asset: the Avatar
    // row is the Copy tab's (workAvatar). The weights are bound to the renderer's m_BlendShapeWeights, so Undo and Inspector
    // edits show by themselves; "N != 0" on the mesh line and the prefab-override look are read again every 300 ms while open.
    public partial class ComponentTweakWindow
    {
        [NonSerialized] private ScrollView shapesScroll;
        [NonSerialized] private string shapesSearch = "";
        // The typed search waits this long before the list is built (one rebuild after the last key).
        private const int ShapesSearchDelayMs = 250;
        [NonSerialized] private IVisualElementScheduledItem shapesSearchItem;
        [NonSerialized] private IVisualElementScheduledItem shapesRefreshItem;
        // Open foldouts of the work avatar (keys "m:<mesh path>" and "g:<mesh path>|<group>"); the face mesh starts open.
        [NonSerialized] private readonly HashSet<string> shapesOpen = new HashSet<string>();
        [NonSerialized] private GameObject shapesOpenFor;
        // Filter popup, pinned shapes (ShapeFacts.Key, per avatar) and the FX facts for the notes (read again by the refresh button).
        [NonSerialized] private ShapeFilter shapesFilter = ShapeFilter.All;
        [NonSerialized] private readonly HashSet<string> shapesPinned = new HashSet<string>();
        [NonSerialized] private ShapeFacts shapesFacts;
        [NonSerialized] private bool shapesFactsDirty = true;
        private static readonly string[] ShapeFilterNames = { "All", "Hide 0", "Animated by FX", "Limited", "Pinned", "Changed since load", "Differs from 2nd" };
        // Compare: a 2nd avatar whose weights show next to the sliders (window only, never the data asset). Save / Load are off meanwhile.
        [SerializeField] private bool shapesCompare;
        [SerializeField] private GameObject compareAvatar;
        [NonSerialized] private ShapeCompare shapesCompareData;
        [NonSerialized] private VisualElement compareRow;
        [NonSerialized] private ObjectField compareField;
        private static Color ShapeDiffTint { get { Color c = ToggleTweakStyle.Orange; c.a = 0.22f; return c; } }
        private static Color ShapeDiffText => ToggleTweakStyle.WarningText;
        // The last Load or Save of the work avatar (ShapeFacts.Key -> weight): what "Changed since load" compares with; null before one.
        [NonSerialized] private Dictionary<string, float> shapesBaseline;
        [NonSerialized] private VisualElement shapesBar, shapesBottom;
        // Row stripes (the same two as Toggle Tweak's Limit shapes list); the mesh and group bars are darker than the rows.
        private static readonly Color ShapeRowLight = new Color(1f, 1f, 1f, 0.05f);
        private static readonly Color ShapeRowDark = new Color(0f, 0f, 0f, 0.15f);

        private static void DarkHeader(Foldout fold)
        {
            VisualElement bar = fold.Q<Toggle>();
            if (bar != null)
                bar.style.backgroundColor = ToggleTweakStyle.GroupHeaderBg;
        }

        private VisualElement BuildShapesTab()
        {
            var area = MakeTabArea();
            EnsureWorkAvatar();
            VisualElement avatarBox = MakeWorkAvatarRow();
            VisualElement compareCheck = MakeCheck("Compare", shapesCompare, "Show a 2nd avatar's weights next to the sliders and mark the shapes that differ. Save and Load work on one avatar, so they are off while this is ticked.",
                SetShapesCompare, out Toggle _);
            compareCheck.style.flexShrink = 0;   // "Compare" stays whole: the Avatar field gives way
            Label compareText = compareCheck.Q<Label>();
            if (compareText != null)
                compareText.style.flexShrink = 0;
            if (!shapesTransformView)
                avatarBox[0].Add(compareCheck);   // Compare is a blendshape feature
            area.Add(avatarBox);
            area.Add(MakeShapesSwitch());
            if (shapesTransformView)
            {
                BuildTransformParts(area);
                return area;
            }
            area.Add(MakeCompareRow());

            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.flexShrink = 0;
            bar.style.marginBottom = 2;
            bar.Add(MakeFoldIconButton("d_scrollup", "Collapse All", () => FoldAllShapes(true), 0f));
            bar.Add(MakeFoldIconButton("d_scrolldown", "Expand All", () => FoldAllShapes(false), -1f));
            var search = new ToolbarSearchField { value = shapesSearch };
            search.tooltip = "Mesh names and shape names. Only the matching shapes are listed.";
            search.style.flexGrow = 1;
            search.style.flexShrink = 1;
            search.style.marginLeft = 6;
            search.RegisterValueChangedCallback(evt =>
            {
                shapesSearch = evt.newValue ?? "";
                // A new item each time: the old one may sit on a search field of an earlier build of this tab.
                shapesSearchItem?.Pause();
                shapesSearchItem = search.schedule.Execute(FillShapesBody).StartingIn(ShapesSearchDelayMs);
            });
            bar.Add(search);
            var filter = new DropdownField(new List<string>(ShapeFilterNames), (int)shapesFilter);
            filter.tooltip = "Hide 0: only shapes above 0 in the scene (the list is built when you pick it, so a slider you move stays until the next refresh). Animated by FX: an FX clip writes the shape. Limited: Limit shapes caps it. Pinned: right-click a shape. Changed since load: shapes that no longer have the weight of the last Load or Save.";
            filter.style.width = 125;
            filter.style.flexShrink = 0;
            filter.style.marginLeft = 4;
            filter.RegisterValueChangedCallback(evt =>
            {
                shapesFilter = (ShapeFilter)Mathf.Max(0, Array.IndexOf(ShapeFilterNames, evt.newValue));
                FillShapesBody();
            });
            bar.Add(filter);
            Button refresh = ToggleTweakUi.MakeSmallButton("", "Read the meshes and the FX again (a swapped mesh or a new renderer).", () =>
            {
                shapesFactsDirty = true;
                FillShapesBody();
            }, 4);
            ToggleTweakUi.SetLucideButtonIcon(refresh, "refresh-cw", "d_Refresh");
            bar.Add(refresh);
            shapesBar = bar;
            area.Add(bar);

            shapesScroll = new ScrollView(ScrollViewMode.Vertical);
            shapesScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            shapesScroll.style.flexGrow = 1;
            shapesScroll.style.flexShrink = 1;
            area.Add(shapesScroll);

            shapesBottom = MakeBottomBar();
            FillShapesBottom();
            area.Add(shapesBottom);

            shapesFactsDirty = true;
            FillShapesBody();
            return area;
        }

        // The Avatar row changed (or a redraw is wanted): build the list again when the Shapes tab is open.
        private void RefreshShapes()
        {
            shapesFactsDirty = true;
            if (shapesScroll != null && shapesScroll.panel != null)
                FillShapesBody();
        }

        // A structure or destroy change under the avatar: read the list again once, 300 ms after the last one (not on a
        // property change: a slider drag would rebuild the list under the mouse).
        internal void ScheduleShapesRefresh()
        {
            if (shapesScroll == null || shapesScroll.panel == null)
                return;
            shapesRefreshItem?.Pause();
            shapesRefreshItem = shapesScroll.schedule.Execute(RefreshShapes).StartingIn(300);
        }

        // False when the renderer is destroyed, its mesh is gone, or the mesh has fewer shapes than the index (a mesh swap
        // or a deleted object while a fold was still closed).
        internal static bool ShapeIndexValid(SkinnedMeshRenderer renderer, int index)
        {
            return renderer != null && renderer.sharedMesh != null && index >= 0 && index < renderer.sharedMesh.blendShapeCount;
        }

        private void FillShapesBody()
        {
            if (shapesScroll == null)
                return;
            if (shapesTransformView)
            {
                FillTransformBody();
                return;
            }
            Vector2 offset = shapesScroll.scrollOffset;
            VisualElement body = shapesScroll.contentContainer;
            body.Clear();
            if (workAvatarField != null)
                workAvatarField.SetValueWithoutNotify(workAvatar);
            UpdateWorkAvatarNote();
            if (shapesLoad != null && shapesLoad.avatar != workAvatar)
                shapesLoad = null;   // a loaded list belongs to its avatar
            FillShapesBottom();
            if (shapesBar != null)
                shapesBar.style.display = shapesLoad != null ? DisplayStyle.None : DisplayStyle.Flex;
            if (workAvatar == null)
            {
                body.Add(MakeEmptyState("No avatar chosen yet. Pick the Avatar above."));
                return;
            }

            List<ShapeMesh> meshes = ShapeList.Build(workAvatar);
            if (shapesOpenFor != workAvatar)
            {
                shapesOpenFor = workAvatar;
                shapesOpen.Clear();
                shapesPinned.Clear();
                shapesBaseline = null;
                shapesLoad = null;
                foreach (ShapeMesh m in meshes)
                    if (m.face)
                        shapesOpen.Add("m:" + m.path);
            }
            if (shapesLoad != null)
            {
                FillShapesLoad(body);   // the "now -> after" list of a loaded file replaces the sliders until Apply or Cancel
                return;
            }
            if (meshes.Count == 0)
            {
                body.Add(MakeEmptyState(workAvatar.name + " has no mesh with blendshapes."));
                return;
            }
            if (PreviewDrivesWeights())
            {
                Label warn = ToggleTweakUi.MakeLabel("An animation preview or Gesture Manager is driving the weights: a slider may not show in the Scene.",
                    ToggleTweakStyle.NoteText, null, true);
                warn.style.marginBottom = 2;
                body.Add(warn);
            }

            if (shapesFactsDirty || shapesFacts == null)
            {
                shapesFacts = ShapeFacts.Read(workAvatar, meshes);
                shapesFactsDirty = false;
            }
            bool comparing = shapesCompare && compareAvatar != null && compareAvatar != workAvatar;
            shapesCompareData = comparing ? ShapeCompare.Build(workAvatar, meshes, compareAvatar) : null;
            if (shapesCompare && !comparing)
                body.Add(ToggleTweakUi.MakeLabel(compareAvatar == null ? "Pick the 2nd Avatar above to compare." : "The 2nd Avatar is the same as the first: pick another one.",
                    ToggleTweakStyle.NoteText, null, true));
            // Searching or filtering opens every mesh and group that still has a shape to show.
            bool searching = !string.IsNullOrWhiteSpace(shapesSearch) || shapesFilter != ShapeFilter.All;
            int shown = 0;
            foreach (ShapeMesh m in meshes)
            {
                if (searching && !m.groups.Any(g => ShapeList.Visible(m, g, shapesSearch, shapesFilter, shapesFacts, shapesPinned, shapesBaseline, shapesCompareData).Count > 0))
                    continue;
                body.Add(MakeShapeMesh(m, searching));
                shown++;
            }
            if (shown == 0)
            {
                string by = shapesFilter == ShapeFilter.All ? "" : " with the filter " + ShapeFilterNames[(int)shapesFilter];
                body.Add(MakeEmptyState(string.IsNullOrWhiteSpace(shapesSearch)
                    ? (shapesFilter == ShapeFilter.Changed && shapesBaseline == null
                        ? "Nothing to compare with yet: Load or Save a shapes file first."
                        : shapesFilter == ShapeFilter.Differs && shapesCompareData == null
                        ? "Tick Compare and pick a 2nd Avatar first."
                        : "No shape passes the filter \"" + ShapeFilterNames[(int)shapesFilter] + "\".")
                    : "No mesh or shape matches \"" + shapesSearch.Trim() + "\"" + by + "."));
            }
            if (shapesCompareData != null && shapesCompareData.onlyOne.Count > 0)
                body.Add(MakeOnlyOneFold(shapesCompareData.onlyOne));
            shapesScroll.schedule.Execute(() => shapesScroll.scrollOffset = offset);
        }

        // Compare: the meshes and shapes only one of the two avatars has (they have no 2nd value to show).
        private static VisualElement MakeOnlyOneFold(List<string> lines)
        {
            const int maxLines = 200;
            var fold = new Foldout { text = "Only on one avatar (" + lines.Count + ")", value = false };
            fold.tooltip = "Meshes or shapes that only one of the two avatars has. They are not compared.";
            DarkHeader(fold);
            fold.style.marginTop = 4;
            for (int i = 0; i < lines.Count && i < maxLines; i++)
                fold.Add(ToggleTweakUi.MakeLabel(lines[i], ToggleTweakStyle.LightGrey, null, false));
            if (lines.Count > maxLines)
                fold.Add(ToggleTweakUi.MakeLabel("+" + (lines.Count - maxLines) + " more", ToggleTweakStyle.LightGrey));
            return fold;
        }

        // The Compare tick: shows the 2nd Avatar row, and leaves a waiting Load (Save / Load work on one avatar).
        private void SetShapesCompare(bool on)
        {
            shapesCompare = on;
            if (on)
                shapesLoad = null;
            else if (shapesFilter == ShapeFilter.Differs)
                shapesFilter = ShapeFilter.All;   // the dropdown is drawn again below
            if (compareRow != null)
                compareRow.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on && currentTab == "shapes")
                RebuildContent();
            else
                FillShapesBody();
        }

        // "2nd Avatar" [field] [Select from Scene]: only read, never changed. Hidden until Compare is ticked.
        private VisualElement MakeCompareRow()
        {
            compareRow = new VisualElement();
            compareRow.style.flexDirection = FlexDirection.Row;
            compareRow.style.alignItems = Align.Center;
            compareRow.style.flexShrink = 0;
            compareRow.style.marginBottom = 2;
            compareRow.style.display = shapesCompare ? DisplayStyle.Flex : DisplayStyle.None;
            compareRow.Add(ToggleTweakUi.MakeLabel("2nd Avatar", null, FontStyle.Bold));
            compareField = new ObjectField { objectType = typeof(GameObject), allowSceneObjects = true };
            compareField.tooltip = "The avatar to compare with. Nothing on it is changed.";
            compareField.SetValueWithoutNotify(compareAvatar);
            compareField.style.flexGrow = 1;
            compareField.style.flexShrink = 1;
            compareField.style.marginLeft = 6;
            compareField.RegisterValueChangedCallback(evt => SetCompareAvatar(evt.newValue as GameObject, true));
            compareRow.Add(compareField);
            compareRow.Add(ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Select from Scene", "Use the avatar of the object selected in the Hierarchy as the 2nd Avatar.",
                () => SetCompareAvatar(Selection.activeGameObject, false), 4), "crosshair", "Select from Scene"));
            return compareRow;
        }

        // The 2nd Avatar field and its button end here. A file is refused (the field goes back); an emptied field clears it.
        internal void SetCompareAvatar(GameObject picked, bool allowNone)
        {
            GameObject resolved = ResolveCopySource(picked);
            if (resolved == null && !(allowNone && picked == null))
            {
                if (compareField != null)
                    compareField.SetValueWithoutNotify(compareAvatar);
                return;
            }
            compareAvatar = resolved;
            if (compareField != null)
                compareField.SetValueWithoutNotify(compareAvatar);
            FillShapesBody();
        }

        // Gesture Manager (an editor tool) or the Animation window's preview sets the weights every frame.
        private static bool PreviewDrivesWeights()
        {
            if (AnimationMode.InAnimationMode())
                return true;
            if (!EditorApplication.isPlaying)   // Gesture Manager only drives the weights in Play mode
                return false;
            foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("BlackStartX.GestureManager.GestureManager");
                if (t != null && UnityEngine.Object.FindObjectOfType(t) != null)
                    return true;
            }
            return false;
        }

        private string ShapeMeshText(ShapeMesh m)
        {
            string name = m.renderer != null ? m.renderer.name : "(removed)";
            string diff = shapesCompareData != null ? "      " + shapesCompareData.DiffCount(m) + " differ" : "";
            return name + "  (" + m.count + ")" + (m.face ? "  face" : "") + "      " + ShapeList.NonZero(m) + " ≠ 0" + diff;
        }

        // One mesh: a foldout whose groups and sliders are built when it opens (a mesh can have 400+ shapes).
        private VisualElement MakeShapeMesh(ShapeMesh m, bool searching)
        {
            string key = "m:" + m.path;
            var fold = new Foldout { text = ShapeMeshText(m), value = searching || shapesOpen.Contains(key) };
            fold.tooltip = m.path;
            fold.style.marginTop = 2;
            DarkHeader(fold);
            // The mesh icon between the fold arrow and the mesh name (A2-3).
            Label foldText = fold.Q<Label>(className: "unity-toggle__text");
            VisualElement meshIcon = TypeIcons.ForKind("mesh");
            if (foldText != null && foldText.parent != null && meshIcon != null)
            {
                meshIcon.style.marginRight = TypeIcons.Gap;
                foldText.parent.Insert(foldText.parent.IndexOf(foldText), meshIcon);
            }
            var so = new SerializedObject(m.renderer);
            var updates = new List<Action>();
            bool built = false;
            Action build = () =>
            {
                if (built)
                    return;
                built = true;
                foreach (ShapeGroup g in m.groups)
                {
                    List<int> shown = ShapeList.Visible(m, g, shapesSearch, shapesFilter, shapesFacts, shapesPinned, shapesBaseline, shapesCompareData);
                    if (shown.Count > 0)
                        fold.Add(MakeShapeGroup(m, g, shown, so, updates, searching));
                }
            };
            if (fold.value)
                build();
            fold.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != fold)
                    return;
                if (evt.newValue)
                {
                    shapesOpen.Add(key);
                    build();
                }
                else
                    shapesOpen.Remove(key);
            });
            Mesh seenMesh = m.renderer != null ? m.renderer.sharedMesh : null;
            fold.schedule.Execute(() =>
            {
                // The renderer is gone or got another mesh (a swap is a property change, not a structure change).
                if (m.renderer == null || m.renderer.sharedMesh != seenMesh)
                {
                    ScheduleShapesRefresh();
                    return;
                }
                fold.text = ShapeMeshText(m);
                if (!fold.value || updates.Count == 0)
                    return;
                so.Update();
                foreach (Action u in updates)
                    u();
            }).Every(300);
            return fold;
        }

        private VisualElement MakeShapeGroup(ShapeMesh m, ShapeGroup g, List<int> shown, SerializedObject so, List<Action> updates, bool searching)
        {
            string key = "g:" + m.path + "|" + g.name;
            var fold = new Foldout { text = g.name + "  (" + shown.Count + ")", value = searching || shapesOpen.Contains(key) };
            DarkHeader(fold);
            bool built = false;
            Action build = () =>
            {
                if (built)
                    return;
                built = true;
                for (int n = 0; n < shown.Count; n++)
                {
                    if (!ShapeIndexValid(m.renderer, shown[n]))
                    {
                        fold.Add(ToggleTweakUi.MakeLabel("(removed)", null, FontStyle.Italic));
                        break;
                    }
                    fold.Add(MakeShapeRow(m, shown[n], so, updates, n % 2 == 0 ? ShapeRowDark : ShapeRowLight));
                }
            };
            if (fold.value)
                build();
            fold.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != fold)
                    return;
                if (evt.newValue)
                {
                    shapesOpen.Add(key);
                    build();
                }
                else
                    shapesOpen.Remove(key);
            });
            return fold;
        }

        // [name] [note] [back to prefab] [slider] [number]. Bound to the weights array when the array holds the index; else (Unity keeps a
        // short array while the last weights are 0) the edit goes through SetBlendShapeWeight with an Undo step.
        private VisualElement MakeShapeRow(ShapeMesh m, int index, SerializedObject so, List<Action> updates, Color stripe)
        {
            SkinnedMeshRenderer renderer = m.renderer;
            string shape = renderer.sharedMesh.GetBlendShapeName(index);
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.backgroundColor = stripe;
            string pinKey = ShapeFacts.Key(m.path, shape);
            Label name = ToggleTweakUi.MakeLabel(shapesPinned.Contains(pinKey) ? "★ " + shape : shape, null, FontStyle.Normal);
            bool comparing = shapesCompareData != null;   // Compare adds the 2nd label and the arrow: the name and note columns get narrower
            name.style.width = comparing ? 140 : 170;
            name.style.minWidth = 70;
            name.style.flexShrink = 1;   // the name gives way before the slider does
            ToggleTweakUi.Ellipsis(name, true);
            name.tooltip = shape + "\nRight-click: Pin / Unpin";
            row.Add(name);
            row.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                bool pinned = shapesPinned.Contains(pinKey);
                evt.menu.AppendAction(pinned ? "Unpin" : "Pin", a =>
                {
                    if (pinned)
                        shapesPinned.Remove(pinKey);
                    else
                        shapesPinned.Add(pinKey);
                    name.text = pinned ? shape : "★ " + shape;
                    if (shapesFilter == ShapeFilter.Pinned)
                        FillShapesBody();
                });
            }));
            // Row order: name, note, back-to-prefab icon, slider (takes the rest), number.
            string note = shapesFacts == null ? "" : shapesFacts.Note(m.path, shape);
            Label notes = ToggleTweakUi.MakeLabel(note, ToggleTweakStyle.NoteText, null, false);
            notes.style.width = comparing ? 78 : 120;
            notes.style.flexShrink = 0;
            notes.style.marginLeft = 4;
            ToggleTweakUi.Ellipsis(notes, true);
            notes.tooltip = note.Length == 0 ? "" : note + "\nanim: FX clips that write this shape (in game the toggle overrides the scene value). max: the limit Limit shapes applied.";
            row.Add(notes);
            var revert = new Button { text = "↺", tooltip = "Back to the prefab's value." };
            revert.style.width = 22;
            revert.style.flexShrink = 0;
            revert.style.marginLeft = 4;
            revert.style.visibility = Visibility.Hidden;   // keeps the column, so the sliders line up
            row.Add(revert);
            var slider = new Slider(0f, 100f);
            slider.style.flexGrow = 1;
            slider.style.flexShrink = 1;
            slider.style.minWidth = 50;
            slider.style.marginLeft = 4;
            row.Add(slider);
            var field = new FloatField();
            field.style.width = 52;
            field.style.flexShrink = 0;
            field.style.marginLeft = 4;
            row.Add(field);
            if (shapesCompareData != null)
            {
                // The 2nd avatar's weight (read live): grey when the same, orange and a tinted row when it differs.
                ShapeCompare compare = shapesCompareData;
                Label other = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.NoteText, null, false);
                other.style.width = 56;
                other.style.flexShrink = 0;
                other.style.marginLeft = 4;
                row.Add(other);
                var copy = new Button { text = "◀", tooltip = "Set this shape on the first avatar to the 2nd Avatar's weight. The 2nd Avatar is not changed." };
                copy.style.width = 22;
                copy.style.flexShrink = 0;
                copy.style.marginLeft = 4;
                row.Add(copy);
                Action showOther = () =>
                {
                    float w = 0f;
                    bool has = renderer != null && compare.TryGet(m.path, shape, out w);
                    bool differs = has && Mathf.Abs(renderer.GetBlendShapeWeight(index) - w) > CopyBlendShapes.WeightEps;
                    other.text = has ? "2nd: " + w.ToString("0.##") : "2nd: -";
                    other.style.color = differs ? ShapeDiffText : ToggleTweakStyle.LightGrey;
                    row.style.backgroundColor = differs ? ShapeDiffTint : stripe;
                    copy.style.visibility = differs ? Visibility.Visible : Visibility.Hidden;   // hidden keeps the column
                };
                copy.clicked += () =>
                {
                    float w;
                    if (renderer == null || !compare.TryGet(m.path, shape, out w))
                        return;
                    Undo.RecordObject(renderer, "Blendshape " + shape);
                    renderer.SetBlendShapeWeight(index, w);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    so.Update();
                    foreach (Action u in updates)
                        u();
                };
                showOther();
                updates.Add(showOther);
            }

            SerializedProperty weights = so.FindProperty("m_BlendShapeWeights");
            if (weights != null && index < weights.arraySize)
            {
                SerializedProperty element = weights.GetArrayElementAtIndex(index);
                slider.BindProperty(element);
                field.BindProperty(element);
                revert.clicked += () =>
                {
                    if (renderer == null || element.serializedObject.targetObject == null)
                        return;
                    PrefabUtility.RevertPropertyOverride(element, InteractionMode.UserAction);
                    so.Update();
                };
                updates.Add(() =>
                {
                    if (renderer == null || element.serializedObject.targetObject == null)
                        return;
                    bool over = element.prefabOverride;
                    name.style.unityFontStyleAndWeight = over ? FontStyle.Bold : FontStyle.Normal;
                    revert.style.visibility = over ? Visibility.Visible : Visibility.Hidden;
                });
            }
            else
            {
                slider.SetValueWithoutNotify(renderer.GetBlendShapeWeight(index));
                field.SetValueWithoutNotify(renderer.GetBlendShapeWeight(index));
                Action<float> set = v =>
                {
                    Undo.RecordObject(renderer, "Blendshape " + shape);
                    renderer.SetBlendShapeWeight(index, v);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    slider.SetValueWithoutNotify(v);
                    field.SetValueWithoutNotify(v);
                };
                slider.RegisterValueChangedCallback(evt => set(evt.newValue));
                field.RegisterValueChangedCallback(evt => set(evt.newValue));
                // Undo, a preview or the Inspector change the weight: show it (the bound rows do this by themselves).
                updates.Add(() =>
                {
                    if (renderer == null)
                        return;
                    float w = renderer.GetBlendShapeWeight(index);
                    slider.SetValueWithoutNotify(w);
                    field.SetValueWithoutNotify(w);
                });
            }
            return row;
        }

        // Collapse / Expand All: every mesh and group of the list (view state only, no Undo).
        private void FoldAllShapes(bool fold)
        {
            shapesOpen.Clear();
            if (!fold && workAvatar != null)
                foreach (ShapeMesh m in ShapeList.Build(workAvatar))
                {
                    shapesOpen.Add("m:" + m.path);
                    foreach (ShapeGroup g in m.groups)
                        shapesOpen.Add("g:" + m.path + "|" + g.name);
                }
            FillShapesBody();
        }

        // Every listed shape of the avatar to 0, in one Undo step.
        private void ResetAllShapes()
        {
            if (workAvatar == null)
                return;
            List<ShapeMesh> meshes = ShapeList.Build(workAvatar);
            Undo.IncrementCurrentGroup();   // a slider edit of the same frame stays its own step
            Undo.SetCurrentGroupName("Reset blendshapes");
            int group = Undo.GetCurrentGroup();
            foreach (ShapeMesh m in meshes)
            {
                Undo.RecordObject(m.renderer, "Reset blendshapes");
                foreach (ShapeGroup g in m.groups)
                    foreach (int i in g.indices)
                        m.renderer.SetBlendShapeWeight(i, 0f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(m.renderer);
            }
            Undo.CollapseUndoOperations(group);
            FillShapesBody();
        }
    }
}

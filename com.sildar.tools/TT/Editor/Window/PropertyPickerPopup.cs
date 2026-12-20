using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The property picker window: a search field and the sections of PropertyPicker. Each section has
    // collapsible sub-groups (closed at the start; open while the search text is not empty).
    internal class PropertyPickerPopup : EditorWindow
    {
        private const float PopupWidth = 520f;
        private const float PopupHeight = 380f;

        internal static Vector2 Size => new Vector2(PopupWidth, PopupHeight);
        // A group with more entries shows the first ones; the search finds the rest.
        private const int MaxGroupRows = 200;

        private List<PickerItem> items;
        private bool anyMarks;
        private bool perMaterial;
        private bool allowColor;
        // BlendShape mode: the entries are blendshape names, grouped by BlendShapeGroups.
        private bool blendShapes;
        private string current;
        private Action<PickerItem> onPick;

        // After a script reload onPick is gone and a click would do nothing: close one tick later (Show sets it right after CreateInstance).
        private void OnEnable()
        {
            EditorApplication.delayCall += () =>
            {
                if (this != null && onPick == null)
                    Close();
            };
        }
        // Eyedropper: the materials to watch and whether the host window is still open (no watch list: no button).
        private IEnumerable<Material> watch;
        private Func<bool> hostAlive;
        private TextField search;
        private ScrollView scroll;

        public static void Show(Rect rect, List<PickerItem> items, string filter, bool anyMarks, bool renamedPerMaterial,
            string current, Action<PickerItem> onPick, bool allowColor, bool blendShapes = false,
            IEnumerable<Material> watch = null, Func<bool> hostAlive = null)
        {
            EditorWindow host = focusedWindow != null ? focusedWindow : mouseOverWindow;
            var screen = host != null ? new Rect(host.position.position + rect.position, rect.size) : rect;
            PropertyPickerPopup popup = CreateInstance<PropertyPickerPopup>();
            popup.titleContent = new GUIContent(blendShapes ? "BlendShapes" : "Properties");
            popup.ShowAsDropDown(screen, new Vector2(PopupWidth, PopupHeight));
            popup.items = items;
            popup.anyMarks = anyMarks;
            popup.perMaterial = renamedPerMaterial;
            popup.current = current;
            popup.onPick = onPick;
            popup.allowColor = allowColor;
            popup.blendShapes = blendShapes;
            popup.watch = watch;
            popup.hostAlive = hostAlive;
            popup.Build(filter);
        }

        private void Build(string filter)
        {
            search = new TextField("Search") { value = filter ?? "" };
            search.labelElement.style.minWidth = 46f;
            search.labelElement.style.width = 46f;
            search.style.marginBottom = 3f;
            search.RegisterValueChangedCallback(evt => Fill());
            scroll = new ScrollView(ScrollViewMode.Vertical);
            ToggleTweakUi.Flex(scroll, 1f, 1f);

            VisualElement root = rootVisualElement;
            ToggleTweakUi.Margin(root, 6f);
            // Esc closes the picker, like the menu picker (audit POP-9).
            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Escape)
                {
                    Close();
                    evt.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            // Esc needs a focused element: a click on a row leaves none, so the window itself takes the focus.
            root.focusable = true;
            root.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (root.focusController != null && root.focusController.focusedElement == null)
                    root.Focus();
            });
            if (watch != null && !blendShapes)
            {
                // The popup closes when the user clicks into the Inspector, so the banner takes over the pick.
                var bar = new VisualElement();
                bar.style.flexDirection = FlexDirection.Row;
                ToggleTweakUi.Flex(search, 1f, 1f);
                bar.Add(search);
                Button dropper = ToggleTweakUi.MakeSmallButton("Eyedropper",
                    "Then change a property in the Material inspector to pick it.", StartEyedropper, 4f);
                dropper.style.marginTop = 0f;
                bar.Add(dropper);
                root.Add(bar);
            }
            else
                root.Add(search);
            root.Add(scroll);
            Fill();
            search.schedule.Execute(() => search.Focus()).ExecuteLater(50);
        }

        private void StartEyedropper()
        {
            List<PickerItem> list = items;
            bool forRenderer = perMaterial;
            Action<PickerItem> pick = onPick;
            IEnumerable<Material> materials = watch;
            Func<bool> alive = hostAlive;
            Close();
            PickModeBanner.Start(list, forRenderer, materials, pick, alive);
        }

        private void Fill()
        {
            scroll.Clear();
            string text = (search.value ?? "").Trim();
            bool searching = text.Length > 0;
            List<PickerItem> matches = PropertyPicker.Filter(items, text);
            List<PickerItem> shown = searching ? matches.Take(PropertyPicker.MaxEntries).ToList() : matches;
            foreach (PickerSection section in blendShapes
                         ? PropertyPicker.BlendShapeSections(shown)
                         : PropertyPicker.BuildSections(shown, anyMarks, perMaterial, searching))
                scroll.Add(MakeSection(section, searching));
            if (searching && matches.Count == 0)
                scroll.Add(PickerLevelStyle.MakeNote("Nothing contains '" + text + "'"));
            else if (matches.Count > shown.Count)
                scroll.Add(PickerLevelStyle.MakeNote("List cut: showing " + shown.Count + " of " + matches.Count + ". Type more of the name."));
        }

        private VisualElement MakeSection(PickerSection section, bool open)
        {
            var box = new VisualElement();
            if (section.note.Length > 0)
            {
                box.Add(PickerLevelStyle.MakeNote(section.note));
                return box;
            }
            // The top group folds like the sub-groups: closed at the start, open while searching.
            var top = new Foldout { text = section.title, value = open || section.openAtStart };
            Label title = top.Q<Label>();
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = ToggleTweakStyle.LightGrey;
            top.style.marginTop = 6f;
            top.style.marginBottom = 2f;
            PickerLevelStyle.StyleFold(top, 0);
            foreach (PickerGroup group in blendShapes
                         ? BlendShapeGroups.Split(section.items)
                         : PropertyGroups.Split(section.items, section.byTemplateGroup))
                top.Add(MakeGroup(group, open));
            box.Add(top);
            return box;
        }

        // A collapsible heading. The rows are made when the group is opened for the first time.
        private VisualElement MakeGroup(PickerGroup group, bool open)
        {
            var fold = new Foldout { text = group.name + "  (" + group.items.Count + ")", value = open };
            PickerLevelStyle.StyleFold(fold, 1);
            Action fill = () =>
            {
                if (fold.contentContainer.childCount > 0)
                    return;
                foreach (PickerItem item in group.items.Take(MaxGroupRows))
                    fold.Add(MakeRow(item, 2));
                if (group.items.Count > MaxGroupRows)
                    fold.Add(PickerLevelStyle.MakeNote("Showing " + MaxGroupRows + " of " + group.items.Count + ". Use the search to find the rest."));
            };
            if (open)
                fill();
            fold.RegisterValueChangedCallback(evt =>
            {
                if (evt.target == fold && evt.newValue)
                    fill();
            });
            return fold;
        }

        private VisualElement MakeRow(PickerItem item, int level)
        {
            bool on = item.name == current;
            var row = new Label(item.display);
            row.tooltip = item.display;
            PickerLevelStyle.StyleRow(row, level, on, !(item.isColor && !allowColor), () =>
            {
                Close();
                onPick(item);
            });
            return row;
        }
    }
}

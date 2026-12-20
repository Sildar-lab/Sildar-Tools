using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The shared Materials window of '++ > Materials (property)...'. This file is the shell: header, materials list,
    // Use Selection, the property picker helpers and the bottom bar. The Add properties panel is MaterialsWindowAdd.cs
    // (every card kind: Bool, Choice and Float; the old Radial mode was removed, Float cards edit their rows in the card).
    // UI Toolkit; the material list is MaterialsNameList (names only).
    // After a script reload the delegates are gone: the window shows a note and closes itself.
    internal partial class MaterialsWindow : EditorWindow
    {
        private static MaterialsWindow current;
        private static readonly string[] MarkOptions = { "Animated", "Renamed" };

        private ToggleTweakProjectData project;
        private GameObject avatar;
        private string toggleName = "";
        // Menu mode ('++' of a menu bar): Add creates one new toggle per row in that menu (toggleName holds the menu name).
        private bool menuMode;
        // A Slider card: the values are Min / Max, not Off / On.
        private bool sliderCard;
        private MaterialListModel materialList;
        private MaterialsNameList materialsList;
        private Func<bool> stillValid;
        // Set in OnDisable and when the main button was pressed: late callbacks do nothing.
        private bool closing;

        // Mark unmarked properties before adding / applying (OFF by default).
        private bool markOnSave = false;
        private int markMode;

        // Fold state of the sections (per window, not saved).
        private bool materialsFolded;
        private bool summaryFolded;

        private Label materialsHeaderLabel;
        private Label statusLabel;
        private VisualElement modeHost;
        private VisualElement summaryHost;
        private VisualElement bottomBar;
        private Button mainButton;
        private VisualElement barDot;
        private Label barHint;

        // Opens the Add properties window for one card (Bool / Choice). isAdded(path, finalName) tells which rows the card has.
        public static void OpenAdd(ToggleTweakProjectData project, GameObject avatar, ToggleConfiguration toggle,
                                   Func<string, string, bool> isAdded, Action<MaterialAddResult> onAdd, Func<bool> stillValid)
        {
            string name = string.IsNullOrEmpty(toggle.toggleName) ? "this toggle" : toggle.toggleName;
            MaterialsWindow window = Create("Add material properties", project, avatar, name, stillValid);
            window.isAdded = isAdded;
            window.onAdd = onAdd;
            window.sliderCard = toggle.kind == ToggleKind.Slider;
            Present(window);
        }

        // Opens the Add properties window for a menu bar: the result makes one toggle per row.
        public static void OpenAddMenu(ToggleTweakProjectData project, GameObject avatar, string menuName,
                                       Func<string, string, bool> isAdded, Action<MaterialAddResult> onAdd, Func<bool> stillValid)
        {
            MaterialsWindow window = Create("New toggles from material properties", project, avatar, menuName, stillValid);
            window.menuMode = true;
            window.isAdded = isAdded;
            window.onAdd = onAdd;
            Present(window);
        }

        // The last size of the window (EditorPrefs), used the next time it opens.
        private const string SizeKey = "ToggleTweak.MaterialsWindow.Size.v2";

        private static MaterialsWindow Create(string title, ToggleTweakProjectData project, GameObject avatar, string name, Func<bool> stillValid)
        {
            if (current != null)
            {
                try { current.Close(); }
                catch (Exception) { }
            }
            var window = CreateInstance<MaterialsWindow>();
            window.titleContent = new GUIContent(title);
            window.project = project;
            window.avatar = avatar;
            window.toggleName = name;
            window.stillValid = stillValid;
            window.materialList = new MaterialListModel(avatar, ColorRadialBuilder.FindMaterials(avatar));
            return window;
        }

        private static void Present(MaterialsWindow window)
        {
            window.minSize = new Vector2(Mathf.Max(640f, PickWindowSize.Min.x), PickWindowSize.Min.y);
            window.ShowUtility();
            Rect main = EditorGUIUtility.GetMainWindowPosition();
            Vector2 size = PickWindowSize.Start(SizeKey, main.height, window.minSize);
            window.position = new Rect(main.x + (main.width - size.x) * 0.5f, main.y + (main.height - size.y) * 0.5f, size.x, size.y);
            current = window;
        }

        private void OnDisable()
        {
            if (position.width > 0f && position.height > 0f)
            {
                PickWindowSize.Save(SizeKey, position);
            }
            closing = true;
            if (current == this)
                current = null;
        }

        // The material list calls this after a click in it.
        private void OnMaterialsChanged()
        {
            Refresh();
        }

        // ------------------------------------------------------------------ window tree

        private void CreateGUI()
        {
            closing = false;
            MaterialPickValues.ClearThryButtonCache();
            VisualElement root = rootVisualElement;
            root.Clear();
            ResetRefs();

            // After a script reload the list, the project and the delegates are gone: show a note and close.
            bool noDelegates = onAdd == null;
            if (materialList == null || noDelegates)
            {
                root.Add(MakeNote("Unity reloaded scripts. This window closes; open it again.", false));
                EditorApplication.delayCall += () =>
                {
                    if (this != null)
                        Close();
                };
                return;
            }
            if (project == null || avatar == null)
            {
                root.Add(MakeNote("Select the avatar in the Settings tab first. Then open this window again.", true));
                return;
            }

            root.focusable = true;
            root.style.paddingLeft = 6;
            root.style.paddingRight = 6;
            root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape)
                {
                    e.StopPropagation();
                    Close();
                }
                // Enter = Add (when the main button can be used). Not in a text or number field: there Enter only confirms
                // the value (it added and closed the window before the Off / On value or the search was taken; audit POP-6).
                else if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && mainButton != null && mainButton.enabledInHierarchy &&
                         !InTextField(e.target as VisualElement))
                {
                    e.StopPropagation();
                    OnMainClicked();
                }
            }, TrickleDown.TrickleDown);

            var scrollView = new ScrollView();
            scrollView.style.flexGrow = 1;
            root.Add(scrollView);

            // Header: toggle name and the mode.
            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            ToggleTweakUi.StyleSectionBar(bar, ToggleTweakStyle.Blue);
            Label name = ToggleTweakUi.MakeLabel(toggleName, null, FontStyle.Bold, false, 1f, 0f, 13f, 3f);
            name.style.flexGrow = 1;
            bar.Add(name);
            bar.Add(ToggleTweakUi.MakeLabel(menuMode ? "New toggles" : "Add material properties", null, FontStyle.Italic, false, 0f, null, 10f, 4f, 8f));
            scrollView.Add(bar);
            scrollView.Add(ToggleTweakUi.MakeLabel(menuMode ? "Check materials, add properties with + Property, set Off / On, then Add: one new toggle per renderer and property. Ones already in this menu are skipped."
                : "Check materials, add properties with + Property, set Off / On, then Add: one Material row per renderer. Rows the card already has are skipped.",
                null, null, true, null, null, null, 4f, 4f, 6f));

            // Materials: names only, in a fold-able section.
            materialsList = new MaterialsNameList(materialList) { changed = OnMaterialsChanged };
            var materialsBody = new VisualElement();
            materialsBody.Add(materialsList);
            statusLabel = ToggleTweakUi.MakeLabel(string.Empty, ToggleTweakStyle.Grey, null, true, null, null, 10f, 2f, 2f, 3f);
            materialsBody.Add(statusLabel);
            VisualElement header = MakeFoldHeader("Materials", ToggleTweakStyle.Blue, materialsFolded, f => materialsFolded = f, materialsBody, out materialsHeaderLabel);
            materialsHeaderLabel.style.flexGrow = 1;
            header.Add(ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Use Selection", "Check the materials of the meshes selected in the Hierarchy now.", UseSelection, 4f), "crosshair", "Use Selection"));
            scrollView.Add(header);
            scrollView.Add(materialsBody);

            modeHost = new VisualElement();
            scrollView.Add(modeHost);
            summaryHost = new VisualElement();
            scrollView.Add(summaryHost);

            BuildBottomBar(root);
            BuildAddPanel();

            // Close when the avatar or the project data changed (the picks would not fit any more).
            if (stillValid != null)
                root.schedule.Execute(CheckStillValid).Every(500);

            // A focused element lets Esc reach the window.
            root.schedule.Execute(() =>
            {
                if (!closing && modeHost != null)
                    rootVisualElement.Focus();
            });
            Refresh();
        }

        private void ResetRefs()
        {
            materialsHeaderLabel = null;
            materialsList = null;
            statusLabel = null;
            modeHost = null;
            summaryHost = null;
            bottomBar = null;
            mainButton = null;
            barDot = null;
            barHint = null;
            addPanelHost = null;
        }

        private void CheckStillValid()
        {
            if (closing || stillValid == null)
                return;
            bool valid;
            try { valid = stillValid(); }
            catch (Exception) { valid = false; }
            if (valid)
                return;
            closing = true;
            Close();
        }

        // Updates the data parts of the window after the materials or the properties changed.
        private void Refresh()
        {
            if (closing || modeHost == null)
                return;
            if (materialsHeaderLabel != null)
                materialsHeaderLabel.text = "Materials (" + materialList.SelectedCount + " checked)";
            RefreshAdd();
        }

        // ------------------------------------------------------------------ Use Selection

        // Ticks the materials of the renderers that are selected in the Hierarchy (kept: the ones already ticked).
        private void UseSelection()
        {
            if (closing || materialList == null || avatar == null)
                return;
            var wanted = new HashSet<Material>(materialList.Selected);
            int added = 0;
            foreach (GameObject go in Selection.gameObjects)
            {
                if (go == null || !go.transform.IsChildOf(avatar.transform))
                    continue;
                foreach (Renderer renderer in go.GetComponents<Renderer>())
                {
                    if (GameObjectToggleBuilder.GetRendererTypeName(renderer) == null)
                        continue;
                    foreach (Material material in renderer.sharedMaterials)
                        if (material != null && wanted.Add(material))
                            added++;
                }
            }
            materialList.SetSelected(wanted);
            if (materialsList != null)
                materialsList.Rebuild();
            if (statusLabel != null)
                statusLabel.text = added > 0
                    ? "Checked from the Hierarchy selection."
                    : "No new material from the Hierarchy selection. Select a mesh of the avatar (SkinnedMeshRenderer or MeshRenderer) first.";
            Refresh();
        }

        // True when the element is (inside) a field you type in: text, search, float or integer field (all are
        // TextInputBaseField<T>; a search field is SearchFieldBase<,> around one). There Enter only confirms the text;
        // it must not add or close (wave 2 bug 8).
        internal static bool InTextField(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                for (Type t = e.GetType(); t != null; t = t.BaseType)
                    if (t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(TextInputBaseField<>) ||
                                            t.GetGenericTypeDefinition().Name == "SearchFieldBase`2"))
                        return true;
            return false;
        }

        // ------------------------------------------------------------------ small builders

        // A note with a colored background and line: blue = information, orange = warning.
        private static VisualElement MakeNote(string text, bool warning)
        {
            return ToggleTweakUi.MakeNoteBox(text, warning);
        }

        // A section title with a soft colored bar and a stronger line on the left.
        private static VisualElement MakeSectionHeader(string text, Color color, out Label label)
        {
            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            bar.style.marginTop = 8;
            ToggleTweakUi.StyleSectionBar(bar, color);
            label = ToggleTweakUi.MakeLabel(text, null, FontStyle.Bold, false, null, null, null, 3f);
            bar.Add(label);
            return bar;
        }

        // Same, with a fold button (">" / "v") first. It shows or hides 'body'; onChanged gets the new folded state.
        private static VisualElement MakeFoldHeader(string text, Color color, bool folded, Action<bool> onChanged, VisualElement body, out Label label)
        {
            VisualElement bar = MakeSectionHeader(text, color, out label);
            bool state = folded;
            body.style.display = state ? DisplayStyle.None : DisplayStyle.Flex;
            Button fold = null;
            fold = ToggleTweakUi.MakeFoldButton(state, () =>
            {
                state = !state;
                body.style.display = state ? DisplayStyle.None : DisplayStyle.Flex;
                ToggleTweakUi.SetFoldState(fold, state);
                if (onChanged != null)
                    onChanged(state);
            });
            bar.Insert(0, fold);
            return bar;
        }

        // Clears the summary host and adds the fold-able header; returns the body that the caller fills.
        private VisualElement BeginSummary(string title)
        {
            summaryHost.Clear();
            var body = new VisualElement();
            Label headerLabel;
            summaryHost.Add(MakeFoldHeader(title, ToggleTweakStyle.Green, summaryFolded, f => summaryFolded = f, body, out headerLabel));
            summaryHost.Add(body);
            return body;
        }

        private static void SmallField(VisualElement field, float width)
        {
            ToggleTweakUi.RelaxMinWidth(field);
            field.style.width = width;
            field.style.minWidth = width;
            ToggleTweakUi.Flex(field, 0, 0);
        }

        // The property picker for the ticked materials (names before renaming; each material is resolved later).
        private void ShowPicker(Rect button, bool allowColor, Action<PickerItem> onPick)
        {
            if (materialList.SelectedCount == 0)
            {
                if (statusLabel != null)
                    statusLabel.text = "Check at least one material first.";
                return;
            }
            Rect rect = PlacePopup(button);
            List<PickerItem> items = PropertyPicker.ForMaterials(materialList.Selected, out bool anyMarks);
            PropertyPicker.Show(rect, items, string.Empty, anyMarks, false, null, item =>
            {
                if (!closing)
                    onPick(item);
            }, allowColor, materialList.Selected, () => !closing);
        }

        // The popup top-left in window coordinates, made from the button position (panel coordinates = window coordinates).
        // Below the button; above it when there is no room; always inside the window.
        private Rect PlacePopup(Rect local)
        {
            Vector2 size = PropertyPickerPopup.Size;
            float top = local.yMax + size.y <= position.height || local.y - size.y < 0f ? local.yMax : local.y - size.y;
            top = Mathf.Clamp(top, 0f, Mathf.Max(0f, position.height - size.y));
            float left = Mathf.Clamp(local.x, 0f, Mathf.Max(0f, position.width - size.x));
            return new Rect(left, top, local.width, 0f);
        }

        // ------------------------------------------------------------------ bottom bar

        private void BuildBottomBar(VisualElement root)
        {
            var outer = new VisualElement();
            outer.style.flexShrink = 0;
            outer.style.marginTop = 6;
            outer.style.marginBottom = 8;

            barHint = ToggleTweakUi.MakeLabel("", null, null, true, null, null, 10f);
            barHint.style.unityTextAlign = TextAnchor.MiddleRight;
            outer.Add(barHint);

            bottomBar = new VisualElement();
            ToggleTweakUi.Row(bottomBar);
            bottomBar.style.flexWrap = Wrap.Wrap;
            bottomBar.style.borderTopWidth = 2;
            bottomBar.style.borderTopColor = ToggleTweakStyle.Grey;
            ToggleTweakUi.Pad(bottomBar, 4);
            ToggleTweakStyle.Round(bottomBar, 3);
            outer.Add(bottomBar);

            const string verb = "Add";
            Toggle markToggle = ToggleTweakUi.MakeLabeledCheck("Mark unmarked properties on " + verb + " as", false);
            markToggle.tooltip = "On " + verb + ": unmarked properties get this mark (unlocked materials only). Default: off.";
            markToggle.SetValueWithoutNotify(markOnSave);
            markToggle.style.flexShrink = 0;
            bottomBar.Add(markToggle);

            var markList = new List<string>(MarkOptions);
            var markPopup = new PopupField<string>(markList, Mathf.Clamp(markMode, 0, MarkOptions.Length - 1));
            SmallField(markPopup, 90f);
            markPopup.SetEnabled(markOnSave);
            markToggle.RegisterValueChangedCallback(e =>
            {
                markOnSave = e.newValue;
                markPopup.SetEnabled(markOnSave);
                Refresh();
            });
            markPopup.RegisterValueChangedCallback(e =>
            {
                markMode = Mathf.Clamp(markList.IndexOf(e.newValue), 0, MarkOptions.Length - 1);
                Refresh();
            });
            bottomBar.Add(markPopup);

            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            bottomBar.Add(spacer);

            var cancel = new Button(() => Close()) { text = "Cancel", tooltip = "Close without adding anything." };
            ToggleTweakUi.StyleBarButton(cancel, ToggleTweakStyle.DarkGrey, Color.white);
            ToggleTweakUi.Size(cancel, 80, 22);
            cancel.style.minWidth = 80;
            bottomBar.Add(cancel);

            barDot = ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Grey, "");
            bottomBar.Add(ToggleTweakUi.MakeDotSlot(barDot));

            mainButton = new Button(OnMainClicked) { text = verb, tooltip = "Add the listed rows to the card (one Undo step)." };
            ToggleTweakUi.StyleBarButton(mainButton, ToggleTweakStyle.GreenButton, Color.white);
            ToggleTweakUi.Size(mainButton, 110, 22);
            mainButton.style.minWidth = 110;
            bottomBar.Add(mainButton);

            root.Add(outer);
        }
    }
}

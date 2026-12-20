using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Shell of the '++' multi-selection windows: search, a tree with checkboxes, All / None (lists without groups) / Use Selection,
    // a footer slot for kind-specific options, Add and Cancel. The caller builds the item tree (MultiPickSources)
    // and gets the checked items back in onAdd. UI Toolkit window (ListView, so big avatars stay fast).
    // Group rows (item.isGroup) tick all their rows and are never returned. After a script reload the delegates
    // are gone: the window closes itself.
    internal class MultiPickWindow : EditorWindow
    {
        private const float RowHeight = 22f;
        // The name is flexible (takes the free width, long names end in "..."); the detail text sits right-aligned at the row's end.
        private const float NameMinWidth = 40f;
        private static Color Grey => ToggleTweakStyle.DimText;

        private static MultiPickWindow current;

        private List<MultiPickItem> roots;
        private readonly List<MultiPickItem> all = new List<MultiPickItem>();
        private readonly List<MultiPickItem> visible = new List<MultiPickItem>();
        private Action<List<MultiPickItem>> onAdd;
        private Action<VisualElement> buildFooterSlot;
        private Func<bool> stillValid;
        private string heading;
        private string hint;
        private string searchText = "";
        // Set in OnDisable and when Add was pressed: late callbacks do nothing.
        private bool closing;

        private ListView list;
        private ToolbarSearchField searchField;
        private Label countLabel;
        private Label statusLabel;
        private Button addButton;

        // title = window title, heading = bar text, hint = one line under the bar (may be empty).
        // footerSlot (optional) fills the line left of Add / Cancel with kind-specific options.
        // stillValid (optional) is checked twice a second: when it returns false (the avatar or the project data changed)
        // the window closes.
        // The last size of the window (EditorPrefs), used the next time it opens.
        private const string SizeKey = "ToggleTweak.MultiPickWindow.Size.v2";

        public static MultiPickWindow Open(string title, string heading, string hint, List<MultiPickItem> roots,
                                           Action<List<MultiPickItem>> onAdd, Action<VisualElement> footerSlot = null,
                                           Func<bool> stillValid = null)
        {
            if (current != null)
            {
                try { current.Close(); }
                catch (Exception) { }
            }
            var window = CreateInstance<MultiPickWindow>();
            window.titleContent = new GUIContent(title);
            window.heading = heading;
            window.hint = hint;
            window.roots = roots;
            window.onAdd = onAdd;
            window.buildFooterSlot = footerSlot;
            window.stillValid = stillValid;
            window.IndexItems();
            window.Flatten();
            window.minSize = PickWindowSize.Min;
            window.ShowUtility();
            Rect main = EditorGUIUtility.GetMainWindowPosition();
            Vector2 size = PickWindowSize.Start(SizeKey, main.height, window.minSize);
            window.position = new Rect(main.x + (main.width - size.x) * 0.5f, main.y + (main.height - size.y) * 0.5f, size.x, size.y);
            current = window;
            return window;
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

        // ------------------------------------------------------------------ window tree

        private void CreateGUI()
        {
            closing = false;
            VisualElement root = rootVisualElement;
            root.Clear();

            // After a script reload the item tree and the delegates are gone: the window is useless, so close it
            // (it is not tracked by 'current' any more, a new picker would leave it open).
            if (roots == null || onAdd == null)
            {
                root.Add(MakeNote("Unity reloaded scripts. This window closes; open it again.", false));
                EditorApplication.delayCall += () =>
                {
                    if (this != null)
                        Close();
                };
                return;
            }

            root.style.paddingLeft = 6;
            root.style.paddingRight = 6;
            root.style.paddingBottom = 10;
            root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape)
                {
                    e.StopPropagation();
                    Close();
                }
                // Enter = Add (when something is ticked). Not in the Search field: there Enter only confirms the text.
                else if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && addButton != null && addButton.enabledInHierarchy &&
                         !MaterialsWindow.InTextField(e.target as VisualElement))
                {
                    e.StopPropagation();
                    OnAddClicked();
                }
            }, TrickleDown.TrickleDown);

            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            bar.style.marginTop = 6;
            bar.style.flexShrink = 0;
            ToggleTweakUi.StyleSectionBar(bar, ToggleTweakStyle.Blue);
            bar.Add(ToggleTweakUi.MakeLabel(heading, null, FontStyle.Bold, false, null, null, null, 3f));
            root.Add(bar);

            if (!string.IsNullOrEmpty(hint))
            {
                Label hintLabel = ToggleTweakUi.MakeLabel(hint, null, null, true, null, null, null, 4f, 4f, 4f);
                hintLabel.style.flexShrink = 0;
                root.Add(hintLabel);
            }

            searchField = new ToolbarSearchField();
            ToggleTweakUi.Margin(searchField, 4, 0, 4, 0);
            searchField.style.flexShrink = 0;
            searchField.RegisterValueChangedCallback(e =>
            {
                if (closing)
                    return;
                searchText = e.newValue ?? string.Empty;
                Flatten();
                list.RefreshItems();
                SetStatus(visible.Count == 0 ? "Nothing matches the search." : string.Empty);
            });
            root.Add(searchField);

            list = new ListView();
            list.fixedItemHeight = RowHeight;
            list.selectionType = SelectionType.None;
            list.makeItem = MakeRow;
            list.bindItem = BindRow;
            list.itemsSource = visible;
            ToggleTweakUi.Flex(list, 1, 1);
            list.style.flexBasis = 0;
            list.style.minHeight = 160;
            list.style.borderTopWidth = 1;
            list.style.borderBottomWidth = 1;
            list.style.borderLeftWidth = 1;
            list.style.borderRightWidth = 1;
            Color line = ToggleTweakStyle.ListBorder;
            list.style.borderTopColor = line;
            list.style.borderBottomColor = line;
            list.style.borderLeftColor = line;
            list.style.borderRightColor = line;
            root.Add(list);

            statusLabel = ToggleTweakUi.MakeLabel(string.Empty, Grey, null, true, null, null, 10f, 2f, 2f, 3f);
            statusLabel.style.flexShrink = 0;
            root.Add(statusLabel);

            // Bottom block (both footer lines): never shrinks, so the list gives way and the buttons stay fully visible.
            var bottom = new VisualElement();
            bottom.style.flexShrink = 0;
            bottom.style.marginBottom = 2;
            root.Add(bottom);

            // Footer line 1: All / None / Use Selection and the count.
            var tools = new VisualElement();
            ToggleTweakUi.Row(tools);
            tools.style.marginTop = 4;
            tools.style.flexShrink = 0;
            tools.style.minHeight = 22;
            // All / None only when the list has no group boxes: a group's box checks its rows then (STYLE.md "Pick lists").
            if (!HasGroupBoxes(roots))
            {
                tools.Add(ToggleTweakUi.MakeSmallButton("All", "Check every row shown. Rows already added stay.", TickVisible));
                tools.Add(ToggleTweakUi.MakeSmallButton("None", "Uncheck every row that is shown.", UntickVisible));
            }
            tools.Add(ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Use Selection", "Check what is selected in the Hierarchy now.", UseSelection), "crosshair", "Use Selection"));
            countLabel = ToggleTweakUi.MakeLabel(string.Empty, Grey, null, false, null, null, null, 8f);
            countLabel.style.flexGrow = 1;
            countLabel.style.unityTextAlign = TextAnchor.MiddleRight;
            tools.Add(countLabel);
            bottom.Add(tools);

            // Footer line 2: kind options (slot) and Add / Cancel.
            var footer = new VisualElement();
            ToggleTweakUi.Row(footer);
            footer.style.marginTop = 4;
            footer.style.flexShrink = 0;
            footer.style.minHeight = 24;
            var slot = new VisualElement();
            ToggleTweakUi.Flex(slot, 1, 1);
            ToggleTweakUi.Row(slot);
            footer.Add(slot);
            if (buildFooterSlot != null)
                buildFooterSlot(slot);

            addButton = ToggleTweakUi.MakeSmallButton("Add", "Add the checked rows to the card (one Undo step).", OnAddClicked);
            addButton.style.minWidth = 70;
            ToggleTweakUi.StyleApplyButton(addButton);
            footer.Add(addButton);
            var cancel = ToggleTweakUi.MakeSmallButton("Cancel", "Close without adding anything.", () => Close());
            cancel.style.minWidth = 70;
            footer.Add(cancel);
            bottom.Add(footer);

            UpdateCount();

            // Close when the avatar or the project data changed (the picks would not fit any more).
            if (stillValid != null)
                root.schedule.Execute(CheckStillValid).Every(500);
            // Rows the card got or lost since the window opened (main window edit, Undo) follow (audit POP-8).
            root.schedule.Execute(RefreshAdded).Every(500);

            // Focus the search field: typing searches at once, and Esc reaches the window (a key press needs a focused
            // element to be sent into the window).
            searchField.schedule.Execute(() =>
            {
                if (!closing && searchField != null)
                    searchField.Focus();
            });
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

        private void RefreshAdded()
        {
            if (closing || list == null)
                return;
            bool changed = false;
            foreach (MultiPickItem item in all)
            {
                if (item.isGroup || item.addedNow == null)
                    continue;
                bool now;
                try { now = item.addedNow(); }
                catch (Exception) { continue; }
                if (now == item.alreadyAdded)
                    continue;
                item.alreadyAdded = now;
                if (now)
                    item.isChecked = false;
                changed = true;
            }
            if (!changed)
                return;
            list.RefreshItems();
            UpdateCount();
        }

        private static VisualElement MakeNote(string text, bool warning)
        {
            return ToggleTweakUi.MakeNoteBox(text, warning);
        }

        // ------------------------------------------------------------------ rows

        // A search with only spaces counts as no search.
        private bool Searching { get { return !string.IsNullOrEmpty(searchText) && searchText.Trim().Length > 0; } }

        // A row that cannot change: already in the toggle (a group: all its rows are).
        private static bool IsLocked(MultiPickItem item)
        {
            if (!item.isGroup)
                return item.alreadyAdded;
            foreach (MultiPickItem child in item.Leaves())
                if (!child.alreadyAdded)
                    return false;
            return true;
        }

        // The row shapes by root, so a rebind can set the indent again (SetPickLevel).
        private readonly Dictionary<VisualElement, ToggleTweakUi.PickRow> pickRows = new Dictionary<VisualElement, ToggleTweakUi.PickRow>();

        private VisualElement MakeRow()
        {
            // Pick list (STYLE.md): indent, fold slot, box, name; ToggleTweakUi.MakePickRow builds the shape.
            ToggleTweakUi.PickRow pick = ToggleTweakUi.MakePickRow(0, true);
            VisualElement row = pick.Root;
            pickRows[row] = pick;
            pick.Indent.name = "indent";

            Button fold = ToggleTweakUi.MakeFoldButton(true, () => OnFoldClicked(row));
            fold.name = "fold";
            fold.style.height = 18;
            fold.style.marginTop = 0;
            fold.style.marginBottom = 0;
            pick.Fold.Add(fold);

            Toggle check = pick.Box;
            check.name = "check";
            // The change callback is set in BindRow (ToggleTweakUi.OnGroupBox), once per bound item.

            // A click on the text ticks the row too.
            EventCallback<ClickEvent> clickText = e =>
            {
                var clicked = row.userData as MultiPickItem;
                if (closing || clicked == null || IsLocked(clicked))
                    return;
                check.value = !check.value;
            };

            Label label = pick.Name;
            label.name = "label";
            label.style.flexShrink = 1;
            label.style.flexGrow = 1;
            label.style.minWidth = NameMinWidth;
            ToggleTweakUi.Ellipsis(label, true);
            label.RegisterCallback(clickText);

            var detail = new Label();
            detail.name = "detail";
            detail.style.flexShrink = 0;
            detail.style.maxWidth = Length.Percent(50);
            detail.style.unityTextAlign = TextAnchor.MiddleRight;
            ToggleTweakUi.Ellipsis(detail, true);
            detail.style.marginLeft = 6;
            detail.style.fontSize = 10;
            detail.style.color = Grey;
            detail.style.overflow = Overflow.Hidden;
            detail.RegisterCallback(clickText);
            row.Add(detail);
            return row;
        }

        private void BindRow(VisualElement row, int index)
        {
            if (index < 0 || index >= visible.Count)
                return;
            MultiPickItem item = visible[index];
            row.userData = item;

            int level = Searching ? 0 : item.depth;
            if (pickRows.TryGetValue(row, out ToggleTweakUi.PickRow pick))
                ToggleTweakUi.SetPickLevel(pick, level);

            Button fold = row.Q<Button>("fold");
            bool hasChildren = !Searching && item.children.Count > 0;
            fold.style.visibility = hasChildren ? Visibility.Visible : Visibility.Hidden;
            if (hasChildren)
                ToggleTweakUi.SetFoldState(fold, !item.expanded);

            bool locked = IsLocked(item);
            int ticked = 0;
            int total = 0;
            if (item.isGroup)
                foreach (MultiPickItem child in item.Leaves())
                {
                    total++;
                    if (child.isChecked && !child.alreadyAdded)
                        ticked++;
                }

            Toggle check = row.Q<Toggle>("check");
            if (item.isGroup)
            {
                // [x] all, [-] some (a click then checks all: the value is false, so the click sends true), [ ] none.
                ToggleTweakUi.SetGroupBox(check, ticked + CountAdded(item), total);
                if (locked)
                    check.SetValueWithoutNotify(true);
            }
            else
            {
                check.SetValueWithoutNotify(item.isChecked || item.alreadyAdded);
                check.showMixedValue = false;
            }
            check.SetEnabled(!locked);
            // One callback per bind, for group and leaf rows (a rebound row never keeps the old one). A click on [ ] / [-]
            // sends true, on [x] false: that rule lives in OnGroupBox.
            ToggleTweakUi.OnGroupBox(check, on => OnCheckChanged(item, on));

            Label label = row.Q<Label>("label");
            label.text = item.label;
            label.tooltip = locked ? item.label + ": already in this toggle." : item.label;
            if (locked)
                label.style.color = Grey;
            else
                label.style.color = StyleKeyword.Null;

            string detailText = Searching ? JoinNonEmpty(PathOf(item), item.detail) : item.detail;
            if (item.isGroup)
            {
                if (locked)
                    detailText = JoinNonEmpty(detailText, "(all already added)");
                else if (ticked > 0)
                    detailText = JoinNonEmpty(detailText, ticked + " of " + total + " checked");
            }
            else if (item.alreadyAdded)
                detailText = JoinNonEmpty(detailText, "(already added)");
            row.Q<Label>("detail").text = detailText ?? string.Empty;
            row.tooltip = locked ? "Already in this toggle." : string.Empty;
        }

        private static int CountAdded(MultiPickItem group)
        {
            int added = 0;
            foreach (MultiPickItem child in group.Leaves())
                if (child.alreadyAdded)
                    added++;
            return added;
        }

        private static string JoinNonEmpty(string a, string b)
        {
            if (string.IsNullOrEmpty(a))
                return b;
            if (string.IsNullOrEmpty(b))
                return a;
            return a + "  " + b;
        }

        private static string PathOf(MultiPickItem item)
        {
            var names = new List<string>();
            for (MultiPickItem p = item.parent; p != null; p = p.parent)
                names.Insert(0, p.label);
            return string.Join("/", names.ToArray());
        }

        private void OnFoldClicked(VisualElement row)
        {
            var item = row.userData as MultiPickItem;
            if (closing || item == null)
                return;
            item.expanded = !item.expanded;
            Flatten();
            list.RefreshItems();
        }

        private void OnCheckChanged(MultiPickItem item, bool value)
        {
            if (closing || item == null)
                return;
            if (!ApplyCheck(item, value))
                return;
            if (item.isGroup || (item.parent != null && item.parent.isGroup))
                list.RefreshItems();
            UpdateCount();
        }

        // Sets the check of a row: a group sets every row that is not already added, a leaf sets itself. A locked row
        // (already added) is left alone. Returns false when nothing was changed.
        internal static bool ApplyCheck(MultiPickItem item, bool value)
        {
            if (item == null || IsLocked(item))
                return false;
            if (item.isGroup)
            {
                foreach (MultiPickItem child in item.Leaves())
                    if (!child.alreadyAdded)
                        child.isChecked = value;
            }
            else
                item.isChecked = value;
            return true;
        }

        // ------------------------------------------------------------------ data

        private void IndexItems()
        {
            all.Clear();
            if (roots == null)
                return;
            var stack = new Stack<MultiPickItem>();
            for (int i = roots.Count - 1; i >= 0; i--)
                stack.Push(roots[i]);
            while (stack.Count > 0)
            {
                MultiPickItem item = stack.Pop();
                all.Add(item);
                for (int i = item.children.Count - 1; i >= 0; i--)
                    stack.Push(item.children[i]);
            }
        }

        // The rows that are shown: the tree (open folds) or, in a search, a flat list of the matches
        // (group rows are not listed: a row matches by its own name or by the name of its group).
        private void Flatten()
        {
            visible.Clear();
            if (roots == null)
                return;
            if (Searching)
            {
                string needle = searchText.Trim().ToLowerInvariant();
                foreach (MultiPickItem item in all)
                {
                    if (item.isGroup)
                        continue;
                    bool match = Contains(item.label, needle) ||
                                 (item.parent != null && item.parent.isGroup && Contains(item.parent.label, needle));
                    if (match)
                        visible.Add(item);
                }
                return;
            }
            foreach (MultiPickItem rootItem in roots)
                AddVisible(rootItem);
        }

        private static bool Contains(string text, string lowerNeedle)
        {
            return text != null && text.ToLowerInvariant().Contains(lowerNeedle);
        }

        private void AddVisible(MultiPickItem item)
        {
            visible.Add(item);
            if (!item.expanded)
                return;
            foreach (MultiPickItem child in item.children)
                AddVisible(child);
        }

        private void SetStatus(string text)
        {
            if (statusLabel != null)
                statusLabel.text = text ?? string.Empty;
        }

        private void UpdateCount()
        {
            if (closing || countLabel == null)
                return;
            int selected = 0;
            int already = 0;
            foreach (MultiPickItem item in all)
            {
                if (item.isGroup)
                    continue;
                if (item.alreadyAdded)
                    already++;
                else if (item.isChecked)
                    selected++;
            }
            countLabel.text = selected + " checked" + (already > 0 ? ", " + already + " already added" : string.Empty);
            addButton.text = selected > 0 ? "Add " + selected : "Add";
            addButton.SetEnabled(selected > 0);
        }

        // ------------------------------------------------------------------ buttons

        // True when any row of the tree is a group row (it has a group box).
        internal static bool HasGroupBoxes(IEnumerable<MultiPickItem> items)
        {
            return items != null && items.Any(i => i.isGroup || HasGroupBoxes(i.children));
        }

        private void TickVisible() { SetVisibleChecked(true); }

        private void UntickVisible() { SetVisibleChecked(false); }

        // A shown row is set; a shown group row sets all the rows of its group (also the folded ones).
        private void SetVisibleChecked(bool value)
        {
            if (closing)
                return;
            foreach (MultiPickItem item in visible)
            {
                if (item.isGroup)
                {
                    foreach (MultiPickItem child in item.Leaves())
                        if (!child.alreadyAdded)
                            child.isChecked = value;
                }
                else if (!item.alreadyAdded)
                    item.isChecked = value;
            }
            list.RefreshItems();
            UpdateCount();
        }

        // Ticks the objects (or the objects of the components) that are selected in the Hierarchy.
        private void UseSelection()
        {
            if (closing)
                return;
            var selection = new HashSet<GameObject>(Selection.gameObjects);
            MultiPickItem first = null;
            int hits = 0;
            foreach (MultiPickItem item in all)
            {
                if (item.isGroup || item.alreadyAdded || !InSelection(item.payload, selection))
                    continue;
                item.isChecked = true;
                hits++;
                if (first == null)
                    first = item;
                for (MultiPickItem p = item.parent; p != null; p = p.parent)
                    p.expanded = true;
            }
            if (hits > 0 && Searching)
            {
                searchText = string.Empty;
                searchField.SetValueWithoutNotify(string.Empty);
            }
            Flatten();
            list.RefreshItems();
            UpdateCount();
            SetStatus(hits > 0 ? hits + " checked from the Hierarchy selection." : "Nothing in the Hierarchy selection fits this list. Select objects of the avatar in the Hierarchy first.");
            if (first != null)
            {
                int index = visible.IndexOf(first);
                if (index >= 0)
                    list.ScrollToItem(index);
            }
        }

        private static bool InSelection(object payload, HashSet<GameObject> selection)
        {
            var go = payload as GameObject;
            if (go != null)
                return selection.Contains(go);
            var component = payload as Component;
            return component != null && selection.Contains(component.gameObject);
        }

        private void OnAddClicked()
        {
            if (closing)
                return;
            List<MultiPickItem> picked = all.Where(i => !i.isGroup && i.isChecked && !i.alreadyAdded).ToList();
            if (picked.Count == 0)
                return;
            Action<List<MultiPickItem>> callback = onAdd;
            closing = true;
            Close();
            callback(picked);
        }
    }

    // The size of a multi-pick window: min 480 x 700, first size 560 wide and 85% of the main window height (at least
    // the minimum); the last size is kept in EditorPrefs under a versioned key (an old saved size is never read).
    internal static class PickWindowSize
    {
        internal static readonly Vector2 Min = new Vector2(480f, 700f);

        internal static Vector2 Start(string key, float mainHeight, Vector2 min)
        {
            float w = Mathf.Max(min.x, EditorPrefs.GetFloat(key + ".w", 560f));
            float h = Mathf.Max(min.y, EditorPrefs.GetFloat(key + ".h", Mathf.Round(mainHeight * 0.85f)));
            return new Vector2(w, h);
        }

        internal static void Save(string key, Rect position)
        {
            if (position.width <= 0f || position.height <= 0f)
                return;
            EditorPrefs.SetFloat(key + ".w", position.width);
            EditorPrefs.SetFloat(key + ".h", position.height);
        }
    }
}

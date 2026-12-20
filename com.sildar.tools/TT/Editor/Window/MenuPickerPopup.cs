using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The menu picker popup (choose a menu / group from a foldable tree; single or multi pick): MenuPickerPopup.Show, ShowMulti.

    // One menu in the menu picker tree. A menu with children is a foldable group.
    internal class MenuPickerNode
    {
        public string id;
        public string name;
        public bool allowed;
        // Toggle mode: a leaf (isToggle) is a toggle row; a node with children is a menu group.
        // reason != null = the row is shown greyed and cannot be clicked; the reason is its tooltip.
        public bool isToggle;
        public string reason;
        public List<MenuPickerNode> children = new List<MenuPickerNode>();

        // Multi pick: the ids a group box ticks (every menu under the node, the node itself and its "(this menu)" row included, that can be chosen).
        // search (not empty): only the menus whose name matches it, the rows the picker shows while searching.
        public static void CollectPickable(MenuPickerNode node, List<string> ids, string search = null)
        {
            bool shown = string.IsNullOrEmpty(search) || (node.name ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
            if (shown && node.allowed && !string.IsNullOrEmpty(node.id))
                ids.Add(node.id);
            foreach (MenuPickerNode child in node.children)
                CollectPickable(child, ids, search);
        }

        // How many of the node's pickable menus are chosen (on) of how many there are (total): feeds ToggleTweakUi.SetGroupBox.
        public static void CountChosen(MenuPickerNode node, ICollection<string> chosen, out int on, out int total, string search = null)
        {
            var ids = new List<string>();
            CollectPickable(node, ids, search);
            total = ids.Count;
            on = ids.Count(chosen.Contains);
        }
    }

    // The menu picker window. It looks like the property picker (PropertyPickerPopup): a Search field,
    // arrow foldouts, light rows, and a bold row with a blue bar for the chosen menu.
    internal class MenuPickerPopup : EditorWindow
    {
        private const float PopupWidth = 320f;
        private const float PopupHeight = 380f;

        private List<MenuPickerNode> tops;
        private List<string> missing;
        private bool hasRoot;
        private string current;
        private Action<string> onPick;
        // Multi-select mode: every menu row has a checkbox and the popup stays open.
        private bool multi;
        private HashSet<string> chosen;
        // Returns false when the change was refused (the data is gone): the row then keeps its old tick (audit POP-12).
        private Func<string, bool, bool> onToggle;
        private Action onClosed;
        private HashSet<string> openIds;
        private TextField search;
        // Multi mode: one redraw of every row box and group box (rebuilt by Fill).
        private readonly List<Action> refreshers = new List<Action>();
        private ScrollView scroll;
        // Toggle mode: the tree holds menu groups and toggle rows (single select). noneLabel = text of an optional first row with an empty ID.
        private bool toggleMode;
        private string noneLabel;

        // Toggle picker: groups follow the menu hierarchy, toggle rows are the choices. Click = onPick(toggle id), then the popup closes.
        public static void ShowToggles(Rect rect, List<MenuPickerNode> tops, string noneLabel, string current, Action<string> onPick)
        {
            MenuPickerPopup popup = Open(rect);
            popup.toggleMode = true;
            popup.tops = tops;
            popup.missing = new List<string>();
            popup.hasRoot = false;
            popup.noneLabel = noneLabel;
            popup.current = current ?? "";
            popup.onPick = onPick;
            popup.openIds = new HashSet<string>();
            foreach (MenuPickerNode node in tops)
                popup.MarkPath(node, popup.openIds);
            popup.Build();
        }

        public static void Show(Rect rect, List<MenuPickerNode> tops, List<string> missing, bool hasRoot, string current, Action<string> onPick)
        {
            MenuPickerPopup popup = Open(rect);
            popup.tops = tops;
            popup.missing = missing;
            popup.hasRoot = hasRoot;
            popup.current = current ?? "";
            popup.onPick = onPick;
            popup.openIds = new HashSet<string>();
            foreach (MenuPickerNode node in tops)
                popup.MarkPath(node, popup.openIds);
            popup.Build();
        }

        // Multi-select: rows with checkboxes for the chosen menus; onToggle(id, nowChosen) runs at once and the popup stays open.
        public static void ShowMulti(Rect rect, List<MenuPickerNode> tops, HashSet<string> chosen, Func<string, bool, bool> onToggle, Action onClosed = null)
        {
            MenuPickerPopup popup = Open(rect);
            popup.onClosed = onClosed;
            popup.tops = tops;
            popup.missing = new List<string>();
            popup.hasRoot = false;
            popup.current = "";
            popup.multi = true;
            popup.chosen = chosen;
            popup.onToggle = onToggle;
            popup.openIds = new HashSet<string>();
            foreach (MenuPickerNode node in tops)
                popup.MarkPath(node, popup.openIds);
            popup.Build();
        }

        // After a script reload the delegates are gone and a click would do nothing: close one tick later (Open() / Show() set
        // them right after CreateInstance, which runs OnEnable).
        private void OnEnable()
        {
            EditorApplication.delayCall += () =>
            {
                if (this != null && onPick == null && onToggle == null)
                    Close();
            };
        }

        // Multi-select: runs once when the popup closes (for a single redraw of the caller).
        private void OnDestroy()
        {
            Action closed = onClosed;
            onClosed = null;
            if (closed != null)
                closed();
        }

        private static MenuPickerPopup Open(Rect rect)
        {
            EditorWindow host = focusedWindow != null ? focusedWindow : mouseOverWindow;
            var screen = host != null ? new Rect(host.position.position + rect.position, rect.size) : rect;
            MenuPickerPopup popup = CreateInstance<MenuPickerPopup>();
            popup.titleContent = new GUIContent("Menus");
            popup.ShowAsDropDown(screen, new Vector2(PopupWidth, PopupHeight));
            return popup;
        }

        private bool IsOn(string id)
        {
            if (multi)
                return chosen.Contains(id);
            return id == current;
        }

        // Adds the menus on the way to the chosen menu (the chosen menu too when it has sub-menus).
        private bool MarkPath(MenuPickerNode node, HashSet<string> open)
        {
            bool found = !string.IsNullOrEmpty(node.id) && IsOn(node.id);
            foreach (MenuPickerNode child in node.children)
                if (MarkPath(child, open))
                    found = true;
            if (found && node.children.Count > 0)
                open.Add(node.id);
            return found;
        }

        private void Build()
        {
            search = new TextField("Search") { value = "" };
            search.labelElement.style.minWidth = 46f;
            search.labelElement.style.width = 46f;
            search.style.marginBottom = 3f;
            search.RegisterValueChangedCallback(evt => Fill());
            scroll = new ScrollView(ScrollViewMode.Vertical);
            ToggleTweakUi.Flex(scroll, 1f, 1f);

            VisualElement root = rootVisualElement;
            ToggleTweakUi.Margin(root, 6f);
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
            root.Add(search);
            root.Add(scroll);
            Fill();
            search.schedule.Execute(() => search.Focus()).ExecuteLater(50);
        }

        // The search the rows are drawn for (the group box counts and ticks only these rows).
        private string searchText => (search != null ? search.value ?? "" : "").Trim();

        private static bool Matches(string name, string text)
        {
            return (name ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // True when the menu or one of its sub-menus matches the search text.
        private static bool AnyMatch(MenuPickerNode node, string text)
        {
            if (Matches(node.name, text))
                return true;
            return node.children.Any(child => AnyMatch(child, text));
        }

        private void Fill()
        {
            scroll.Clear();
            refreshers.Clear();
            string text = (search.value ?? "").Trim();
            bool searching = text.Length > 0;
            if (toggleMode)
            {
                FillToggles(text, searching);
                return;
            }
            int rows = 0;

            if (hasRoot && (!searching || Matches("Root menu", text)))
            {
                scroll.Add(MakeRow("Root menu", "", true, 0));
                rows++;
            }
            foreach (MenuPickerNode node in tops)
            {
                if (searching && !AnyMatch(node, text))
                    continue;
                scroll.Add(MakeNode(node, text, searching, 0));
                rows++;
            }
            foreach (string id in missing)
            {
                if (searching && !Matches("(missing menu)", text))
                    continue;
                scroll.Add(MakeRow("(missing menu)", id, true, 0));
                rows++;
            }
            if (searching && rows == 0)
                scroll.Add(PickerLevelStyle.MakeNote("Nothing contains '" + text + "'"));
        }

        // ---- toggle mode

        // True when a toggle under the node matches the search text (menus are kept only on the path).
        private static bool AnyToggleMatch(MenuPickerNode node, string text)
        {
            if (node.isToggle)
                return Matches(node.name, text);
            return node.children.Any(child => AnyToggleMatch(child, text));
        }

        private void FillToggles(string text, bool searching)
        {
            int rows = 0;
            if (noneLabel != null && (!searching || Matches(noneLabel, text)))
            {
                scroll.Add(MakeRow(noneLabel, "", true, 0));
                rows++;
            }
            foreach (MenuPickerNode node in tops)
            {
                if (searching && !AnyToggleMatch(node, text))
                    continue;
                scroll.Add(MakeToggleNode(node, text, searching, 0));
                rows++;
            }
            if (searching && rows == 0)
                scroll.Add(PickerLevelStyle.MakeNote("Nothing contains '" + text + "'"));
        }

        private VisualElement MakeToggleNode(MenuPickerNode node, string text, bool searching, int level)
        {
            if (node.isToggle)
                return MakeRow(node.name, node.id, node.reason == null, level, node.reason);

            // Search ignores the fold state: groups with matches are open.
            var fold = new Foldout { text = node.name, value = searching || openIds.Contains(node.id) };
            PickerLevelStyle.StyleFold(fold, level);
            foreach (MenuPickerNode child in node.children)
            {
                if (searching && !AnyToggleMatch(child, text))
                    continue;
                fold.Add(MakeToggleNode(child, text, searching, level + 1));
            }
            return fold;
        }

        // Row background per menu level: 0.12 grey (the menu bar tone) at level 0, +0.03 per level, capped at level 5 (0.27).
        private static Color LevelColor(int level, float extra)
        {
            return PickerLevelStyle.LevelColor(level, extra);
        }

        private VisualElement MakeNode(MenuPickerNode node, string text, bool searching, int level)
        {
            if (node.children.Count == 0)
                return MakeRow(node.name, node.id, node.allowed, level);

            // Search ignores the fold state: groups with matches are open.
            var fold = new Foldout { text = node.name, value = searching || openIds.Contains(node.id) };
            PickerLevelStyle.StyleFold(fold, level);
            if (multi)
                AddGroupBox(fold, node);
            bool selfMatch = !searching || Matches(node.name, text);
            if (node.allowed && selfMatch)
                fold.Add(MakeRow(node.name + " (this menu)", node.id, true, level + 1));
            foreach (MenuPickerNode child in node.children)
            {
                if (searching && !AnyMatch(child, text))
                    continue;
                fold.Add(MakeNode(child, text, searching, level + 1));
            }
            return fold;
        }

        // Multi mode: a group box left of the group's name, [x] all / [-] some / [ ] none of the menus in the group.
        // A click on [ ] / [-] ticks all, on [x] unticks all (ToggleTweakUi.OnGroupBox); it never folds the group.
        private void AddGroupBox(Foldout fold, MenuPickerNode node)
        {
            Toggle header = fold.Q<Toggle>();
            if (header == null)
                return;
            Toggle box = ToggleTweakUi.MakePickBox(false);
            box.name = "group-box";
            // The header Toggle holds one input element (arrow + name): the box goes between the arrow and the name.
            VisualElement input = header.childCount > 0 ? header[0] : header;
            input.Insert(Mathf.Min(1, input.childCount), box);
            box.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            box.RegisterCallback<PointerUpEvent>(evt => evt.StopPropagation());
            box.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());
            Action show = () =>
            {
                CountChosenOf(node, out int on, out int total);
                ToggleTweakUi.SetGroupBox(box, on, total);
            };
            ToggleTweakUi.OnGroupBox(box, now =>
            {
                var ids = new List<string>();
                MenuPickerNode.CollectPickable(node, ids, searchText);
                foreach (string id in ids)
                {
                    if (chosen.Contains(id) == now || !onToggle(id, now))
                        continue;
                    if (now)
                        chosen.Add(id);
                    else
                        chosen.Remove(id);
                }
                RefreshAll();
            });
            refreshers.Add(show);
            show();
        }

        private void CountChosenOf(MenuPickerNode node, out int on, out int total)
        {
            MenuPickerNode.CountChosen(node, chosen, out on, out total, searchText);
        }

        private void RefreshAll()
        {
            foreach (Action refresh in refreshers)
                refresh();
        }

        private VisualElement MakeRow(string display, string id, bool selectable, int level, string tip = null)
        {
            if (multi && selectable)
                return MakeCheckRow(display, id, level);
            bool on = id == current;
            var row = new Label(display);
            row.tooltip = string.IsNullOrEmpty(tip) ? display : tip;
            PickerLevelStyle.StyleRow(row, level, on, selectable, () =>
            {
                Close();
                onPick(id);
            });
            return row;
        }

        // Multi-select row: name + checkbox (box at the right end). A click on the row toggles the menu and the popup stays open.
        private VisualElement MakeCheckRow(string display, string id, int level)
        {
            var row = new VisualElement();
            row.tooltip = display;
            ToggleTweakUi.Row(row);
            row.style.minHeight = 20f;
            row.style.paddingLeft = PickerLevelStyle.PickerIndent(level);
            row.style.backgroundColor = LevelColor(level, 0f);
            row.style.borderLeftWidth = 3f;

            var label = new Label(display);
            label.pickingMode = PickingMode.Ignore;
            ToggleTweakUi.Flex(label, 1f, 1f);
            label.style.minWidth = 0f;
            label.style.unityTextAlign = TextAnchor.MiddleLeft;
            ToggleTweakUi.Ellipsis(label, true);

            // Pick list (STYLE.md): box, then name.
            Toggle box = ToggleTweakUi.MakePickBox(false);
            // Clicks go to the row, so the box and the row never toggle twice.
            box.pickingMode = PickingMode.Ignore;
            box.Query<VisualElement>().ForEach(child => child.pickingMode = PickingMode.Ignore);
            row.Add(box);
            row.Add(label);

            Action show = () =>
            {
                bool on = chosen.Contains(id);
                box.SetValueWithoutNotify(on);
                row.style.borderLeftColor = on ? ToggleTweakStyle.Blue : ToggleTweakStyle.Transparent;
                label.style.unityFontStyleAndWeight = on ? FontStyle.Bold : FontStyle.Normal;
            };
            show();
            refreshers.Add(show);
            row.RegisterCallback<MouseEnterEvent>(evt => row.style.backgroundColor = LevelColor(level, 0.08f));
            row.RegisterCallback<MouseLeaveEvent>(evt => row.style.backgroundColor = LevelColor(level, 0f));
            row.RegisterCallback<ClickEvent>(evt =>
            {
                bool now = !chosen.Contains(id);
                if (!onToggle(id, now))
                    return;
                if (now)
                    chosen.Add(id);
                else
                    chosen.Remove(id);
                RefreshAll();
            });
            return row;
        }
    }
}

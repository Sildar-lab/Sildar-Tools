using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The shared menu picker: a button that shows the path of the chosen menu and opens a popup list in the style of the material property picker.
    // Used by the small parent-name button of toggles, presets and menus.
    public partial class ToggleTweakWindow
    {
        // The name of a menu for the parent-name button. Empty ID = the avatar's main menu name (or "Root menu").
        private string GetMenuNameText(string groupId)
        {
            if (string.IsNullOrEmpty(groupId))
                return RootMenuTitle();
            ToggleGroup group = GameObjectToggleBuilder.FindGroup(projectData, groupId);
            if (group == null)
                return "(missing menu)";
            return string.IsNullOrEmpty(group.groupName) ? "(no name)" : group.groupName;
        }

        // The tree of the menu list: the allowed menus, with their parent menus as groups.
        private List<MenuPickerNode> BuildMenuPickerTree(List<string> choices, out List<string> missing)
        {
            var allowedIds = new HashSet<string>(choices.Where(c => !string.IsNullOrEmpty(c)));
            var nodes = new Dictionary<string, MenuPickerNode>();
            var top = new List<MenuPickerNode>();

            foreach (ToggleGroup g in projectData.groups)
            {
                if (g == null || !allowedIds.Contains(g.Id))
                    continue;
                // Walk up: make a node for the menu and for each parent menu (the chain stops at a cycle).
                var chain = new List<ToggleGroup>();
                var seen = new HashSet<string>();
                ToggleGroup c = g;
                while (c != null && seen.Add(c.Id))
                {
                    chain.Add(c);
                    c = string.IsNullOrEmpty(c.parentGroupId) ? null : GameObjectToggleBuilder.FindGroup(projectData, c.parentGroupId);
                }
                var isNew = new List<bool>();
                foreach (ToggleGroup member in chain)
                {
                    bool fresh = !nodes.ContainsKey(member.Id);
                    isNew.Add(fresh);
                    if (fresh)
                        nodes[member.Id] = new MenuPickerNode { id = member.Id, name = member.groupName ?? "", allowed = allowedIds.Contains(member.Id) };
                }
                for (int i = 0; i < chain.Count; i++)
                {
                    if (!isNew[i])
                        break;
                    MenuPickerNode node = nodes[chain[i].Id];
                    if (i + 1 < chain.Count)
                        nodes[chain[i + 1].Id].children.Add(node);
                    else
                        top.Add(node);
                }
            }

            // A chosen menu that no longer exists stays in the list (like the old popup).
            missing = new List<string>();
            foreach (string id in allowedIds)
                if (GameObjectToggleBuilder.FindGroup(projectData, id) == null)
                    missing.Add(id);
            return top;
        }

        // The look of the picker button (text + arrow), shared by the menu picker and the toggle picker.
        private Button MakePickerButton(out Label text)
        {
            var button = new Button();
            button.ClearClassList();
            button.AddToClassList("unity-base-field__input");
            button.AddToClassList("unity-base-popup-field__input");
            button.AddToClassList("unity-popup-field__input");
            ToggleTweakUi.Row(button);
            button.style.justifyContent = Justify.FlexStart;
            button.style.minHeight = 18;
            button.style.marginTop = 1;
            button.style.marginBottom = 1;
            ToggleTweakUi.Pad(button, 0, 2, 0, 4);
            button.style.backgroundColor = ToggleTweakStyle.FieldBg;
            button.style.borderTopWidth = 1;
            button.style.borderBottomWidth = 1;
            button.style.borderLeftWidth = 1;
            button.style.borderRightWidth = 1;
            Color border = ToggleTweakStyle.FieldBorder;
            button.style.borderTopColor = border;
            button.style.borderBottomColor = border;
            button.style.borderLeftColor = border;
            button.style.borderRightColor = border;
            button.style.borderTopLeftRadius = 3;
            button.style.borderTopRightRadius = 3;
            button.style.borderBottomLeftRadius = 3;
            button.style.borderBottomRightRadius = 3;

            text = new Label();
            ToggleTweakUi.Flex(text, 1, 1);
            text.style.minWidth = 0;
            text.style.flexBasis = 0;
            text.style.color = ToggleTweakStyle.FieldText;
            text.style.marginLeft = 0;
            text.style.marginRight = 0;
            text.style.unityTextAlign = TextAnchor.MiddleLeft;
            ToggleTweakUi.Ellipsis(text, true);
            button.Add(text);

            AddPickerArrow(button, 13, 14, 2);
            return button;
        }

        // The small drop-down arrow at the right end of a picker button (size and left margin differ per style).
        private static void AddPickerArrow(Button button, float size, float height, float marginLeft)
        {
            var arrow = new VisualElement();
            arrow.AddToClassList("unity-base-popup-field__arrow");
            ToggleTweakUi.Flex(arrow, 0, 0);
            ToggleTweakUi.Size(arrow, size, height);
            arrow.style.minWidth = size;
            arrow.style.marginLeft = marginLeft;
            arrow.style.marginRight = 0;
            arrow.pickingMode = PickingMode.Ignore;
            button.Add(arrow);
        }

        // The parent-name button: a flat, text-like button that shows only the name of the parent menu and opens the menu picker.
        // getCurrent = the menu ID now; getChoices = the allowed IDs ("" = Root menu);
        // onPick runs with the chosen ID (the handler decides about full menus, Undo and so on). The text is read again after it.
        private VisualElement MakeMenuPicker(Func<string> getCurrent, Func<List<string>> getChoices, Action<string> onPick, float fontSize)
        {
            var button = new Button();
            button.ClearClassList();
            ToggleTweakUi.Row(button);
            button.style.justifyContent = Justify.FlexStart;
            ToggleTweakUi.Flex(button, 0, 1);
            button.style.minWidth = 70f;
            button.style.maxWidth = 150f;
            button.style.minHeight = 16f;
            ToggleTweakUi.Margin(button, 0);
            ToggleTweakUi.Pad(button, 0, 0, 0, 2);
            button.style.borderTopWidth = 0;
            button.style.borderBottomWidth = 0;
            button.style.borderLeftWidth = 0;
            button.style.borderRightWidth = 0;
            button.style.overflow = Overflow.Hidden;
            Color idle = ToggleTweakStyle.FieldIdle;
            Color hover = ToggleTweakStyle.FieldHover;
            button.style.backgroundColor = idle;
            button.RegisterCallback<MouseEnterEvent>(evt => button.style.backgroundColor = hover);
            button.RegisterCallback<MouseLeaveEvent>(evt => button.style.backgroundColor = idle);

            var text = new Label();
            ToggleTweakUi.Flex(text, 0, 1);
            text.style.minWidth = 0;
            text.style.fontSize = fontSize;
            text.style.color = ToggleTweakStyle.FieldText;
            ToggleTweakUi.Margin(text, 0);
            ToggleTweakUi.Pad(text, 0);
            text.style.unityTextAlign = TextAnchor.MiddleLeft;
            ToggleTweakUi.Ellipsis(text, true);
            button.Add(text);

            AddPickerArrow(button, 12, 12, 1);

            Action refresh = () =>
            {
                string name = GetMenuNameText(getCurrent() ?? "");
                text.text = name;
                button.tooltip = "Parent menu: " + name + ". Click to move.";
            };
            refresh();

            button.clicked += () =>
            {
                List<string> choices = getChoices();
                List<string> missing;
                List<MenuPickerNode> tree = BuildMenuPickerTree(choices, out missing);
                MenuPickerPopup.Show(button.worldBound, tree, missing, choices.Contains(""), getCurrent() ?? "", picked =>
                {
                    // The same value again does nothing.
                    if ((getCurrent() ?? "") == (picked ?? ""))
                        return;
                    onPick(picked ?? "");
                    refresh();
                });
            };
            return button;
        }

        // ---- toggle picker

        private static MenuPickerNode MakeToggleLeaf(string id, Func<string, string> labelOf, Func<string, string> reasonOf)
        {
            return new MenuPickerNode { id = id, name = labelOf(id), isToggle = true, reason = reasonOf != null ? reasonOf(id) : null };
        }

        // The tree of a toggle list: Root menu (the root toggles) first, then the menus with their sub-menus and toggles.
        // Menus without a listed toggle are left out. A listed ID that is no project toggle becomes a row at the end.
        private List<MenuPickerNode> BuildToggleTree(List<string> toggleIds, Func<string, string> labelOf, Func<string, string> reasonOf)
        {
            var wanted = new HashSet<string>(toggleIds.Where(i => !string.IsNullOrEmpty(i)));
            var placed = new HashSet<string>();
            var visited = new HashSet<string>();
            var tops = new List<MenuPickerNode>();

            var rootNode = new MenuPickerNode { id = "__root_menu__", name = "Root menu" };
            foreach (ToggleConfiguration toggle in projectData.toggles)
            {
                if (toggle == null || !wanted.Contains(toggle.Id))
                    continue;
                bool inRoot = string.IsNullOrEmpty(toggle.groupId) || GameObjectToggleBuilder.FindGroup(projectData, toggle.groupId) == null;
                if (inRoot && placed.Add(toggle.Id))
                    rootNode.children.Add(MakeToggleLeaf(toggle.Id, labelOf, reasonOf));
            }
            if (rootNode.children.Count > 0)
                tops.Add(rootNode);

            foreach (ToggleGroup g in projectData.groups)
            {
                if (g == null)
                    continue;
                bool isTop = string.IsNullOrEmpty(g.parentGroupId) || GameObjectToggleBuilder.FindGroup(projectData, g.parentGroupId) == null;
                if (!isTop)
                    continue;
                MenuPickerNode node = BuildToggleGroupNode(g, wanted, placed, visited, labelOf, reasonOf);
                if (node != null)
                    tops.Add(node);
            }

            foreach (string id in toggleIds)
                if (!string.IsNullOrEmpty(id) && placed.Add(id))
                    tops.Add(MakeToggleLeaf(id, labelOf, reasonOf));
            return tops;
        }

        private MenuPickerNode BuildToggleGroupNode(ToggleGroup g, HashSet<string> wanted, HashSet<string> placed, HashSet<string> visited,
            Func<string, string> labelOf, Func<string, string> reasonOf)
        {
            if (!visited.Add(g.Id))
                return null;
            var node = new MenuPickerNode { id = g.Id, name = g.groupName ?? "" };
            foreach (ToggleGroup child in projectData.groups)
            {
                if (child == null || child.parentGroupId != g.Id)
                    continue;
                MenuPickerNode childNode = BuildToggleGroupNode(child, wanted, placed, visited, labelOf, reasonOf);
                if (childNode != null)
                    node.children.Add(childNode);
            }
            foreach (ToggleConfiguration toggle in projectData.toggles)
                if (toggle != null && wanted.Contains(toggle.Id) && toggle.groupId == g.Id && placed.Add(toggle.Id))
                    node.children.Add(MakeToggleLeaf(toggle.Id, labelOf, reasonOf));
            return node.children.Count > 0 ? node : null;
        }

        // A button that shows the chosen toggle (text from labelOf) and opens the toggle picker under it.
        // getIds = the listed toggle IDs; allowNone adds a first row for the empty choice (its text is labelOf of an empty ID);
        // reasonOf(id) not null = the row is shown greyed and cannot be clicked (the reason is its tooltip).
        private VisualElement MakeTogglePicker(string tip, Func<string> getCurrent, Func<List<string>> getIds, Func<string, string> labelOf,
            bool allowNone, Action<string> onPick, Func<string, string> reasonOf = null)
        {
            Label text;
            Button button = MakePickerButton(out text);
            Action refresh = () =>
            {
                string shown = labelOf(getCurrent() ?? "");
                text.text = shown;
                button.tooltip = string.IsNullOrEmpty(tip) ? shown : tip + "\nNow: " + shown;
            };
            refresh();
            button.clicked += () =>
            {
                List<MenuPickerNode> tree = BuildToggleTree(getIds(), labelOf, reasonOf);
                MenuPickerPopup.ShowToggles(button.worldBound, tree, allowNone ? labelOf("") : null, getCurrent() ?? "", picked =>
                {
                    onPick(picked ?? "");
                    refresh();
                });
            };
            return button;
        }

        // Lets a toggle picker button fill the free width of its row and shrink with it.
        private static void StretchPicker(VisualElement picker)
        {
            ToggleTweakUi.Flex(picker, 1, 1);
            picker.style.minWidth = 0;
            picker.style.marginLeft = 0;
        }
    }
}

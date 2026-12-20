using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The Parameters tab, one card (its top - title with the sync bits, bar, chips and filter row - is in ToggleTweakWindowParametersBar.cs):
    // one row for every expression parameter in grey / dark stripes (a picked row tinted blue), with hints, row selection and the
    // Animator only part at the bottom. Edits need Avatar Data; without it the tab is read only. A Toggle Tweak row opens its card; the buttons show the
    // parameters asset in the Project window or the Inspector. Search, sort (menu order, name, cost), group by menu with
    // folds, and owner chips that hide rows (SortParameterRows, GroupParameterRows, ParameterMenuPlaces).
    public partial class ToggleTweakWindow
    {
        private const float ParamOwnerWidth = 92f;
        private const float ParamTypeWidth = 56f;
        private const float ParamDefaultWidth = 56f;
        private const float ParamFlagWidth = 44f;
        private const float ParamBitsWidth = 36f;
        private const float ParamActionWidth = ToggleTweakUi.DeleteWidth;

        private VisualElement BuildParametersTab()
        {
            VisualElement top;
            VisualElement area = ToolWindowChrome.MakeTabArea(out top);
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            VRCExpressionParameters asset = descriptor != null ? descriptor.expressionParameters : null;
            if (asset == null)
            {
                area.Add(top);
                area.Add(MakeEmptyState("Detect or pick an avatar with expression parameters first."));
                return area;
            }

            top.Add(ToggleTweakUi.MakeSmallButton("Open Inspector", "Open the Expression Parameters asset in its own Inspector.",
                () => OpenParametersInspector(asset), 0f));
            Button ping = ToggleTweakUi.MakePingButton(() => asset, "Show the Expression Parameters asset in the Project window.");
            ping.style.marginLeft = 4;
            top.Add(ping);
            area.Add(top);

            HashSet<string> buildTime = ParameterOwners.BuildTimeNames(avatarRoot);
            List<ParameterRow> rows = ParameterRows.Build(projectData, asset, buildTime,
                avatarRoot != null ? AvatarDescriptorUtility.GetFxController(avatarRoot, false) : null);

            paramRows = rows;
            paramPlaces = ParameterMenuPlaces(descriptor.expressionsMenu);
            List<UnityEditor.Animations.AnimatorController> controllers = CleanScanner.AllControllers(descriptor).ToList();
            HashSet<string> unusedNames;
            paramHints = ParameterHints.Find(rows, controllers, descriptor.expressionsMenu, avatarRoot, out unusedNames);
            paramAnimatorOnly = ParameterHints.FindAnimatorOnly(controllers, asset, projectData, buildTime);
            paramLeftover = CleanScanner.FindUnusedFxParameters(projectData, descriptor);
            // With no playable layer controller every parameter outside the menu would look unused: no unused marks then.
            paramUnused = controllers.Count > 0 ? unusedNames : new HashSet<string>();
            paramSelected.IntersectWith(rows.Select(r => ParameterRowKey(projectData, r)));
            // One card: budget, chips and filters, bulk bar, column header and rows; the owner column is dropped when the window is narrow.
            VisualElement listBox = BuildParameterCard(rows);
            listBox.Add(BuildParameterBulkBar());
            ToggleTweakUi.Flex(listBox, 1, 1);
            paramNarrow = false;
            VisualElement header = BuildParameterHeader();
            listBox.Add(header);
            var list = new ScrollView(ScrollViewMode.Vertical);
            list.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            ToggleTweakUi.Flex(list, 1, 1);
            // The rows lose the scrollbar's width: the header loses it too, so the columns stay under their titles.
            list.contentViewport.RegisterCallback<GeometryChangedEvent>(evt =>
                header.style.paddingRight = 4f + Mathf.Max(0f, header.worldBound.xMax - list.contentViewport.worldBound.xMax));
            paramList = list;
            RebuildParameterList();
            listBox.Add(list);
            listBox.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                bool narrow = evt.newRect.width < ParamNarrowWidth;
                if (narrow == paramNarrow)
                    return;
                paramNarrow = narrow;
                DisplayStyle display = narrow ? DisplayStyle.None : DisplayStyle.Flex;
                if (paramHeaderOwner != null)
                    paramHeaderOwner.style.display = display;
                listBox.schedule.Execute(RebuildParameterList);
            });
            area.Add(listBox);
            return area;
        }

        // EditorUtility.OpenPropertyEditor is not documented for 2022.3: probe it, fall back to selecting the asset.
        private static void OpenParametersInspector(Object asset)
        {
            System.Reflection.MethodInfo open = typeof(EditorUtility).GetMethod("OpenPropertyEditor",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static,
                null, new[] { typeof(Object) }, null);
            if (open != null)
                open.Invoke(null, new object[] { asset });
            else
                AssetShow.Show(asset);
        }

        private VisualElement BuildParameterHeader()
        {
            VisualElement header = ParameterRowShell(false, ToggleTweakStyle.HeaderBg);
            header.style.marginTop = 4;
            foreach (VisualElement cell in ParameterCells("Name", "Owner", "Type", "Default", "Saved", "Synced", "Bits"))
                header.Add(cell);
            foreach (VisualElement cell in header.Children())
                if (cell is Label label)
                {
                    label.style.unityFontStyleAndWeight = FontStyle.Bold;
                    label.style.color = ToggleTweakStyle.LightGrey;
                }
            paramHeaderOwner = header[1];
            header.Insert(0, ParameterHintSlot(null));
            header.Insert(0, ParameterSelectAllCell());
            return header;
        }

        // stripe = the row's place in its block: even rows grey, odd rows dark (ParameterStripe).
        private VisualElement BuildParameterRow(ParameterRow row, int stripe)
        {
            bool clickable = projectData != null && row.card != null && (row.owner == ParameterOwner.TtCard || row.owner == ParameterOwner.Dbt);
            ParameterHint hint;
            paramHints.TryGetValue(row.name ?? "", out hint);
            // A row with a hint line: the stripe goes on the box around both lines, so it is not painted twice.
            Color? stripeColor = hint == null ? ParameterStripe(stripe) : (Color?)null;
            VisualElement line = ParameterRowShell(clickable, stripeColor);
            string typeText = row.type == VRCExpressionParameters.ValueType.Bool ? "Bool" : row.type == VRCExpressionParameters.ValueType.Int ? "Int" : "Float";
            string defaultText = row.type == VRCExpressionParameters.ValueType.Bool ? (row.defaultValue != 0f ? "on" : "off")
                : row.type == VRCExpressionParameters.ValueType.Int ? Mathf.RoundToInt(row.defaultValue).ToString()
                : row.defaultValue.ToString("0.##");
            string bitsText = row.bitsNow == row.bitsAfter ? (row.bitsNow > 0 ? row.bitsNow.ToString() : "-") : (row.bitsNow > 0 ? row.bitsNow.ToString() : "-") + ">" + row.bitsAfter;

            var cells = ParameterCells(string.IsNullOrEmpty(row.name) ? "(no name)" : row.name, ParameterOwners.Label(row.owner), typeText,
                defaultText, row.saved ? "Saved" : "-", row.synced ? "Synced" : "-", bitsText);
            cells[0].tooltip = row.name + (row.pending ? "\nWaiting for Apply: the avatar does not have this parameter yet." : "")
                + (clickable ? "\nClick to go to the card." : "");
            if (row.pending)
                cells[0].style.color = ToggleTweakStyle.NoteText;
            cells[1].style.color = ParameterOwnerColor(row.owner) == ToggleTweakStyle.Green ? ToggleTweakStyle.OkText : ToggleTweakStyle.LightGrey;
            if (paramNarrow)
            {
                cells[1].style.display = DisplayStyle.None;
                cells[0].tooltip += "\nOwner: " + ParameterOwners.Label(row.owner);
            }
            AddParameterEditCells(row, cells);
            cells[7] = ParameterDeleteCell(row);
            bool unusedOther = hint == null && ParameterEdit.CanRemoveUnused(row, projectData != null, paramUnused);
            cells.Insert(0, ParameterHintSlot(hint, unusedOther ? "No layer or menu control uses it." : null));
            cells.Insert(0, ParameterSelectCell(row));
            foreach (VisualElement cell in cells)
                line.Add(cell);

            // A picked row is tinted blue (over the stripe); its box follows the pick at once, without a rebuild.
            string key = ParameterRowKey(projectData, row);
            if (paramSelected.Contains(key))
                SetParameterRowBackground(line, ParameterPickedTint);
            Toggle pick = cells[0].Q<Toggle>();
            if (pick != null && pick.enabledSelf)
                pick.RegisterValueChangedCallback(evt => SetParameterRowBackground(line, evt.newValue ? ParameterPickedTint : stripeColor));

            if (clickable)
            {
                ToggleConfiguration card = row.card;
                line.RegisterCallback<ClickEvent>(evt =>
                {
                    if (!IsParameterEditControl(evt.target as VisualElement, line))
                        RevealInToggles(card, null);
                });
            }
            if (hint == null)
                return line;
            VisualElement box = WithParameterHint(line, row, hint);
            box.style.backgroundColor = ParameterStripe(stripe);
            return box;
        }

        // The two row backgrounds of the list, the same grey / dark pair as the FX Layers list (both themes).
        internal static Color ParameterStripe(int stripe)
        {
            return stripe % 2 == 0 ? ToggleTweakStyle.RowStripeA : ToggleTweakStyle.RowStripeB;
        }

        private static Color ParameterPickedTint
        {
            get { Color c = ToggleTweakStyle.Blue; return new Color(c.r, c.g, c.b, 0.22f); }
        }

        // The row's resting background (stripe or picked tint; null = none): hover paints over it and gives it back on leave.
        private static void SetParameterRowBackground(VisualElement line, Color? color)
        {
            line.userData = color;
            line.style.backgroundColor = color.HasValue ? new StyleColor(color.Value) : new StyleColor(StyleKeyword.Null);
        }

        // A click on a checkbox, field, dropdown or button of a row edits; only the rest of the row opens the card.
        private static bool IsParameterEditControl(VisualElement target, VisualElement line)
        {
            for (VisualElement e = target; e != null && e != line; e = e.parent)
                if (e is Toggle || e is DropdownField || e is FloatField || e is Button)
                    return true;
            return false;
        }

        private static VisualElement ParameterRowShell(bool clickable, Color? background = null)
        {
            var line = new VisualElement();
            ToggleTweakUi.Row(line);
            line.style.flexShrink = 0;
            ToggleTweakUi.Pad(line, 1, 4, 1, 4);
            SetParameterRowBackground(line, background);
            if (clickable)
            {
                line.RegisterCallback<MouseEnterEvent>(evt => line.style.backgroundColor = ToggleTweakStyle.Shade);
                line.RegisterCallback<MouseLeaveEvent>(evt => SetParameterRowBackground(line, line.userData as Color?));
            }
            return line;
        }

        // Name grows; the other columns have a fixed width so the rows line up.
        private static List<VisualElement> ParameterCells(string name, string owner, string type, string def, string saved, string synced, string bits)
        {
            var cells = new List<VisualElement>();
            Label nameLabel = ToggleTweakUi.MakeLabel(name);
            ToggleTweakUi.Flex(nameLabel, 1, 1);
            nameLabel.style.minWidth = 60;
            ToggleTweakUi.Ellipsis(nameLabel, true);
            cells.Add(nameLabel);
            // Every fixed column is centered under its centered title (header and rows use the same cells).
            AddParameterCell(cells, owner, ParamOwnerWidth, TextAnchor.MiddleCenter);
            AddParameterCell(cells, type, ParamTypeWidth, TextAnchor.MiddleCenter);
            AddParameterCell(cells, def, ParamDefaultWidth, TextAnchor.MiddleCenter);
            AddParameterCell(cells, saved, ParamFlagWidth, TextAnchor.MiddleCenter);
            AddParameterCell(cells, synced, ParamFlagWidth + 6f, TextAnchor.MiddleCenter);
            AddParameterCell(cells, bits, ParamBitsWidth, TextAnchor.MiddleCenter);
            AddParameterCell(cells, "", ParamActionWidth, TextAnchor.MiddleLeft);
            return cells;
        }

        private static void AddParameterCell(List<VisualElement> cells, string text, float width, TextAnchor align)
        {
            Label label = ToggleTweakUi.MakeLabel(text);
            ToggleTweakUi.SizeFixed(label, width);
            label.style.flexShrink = 0;
            label.style.unityTextAlign = align;
            ToggleTweakUi.Ellipsis(label, true);
            cells.Add(label);
        }

        // ---- Search, sort, group by menu, owner filter (memory only, like the Animation filter) ----

        internal enum ParameterSortMode { Menu, Name, Cost }

        // Where a parameter is first used in the avatar menu: its place in menu order and the menu path ("Main/Clothes").
        internal struct ParameterMenuPlace
        {
            public int order;
            public string path;
        }

        internal const string NotInMenuGroup = "Not in the menu";
        private static readonly List<string> ParamSortOptions = new List<string> { "Menu order", "Name", "Cost" };

        private string paramSearchText = "";
        private int paramSort;
        private bool paramGroupByMenu;
        private readonly HashSet<ParameterOwner> paramHiddenOwners = new HashSet<ParameterOwner>();
        private readonly HashSet<string> paramFoldedGroups = new HashSet<string>();
        private List<ParameterRow> paramRows;
        private Dictionary<string, ParameterHint> paramHints = new Dictionary<string, ParameterHint>();
        private List<AnimatorOnlyParameter> paramAnimatorOnly = new List<AnimatorOnlyParameter>();
        // FX parameters that no layer reads and the Expression Parameters lack: rows at the bottom of the list with a "!" and a trash button.
        private List<CleanItem> paramLeftover = new List<CleanItem>();
        private HashSet<string> paramUnused = new HashSet<string>();
        private readonly HashSet<string> paramSelected = new HashSet<string>();
        private Dictionary<string, ParameterMenuPlace> paramPlaces;
        private ScrollView paramList;
        private bool paramNarrow;
        private VisualElement paramHeaderOwner;
        private const float ParamNarrowWidth = 480f;
        private Label paramTitleLabel;
        // " · 23 / 256 bits" (and "(25 after Apply All)"): the end of the card title, kept while the count part changes.
        private string paramBudgetText = "";

        private void RebuildParameterList()
        {
            if (paramList == null || paramRows == null)
                return;
            paramList.Clear();
            paramGroupBoxes.Clear();
            AddLeftoverRows(FillParameterRows());
            paramList.Add(BuildAnimatorOnlySection());
            // The shown rows changed (search, owner chips, select-all): the "N selected" count and the select-all box follow.
            UpdateParameterBulkBar();
        }

        // The rows that pass the search and the owner chips, in the chosen order.
        private List<ParameterRow> ShownParameterRows()
        {
            return SortParameterRows(paramRows.Where(r => ParameterRowMatches(r, paramSearchText, paramHiddenOwners)),
                (ParameterSortMode)paramSort, paramPlaces);
        }

        // The rows you can see: the shown rows, minus those inside a folded "Group by menu" group. Select-all and the bulk
        // buttons use these, so a click never changes a row you cannot see.
        private List<ParameterRow> VisibleParameterRows()
        {
            return WithoutFoldedGroups(ShownParameterRows(), paramGroupByMenu, paramPlaces, paramFoldedGroups);
        }

        internal static List<ParameterRow> WithoutFoldedGroups(List<ParameterRow> shown, bool groupByMenu,
            Dictionary<string, ParameterMenuPlace> places, ISet<string> foldedGroups)
        {
            if (!groupByMenu || foldedGroups == null || foldedGroups.Count == 0)
                return shown;
            var visible = new List<ParameterRow>();
            foreach (KeyValuePair<string, List<ParameterRow>> group in GroupParameterRows(shown, places))
                if (!foldedGroups.Contains(group.Key))
                    visible.AddRange(group.Value);
            return visible;
        }

        // Returns the stripe the next rows start with: the leftover rows go on with it when they follow without a group head.
        private int FillParameterRows()
        {
            if (paramRows.Count == 0)
            {
                paramList.Add(ToggleTweakUi.MakeLabel("This avatar has no expression parameters.", ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 4f));
                return 0;
            }

            List<ParameterRow> shown = ShownParameterRows();
            bool active = !string.IsNullOrEmpty(paramSearchText) || paramHiddenOwners.Count > 0;
            if (paramTitleLabel != null)
                paramTitleLabel.text = "Parameters (" + (active ? shown.Count + " of " + paramRows.Count : paramRows.Count.ToString()) + ")"
                    + (LeftoverShownCount() > 0 ? " + " + LeftoverShownCount() + " FX only" : "") + paramBudgetText;
            if (shown.Count == 0)
            {
                if (LeftoverShownCount() == 0 || paramHiddenOwners.Count > 0)
                    paramList.Add(ToggleTweakUi.MakeLabel("No parameter matches. Clear the search or show the hidden owners.", ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 4f));
                return 0;
            }

            if (!paramGroupByMenu)
            {
                for (int i = 0; i < shown.Count; i++)
                    paramList.Add(BuildParameterRow(shown[i], i));
                return shown.Count;
            }
            foreach (KeyValuePair<string, List<ParameterRow>> group in GroupParameterRows(shown, paramPlaces))
            {
                string key = group.Key;
                bool folded = paramFoldedGroups.Contains(key);
                int bits = group.Value.Sum(r => r.bitsNow);
                paramList.Add(BuildParameterGroupHead(key, CountText(group.Value.Count, "parameter", "parameters") + ", " + bits + " bits",
                    group.Value, folded, () =>
                    {
                        if (!paramFoldedGroups.Remove(key))
                            paramFoldedGroups.Add(key);
                        RebuildParameterList();
                    }));
                if (folded)
                    continue;
                // Stripes start again under each group head.
                for (int i = 0; i < group.Value.Count; i++)
                    paramList.Add(BuildParameterRow(group.Value[i], i));
            }
            return 0;
        }

        // Every parameter a menu control uses (its own parameter and its puppet sub-parameters), in menu order.
        // The first use wins; sub menus are walked once.
        internal static Dictionary<string, ParameterMenuPlace> ParameterMenuPlaces(VRCExpressionsMenu root)
        {
            var places = new Dictionary<string, ParameterMenuPlace>();
            WalkMenuPlaces(root, "Main", places, new HashSet<VRCExpressionsMenu>());
            return places;
        }

        // Depth first: a sub menu is read where its control sits, before the next control of the parent.
        private static void WalkMenuPlaces(VRCExpressionsMenu menu, string path, Dictionary<string, ParameterMenuPlace> places,
            HashSet<VRCExpressionsMenu> seen)
        {
            if (menu == null || !seen.Add(menu) || menu.controls == null)
                return;
            foreach (VRCExpressionsMenu.Control control in menu.controls)
            {
                if (control == null)
                    continue;
                AddMenuPlace(places, control.parameter, path);
                if (control.subParameters != null)
                    foreach (VRCExpressionsMenu.Control.Parameter sub in control.subParameters)
                        AddMenuPlace(places, sub, path);
                if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu != null)
                    WalkMenuPlaces(control.subMenu, path + "/" + (string.IsNullOrEmpty(control.name) ? control.subMenu.name : control.name), places, seen);
            }
        }

        private static void AddMenuPlace(Dictionary<string, ParameterMenuPlace> places, VRCExpressionsMenu.Control.Parameter p, string path)
        {
            if (p == null || string.IsNullOrEmpty(p.name) || places.ContainsKey(p.name))
                return;
            places[p.name] = new ParameterMenuPlace { order = places.Count, path = path };
        }

        // Search is a case-blind part of the name; a hidden owner hides its rows.
        internal static bool ParameterRowMatches(ParameterRow row, string search, ICollection<ParameterOwner> hiddenOwners)
        {
            if (hiddenOwners != null && hiddenOwners.Contains(row.owner))
                return false;
            return string.IsNullOrEmpty(search) || TreeNameMatches(row.name, search);
        }

        // Menu order: rows in the menu first (menu order), then the rest in avatar order. Name: A-Z. Cost: most bits first
        // (now or after Apply All, whichever is higher), then name. Stable: equal rows keep their avatar order.
        internal static List<ParameterRow> SortParameterRows(IEnumerable<ParameterRow> rows, ParameterSortMode mode,
            Dictionary<string, ParameterMenuPlace> places)
        {
            List<ParameterRow> list = rows.ToList();
            switch (mode)
            {
                case ParameterSortMode.Name:
                    return list.OrderBy(r => r.name ?? "", System.StringComparer.OrdinalIgnoreCase).ToList();
                case ParameterSortMode.Cost:
                    return list.OrderByDescending(r => Mathf.Max(r.bitsNow, r.bitsAfter))
                               .ThenBy(r => r.name ?? "", System.StringComparer.OrdinalIgnoreCase).ToList();
                default:
                    return list.OrderBy(r => MenuOrderOf(r, places)).ToList();
            }
        }

        private static int MenuOrderOf(ParameterRow row, Dictionary<string, ParameterMenuPlace> places)
        {
            ParameterMenuPlace place;
            return places != null && !string.IsNullOrEmpty(row.name) && places.TryGetValue(row.name, out place) ? place.order : int.MaxValue;
        }

        // Groups by the menu path of each row's first use, in the order the rows come; "Not in the menu" last.
        internal static List<KeyValuePair<string, List<ParameterRow>>> GroupParameterRows(IEnumerable<ParameterRow> rows,
            Dictionary<string, ParameterMenuPlace> places)
        {
            var groups = new List<KeyValuePair<string, List<ParameterRow>>>();
            var byKey = new Dictionary<string, List<ParameterRow>>();
            var outside = new List<ParameterRow>();
            foreach (ParameterRow row in rows)
            {
                ParameterMenuPlace place;
                if (places == null || string.IsNullOrEmpty(row.name) || !places.TryGetValue(row.name, out place))
                {
                    outside.Add(row);
                    continue;
                }
                List<ParameterRow> list;
                if (!byKey.TryGetValue(place.path, out list))
                {
                    list = new List<ParameterRow>();
                    byKey[place.path] = list;
                    groups.Add(new KeyValuePair<string, List<ParameterRow>>(place.path, list));
                }
                list.Add(row);
            }
            if (outside.Count > 0)
                groups.Add(new KeyValuePair<string, List<ParameterRow>>(NotInMenuGroup, outside));
            return groups;
        }
    }
}

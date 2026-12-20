using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The edit controls of a Parameters tab row (ParameterEdit does the writing): hint mark with Unsync, row checkboxes, the bulk
    // bar, Saved and Synced checkboxes, and for an
    // Other row the Default field and the Type dropdown; every row has the red trash button (ParameterDeleteCell: card, preset or
    // parameter). Every edit goes to a TT_ copy: when the avatar still uses
    // the creator's files, the first edit offers "Make TT copies" instead.
    public partial class ToggleTweakWindow
    {
        private static readonly List<string> ParamTypeChoices = new List<string> { "Bool", "Int", "Float" };

        // Replaces the label cells of a row with controls (cells: ParameterCells order, see BuildParameterRow).
        private void AddParameterEditCells(ParameterRow row, List<VisualElement> cells)
        {
            bool hasProject = projectData != null;
            if (ParameterEdit.CanEditFlags(row, hasProject))
            {
                cells[4] = ParameterFlagCell(row.saved, "Saved: VRChat remembers the value when you change avatar or world.",
                    value => RunParameterEdit((asset) => ParameterEdit.SetSaved(projectData, asset, row, value),
                        row.name + ": Saved " + (value ? "on" : "off") + "."));
                cells[5] = ParameterFlagCell(row.synced, "Synced: other players see the value. Costs sync bits.",
                    value => RunParameterEdit((asset) => ParameterEdit.SetSynced(projectData, asset, row, value),
                        row.name + ": Synced " + (value ? "on" : "off") + "."));
                cells[5].style.width = ParamFlagWidth + 6f;
            }
            else
            {
                // Read only rows keep the same cells: disabled checkboxes at the same width.
                string why = hasProject ? "Read only: " + ParameterOwners.Label(row.owner) + " owns it." : "Read only: no Avatar Data for this avatar.";
                cells[4] = ParameterFlagCell(row.saved, why, null);
                cells[5] = ParameterFlagCell(row.synced, why, null);
                cells[4].SetEnabled(false);
                cells[5].SetEnabled(false);
                cells[5].style.width = ParamFlagWidth + 6f;
            }
            if (!ParameterEdit.CanEditOther(row, hasProject))
                return;

            var type = new DropdownField(ParamTypeChoices, ParamTypeChoices.IndexOf(TypeName(row.type)));
            type.tooltip = "The value type. Changing it can break FX layers that read this parameter.";
            ToggleTweakUi.SizeFixed(type, ParamTypeWidth);
            type.style.flexShrink = 0;
            type.RegisterValueChangedCallback(evt => ChangeParameterType(row, evt.newValue));
            cells[2] = type;

            VisualElement def;
            if (row.type == VRCExpressionParameters.ValueType.Bool)
            {
                var check = new Toggle { value = row.defaultValue != 0f, tooltip = "The value when the avatar loads (checked = on)." };
                check.RegisterValueChangedCallback(evt => RunParameterEdit(
                    (asset) => ParameterEdit.SetDefault(asset, row, evt.newValue ? 1f : 0f), row.name + ": default " + (evt.newValue ? "on" : "off") + "."));
                def = check;
                check.style.justifyContent = Justify.Center;
                VisualElement checkInput = check.Q(className: Toggle.inputUssClassName);
                if (checkInput != null)
                    checkInput.style.justifyContent = Justify.Center;
            }
            else
            {
                var field = new FloatField { value = row.defaultValue, tooltip = row.type == VRCExpressionParameters.ValueType.Int
                    ? "The value when the avatar loads (0 to 255)." : "The value when the avatar loads (-1 to 1)." };
                // The edit rebuilds the tab, which would eat the click that moved the focus: run it after that click (also for Enter).
                float applied = row.defaultValue;
                System.Action commit = () =>
                {
                    float value = field.value;
                    if (Mathf.Approximately(value, applied))
                        return;
                    applied = value;
                    rootVisualElement.schedule.Execute(() => RunParameterEdit((asset) => ParameterEdit.SetDefault(asset, row, value),
                        row.name + ": default " + value.ToString("0.##") + "."));
                };
                field.RegisterCallback<FocusOutEvent>(evt => commit());
                field.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                        commit();
                });
                def = field;
            }
            ToggleTweakUi.SizeFixed(def, ParamDefaultWidth);
            // Controls keep the 2 px side margins of the header labels (SizeFixed), so every column lines up with its title.
            def.style.flexShrink = 0;
            def.style.unityTextAlign = TextAnchor.MiddleCenter;
            type.style.unityTextAlign = TextAnchor.MiddleCenter;
            cells[3] = def;
        }

        // The red trash button of a row (same look as the Menus tab): a TT card or DBT row removes its card, a preset row its
        // preset (the Menus tab dialogs and Undo), an Other row the parameter. VRChat built-in, VRCFury / MA rows and a tab
        // without Avatar Data get a greyed button whose tooltip says why.
        private VisualElement ParameterDeleteCell(ParameterRow row)
        {
            string tip;
            System.Action click = null;
            if (projectData == null)
                tip = "Read only: no Avatar Data for this avatar.";
            else if ((row.owner == ParameterOwner.TtCard || row.owner == ParameterOwner.Dbt) && row.card != null)
            {
                ToggleConfiguration card = row.card;
                tip = "Remove the card '" + card.toggleName + "' with its parameter, like the red button in the Menus tab.";
                click = () => { DeleteToggle(card); RebuildParametersTab(); };
            }
            else if (row.owner == ParameterOwner.TtPreset && row.preset != null)
            {
                PresetConfiguration preset = row.preset;
                tip = "Remove the preset '" + preset.presetName + "' with its parameter, like the red button in the Menus tab.";
                click = () => { DeletePreset(preset); RebuildParametersTab(); };
            }
            else if (ParameterEdit.CanEditOther(row, true))
            {
                tip = paramUnused.Contains(row.name ?? "") ? "Remove it: no layer or menu control uses it." : "Remove it from the Expression Parameters.";
                click = () => RemoveParameter(row);
            }
            else if (row.owner == ParameterOwner.BuiltIn)
                tip = "VRChat owns this parameter: it cannot be removed.";
            else if (row.owner == ParameterOwner.BuildTime)
                tip = "VRCFury / Modular Avatar add this parameter when the avatar is built: remove it there.";
            else
                tip = "This row cannot be removed here.";

            Button button = ToggleTweakUi.MakeRemoveButton(tip, click);
            ToggleTweakUi.SizeFixed(button, ParamActionWidth);
            if (click == null)
                button.SetEnabled(false);
            return button;
        }

        private static string TypeName(VRCExpressionParameters.ValueType type)
        {
            return type == VRCExpressionParameters.ValueType.Bool ? "Bool" : type == VRCExpressionParameters.ValueType.Int ? "Int" : "Float";
        }

        private static VisualElement ParameterFlagCell(bool value, string tooltip, System.Action<bool> changed)
        {
            var cell = new Toggle { value = value, tooltip = tooltip };
            ToggleTweakUi.SizeFixed(cell, ParamFlagWidth);
            cell.style.flexShrink = 0;
            // The check mark sits in the middle of its column, under the centered header.
            cell.style.justifyContent = Justify.Center;
            VisualElement input = cell.Q(className: Toggle.inputUssClassName);
            if (input != null)
                input.style.justifyContent = Justify.Center;
            if (changed != null)
                cell.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return cell;
        }

        // Runs one edit on the avatar's current Expression Parameters: copies first when they are the creator's, a message
        // when ParameterEdit refuses, then the tab is built again from the asset.
        private void RunParameterEdit(System.Func<VRCExpressionParameters, string> edit, string doneText)
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null || projectData == null)
                return;
            if (AvatarCopies.NeedsCopies(descriptor))
            {
                RebuildParametersTab();
                if (EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "The avatar still uses the creator's files, and they are never changed.\n\nMake TT_ copies of the FX, Parameters and Menu first, then change the value again.",
                    "Make TT copies", "Cancel"))
                    MakeTtCopies();
                return;
            }

            string problem = edit(descriptor.expressionParameters);
            if (problem != null)
            {
                ActionLog.Add("Parameters", problem, ActionLevel.Warning);
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The parameter change was not made.\n\n" + problem, "OK");
            }
            else
            {
                ActionLog.Add("Parameters", doneText, ActionLevel.Ok);
            }
            RebuildParametersTab();
        }

        // Builds the whole tab again (the bar, the chips and the rows read the asset) and keeps the list scroll.
        private void RebuildParametersTab()
        {
            Vector2 scroll = paramList != null ? paramList.scrollOffset : Vector2.zero;
            RebuildContent();
            ScrollView list = paramList;
            if (list != null && scroll.y > 0f)
                list.schedule.Execute(() => list.scrollOffset = scroll);
        }

        private void ChangeParameterType(ParameterRow row, string typeName)
        {
            VRCExpressionParameters.ValueType type = typeName == "Bool" ? VRCExpressionParameters.ValueType.Bool
                : typeName == "Int" ? VRCExpressionParameters.ValueType.Int : VRCExpressionParameters.ValueType.Float;
            if (type == row.type)
                return;
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null || AvatarCopies.NeedsCopies(descriptor))
            {
                RunParameterEdit((asset) => ParameterEdit.SetType(asset, row, type), "");
                return;
            }
            UnityEditor.Animations.AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
            List<string> layers = fx != null ? GameObjectToggleBuilder.FindAnimatorParameterUsers(fx, row.name, -1) : new List<string>();
            bool alignsAnimator = ParameterEdit.AnimatorParameterToAlign(fx, row.name, type) >= 0;
            string text = "Change '" + row.name + "' from " + TypeName(row.type) + " to " + typeName + "?\n\n"
                + (alignsAnimator ? "The FX animator parameter '" + row.name + "' becomes " + typeName + " too.\n\n" : "")
                + (layers.Count == 0 ? "No FX layer reads it."
                    : "These FX layers read it and may stop working:\n- " + string.Join("\n- ", layers.Take(12).ToArray())
                      + (layers.Count > 12 ? "\n- and " + (layers.Count - 12) + " more" : ""));
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Change", "Cancel"))
            {
                RebuildParametersTab();
                return;
            }
            RunParameterEdit((asset) => ParameterEdit.SetType(asset, row, type, fx),
                row.name + ": type " + typeName + (alignsAnimator ? " (FX animator parameter too)." : "."));
        }

        // ---- Hints, row selection and bulk Saved / Synced ----

        private const float ParamHintWidth = ToggleTweakUi.DotSlotWidth;

        private Label paramBulkLabel;
        private readonly List<Button> paramBulkButtons = new List<Button>();
        private VisualElement paramBulkBar;
        private Button paramBulkClear;
        private Toggle paramSelectAll;
        private VisualElement paramHeaderIndent;
        // The "Group by menu" heads' boxes of the list now: the box, its group's shown rows, folded.
        private readonly List<ParameterGroupBox> paramGroupBoxes = new List<ParameterGroupBox>();

        private sealed class ParameterGroupBox
        {
            internal Toggle box;
            internal List<ParameterRow> rows;
            internal bool folded;
        }

        // Pick list (STYLE.md "Pick lists"): grouped rows sit one level in, their box under the group's name; flat rows
        // have no fold column.
        private float ParameterBoxX()
        {
            return paramGroupByMenu ? ToggleTweakUi.PickBoxX(1, true) : 0f;
        }

        private static VisualElement ParameterIndent(float width)
        {
            var indent = new VisualElement();
            indent.style.flexShrink = 0;
            indent.style.width = width;
            return indent;
        }

        // The "!" cell of a row: a yellow mark with the hint as tooltip, an empty slot when the row has no hint.
        private static VisualElement ParameterHintSlot(ParameterHint hint, string unusedText = null)
        {
            VisualElement dot;
            if (hint != null)
                dot = ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Yellow, hint.text);
            else if (unusedText != null)
                dot = ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Yellow, unusedText);
            else
            {
                dot = new VisualElement();
                ToggleTweakUi.Size(dot, 10, 10);
            }
            return ToggleTweakUi.MakeDotSlot(dot);
        }

        // The row's indent and pick box. A row the bulk buttons can not change has a greyed box that says why.
        private VisualElement ParameterSelectCell(ParameterRow row)
        {
            var cell = new VisualElement();
            ToggleTweakUi.Row(cell);
            cell.style.flexShrink = 0;
            cell.Add(ParameterIndent(ParameterBoxX()));
            string blocked = ParameterPickBlockedReason(row, projectData != null);
            if (blocked != null)
            {
                cell.Add(GreyedPickBox(blocked));
                return cell;
            }
            string key = ParameterRowKey(projectData, row);
            Toggle check = ToggleTweakUi.MakePickBox(paramSelected.Contains(key));
            check.tooltip = "Select this row for the Saved and Synced buttons above the list.";
            check.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue)
                    paramSelected.Add(key);
                else
                    paramSelected.Remove(key);
                UpdateParameterBulkBar();
            });
            cell.Add(check);
            return cell;
        }

        private static Toggle GreyedPickBox(string reason)
        {
            Toggle box = ToggleTweakUi.MakePickBox(false);
            box.tooltip = reason;
            box.SetEnabled(false);
            return box;
        }

        // Why a row has no box to pick (null = it can be picked): the Saved and Synced buttons can not change it.
        internal static string ParameterPickBlockedReason(ParameterRow row, bool hasProject)
        {
            if (ParameterEdit.CanEditFlags(row, hasProject))
                return null;
            if (!hasProject)
                return "Read only: no Avatar Data for this avatar.";
            switch (row != null ? row.owner : ParameterOwner.BuiltIn)
            {
                case ParameterOwner.TtPreset: return "A preset owns it: change it in the Presets tab.";
                case ParameterOwner.Dbt: return "The DBT owns it: change it on its card.";
                case ParameterOwner.BuildTime: return "Made at build time by another tool: change it there.";
                default: return "Built into VRChat: it can not be changed.";
            }
        }

        // Header: the indent the rows have (grouped rows sit one level in) and the select-all box, shown only when the
        // list is not grouped (the group boxes do that job then).
        private VisualElement ParameterSelectAllCell()
        {
            var cell = new VisualElement();
            ToggleTweakUi.Row(cell);
            cell.style.flexShrink = 0;
            paramHeaderIndent = ParameterIndent(ParameterBoxX());
            cell.Add(paramHeaderIndent);
            Toggle check = ToggleTweakUi.MakePickBox(false);
            check.tooltip = "Select every shown row that can be changed, or none.";
            check.SetEnabled(projectData != null);
            paramSelectAll = check;
            check.RegisterValueChangedCallback(evt =>
            {
                SetRowsPicked(projectData, VisibleParameterRows(), paramSelected, evt.newValue);
                RebuildParameterList();
            });
            cell.Add(check);
            return cell;
        }

        // Selects (on) or unselects the given rows that can be changed; every other row keeps its pick.
        internal static void SetRowsPicked(ToggleTweakProjectData project, IEnumerable<ParameterRow> rows, ISet<string> selected, bool on)
        {
            foreach (ParameterRow row in rows.Where(r => ParameterEdit.CanEditFlags(r, project != null)))
                if (on)
                    selected.Add(ParameterRowKey(project, row));
                else
                    selected.Remove(ParameterRowKey(project, row));
        }

        // A group box's count: picked rows of the group and rows that can be picked (greyed rows do not count).
        internal static (int on, int total) GroupPickCount(ToggleTweakProjectData project, IEnumerable<ParameterRow> rows, ISet<string> selected)
        {
            List<ParameterRow> editable = rows.Where(r => ParameterEdit.CanEditFlags(r, project != null)).ToList();
            return (editable.Count(r => selected.Contains(ParameterRowKey(project, r))), editable.Count);
        }

        // A "Group by menu" head: fold, group box, name, then the count (STYLE.md "Pick lists"). rows = the group's shown
        // rows; null = a group with nothing to pick (greyed box). onFold null = a group that can not fold (empty slot).
        private VisualElement BuildParameterGroupHead(string title, string countText, List<ParameterRow> rows, bool folded, System.Action onFold)
        {
            ToggleTweakUi.PickRow head = ToggleTweakUi.MakePickRow(0, true);
            VisualElement root = head.Root;
            root.style.flexShrink = 0;
            ToggleTweakUi.StyleSectionBar(root, ToggleTweakStyle.Grey);
            // The bar's left line is as wide as a row's left padding: the boxes line up with the rows' boxes.
            root.style.paddingLeft = 0;
            root.style.marginTop = 3;
            if (onFold != null)
                head.Fold.Add(ToggleTweakUi.MakeFoldButton(folded, onFold));
            head.Name.text = title;
            head.Name.style.unityFontStyleAndWeight = FontStyle.Bold;
            head.Name.style.textOverflow = TextOverflow.Ellipsis;
            if (countText != null)
            {
                Label count = ToggleTweakUi.MakeLabel(countText, ToggleTweakStyle.LightGrey);
                count.style.flexShrink = 0;
                head.Rest.Add(count);
            }
            Toggle box = head.Box;
            if (rows == null)
            {
                box.SetEnabled(false);
                box.tooltip = "Nothing here can be selected.";
                return root;
            }
            var group = new ParameterGroupBox { box = box, rows = rows, folded = folded };
            paramGroupBoxes.Add(group);
            UpdateParameterGroupBox(group);
            ToggleTweakUi.OnGroupBox(box, on =>
            {
                SetRowsPicked(projectData, rows, paramSelected, on);
                RebuildParameterList();
            });
            return root;
        }

        // [x] / [ ] / [-] over the group's shown rows. Greyed while folded: a click never picks a row you can not see
        // (the bulk buttons skip folded rows too).
        private void UpdateParameterGroupBox(ParameterGroupBox group)
        {
            (int on, int total) count = GroupPickCount(projectData, group.rows, paramSelected);
            ToggleTweakUi.SetGroupBox(group.box, count.on, count.total);
            if (group.folded)
                group.box.SetEnabled(false);
            group.box.tooltip = count.total == 0 ? "Nothing in this group can be selected."
                : group.folded ? "Open the group to select its rows."
                : "Select every shown row of this group, or none.";
        }

        // The row, then its hint under it (with "Unsync" for a parameter nothing drives).
        private VisualElement WithParameterHint(VisualElement line, ParameterRow row, ParameterHint hint)
        {
            var box = new VisualElement();
            box.style.flexShrink = 0;
            box.Add(line);
            var note = new VisualElement();
            ToggleTweakUi.Row(note);
            // Under the name: row padding, indent, box, hint slot.
            ToggleTweakUi.Pad(note, 0, 4, 2, 4 + ParameterBoxX() + ToggleTweakUi.PickStep + ParamHintWidth);
            Label text = ToggleTweakUi.MakeLabel(hint.text, ToggleTweakStyle.NoteText, null, true);
            ToggleTweakUi.Flex(text, 1, 1);
            note.Add(text);
            if (hint.kind == ParameterHintKind.NeverDriven && row.synced && ParameterEdit.CanEditFlags(row, projectData != null))
                note.Add(ToggleTweakUi.MakeSmallButton("Unsync", "Stop syncing it. Other players stop seeing it.",
                    () => RunParameterEdit(asset => ParameterEdit.SetSynced(projectData, asset, row, false), row.name + ": Synced off."), 4f));
            box.Add(note);
            return box;
        }

        // The rows the bulk buttons change: selected and shown (a search or a hidden owner hides the rest).
        private List<ParameterRow> SelectedParameterRows()
        {
            return SelectedShownRows(projectData, VisibleParameterRows(), paramSelected);
        }

        // A row's selection key: its place in the Expression Parameters, or (a card not on the avatar yet) the card's place in
        // the Avatar Data. Names are not unique (cards with no name yet, the same name twice); places are. The name is part of
        // the key too: after a row is removed the places shift, and a kept place must not select another parameter.
        internal static string ParameterRowKey(ToggleTweakProjectData project, ParameterRow row)
        {
            if (row.index >= 0)
                return "p" + row.index + ":" + row.name;
            int card = project != null && project.toggles != null && row.card != null ? project.toggles.IndexOf(row.card) : -1;
            return "c" + card + ":" + row.name;
        }

        internal static List<ParameterRow> SelectedShownRows(ToggleTweakProjectData project, IEnumerable<ParameterRow> shown, ISet<string> selected)
        {
            return shown.Where(r => selected.Contains(ParameterRowKey(project, r)) && ParameterEdit.CanEditFlags(r, project != null)).ToList();
        }

        // The select-all box over the shown rows that can be changed: true = all selected, false = none, null = some ([-]).
        internal static bool? SelectAllState(ToggleTweakProjectData project, IEnumerable<ParameterRow> shown, ISet<string> selected)
        {
            List<ParameterRow> editable = shown.Where(r => ParameterEdit.CanEditFlags(r, project != null)).ToList();
            int picked = editable.Count(r => selected.Contains(ParameterRowKey(project, r)));
            if (picked == 0)
                return false;
            return picked == editable.Count ? (bool?)true : null;
        }

        // Rows that are synced and that no layer or menu uses.
        private List<ParameterRow> HintedUnsyncRows()
        {
            return paramRows.Where(r => r.synced && ParameterEdit.CanEditFlags(r, projectData != null) && paramHints.ContainsKey(r.name ?? "")
                && paramHints[r.name].kind == ParameterHintKind.NeverDriven).ToList();
        }

        // Shown only while a row is selected: "N selected", the four Saved / Synced buttons and Clear.
        private VisualElement BuildParameterBulkBar()
        {
            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            bar.style.flexWrap = Wrap.Wrap;
            bar.style.flexShrink = 0;
            ToggleTweakUi.StyleSectionBar(bar, ToggleTweakStyle.Yellow);
            ToggleTweakUi.Margin(bar, 2, 0, 2, 0);
            paramBulkBar = bar;
            paramBulkLabel = ToggleTweakUi.MakeLabel("", null, FontStyle.Bold);
            paramBulkLabel.style.flexShrink = 0;
            bar.Add(paramBulkLabel);
            paramBulkButtons.Clear();
            AddBulkButton(bar, "Saved on", "Turn Saved on for the selected rows.", true, true, 6f);
            AddBulkButton(bar, "Saved off", "Turn Saved off for the selected rows.", true, false, 3f);
            AddBulkButton(bar, "Synced on", "Turn Synced on for the selected rows. Costs sync bits.", false, true, 3f);
            AddBulkButton(bar, "Synced off", "Turn Synced off for the selected rows. Other players stop seeing them.", false, false, 3f);
            // Only when not grouped: the group boxes unselect then (STYLE.md "Pick lists").
            paramBulkClear = ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Clear", "Unselect every row.", ClearParameterSelection, 8f), "eraser", "Clear");
            bar.Add(paramBulkClear);
            UpdateParameterBulkBar();
            return bar;
        }

        private void ClearParameterSelection()
        {
            paramSelected.Clear();
            RebuildParameterList();
        }

        private void AddBulkButton(VisualElement bar, string text, string tooltip, bool saved, bool value, float marginLeft)
        {
            Button button = ToggleTweakUi.MakeSmallButton(text, tooltip, () => RunBulkEdit(saved, value), marginLeft);
            paramBulkButtons.Add(button);
            bar.Add(button);
        }

        private void UpdateParameterBulkBar()
        {
            if (paramBulkLabel == null || paramRows == null)
                return;
            int selected = SelectedParameterRows().Count;
            paramBulkLabel.text = selected + " selected";
            foreach (Button button in paramBulkButtons)
                button.SetEnabled(selected > 0);
            if (paramBulkBar != null)
                paramBulkBar.style.display = projectData != null && selected > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (paramBulkClear != null)
                paramBulkClear.style.display = paramGroupByMenu ? DisplayStyle.None : DisplayStyle.Flex;
            if (paramHeaderIndent != null)
                paramHeaderIndent.style.width = ParameterBoxX();
            if (paramSelectAll != null)
            {
                bool? all = SelectAllState(projectData, VisibleParameterRows(), paramSelected);
                paramSelectAll.SetValueWithoutNotify(all == true);
                paramSelectAll.showMixedValue = all == null;
                // Hidden (its width kept, so "Name" stays over the names) while grouped.
                paramSelectAll.style.visibility = paramGroupByMenu ? Visibility.Hidden : Visibility.Visible;
            }
            foreach (ParameterGroupBox group in paramGroupBoxes)
                UpdateParameterGroupBox(group);
        }

        private void RunBulkEdit(bool saved, bool value)
        {
            List<ParameterRow> rows = SelectedParameterRows();
            if (rows.Count == 0)
                return;
            RunParameterEdit(asset => ParameterEdit.SetMany(projectData, asset, rows, saved, value),
                CountText(rows.Count, "parameter", "parameters") + ": " + (saved ? "Saved " : "Synced ") + (value ? "on." : "off."));
        }

        private void UnsyncAllHinted()
        {
            List<ParameterRow> rows = HintedUnsyncRows();
            if (rows.Count == 0)
                return;
            int bits = rows.Sum(r => r.bitsNow);
            string text = "Stop syncing " + CountText(rows.Count, "parameter", "parameters") + " that no layer or menu control uses? Other players stop seeing them. This frees "
                + bits + " bits. OSC, contacts, PhysBones and VRCFury may still use them. Ctrl+Z brings them back.\n\n- "
                + string.Join("\n- ", rows.Take(12).Select(r => r.name).ToArray()) + (rows.Count > 12 ? "\n- and " + (rows.Count - 12) + " more" : "");
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Unsync", "Cancel"))
                return;
            RunParameterEdit(asset => ParameterEdit.SetMany(projectData, asset, rows, false, false),
                "Unsynced " + CountText(rows.Count, "parameter", "parameters") + ".");
        }

        // ---- Animator only: parameters a layer uses that the Expression Parameters do not have ----

        // ------------------------------------------------------------ Leftover FX parameters (tt-params-leftovers)

        // One row per FX parameter that no layer reads (and the Expression Parameters lack), after the Expression rows. Same row look:
        // a yellow "!" with the reason, no flags or bits, and the trash button. The search box filters them by name.
        // stripe = where the stripes go on (0 again under the "FX only" group head).
        private void AddLeftoverRows(int stripe)
        {
            List<CleanItem> shown = paramLeftover.Where(item => string.IsNullOrEmpty(paramSearchText) || TreeNameMatches(item.name, paramSearchText)).ToList();
            if (shown.Count > 0 && paramGroupByMenu)
            {
                stripe = 0;
                // Without a header these rows would look like part of the last menu group. Nothing in it can be
                // selected (greyed group box) and it does not fold (empty arrow slot).
                VisualElement header = BuildParameterGroupHead("FX only", null, null, false, null);
                header.tooltip = "FX parameters that no layer reads and that are not Expression Parameters.";
                paramList.Add(header);
            }
            foreach (CleanItem item in shown)
                paramList.Add(BuildLeftoverRow(item, stripe++));
        }

        // How many leftover rows the search lets through.
        private int LeftoverShownCount()
        {
            return paramLeftover.Count(item => string.IsNullOrEmpty(paramSearchText) || TreeNameMatches(item.name, paramSearchText));
        }

        private VisualElement BuildLeftoverRow(CleanItem item, int stripe)
        {
            VisualElement line = ParameterRowShell(false, ParameterStripe(stripe));
            var cells = ParameterCells(item.name, "FX only", item.detail, "-", "-", "-", "-");
            cells[0].tooltip = item.name + "\nOnly in the FX controller: no layer reads it.";
            cells[1].style.color = ToggleTweakStyle.LightGrey;
            if (paramNarrow)
            {
                cells[1].style.display = DisplayStyle.None;
                cells[0].tooltip += "\nOwner: FX only";
            }
            cells[7] = LeftoverDeleteCell(item);
            cells.Insert(0, ParameterHintSlot(null, "No layer of the FX reads this parameter and it is not in the Expression Parameters, so it costs no sync bits. " +
                                                    "OSC, contacts and PhysBones may still use the name."));
            var select = new VisualElement();
            ToggleTweakUi.Row(select);
            select.style.flexShrink = 0;
            select.Add(ParameterIndent(ParameterBoxX()));
            select.Add(GreyedPickBox(LeftoverPickReason));
            cells.Insert(0, select);
            foreach (VisualElement cell in cells)
                line.Add(cell);
            return line;
        }

        internal const string LeftoverPickReason = "Only in the FX controller: Saved and Synced do not apply.";

        private VisualElement LeftoverDeleteCell(CleanItem item)
        {
            System.Action click = null;
            string tip = "Read only: no Avatar Data for this avatar.";
            if (projectData != null)
            {
                tip = "Remove '" + item.name + "' from the FX controller: no layer reads it. Ctrl+Z brings it back.";
                click = () => RemoveLeftover(item);
            }
            Button button = ToggleTweakUi.MakeRemoveButton(tip, click);
            ToggleTweakUi.SizeFixed(button, ParamActionWidth);
            if (click == null)
                button.SetEnabled(false);
            return button;
        }

        // Asks, then removes the FX parameter through the Clean code (one Undo step). On the creator's original files the tab's
        // "Make TT copies" dialog comes first (RunParameterEdit), as for the other edits of this tab.
        private void RemoveLeftover(CleanItem item)
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null || projectData == null)
                return;
            if (!AvatarCopies.NeedsCopies(descriptor) && !EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Remove '" + item.name + "' from the FX controller?\n\nNo layer reads it and it is not synced. OSC, contacts or other tools " +
                    "may still use the name. Ctrl+Z brings it back.", "Remove", "Cancel"))
                return;
            RunParameterEdit(asset =>
            {
                // The row comes from a list made when the tab was built: ask again, so a parameter that a layer reads by now stays.
                if (!CleanScanner.FindUnusedFxParameters(projectData, descriptor).Any(i => i.name == item.name))
                    return "'" + item.name + "' is used by a layer now, or is already gone. The list was refreshed and nothing was removed.";
                CleanScanner.Result result = CleanScanner.Execute(projectData, new List<CleanItem> { item }, avatarRoot);
                if (result.errors.Count > 0)
                    return result.errors[0];
                return result.removed == 0 ? "Nothing was removed." : null;
            }, "Removed the FX parameter '" + item.name + "'.");
        }

        private bool paramAnimatorOnlyFolded;
        private bool paramAnimatorOnlySaved = true;
        private bool paramAnimatorOnlySynced = true;

        private void AddAllAnimatorOnly()
        {
            AddAnimatorOnly(paramAnimatorOnly);
        }

        private void AddAnimatorOnly(IList<AnimatorOnlyParameter> items)
        {
            var list = items.Select(i => new ParameterEdit.NewParameter { name = i.name, type = i.type }).ToList();
            bool saved = paramAnimatorOnlySaved;
            bool synced = paramAnimatorOnlySynced;
            RunParameterEdit(asset => ParameterEdit.AddParameters(asset, list, saved, synced),
                "Added " + CountText(list.Count, "parameter", "parameters") + " to the Expression Parameters.");
        }

        private void RemoveParameter(ParameterRow row)
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null)
                return;
            if (AvatarCopies.NeedsCopies(descriptor))
            {
                RunParameterEdit((asset) => ParameterEdit.Remove(asset, row), "");
                return;
            }
            List<string> controls = ParameterEdit.MenuControlsUsing(descriptor.expressionsMenu, row.name);
            List<string> layers = LayersUsing(descriptor, row.name);
            string text = "Remove '" + row.name + "' from the Expression Parameters? Ctrl+Z brings it back.\n\n";
            if (controls.Count == 0 && layers.Count == 0)
                text += "No layer or menu control uses it. "
                    + (ParameterHints.ComponentParameterNames(avatarRoot).Contains(row.name ?? "") ? "A PhysBone or Contact Receiver on the avatar uses it." : "OSC, contacts, PhysBones and VRCFury may still use it.");
            else
            {
                if (controls.Count > 0)
                    text += "These menu controls use it and will point at a missing parameter:\n- " + string.Join("\n- ", controls.Take(12).ToArray())
                        + (controls.Count > 12 ? "\n- and " + (controls.Count - 12) + " more" : "") + (layers.Count > 0 ? "\n\n" : "");
                if (layers.Count > 0)
                    text += "These layers use it and may stop working:\n- " + string.Join("\n- ", layers.Take(12).ToArray())
                        + (layers.Count > 12 ? "\n- and " + (layers.Count - 12) + " more" : "");
            }
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Remove", "Cancel"))
                return;
            RunParameterEdit((asset) => ParameterEdit.Remove(asset, row), "Removed parameter " + row.name + ".");
        }

        // "Controller / Layer" for every layer of every playable layer controller that uses the parameter.
        private static List<string> LayersUsing(VRCAvatarDescriptor descriptor, string name)
        {
            var result = new List<string>();
            foreach (UnityEditor.Animations.AnimatorController controller in CleanScanner.AllControllers(descriptor))
                foreach (UnityEditor.Animations.AnimatorControllerLayer layer in controller.layers)
                    if (CleanScanner.CollectLayerParameters(controller, layer).Contains(name))
                        result.Add(controller.name + " / " + layer.name);
            return result;
        }

        // The bulk "Remove unused (N)": the unused Other rows are worked out again here (the asset may have changed since the
        // tab was built), then one dialog and one Undo step.
        private void RemoveUnusedParameters()
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null || projectData == null)
                return;
            if (AvatarCopies.NeedsCopies(descriptor))
            {
                RunParameterEdit((asset) => null, "");
                return;
            }
            if (!CleanScanner.AllControllers(descriptor).Any() || descriptor.expressionParameters == null)
                return;
            // The same rows as Clean's "unused Expression Parameters" list (one rule).
            List<ParameterRow> rows = CleanScanner.UnusedExpressionRows(projectData, descriptor);
            if (rows.Count == 0)
            {
                RebuildParametersTab();
                return;
            }
            int bits = rows.Sum(r => r.bitsNow);
            string text = "Remove " + CountText(rows.Count, "parameter", "parameters") + " that no layer or menu control uses? This frees " + bits
                + " bits. OSC, contacts, PhysBones and VRCFury may still use them. Ctrl+Z brings them back.\n\n- "
                + string.Join("\n- ", rows.Take(12).Select(r => r.name).ToArray()) + (rows.Count > 12 ? "\n- and " + (rows.Count - 12) + " more" : "");
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Remove", "Cancel"))
                return;
            RunParameterEdit(asset => ParameterEdit.RemoveMany(asset, rows), "Removed " + CountText(rows.Count, "parameter", "parameters") + ".");
        }
    }
}

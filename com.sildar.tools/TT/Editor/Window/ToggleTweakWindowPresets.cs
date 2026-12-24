using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Presets: buttons that set several toggles, radials and Choice cards in one click.
    // They are shown inside their menu in the Toggles tab. This file builds the preset rows and their actions.
    public partial class ToggleTweakWindow
    {

private VisualElement BuildPresetItem(PresetConfiguration preset)
        {
            var box = new VisualElement();
            // Same look as a toggle in the Toggles tab: a colored line on the left and a tinted name row.
            StyleCardBoxSpacing(box);
            ToggleTweakStyle.StyleBox(box);
            RegisterRow(preset.Id, box);
            // Clicking another toggle or preset resets a running preview.
            string boxPresetId = preset.Id;
            box.RegisterCallback<PointerDownEvent>(evt => TogglePreview.StopIfNotFor(boxPresetId), TrickleDown.TrickleDown);
            if (IsCollapsedView(preset))
                ToggleTweakStyle.StyleFoldedBox(box);
            MakeReorderTarget(box, preset);

            // Header line: badge, fold, name, status, Apply, icon, more. A folded preset is only this line.
            box.Add(BuildPresetHeader(preset));
            if (IsCollapsedView(preset))
                return box;

            // The Parameter field and the Preview button share one line (Sildar 2026-11-28); always shown (a preset has no Advanced button).
            {
                VisualElement advanced = MakeFieldGrid();
                advanced.Add(MakeParameterField(preset.parameterName));
                VisualElement previewRow = BuildPresetPreviewRow(preset);
                previewRow.style.marginLeft = 6f;
                advanced.Add(previewRow);
                box.Add(advanced);
                AddPresetNotAppliedRows(box, preset);
            }

            // Rows.
            var setsLabel = new Label("Sets these (one click):");
            setsLabel.style.marginLeft = ActionIndent;
            setsLabel.style.marginTop = 4;
            setsLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            box.Add(setsLabel);

            AddPresetRows(box, preset);
            box.Add(BuildPresetTurnOffRow(preset));

            return box;
        }

        // The header row of a preset: fold button, badge, name, status, Apply and More.
private VisualElement BuildPresetHeader(PresetConfiguration preset)
        {
            bool folded = IsCollapsedView(preset);
            VisualElement header = MakeCardHeader(CardHeaderBg);

            header.Add(MakePresetBadge(preset));
            header.Add(MakeFoldButton(folded, () =>
            {
                preset.collapsed = !preset.collapsed;
                MarkDirty();
                RebuildList();
            }));

            // Folded: a name chip. Opened: the name field.
            VisualElement name = folded
                ? MakeNameChip(preset.presetName, CountText(preset.rows.Count, "row", "rows"))
                : BuildPresetNameField(preset);
            if (!folded)
                header.style.flexWrap = Wrap.NoWrap;

            // Apply sits at the right edge with the dot, icon and "-" (ADR 2026-11-23, Sildar 2026-11-28).
            var apply = MakeSmallButton("Apply", null,
                () => ApplyPresetToAvatar(preset), 4f);
            apply.style.flexShrink = 0;

            header.Add(MakeRowMiddle(
                folded ? MiddleMinWidth : HeaderNameMinWidth + HeaderParentMinWidth,
                name,
                folded ? null : BuildPresetParentButton(preset),
                MakeParameterLabel(preset.parameterName)));

            // Status text and dot (green = applied, orange = not applied).
            // Applied: only the green dot. Not applied: the text and the orange dot.
            var status = new Label(!preset.NeedsApply ? "Applied" : "Not applied");
            status.style.flexShrink = 0;
            status.style.marginLeft = 6;
            status.style.display = DisplayStyle.None; // only the dot is shown; orange = not applied

            header.Add(MakeRowEnd(
                apply,
                status,
                MakeDotSlot(MakeStatusDot(!preset.NeedsApply ? ToggleTweakStyle.Green : ToggleTweakStyle.Orange)),
                MakePresetIconField(preset),
                MakeRemoveButton(
                    () => DeletePreset(preset))));
            return header;
        }

        private VisualElement BuildPresetNameField(PresetConfiguration preset)
        {
            var nameField = new TextField { value = preset.presetName, isDelayed = true };
            SizeFlexible(nameField);
            RelaxMinWidth(nameField);
            nameField.style.minWidth = HeaderNameMinWidth;
            nameField.RegisterValueChangedCallback(evt =>
            {
                Undo.RecordObject(projectData, "Toggle Tweak: Rename Preset");
                preset.presetName = evt.newValue.Trim();
                preset.applied = false;
                MarkDirty();
                RebuildContent();
            });
            return nameField;
        }

        private VisualElement MakePresetIconField(PresetConfiguration preset)
        {
            return MakeIconField(
                preset.icon,
                "Icon in the menu. Drag a texture here.",
                newIcon => EditToggle(preset, "Toggle Tweak: Change Preset Icon", () => preset.icon = newIcon, false),
                IconTarget.For(projectData, preset));
        }

        // The small parent name button of a preset header: menu IDs, grouped in the shared menu picker.
        private VisualElement BuildPresetParentButton(PresetConfiguration preset)
        {
            string presetIdForPick = preset.Id;
            Func<List<string>> parentIds = () =>
            {
                var ids = new List<string> { "" };
                foreach (ToggleGroup group in projectData.groups)
                    if (group != null)
                        ids.Add(group.Id);
                if (!string.IsNullOrEmpty(preset.groupId) && !ids.Contains(preset.groupId))
                    ids.Add(preset.groupId);
                return ids;
            };
            VisualElement parentButton = MakeMenuPicker(
                () => preset.groupId ?? "",
                parentIds,
                newId =>
                {
                    // After Undo the data holds new objects: write to the live preset, not the one this row was drawn from.
                    PresetConfiguration live = LivePreset(presetIdForPick);
                    if (live == null)
                        return;
                    // The menu may be full: a "-->" sub-menu is offered (null = the user cancelled).
                    string resolvedGroup = ResolveItemTarget(live.groupId, newId ?? "");
                    if (resolvedGroup == null)
                        return;

                    Undo.RecordObject(projectData, "Toggle Tweak: Change Preset Menu");
                    live.groupId = resolvedGroup;
                    live.applied = false;
                    MarkDirty();
                    RebuildContent();
                },
                11f);
            return StyleHeaderParentButton(parentButton);
        }

        // The rows of a preset, with the notes for no rows and for two rows with the same target.
        private void AddPresetRows(VisualElement box, PresetConfiguration preset)
        {
            var used = new HashSet<string>();
            bool duplicate = false;
            foreach (PresetRow row in preset.rows.ToList())
            {
                if (!string.IsNullOrEmpty(row.targetToggleId) && !used.Add(row.targetToggleId))
                    duplicate = true;
                PresetRow presetRow = row;
                VisualElement line = BuildPresetRow(preset, presetRow);
                line.Insert(0, MakeRowGrip(preset.rows, presetRow, () =>
                {
                    ToggleConfiguration t = FindPresetTarget(presetRow);
                    return t != null ? t.toggleName : "Row";
                }));
                MakeRowReorderTarget(line, preset.rows, presetRow, change => EditToggle(preset, "Toggle Tweak: Move Preset Row", change));
                box.Add(line);
            }

            if (preset.rows.Count == 0)
            {
                var none = new Label("No rows. Press '+ Row' and pick a toggle.");
                none.style.marginLeft = CardRowIndent;
                none.style.opacity = 0.7f;
                none.style.unityFontStyleAndWeight = FontStyle.Italic;
                box.Add(none);
            }

            if (duplicate)
            {
                var warn = new Label("Two rows use the same toggle. Remove one.");
                warn.style.marginLeft = CardRowIndent;
                warn.style.color = ToggleTweakStyle.Orange;
                box.Add(warn);
            }
        }

        // The "+ Row" button of a preset (first on the bottom row, left of "Turn off menus").
        private Button BuildPresetAddRowButton(PresetConfiguration preset)
        {
            // The button opens the toggle picker under it; the picked toggle becomes a new row with its default value.
            Button addRow = null;
            addRow = MakeSmallButton("+ Row", null, () =>
            {
                List<MenuPickerNode> tree = BuildToggleTree(PresetTargetIds(null), PresetTargetLabel, null);
                string presetId = preset.Id;
                MenuPickerPopup.ShowToggles(addRow.worldBound, tree, null, "", pickedId =>
                {
                    preset = LivePreset(presetId);
                    if (string.IsNullOrEmpty(pickedId) || preset == null)
                        return;
                    Undo.RecordObject(projectData, "Toggle Tweak: Add Preset Row");
                    var newRow = new PresetRow { targetToggleId = pickedId };
                    ToggleConfiguration pickedToggle = FindPresetTarget(newRow);
                    if (pickedToggle != null)
                        SetRowToDefault(newRow, pickedToggle);
                    preset.rows.Add(newRow);
                    preset.applied = false;
                    MarkDirty();
                    RebuildContent();
                });
            });
            // "+ [list icon] Row" (Sildar 2026-11-28); the text "+ Row" stays only when the icon is missing.
            ToggleTweakUi.SetButtonIcon(addRow, "d_ListView", "+", 14f, "Row");
            return addRow;
        }

        // Bottom row of a preset: "+ Row", then "Turn off menus" (a checkbox, and the menus where the preset turns off
        // the other On/Off toggles).
        private VisualElement BuildPresetTurnOffRow(PresetConfiguration preset)
        {
            var line = new VisualElement();
            ToggleTweakUi.Row(line);
            line.style.flexWrap = Wrap.NoWrap;
            line.style.marginLeft = CardRowIndent;
            line.style.marginTop = 4;
            line.style.minHeight = 20;

            Button addRow = BuildPresetAddRowButton(preset);
            ToggleTweakUi.Margin(addRow, 0, 8, 0, 0);
            line.Add(addRow);

            var title = new Label("Turn off menus");
            // Width fits the text (no fixed width), so the gap to the checkbox is exactly the 6 px margin below.
            title.style.width = StyleKeyword.Auto;
            title.style.minWidth = StyleKeyword.Auto;
            ToggleTweakUi.Flex(title, 0, 0);
            title.style.whiteSpace = WhiteSpace.NoWrap;
            title.style.unityTextAlign = TextAnchor.MiddleLeft;
            ToggleTweakUi.Margin(title, 0);
            ToggleTweakUi.Pad(title, 0);
            line.Add(title);

            var check = new Toggle { value = preset.turnOffRest };
            check.tooltip = "Also turn off every On/Off toggle in the chosen menus that has no row here.";
            title.tooltip = check.tooltip;
            check.style.flexShrink = 0;
            check.style.width = 16;
            check.style.minWidth = 16;
            ToggleTweakUi.Margin(check, 0, 0, 0, 6);
            check.style.paddingLeft = 0;
            check.style.paddingRight = 0;
            check.RegisterValueChangedCallback(evt =>
            {
                Undo.RecordObject(projectData, "Toggle Tweak: Change Preset Turn Off Menus");
                preset.turnOffRest = evt.newValue;
                preset.applied = false;
                MarkDirty();
                RebuildContent();
            });
            line.Add(check);

            if (!preset.turnOffRest)
                return line;

            List<string> chosen = projectData.groups
                .Where(g => g != null && preset.turnOffGroupIds.Contains(g.Id))
                .Select(g => g.groupName)
                .ToList();
            Button pick = null;
            pick = MakeSmallButton(chosen.Count == 0 ? "Choose menus..." : "Menus: " + string.Join(", ", chosen.ToArray()),
                "Pick the menus. A menu also includes the menus inside it.",
                () => ShowTurnOffMenuPicker(preset, pick.worldBound));
            pick.style.flexShrink = 1; // a long menu list shrinks with an ellipsis
            pick.style.minWidth = 80;
            ToggleTweakUi.Margin(pick, 0, 0, 0, 6);
            ToggleTweakUi.Ellipsis(pick, true);
            line.Add(pick);

            int count = GameObjectToggleBuilder.GetTurnOffTargets(projectData, preset, false).Count;
            var info = new Label(chosen.Count == 0 ? "No menu chosen." : "Turns off " + CountText(count, "toggle", "toggles") + ".");
            ToggleTweakUi.Margin(info, 0, 0, 0, 8);
            info.style.flexShrink = 1;
            ToggleTweakUi.Ellipsis(info, true);
            info.style.opacity = 0.75f;
            info.style.unityFontStyleAndWeight = FontStyle.Italic;
            if (chosen.Count == 0)
                info.style.color = ToggleTweakStyle.Orange;
            line.Add(info);
            return line;
        }

        private void ShowTurnOffMenuPicker(PresetConfiguration preset, Rect bounds)
        {
            List<string> ids = projectData.groups.Where(g => g != null).Select(g => g.Id).ToList();
            if (ids.Count == 0)
            {
                var empty = new GenericMenu();
                empty.AddDisabledItem(new GUIContent("No menus yet"));
                empty.DropDown(bounds);
                return;
            }

            // The menu picker in multi-select mode: a checkbox per menu, the popup stays open, each click applies at once.
            List<string> missing;
            List<MenuPickerNode> tree = BuildMenuPickerTree(ids, out missing);
            var chosen = new HashSet<string>(preset.turnOffGroupIds);
            string presetId = preset.Id;
            MenuPickerPopup.ShowMulti(bounds, tree, chosen, (id, nowOn) =>
            {
                // Undo while the picker is open rebuilds the presets: write into the live one, never a detached copy (audit POP-5).
                preset = LivePreset(presetId);
                if (preset == null)
                    return false;
                Undo.RecordObject(projectData, "Toggle Tweak: Change Preset Turn Off Menus");
                if (nowOn)
                {
                    if (!preset.turnOffGroupIds.Contains(id))
                        preset.turnOffGroupIds.Add(id);
                }
                else
                    preset.turnOffGroupIds.Remove(id);
                preset.applied = false;
                MarkDirty();
                RebuildContent();
                return true;
            });
        }

        // The preset with this id in the open Avatar Data, or null (Undo or another data replaced it).
        private PresetConfiguration LivePreset(string presetId)
        {
            return projectData != null && !string.IsNullOrEmpty(presetId)
                ? projectData.presets.FirstOrDefault(p => p != null && p.Id == presetId)
                : null;
        }

        private VisualElement BuildPresetRow(PresetConfiguration preset, PresetRow row)
        {
            var line = new VisualElement();
            ToggleTweakUi.Row(line);
            line.style.marginLeft = CardRowIndent;
            line.style.marginTop = 2;

            ToggleConfiguration target = FindPresetTarget(row);
            line.Add(MakePresetTargetPicker(preset, row, target));

            // Sets only this row to the default value of its toggle, radial or Choice card.
            ToggleConfiguration defaultTarget = target;
            var defaultButton = MakeSmallButton("Default", null, () =>
            {
                Undo.RecordObject(projectData, "Toggle Tweak: Row Default");
                SetRowToDefault(row, defaultTarget);
                preset.applied = false;
                MarkDirty();
                RebuildContent();
            }, 4f);
            defaultButton.SetEnabled(target != null);
            line.Add(defaultButton);

            line.Add(MakeSmallLabel("=", 6f));
            line.Add(MakePresetValueField(preset, row, target));

            line.Add(MakeSmallRemoveButton(() =>
            {
                Undo.RecordObject(projectData, "Toggle Tweak: Remove Preset Row");
                preset.rows.Remove(row);
                preset.applied = false;
                MarkDirty();
                RebuildContent();
            }));

            return line;
        }

        // Target of a preset row: every toggle, radial and Choice card of the project, grouped by menu (the toggle picker).
        private VisualElement MakePresetTargetPicker(PresetConfiguration preset, PresetRow row, ToggleConfiguration target)
        {
            string rowPresetId = preset.Id;
            int rowIndex = preset.rows.IndexOf(row);
            string drawnTargetId = row.targetToggleId ?? "";

            var targetPopup = MakeTogglePicker("The toggle, radial or Choice card this preset sets.",
                () => row.targetToggleId ?? "",
                () =>
                {
                    List<string> list = PresetTargetIds(row.targetToggleId);
                    if (!string.IsNullOrEmpty(row.targetToggleId) && target == null)
                        list.Add(row.targetToggleId);
                    return list;
                },
                PresetTargetLabel, true,
                pickedId =>
                {
                    // After Undo the data holds new objects: find the live preset and row again (same place in the list).
                    PresetConfiguration livePreset = LivePreset(rowPresetId);
                    PresetRow liveRow = livePreset == null ? null
                        : livePreset.rows.Contains(row) ? row
                        : rowIndex >= 0 && rowIndex < livePreset.rows.Count && (livePreset.rows[rowIndex].targetToggleId ?? "") == drawnTargetId
                            ? livePreset.rows[rowIndex] : null;
                    if (liveRow == null)
                        return;
                    if (pickedId == (liveRow.targetToggleId ?? ""))
                        return;
                    Undo.RecordObject(projectData, "Toggle Tweak: Change Preset Target");
                    liveRow.targetToggleId = pickedId ?? "";
                    ToggleConfiguration picked = FindPresetTarget(liveRow);
                    if (picked != null)
                        SetRowToDefault(liveRow, picked);
                    livePreset.applied = false;
                    MarkDirty();
                    RebuildContent();
                });
            StretchPicker(targetPopup);
            return targetPopup;
        }

        // The cards a preset row can set: no puppet and no card without a menu switch. keepId (the row's pick) stays listed,
        // so a row that lost its target's switch still shows which card it means.
        private List<string> PresetTargetIds(string keepId)
        {
            return projectData.toggles
                .Where(x => x != null && (x.Id == keepId || x.kind != ToggleKind.Puppet && !GameObjectToggleBuilder.IsSwitchless(x)))
                .Select(x => x.Id).ToList();
        }

        // Value of a preset row: depends on the type of the target (hint, radial value, Choice option or On / Off).
        private VisualElement MakePresetValueField(PresetConfiguration preset, PresetRow row, ToggleConfiguration target)
        {
            if (target == null)
            {
                var hint = new Label(string.IsNullOrEmpty(row.targetToggleId) ? "(choose a toggle)" : "(missing toggle)");
                hint.style.width = 120;
                hint.style.flexShrink = 0;
                hint.style.opacity = 0.7f;
                hint.style.unityFontStyleAndWeight = FontStyle.Italic;
                if (!string.IsNullOrEmpty(row.targetToggleId))
                    hint.style.color = ToggleTweakStyle.Orange;
                return hint;
            }
            if (GameObjectToggleBuilder.IsSwitchless(target))
            {
                var none = new Label("(no menu switch)");
                none.tooltip = "A preset cannot set a card without a menu switch. Tick 'Menu switch' on its card or remove the row.";
                none.style.opacity = 0.7f;
                none.style.unityFontStyleAndWeight = FontStyle.Italic;
                none.style.color = ToggleTweakStyle.Orange;
                return none;
            }
            if (target.kind == ToggleKind.Puppet)
            {
                var skipped = new Label("(a preset cannot set a puppet)");
                skipped.style.opacity = 0.7f;
                skipped.style.unityFontStyleAndWeight = FontStyle.Italic;
                skipped.style.color = ToggleTweakStyle.Orange;
                return skipped;
            }
            if (target.kind == ToggleKind.Slider)
            {
                var value = new FloatField { value = row.floatValue, isDelayed = true };
                SizeFixed(value, 120f);
                RelaxMinWidth(value);
                value.tooltip = "Radial value, 0 to 1.";
                value.RegisterValueChangedCallback(evt =>
                {
                    Undo.RecordObject(projectData, "Toggle Tweak: Change Preset Value");
                    row.floatValue = Mathf.Clamp01(evt.newValue);
                    preset.applied = false;
                    MarkDirty();
                    RebuildContent();
                });
                return value;
            }
            if (target.kind == ToggleKind.Choice)
            {
                target.EnsureChoiceOptions();
                var values = target.choiceOptions.Where(o => o != null).Select(o => o.value).OrderBy(v => v).ToList();
                if (!values.Contains(row.choiceValue))
                    values.Add(row.choiceValue);
                ToggleConfiguration card = target;
                System.Func<int, string> label = v =>
                {
                    ChoiceOption option = card.FindChoiceOption(v);
                    return option == null ? v + ": (missing option)" : v + ": " + (string.IsNullOrEmpty(option.optionName) ? "Option " + v : option.optionName);
                };
                return MakeFixedPopup(values, Mathf.Max(0, values.IndexOf(row.choiceValue)), 120f,
                    "The option this preset selects. 0 is the default state.", value =>
                {
                    Undo.RecordObject(projectData, "Toggle Tweak: Change Preset Value");
                    row.choiceValue = value;
                    preset.applied = false;
                    MarkDirty();
                    RebuildContent();
                }, label, true);
            }
            var onOff = new List<string> { "On", "Off" };
            return MakeFixedPopup(onOff, row.boolValue ? 0 : 1, 120f,
                "On or Off: the state this preset sets.", value =>
            {
                Undo.RecordObject(projectData, "Toggle Tweak: Change Preset Value");
                row.boolValue = value == "On";
                preset.applied = false;
                MarkDirty();
                RebuildContent();
            }, null, true);
        }

        private ToggleConfiguration FindPresetTarget(PresetRow row)
        {
            return GameObjectToggleBuilder.FindPresetTarget(projectData, row);
        }

        private string PresetTargetLabel(string toggleId)
        {
            if (string.IsNullOrEmpty(toggleId))
                return "(choose a toggle)";

            ToggleConfiguration toggle = projectData.toggles.FirstOrDefault(t => t != null && t.Id == toggleId);
            if (toggle == null)
                return "(missing toggle)";

            ToggleGroup group = GameObjectToggleBuilder.FindGroupOf(projectData, toggle);
            string kind = toggle.kind == ToggleKind.Slider ? "Radial" : toggle.kind == ToggleKind.Choice ? "Choice" : "Toggle";
            string name = group != null ? group.groupName + " / " + toggle.toggleName : toggle.toggleName;
            return name + "  (" + kind + ")";
        }

        // The default of the target becomes the value of the row.
        private static void SetRowToDefault(PresetRow row, ToggleConfiguration target)
        {
            row.boolValue = target.defaultEnabled;
            row.floatValue = Mathf.Clamp01(target.defaultSlider);
            row.choiceValue = target.defaultChoice;
        }

        // The presets whose button is in this menu ("" = root menu).
        private List<PresetConfiguration> PresetsOfMenu(string groupId)
        {
            return projectData.presets.Where(p => p != null && (p.groupId ?? "") == (groupId ?? "")).ToList();
        }

        // Search text and status filter of the Toggles tab, for a preset.
        private bool MatchesPresetFilter(PresetConfiguration preset)
        {
            if (!string.IsNullOrEmpty(searchText) &&
                (preset.presetName ?? "").IndexOf(searchText, StringComparison.OrdinalIgnoreCase) < 0)
                return false;
            if (statusFilter == 0)
                return true;
            if (statusFilter == 1)
                return preset.NeedsApply;
            // Preset (P) shows all presets; the other kinds and the rule filters show none.
            return statusFilter == 6;
        }

        private void CreatePresetIn(ToggleGroup group)
        {
            if (projectData == null)
                return;

            // The menu may be full: a "-->" sub-menu is offered (null = the user cancelled).
            string resolvedGroup = ResolveItemTarget("", group.Id);
            if (resolvedGroup == null)
                return;

            Undo.RecordObject(projectData, "Toggle Tweak: Add Preset");
            var preset = new PresetConfiguration { presetName = "New Preset", groupId = resolvedGroup };
            preset.EnsureId();
            preset.collapsed = false;
            projectData.presets.Add(preset);
            MarkDirty();
            RevealNewRow(preset.Id);
        }

        private void AddPreset()
        {
            if (projectData == null)
                return;

            Undo.RecordObject(projectData, "Toggle Tweak: Add Preset");
            var preset = new PresetConfiguration { presetName = "New Preset" };
            preset.EnsureId();
            preset.collapsed = false;
            projectData.presets.Add(preset);
            MarkDirty();
            RevealNewRow(preset.Id);
        }

        // Remove (red "-"): takes the preset off the avatar (if it is there) and removes it from the list. No file is moved.
        private void DeletePreset(PresetConfiguration preset)
        {
            bool onAvatar = HasPresetOnAvatar(preset);
            if (onAvatar && avatarRoot == null)
            {
                RequireAvatar(AvatarSelectMessage);
                return;
            }

            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Remove the preset '" + preset.presetName + "' " + (onAvatar ? "from the avatar and from the list?" : "from the list?") + " " +
                    KeepFilesNote() + "\n\n" +
                    (onAvatar ? "Its menu button, FX layer and parameter are removed from the avatar.\n\n" : "") +
                    "You can undo this with Edit > Undo.",
                    "Remove", "Cancel"))
                return;

            if (onAvatar && !GameObjectToggleBuilder.RemovePreset(projectData, preset, avatarRoot, out string removeMessage, true))
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The preset was not removed.\n\n" + removeMessage, "OK");
                ActionLog.Add("Remove Preset", "Not removed: " + preset.presetName, ActionLevel.Error);
                return;
            }

            Undo.RecordObject(projectData, "Toggle Tweak: Remove Preset");
            projectData.presets.Remove(preset);
            MarkDirty();
            RebuildContent();
            ActionLog.Add("Remove Preset", "Removed '" + preset.presetName + "'.", ActionLevel.Ok);
        }

        // True when Apply made something for this preset (even if the preset was edited after that).
        private static bool HasPresetOnAvatar(PresetConfiguration preset)
        {
            return preset.applied || !string.IsNullOrEmpty(preset.layerName) || !string.IsNullOrEmpty(preset.parameterName);
        }

        private void ApplyPresetToAvatar(PresetConfiguration preset)
        {
            // Only moved after its last Apply: the menu changes, the FX layer and the preset rows are not touched.
            if (BatchApply.IsMenuMoveOnly(preset))
            {
                bool moved = GameObjectToggleBuilder.ApplyPresetMenuMove(projectData, preset, avatarRoot, out string moveMessage);
                MarkDirty();
                RebuildContent();
                if (moved)
                    Debug.Log("Toggle Tweak: " + moveMessage);
                else
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot apply the preset '" + preset.presetName + "'.\n\n" + moveMessage, "OK");
                return;
            }

            string plan = GameObjectToggleBuilder.DescribePresetPlan(projectData, preset, avatarRoot);
            if (plan.StartsWith("Cannot apply"))
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot apply the preset '" + preset.presetName + "'.\n\n" + plan, "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Apply the preset '" + preset.presetName + "' to the avatar?\n\n" + plan, "Apply", "Cancel"))
                return;

            bool success = GameObjectToggleBuilder.ApplyPreset(projectData, preset, avatarRoot, out string message);
            MarkDirty();
            RebuildContent();

            if (success)
                Debug.Log("Toggle Tweak: " + message);
            else
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot apply the preset '" + preset.presetName + "'.\n\n" + message, "OK");
        }

    }
}

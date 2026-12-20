using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Window code for Choice cards: one card = one Int parameter with several options.
    // Each action row has a value button: the row is "On" for those values and "Off" for all others.
    public partial class ToggleTweakWindow
    {
        private const float ChoiceValuesWidth = 40f;

        private static string ChoiceOptionLabel(ChoiceOption option)
        {
            string name = string.IsNullOrEmpty(option.optionName) ? "(no name)" : option.optionName;
            // GenericMenu uses "/" for sub-menus, so it is shown as a similar character.
            return option.value + ": " + name.Replace('/', '\u2215');
        }

        // Changes the type of a toggle. Returns false when the change is refused.
        private bool ChangeToggleKind(ToggleConfiguration toggle, ToggleKind newKind)
        {
            ToggleKind oldKind = toggle.kind;
            // A puppet has the positions 0 to 4 only: ask before options 5 and up (and their row values) are dropped.
            if (newKind == ToggleKind.Puppet && oldKind == ToggleKind.Choice && ChoiceHasValuesAboveFour(toggle) &&
                !EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Change this card to a Puppet? A puppet has 5 positions (Center, Up, Right, Down, Left). Options with a value above 4, and the row values of " +
                    "those options, are removed. Ctrl+Z brings them back.", "Change to Puppet", "Cancel"))
                return false;

            Undo.RecordObject(projectData, "Toggle Tweak: Change Toggle Type");
            toggle.kind = newKind;

            if (oldKind == ToggleKind.Puppet && newKind != ToggleKind.Puppet && !GameObjectToggleBuilder.IsOnAvatar(toggle) &&
                toggle.puppetParameters != null && toggle.puppetParameters.Count > 0 &&
                (toggle.parameterName ?? "") == toggle.puppetParameters[0])
                toggle.parameterName = "";   // the first axis name is not the name of a Bool, Radial or Choice

            if (newKind == ToggleKind.Puppet)
            {
                GameObjectToggleBuilder.EnsurePuppetPositions(toggle);
                foreach (ToggleAction action in toggle.actions)
                {
                    if (action == null)
                        continue;
                    if (action.optionValues != null)
                        action.optionValues.RemoveAll(v => v != null && v.value > 4);
                    SeedPuppetRow(action, oldKind == ToggleKind.Choice);
                }
                toggle.saved = false;   // a puppet starts unsaved, like a new puppet card
            }

            if (newKind == ToggleKind.Choice)
            {
                toggle.EnsureChoiceOptions();

                // The first option keeps the meaning of the existing rows:
                // what the toggle did when it was on, option 1 does.
                if (toggle.MaxChoiceValue() == 0)
                {
                    toggle.choiceOptions.Add(new ChoiceOption { value = 1, optionName = "Option 1" });
                    foreach (ToggleAction action in toggle.actions)
                        if (action != null && action.choiceValues.Count == 0)
                            action.choiceValues.Add(1);
                }
            }

            toggle.applied = false;
            MarkDirty();
            RebuildList();
            return true;
        }

        // Second row of a Choice card, after the Type popup: Saved, Default and Bits.
private VisualElement BuildChoiceDefaultPopup(ToggleConfiguration toggle)
        {
            List<ChoiceOption> options = (toggle.choiceOptions ?? new List<ChoiceOption>()).Where(o => o != null).ToList();
            if (options.Count == 0)
                return null;

            List<string> labels = options.Select(ChoiceOptionLabel).ToList();
            int index = Mathf.Max(0, options.FindIndex(o => o.value == toggle.defaultChoice));
            return MakeFixedPopup(labels, index, 120f,
                "The option that is selected when the avatar is loaded for the first time.", value =>
            {
                int picked = labels.IndexOf(value);
                if (picked < 0) return;
                EditToggle(toggle, "Toggle Tweak: Change Choice Default", () =>
                {
                    toggle.defaultChoice = options[picked].value;
                });
            });
        }

        // The Bits popup of a Choice card (Advanced).
        private VisualElement BuildChoiceBitsPopup(ToggleConfiguration toggle)
        {
            int autoBits = GameObjectToggleBuilder.GetCardAutoChoiceBits(toggle);
            var bitOptions = new List<string> { "Auto (" + autoBits + ")" };
            for (int bits = GameObjectToggleBuilder.MinBits; bits <= GameObjectToggleBuilder.MaxBits; bits++)
                bitOptions.Add(bits.ToString());
            int bitIndex = toggle.choiceBitWidth == 0
                ? 0
                : GameObjectToggleBuilder.ClampBits(toggle.choiceBitWidth) - GameObjectToggleBuilder.MinBits + 1;
            return MakeFixedPopup(bitOptions, bitIndex, 72f,
                "Sync bits for this Choice. Auto = smallest size that fits all options. 8 = VRChat default.", value =>
            {
                int picked = bitOptions.IndexOf(value);
                EditToggle(toggle, "Toggle Tweak: Change Choice Bits", () =>
                {
                    toggle.choiceBitWidth = picked <= 0 ? 0 : GameObjectToggleBuilder.MinBits + picked - 1;
                });
            });
        }

        // Bits popup and the "Submenu" check box of a Choice card (Advanced), in the same row.
        private void AddChoiceBitsAndSubmenu(VisualElement grid, ToggleConfiguration toggle)
        {
            grid.Add(MakeLabeled("Bits", BuildChoiceBitsPopup(toggle), 12f));

            var submenu = new Toggle { value = toggle.createSubMenu };
            submenu.style.flexShrink = 0;
            submenu.tooltip = "On: options open in their own sub-menu. Off: option buttons go into this card's menu.";
            submenu.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Choice Submenu", () =>
                {
                    toggle.createSubMenu = evt.newValue;
                });
            });
            grid.Add(MakeLabeled("Sub-menu", submenu, 12f));

            if (!toggle.createSubMenu && toggle.choiceMenu != null)
                grid.Add(MakeSubmenuExistsHint());
        }

        // Shown when a card has a sub-menu from an earlier Apply but "Submenu" is unchecked now.
        private static Label MakeSubmenuExistsHint()
        {
            Label hint = MakeSmallLabel("Sub-menu exists. Press Apply to remove it. The menu file stays.", 12f);
            hint.style.unityFontStyleAndWeight = FontStyle.Italic;
            hint.style.flexShrink = 1;
            hint.style.whiteSpace = WhiteSpace.Normal;
            return hint;
        }

        // Third row of a Choice card: the options with their names, and "+ Option" as the last cell.
        private VisualElement BuildChoiceOptionsLine(ToggleConfiguration toggle)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginLeft = ActionIndent;
            row.style.marginTop = 2;

            // Two options per line (half width each), so the list takes half the height; "+ Option" goes below it.
            foreach (ChoiceOption option in (toggle.choiceOptions ?? new List<ChoiceOption>()).Where(o => o != null).ToList())
            {
                if (option == null)
                    continue;

                ChoiceOption captured = option;
                var cell = new VisualElement();
                // Two per line (drag handle on the left); a drop on the top or bottom half of a cell means before / after.
                // Option 0 has its own full line: Button, Writes nothing and its icon do not fit in half the width.
                cell.style.width = new Length(option.value == 0 ? 100 : 50, LengthUnit.Percent);
                cell.style.paddingRight = 6;
                cell.style.marginTop = 1;
                cell.style.marginBottom = 1;

                var chip = new VisualElement();
                ToggleTweakUi.Row(chip);
                chip.style.flexGrow = 1;
                // The same height with or without the icon field (option 0 has none), so the cells line up.
                chip.style.minHeight = 22;
                chip.style.paddingLeft = 4;
                chip.style.backgroundColor = ToggleTweakStyle.ChipShade;
                ToggleTweakStyle.Round(chip, 3);
                cell.Add(chip);

                chip.Add(MakeRowGrip(toggle.choiceOptions, captured, () => ChoiceOptionLabel(captured)));
                MakeRowReorderTarget(cell, toggle.choiceOptions, captured,
                    change => EditToggle(toggle, "Toggle Tweak: Move Choice Option", change));

                var valueLabel = new Label(option.value + ":");
                valueLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
                valueLabel.style.marginRight = 2;
                // The same width for 1- to 3-digit values, so the name fields start at the same x.
                valueLabel.style.width = 22;
                valueLabel.style.minWidth = 22;
                valueLabel.style.flexShrink = 0;
                chip.Add(valueLabel);

                var name = new TextField { value = option.optionName, isDelayed = true };
                SizeFlexible(name);
                RelaxMinWidth(name);
                name.style.minWidth = 50;
                name.tooltip = option.value == 0
                    ? "Default state (value 0). VRChat returns to 0 when the active option is turned off." +
                      (toggle.choiceZeroButton ? " It is also the name of its menu button." : "")
                    : "Name of option " + option.value + ". It is the name of its button in the menu.";
                name.RegisterValueChangedCallback(evt =>
                {
                    EditToggle(toggle, "Toggle Tweak: Rename Choice Option", () =>
                    {
                        captured.optionName = evt.newValue.Trim();
                    });
                });
                chip.Add(name);

                if (option.value != 0)
                {
                    VisualElement optionIcon = MakeIconField(
                        option.icon,
                        "Icon of the menu button of option " + option.value + ". Drag a texture here.",
                        newIcon =>
                        {
                            EditToggle(toggle, "Toggle Tweak: Change Option Icon", () =>
                            {
                                captured.icon = newIcon;
                            }, false);
                        },
                        IconTarget.For(toggle, captured));
                    LetIconFieldShrink(optionIcon);
                    chip.Add(optionIcon);

                    chip.Add(MakeSmallRemoveButton("Remove option " + option.value + ".", () => RemoveChoiceOption(toggle, captured), 2f, 2f));
                }
                else
                {
                    // Value 0 can have a menu button too (a creator's "default" button, like Snezha's '.bangs').
                    Toggle button = ToggleTweakUi.MakeLabeledCheck("Button", toggle.choiceZeroButton);
                    button.tooltip = "Add a menu button for value 0, so the default can be picked.";
                    button.style.flexShrink = 0;
                    button.style.marginLeft = 4;
                    button.RegisterValueChangedCallback(evt =>
                    {
                        EditToggle(toggle, "Toggle Tweak: Value 0 Button", () => { toggle.choiceZeroButton = evt.newValue; });
                    });
                    chip.Add(button);
                    Toggle keeps = ToggleTweakUi.MakeLabeledCheck("Writes nothing", toggle.choiceZeroKeeps);
                    keeps.tooltip = "Value 0 writes nothing: with Write Defaults off the last look stays, with it on the scene values return.";
                    keeps.style.flexShrink = 0;
                    keeps.style.marginLeft = 4;
                    keeps.RegisterValueChangedCallback(evt =>
                    {
                        EditToggle(toggle, "Toggle Tweak: Value 0 Writes nothing", () => { toggle.choiceZeroKeeps = evt.newValue; });
                    });
                    chip.Add(keeps);
                    if (toggle.choiceZeroButton)
                    {
                        VisualElement zeroIcon = MakeIconField(
                            option.icon,
                            "Icon of the menu button of value 0. Drag a texture here.",
                            newIcon =>
                            {
                                EditToggle(toggle, "Toggle Tweak: Change Option Icon", () =>
                                {
                                    captured.icon = newIcon;
                                }, false);
                            },
                            IconTarget.For(toggle, captured));
                        LetIconFieldShrink(zeroIcon);
                        chip.Add(zeroIcon);
                    }
                }

                row.Add(cell);
            }

            // "+ Option" is the last cell of the list (a half-width holder like the option cells): after an odd last option
            // it sits beside it, in the free half; after an even one it starts the next line.
            var addLine = new VisualElement { name = "AddOptionLine" };
            ToggleTweakUi.Row(addLine);
            addLine.style.width = Length.Percent(50);
            addLine.style.paddingRight = 6;
            addLine.style.marginTop = 1;
            addLine.style.marginBottom = 1;
            addLine.Add(MakeAddOptionButton(toggle));
            row.Add(addLine);

            // "Per-option rows" sits on the Type row, right of Default (MakePerOptionRowsButton).
            return row;
        }

        // The "Per-option rows" button of a Choice card (on the Type row, right of Default; only when the card has
        // old-style rows: On for a list of values, the "+" button). It turns them into rows with a value per option.
        private Button MakePerOptionRowsButton(ToggleConfiguration toggle)
        {
            return MakeSmallButton("Per-option rows", "Turn old On/Off rows into rows with a value for every option. Ctrl+Z undoes it.",
                () => EditToggle(toggle, "Toggle Tweak: Per-option rows", () => GameObjectToggleBuilder.MergeChoiceRows(toggle, true)), 8f);
        }

        // The "+ Option" button of a Choice card (under the option list).
        private Button MakeAddOptionButton(ToggleConfiguration toggle)
        {
            var add = MakeSmallButton("+ Option", "+ Option: add an option. It gets the smallest free value.", () => AddChoiceOption(toggle));
            ToggleTweakUi.SetButtonIcon(add, "Toolbar Plus");
            add.SetEnabled(toggle.NextChoiceValue() <= 255);
            return add;
        }

        // "Close gaps" on the Type row, only when the option numbers have a gap (1, 3, 5 -> 1, 2, 3). The card has no menu,
        // so this is the card's menu item as a button (tt-menu-polish P13). Asks first, then ChoiceRenumber.Apply.
        private Button MakeCloseGapsButton(ToggleConfiguration toggle)
        {
            return MakeSmallButton("Close gaps", "Renumber the options without gaps (1, 3, 5 become 1, 2, 3). Asks first.",
                () => CloseNumberGaps(toggle), 4f);
        }

        internal static string CloseGapsDialogText(ToggleConfiguration toggle, Dictionary<int, int> map)
        {
            var text = new System.Text.StringBuilder();
            text.Append("Renumber the options of '").Append(string.IsNullOrEmpty(toggle.toggleName) ? "this card" : toggle.toggleName)
                .Append("' so there is no gap:\n\n");
            int shown = 0;
            foreach (KeyValuePair<int, int> pair in map.Where(p => p.Key != p.Value).OrderBy(p => p.Key))
            {
                if (shown++ >= 10) break;
                text.Append("- ").Append(pair.Key).Append(" -> ").Append(pair.Value).Append('\n');
            }
            int changed = map.Count(p => p.Key != p.Value);
            if (changed > 10) text.Append("+").Append(changed - 10).Append(" more\n");
            text.Append("\nThe card, its rows and presets follow, and the clip files named _V<number> are renamed. " +
                        "Edit > Undo brings the card data back, but NOT the clip file names.\n\n" +
                        "Toggle Tweak cannot update:\n" +
                        "- layers made by the avatar's creator\n" +
                        "- taken-over drivers that set these numbers\n" +
                        "- OSC and saved values on avatars already uploaded: the saved numbers change meaning " +
                        "until players pick the option again.\n\n" +
                        "Press Apply afterwards.");
            return text.ToString();
        }

        private void CloseNumberGaps(ToggleConfiguration toggle)
        {
            Dictionary<int, int> map = ChoiceRenumber.BuildMap(toggle);
            if (map.Count == 0)
                return;
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, FitDialog(CloseGapsDialogText(toggle, map)), "Close gaps", "Cancel"))
                return;
            ChoiceRenumber.Apply(projectData, toggle);
            MarkDirty();
            ActionLog.Add("Close number gaps", "Closed number gaps of '" + toggle.toggleName + "' (" +
                CountText(map.Count(p => p.Key != p.Value), "option", "options") + " renumbered)", ActionLevel.Ok);
            RebuildList();
        }

        private void AddChoiceOption(ToggleConfiguration toggle)
        {
            EditToggle(toggle, "Toggle Tweak: Add Choice Option", () =>
            {
                toggle.EnsureChoiceOptions();
                int value = toggle.NextChoiceValue();
                toggle.choiceOptions.Add(new ChoiceOption { value = value, optionName = "Option " + value });
            });
        }

        private void RemoveChoiceOption(ToggleConfiguration toggle, ChoiceOption option)
        {
            if (toggle == null || option == null || toggle.actions == null || toggle.choiceOptions == null)
                return;
            int used = toggle.actions.Count(a => a != null && (a.IsOnForChoice(option.value) || (a.HasOptionValues && a.optionValues.Any(o => o.value == option.value))));
            if (used > 0 && !EditorUtility.DisplayDialog(
                    ToggleTweakUi.DialogTitle,
                    "Remove option " + ChoiceOptionLabel(option) + "? It is used by " + CountText(used, "action row", "action rows") + ".\n\n" +
                    "The value " + option.value + " is removed from these rows. The rows themselves are kept.",
                    "Remove", "Cancel"))
                return;

            Undo.RecordObject(projectData, "Toggle Tweak: Remove Choice Option");
            toggle.choiceOptions.Remove(option);
            foreach (ToggleAction action in toggle.actions)
            {
                if (action != null && action.choiceValues != null)
                    action.choiceValues.RemoveAll(v => v == option.value);
                if (action != null && action.optionValues != null)
                    action.optionValues.RemoveAll(o => o.value == option.value);
            }
            if (toggle.defaultChoice == option.value)
                toggle.defaultChoice = 0;
            toggle.applied = false;
            // A preset that sets the removed value needs Apply again, so Apply All shows "option does not exist" (audit MENU-2).
            if (projectData.presets != null)
                foreach (PresetConfiguration preset in projectData.presets)
                    if (preset != null && preset.rows != null &&
                        preset.rows.Any(r => r != null && r.targetToggleId == toggle.Id && r.choiceValue == option.value))
                        preset.applied = false;
            MarkDirty();
            RebuildList();
        }

        // A new row of a Choice card starts in option 0 (the lowest).
        private static void AssignNewRowChoiceValue(ToggleConfiguration toggle, ToggleAction action)
        {
            if (action.choiceValues == null)
                action.choiceValues = new List<int>();
            if (!action.choiceValues.Contains(0))
                action.choiceValues.Add(0);
        }

        // Places the value button in an action row of a Choice card, just before the "x" button (also when the "x" sits
        // in a group, as in a material row). Both stay on the right side of the row.
        private void AddChoiceValuesButton(VisualElement row, ToggleConfiguration toggle, ToggleAction action)
        {
            Button button = MakeChoiceValuesButton(toggle, action);
            Button remove = row.Q<Button>(ActionRemoveName);
            if (remove != null)
            {
                remove.parent.Insert(remove.parent.IndexOf(remove), button);
                button.style.marginLeft = StyleKeyword.Auto;
            }
            else
                row.Add(button);
        }

        private Button MakeChoiceValuesButton(ToggleConfiguration toggle, ToggleAction action)
        {
            Button button = null;
            button = new Button(() => ShowChoiceValuesMenu(toggle, action, button.worldBound, button));
            SizeFixed(button, ChoiceValuesWidth);
            ToggleTweakUi.Ellipsis(button, true);
            UpdateChoiceValuesButton(button, toggle, action);
            return button;
        }

        // Sets the text, tooltip and color of the value button. Also used while the picker is open.
        private void UpdateChoiceValuesButton(Button button, ToggleConfiguration toggle, ToggleAction action)
        {
            List<int> values = (action.choiceValues ?? new List<int>()).Distinct().OrderBy(v => v).ToList();
            List<int> unknown = values.Where(v => toggle.FindChoiceOption(v) == null).ToList();

            button.style.color = StyleKeyword.Null;
            // Only the option numbers (the names are in the tooltip and in the option line above): less repeated text.
            button.text = values.Count == 0 ? "-" : string.Join(",", values.Select(v => v.ToString()).ToArray());

            if (values.Count == 0)
            {
                button.tooltip = "This row is Off for every value. Click to choose options.";
                button.style.color = ToggleTweakStyle.WarningText;
            }
            else
            {
                List<string> names = values
                    .Select(v => toggle.FindChoiceOption(v))
                    .Where(o => o != null)
                    .Select(ChoiceOptionLabel)
                    .ToList();
                button.tooltip = "On for: " + string.Join(", ", names.ToArray()) +
                                 ". Off for all other values. Click to change.";
                if (unknown.Count > 0)
                {
                    button.tooltip += "\nIt also uses " + CountText(unknown.Count, "value", "values") + " that no option has: " + string.Join(", ", unknown.Select(v => v.ToString()).ToArray()) + ".";
                    button.style.color = ToggleTweakStyle.WarningText;
                }
            }
        }

        private void ShowChoiceValuesMenu(ToggleConfiguration toggle, ToggleAction action, Rect bounds, Button button)
        {
            var tops = new List<MenuPickerNode>();
            foreach (ChoiceOption option in (toggle.choiceOptions ?? new List<ChoiceOption>()).Where(o => o != null))
                tops.Add(new MenuPickerNode { id = option.value.ToString(), name = ChoiceOptionLabel(option), allowed = true });
            foreach (int u in (action.choiceValues ?? new List<int>()).Distinct().Where(v => toggle.FindChoiceOption(v) == null).OrderBy(v => v))
                tops.Add(new MenuPickerNode { id = u.ToString(), name = u + ": (no option) - uncheck to remove", allowed = true });

            var chosen = new HashSet<string>((action.choiceValues ?? new List<int>()).Select(v => v.ToString()));
            MenuPickerPopup.ShowMulti(bounds, tops, chosen, (id, nowOn) =>
            {
                // The data may have changed (Undo) while the picker was open.
                if (projectData == null || !projectData.toggles.Contains(toggle) || toggle.actions == null || !toggle.actions.Contains(action))
                    return false;
                int value = int.Parse(id);
                Undo.RecordObject(projectData, "Toggle Tweak: Change Row Option");
                if (action.choiceValues == null)
                    action.choiceValues = new List<int>();
                action.choiceValues.RemoveAll(v => v == value);
                if (nowOn)
                    action.choiceValues.Add(value);
                action.choiceValues.Sort();
                toggle.applied = false;
                MarkDirty();
                if (button != null)
                    UpdateChoiceValuesButton(button, toggle, action);
                return true;
            }, () =>
            {
                // Rebuild on the next frame, and never on a closed window.
                if (this != null && rootVisualElement != null)
                    rootVisualElement.schedule.Execute(RebuildList);
            });
        }

        // Short text of the values of a row, for the summary of a collapsed card.
        private static string ChoiceValuesText(ToggleAction action)
        {
            List<int> values = (action.choiceValues ?? new List<int>()).Distinct().OrderBy(v => v).ToList();
            return values.Count == 0 ? "[-]" : "[" + string.Join(", ", values.Select(v => v.ToString()).ToArray()) + "]";
        }
    }
}

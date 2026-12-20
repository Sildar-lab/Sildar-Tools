using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Window code for Puppet cards (tt-axis-puppets): the Axes popup, the 2 or 4 parameter name fields and the 4 labels
    // (name + icon) of the control. The positions are the Choice data (choiceOptions 0-4), see GameObjectToggleBuilderPuppet.cs.
    public partial class ToggleTweakWindow
    {
        private static readonly string[] PuppetAxisLabels2 = { "X", "Y" };
        private static readonly string[] PuppetAxisLabels4 = { "Up", "Right", "Down", "Left" };

        // The Axes popup (2 or 4), in the place of Default on the Type row. Locked while the card is on the avatar: a change
        // would leave the old tree, parameters and control behind. Remove the card from the avatar first, like the Type.
        private VisualElement BuildPuppetAxesPopup(ToggleConfiguration toggle)
        {
            bool applied = GameObjectToggleBuilder.HasAppliedContent(toggle);
            var axisOptions = new List<string> { "2 axes (X, Y)", "4 axes (Up, Right, Down, Left)" };
            var popup = new PopupField<string>("", axisOptions, GameObjectToggleBuilder.PuppetAxisCount(toggle) == 4 ? 1 : 0);
            popup.style.width = 150f;
            popup.style.minWidth = 150f;
            popup.style.flexShrink = 0;
            popup.style.marginLeft = 0;
            popup.tooltip = applied
                ? "Apply switches the puppet on the avatar to the new axes: it gets new parameter names and the old parameters nothing else uses are removed. The labels stay."
                : "2 axes: one stick (X, Y), values -1 to 1. 4 axes: four values 0 to 1 (Up, Right, Down, Left). The labels stay when you switch.";
            popup.RegisterValueChangedCallback(evt =>
            {
                int axes = axisOptions.IndexOf(evt.newValue) == 1 ? 4 : 2;
                if (axes == GameObjectToggleBuilder.PuppetAxisCount(toggle))
                    return;
                EditToggle(toggle, "Toggle Tweak: Change Puppet Axes", () => { toggle.puppetAxes = axes; });
            });
            return MakeLabeled("Axes", popup, 12f);
        }

        // The name typed for axis i, as the card holds it (the first one is the card's parameterName).
        private static string PuppetNameAt(ToggleConfiguration toggle, int i)
        {
            string[] typed = GameObjectToggleBuilder.PuppetTypedNames(toggle);
            return i < typed.Length ? typed[i] : "";
        }

        // Stores one parameter name of the card. The list keeps 4 slots; parameterName stays the first name.
        private static void SetPuppetName(ToggleConfiguration toggle, int i, string name)
        {
            var list = new List<string>();
            for (int k = 0; k < 4; k++)
            {
                string typed = toggle.puppetParameters != null && k < toggle.puppetParameters.Count ? toggle.puppetParameters[k] : "";
                list.Add(typed ?? "");
            }
            // A card from before the list: its parameterName is the first name.
            if (list.All(n => n.Trim().Length == 0) && !string.IsNullOrWhiteSpace(toggle.parameterName))
                list[0] = toggle.parameterName.Trim();
            list[i] = name;
            toggle.puppetParameters = list;
            toggle.parameterName = list[0];
        }

        // The parameter name fields of a puppet card (Advanced): X, Y or Up, Right, Down, Left. Empty = Apply makes a name.
        private VisualElement BuildPuppetParameterFields(ToggleConfiguration toggle)
        {
            bool locked = GameObjectToggleBuilder.IsOnAvatar(toggle);
            string[] axisLabels = GameObjectToggleBuilder.PuppetAxisCount(toggle) == 4 ? PuppetAxisLabels4 : PuppetAxisLabels2;
            VisualElement grid = MakeFieldGrid();
            for (int i = 0; i < axisLabels.Length; i++)
            {
                int index = i;
                var field = new TextField { value = PuppetNameAt(toggle, i), isDelayed = true, isReadOnly = locked };
                SizeFixed(field, ParameterFieldWidth);
                RelaxMinWidth(field);
                field.tooltip = locked
                    ? "Remove the puppet first to rename its parameters."
                    : "Float parameter of the " + axisLabels[i] + " axis. Empty: Apply makes a name. A typed name is created only if missing.";
                field.SetEnabled(!locked);

                if (!locked)
                {
                    VisualElement input = field.Q(null, "unity-base-text-field__input") ?? field;
                    var hint = new Label("(made when applied)");
                    hint.pickingMode = PickingMode.Ignore;
                    hint.style.position = Position.Absolute;
                    hint.style.left = 6f;
                    hint.style.top = 2f;
                    hint.style.color = ToggleTweakStyle.HintText;
                    hint.style.display = string.IsNullOrEmpty(field.value) ? DisplayStyle.Flex : DisplayStyle.None;
                    input.Add(hint);
                    field.RegisterCallback<FocusInEvent>(evt => hint.style.display = DisplayStyle.None);
                    field.RegisterCallback<FocusOutEvent>(evt =>
                        hint.style.display = string.IsNullOrEmpty(field.value) ? DisplayStyle.Flex : DisplayStyle.None);
                }

                field.RegisterValueChangedCallback(evt =>
                {
                    if (GameObjectToggleBuilder.IsOnAvatar(toggle))
                    {
                        field.SetValueWithoutNotify(PuppetNameAt(toggle, index));
                        return;
                    }
                    string cleaned = (evt.newValue ?? "").Trim();
                    if (cleaned == PuppetNameAt(toggle, index))
                    {
                        field.SetValueWithoutNotify(cleaned);
                        return;
                    }
                    EditToggle(toggle, "Toggle Tweak: Change Puppet Parameter", () => SetPuppetName(toggle, index, cleaned));
                });
                grid.Add(MakeLabeled(i == 0 ? "Parameter " + axisLabels[i] : axisLabels[i], field, i == 0 ? 0f : 12f));
            }
            return grid;
        }

        // The labels of a puppet card: the name and icon the control shows at Up, Right, Down and Left (choiceOptions 1-4).
        // The four positions are fixed, so there is no add, remove or move.
        private VisualElement BuildPuppetLabelsLine(ToggleConfiguration toggle)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginLeft = ActionIndent;
            row.style.marginTop = 2;

            string[] directions = PuppetAxisLabels4;
            for (int value = 1; value <= 4; value++)
            {
                ChoiceOption option = toggle.FindChoiceOption(value);
                if (option == null)
                    continue;
                ChoiceOption captured = option;
                string direction = directions[value - 1];

                var cell = new VisualElement();
                cell.style.width = new Length(50, LengthUnit.Percent);
                cell.style.paddingRight = 6;
                cell.style.marginTop = 1;
                cell.style.marginBottom = 1;

                var chip = new VisualElement();
                ToggleTweakUi.Row(chip);
                chip.style.flexGrow = 1;
                chip.style.minHeight = 22;
                chip.style.paddingLeft = 4;
                chip.style.backgroundColor = ToggleTweakStyle.ChipShade;
                ToggleTweakStyle.Round(chip, 3);
                cell.Add(chip);

                var label = new Label(direction + ":");
                label.style.unityFontStyleAndWeight = FontStyle.Bold;
                label.style.marginRight = 2;
                label.style.width = 42;
                label.style.minWidth = 42;
                label.style.flexShrink = 0;
                chip.Add(label);

                var name = new TextField { value = option.optionName ?? "", isDelayed = true };
                SizeFlexible(name);
                RelaxMinWidth(name);
                name.style.minWidth = 50;
                name.tooltip = "Label of the " + direction + " side of the puppet in the menu.";
                name.RegisterValueChangedCallback(evt =>
                {
                    EditToggle(toggle, "Toggle Tweak: Rename Puppet Label", () => { captured.optionName = evt.newValue.Trim(); });
                });
                chip.Add(name);

                chip.Add(MakeIconField(
                    option.icon,
                    "Icon of the " + direction + " side of the puppet in the menu. Drag a texture here.",
                    newIcon =>
                    {
                        EditToggle(toggle, "Toggle Tweak: Change Puppet Icon", () => { captured.icon = newIcon; }, false);
                    },
                    IconTarget.For(toggle, captured)));
                row.Add(cell);
            }
            return row;
        }

        private static readonly string[] PuppetPositionLabels = { "Center", "Up", "Right", "Down", "Left" };

        // Gives a row one value per position (Center, Up, Right, Down, Left), all the row's Off value; a row that comes from a
        // Choice card keeps its On / Off per option (choiceRow). Rows that a puppet cannot blend are left alone.
        private static void SeedPuppetRow(ToggleAction action, bool choiceRow)
        {
            GameObjectToggleBuilder.SeedPuppetValues(action, choiceRow);
        }

        // A line under the labels when a 4-axis card has a clip with a rotation curve that Apply cannot add up.
        private VisualElement BuildPuppetNote(ToggleConfiguration toggle)
        {
            List<string> errors = GameObjectToggleBuilder.PuppetApplyErrors(toggle);
            if (errors.Count == 0)
                return null;
            var note = new Label(errors[0]);
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.color = ToggleTweakStyle.Orange;
            note.style.fontSize = 11;
            note.style.marginLeft = ActionIndent;
            note.style.marginTop = 2;
            return note;
        }

        // True when a Choice card has options or per-option row values above 4: a puppet has positions 0 to 4 only.
        private static bool ChoiceHasValuesAboveFour(ToggleConfiguration toggle)
        {
            if (toggle.choiceOptions != null && toggle.choiceOptions.Any(o => o != null && o.value > 4))
                return true;
            return toggle.actions != null && toggle.actions.Any(a => a != null && a.optionValues != null &&
                                                                     a.optionValues.Any(v => v != null && v.value > 4));
        }
    }
}

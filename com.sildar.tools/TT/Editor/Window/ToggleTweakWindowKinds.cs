using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Window code for the parameter settings: type (toggle or slider), Saved, slider default
    // and the choice list option of a group.
    public partial class ToggleTweakWindow
    {
        // The "Saved" and "Synced" check boxes of the options row of a toggle.
private void AddSavedAndSynced(VisualElement row, ToggleConfiguration toggle)
        {
            var saved = new Toggle { value = toggle.saved };
            saved.style.flexShrink = 0;
            saved.tooltip = "Checked: VRChat remembers the value when you change avatar or world.";
            saved.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Toggle Saved", () =>
                {
                    toggle.saved = evt.newValue;
                });
            });
            row.Add(MakeLabeled("Saved", saved, 12f));

            var synced = new Toggle { value = toggle.synced };
            synced.style.flexShrink = 0;
            synced.tooltip = "On: other players see the change (costs sync bits). Off: only you see it.";
            synced.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Toggle Synced", () =>
                {
                    toggle.synced = evt.newValue;
                });
            });
            row.Add(MakeLabeled("Synced", synced, 12f));
        }

        // Second row of a toggle: type, Saved and settings that depend on the type.
private VisualElement BuildOptionsRow(ToggleConfiguration toggle)
        {
            VisualElement grid = MakeFieldGrid();
            grid.Add(MakeLabeled("Type", BuildTypePopup(toggle), 0f));
            // The Advanced button follows the Type, so in a narrow window it never wraps alone to a line of its own.
            Button advancedButton = MakeAdvancedButton(AdvancedKeyOf(toggle));
            advancedButton.style.width = 90f;
            advancedButton.style.minWidth = 90f;
            grid.Add(advancedButton);

            // A puppet has no Default (its parameters start at 0): the Axes popup takes its place.
            if (toggle.kind == ToggleKind.Puppet)
            {
                grid.Add(BuildPuppetAxesPopup(toggle));
                return grid;
            }

            // The Default control sits in a slot of one fixed width (left-aligned), the same in all three kinds.
            VisualElement defaultControl = BuildDefaultControl(toggle) ?? new VisualElement();
            var defaultSlot = new VisualElement();
            defaultSlot.style.width = 120f;
            defaultSlot.style.minWidth = 120f;
            defaultSlot.style.flexShrink = 0;
            ToggleTweakUi.Row(defaultSlot);
            defaultSlot.style.justifyContent = Justify.FlexStart;
            defaultSlot.Add(defaultControl);
            // Radial cards had a "Multi-Radial (Shader)" button here; it was removed (dcain, Nov 9).
            // Float cards add material rows with "++ > Materials..." and edit Off / On in the card.

            grid.Add(MakeLabeled("Default", defaultSlot, 12f));
            if (toggle.kind == ToggleKind.Choice)
            {
                if (GameObjectToggleBuilder.HasOldStyleChoiceRows(toggle))
                    grid.Add(MakePerOptionRowsButton(toggle));
                if (ChoiceRenumber.HasGaps(toggle))
                    grid.Add(MakeCloseGapsButton(toggle));
            }
            return grid;
        }

        // The Default control depends on the type: a check box, a number or the option list.
        private VisualElement BuildDefaultControl(ToggleConfiguration toggle)
        {
            if (toggle.kind == ToggleKind.Choice)
                return BuildChoiceDefaultPopup(toggle);
            if (GameObjectToggleBuilder.GetKind(projectData, toggle) == ToggleParameterKind.Slider)
                return BuildSliderDefaultField(toggle);
            return BuildDefaultToggle(toggle);
        }

        // The Type popup: Toggle (Bool), Radial (Float), Choice (Int) or Puppet (Float).
        private VisualElement BuildTypePopup(ToggleConfiguration toggle)
        {
            bool locked = GameObjectToggleBuilder.HasAppliedContent(toggle);
            var typeOptions = new List<string> { "Toggle (Bool)", "Radial (Float)", "Choice (Int)", "Puppet (Float)" };
            int typeIndex = toggle.kind == ToggleKind.Slider ? 1 : toggle.kind == ToggleKind.Choice ? 2 : toggle.kind == ToggleKind.Puppet ? 3 : 0;
            var typePopup = new PopupField<string>("", typeOptions, typeIndex);
            typePopup.style.width = 130f;
            typePopup.style.minWidth = 130f;
            typePopup.style.flexShrink = 0;
            typePopup.style.marginLeft = 0;
            typePopup.tooltip = locked
                ? "Remove the toggle from the avatar before you change its type."
                : "Toggle (Bool): on/off. Radial (Float): 0 to 1. Choice (Int): several options in one parameter. Puppet (Float): a 2-axis or 4-axis puppet in the menu.";
            typePopup.SetEnabled(!locked);
            typePopup.RegisterValueChangedCallback(evt =>
            {
                int picked = typeOptions.IndexOf(evt.newValue);
                ToggleKind newKind = picked == 1 ? ToggleKind.Slider : picked == 2 ? ToggleKind.Choice : picked == 3 ? ToggleKind.Puppet : ToggleKind.Toggle;
                if (!ChangeToggleKind(toggle, newKind))
                    typePopup.SetValueWithoutNotify(evt.previousValue);
            });
            return typePopup;
        }

        // The starting value of a slider (0 to 1).
        private VisualElement BuildSliderDefaultField(ToggleConfiguration toggle)
        {
            var defaultValue = new FloatField { value = toggle.defaultSlider, isDelayed = true };
            SizeFixed(defaultValue, ValueWidth);
            RelaxMinWidth(defaultValue);
            defaultValue.tooltip = "Starting value of the Radial (0 to 1).";
            defaultValue.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Slider Default", () =>
                {
                    toggle.defaultSlider = Mathf.Clamp01(evt.newValue);
                });
            });
            return defaultValue;
        }

        // The Advanced part of an opened card: Parameter (read-only), Saved, Synced, Bits of a Choice card,
        // and Sync bits and Lerp of a Radial.
        private VisualElement BuildAdvancedRow(ToggleConfiguration toggle)
        {
            if (toggle.kind == ToggleKind.Puppet)
            {
                // Puppet: the 2 or 4 parameter names in their own line, then Saved and Synced.
                var puppetBox = new VisualElement();
                puppetBox.Add(BuildPuppetParameterFields(toggle));
                VisualElement savedLine = MakeFieldGrid();
                AddSavedAndSynced(savedLine, toggle);
                puppetBox.Add(savedLine);
                // The Preview button and its pad have their own row under the settings, like the Choice one.
                puppetBox.Add(BuildPuppetPreviewRow(toggle));
                return puppetBox;
            }
            VisualElement grid = MakeFieldGrid();
            grid.Add(BuildParameterField(toggle));
            AddSavedAndSynced(grid, toggle);
            if (toggle.kind == ToggleKind.Choice)
                AddChoiceBitsAndSubmenu(grid, toggle);
            if (GameObjectToggleBuilder.GetKind(projectData, toggle) == ToggleParameterKind.Slider)
            {
                grid.Add(MakeLabeled("Sync bits", BuildSliderBitsPopup(toggle), 12f));
                grid.Add(MakeLabeled("Lerp (s)", BuildSliderLerpField(toggle), 12f));
                // The Preview button has its own row under the settings (Radial only).
                var wrapper = new VisualElement();
                wrapper.Add(grid);
                wrapper.Add(BuildPreviewRow(toggle));
                return wrapper;
            }
            if (GameObjectToggleBuilder.GetKind(projectData, toggle) == ToggleParameterKind.Toggle)
            {
                // Bool toggle: the Preview button has its own row under the settings, like the Radial one.
                var boolWrapper = new VisualElement();
                boolWrapper.Add(grid);
                boolWrapper.Add(BuildBoolPreviewRow(toggle));
                return boolWrapper;
            }
            if (toggle.kind == ToggleKind.Choice)
            {
                // Choice toggle: the Preview button and the option popup have their own row under the settings.
                var choiceWrapper = new VisualElement();
                choiceWrapper.Add(grid);
                choiceWrapper.Add(BuildChoicePreviewRow(toggle));
                return choiceWrapper;
            }
            return grid;
        }

        // The parameter name. Empty: Apply makes a name. Typed: Apply uses it. Locked once the toggle is on the avatar.
        private VisualElement BuildParameterField(ToggleConfiguration toggle)
        {
            bool locked = GameObjectToggleBuilder.IsOnAvatar(toggle);
            var field = new TextField { value = toggle.parameterName ?? "", isDelayed = true, isReadOnly = locked };
            SizeFixed(field, ParameterFieldWidth);
            RelaxMinWidth(field);

            List<string> sharers = FindParameterSharers(toggle);
            string tip = locked
                ? "Remove the toggle first to rename the parameter."
                : "Parameter name. Empty: Apply makes one. A typed name is created only if missing. An existing parameter is not changed (type, Default, Saved, Synced).";
            if (sharers.Count > 0)
                tip += "\nWarning: this name is also used by " + string.Join(", ", sharers.ToArray()) + ".";
            field.tooltip = tip;
            // Grey like the Type popup when the toggle is on the avatar.
            field.SetEnabled(!locked);

            VisualElement input = field.Q(null, "unity-base-text-field__input");
            if (sharers.Count > 0 && input != null)
            {
                Color orange = ToggleTweakStyle.LevelWarning;
                input.style.borderTopColor = orange;
                input.style.borderBottomColor = orange;
                input.style.borderLeftColor = orange;
                input.style.borderRightColor = orange;
            }

            if (!locked)
            {
                var hint = new Label("(made when applied)");
                hint.pickingMode = PickingMode.Ignore;
                hint.style.position = Position.Absolute;
                hint.style.left = 6f;
                hint.style.top = 2f;
                hint.style.color = ToggleTweakStyle.HintText;
                hint.style.display = string.IsNullOrEmpty(field.value) ? DisplayStyle.Flex : DisplayStyle.None;
                (input ?? field).Add(hint);
                field.RegisterCallback<FocusInEvent>(evt => hint.style.display = DisplayStyle.None);
                field.RegisterCallback<FocusOutEvent>(evt =>
                    hint.style.display = string.IsNullOrEmpty(field.value) ? DisplayStyle.Flex : DisplayStyle.None);
            }
            else if (string.IsNullOrEmpty(field.value))
            {
                field.SetValueWithoutNotify("(made when applied)");
            }

            field.RegisterValueChangedCallback(evt =>
            {
                if (GameObjectToggleBuilder.IsOnAvatar(toggle))
                {
                    field.SetValueWithoutNotify(toggle.parameterName ?? "");
                    return;
                }
                string cleaned = (evt.newValue ?? "").Trim();
                if (cleaned == (toggle.parameterName ?? ""))
                {
                    field.SetValueWithoutNotify(cleaned);
                    return;
                }
                EditToggle(toggle, "Toggle Tweak: Change Parameter Name", () => { toggle.parameterName = cleaned; });
            });
            return MakeLabeled("Parameter", field, 0f);
        }

        // Other toggles and presets that use the same parameter name (a warning only).
        private List<string> FindParameterSharers(ToggleConfiguration toggle)
        {
            var result = new List<string>();
            string name = (toggle.parameterName ?? "").Trim();
            if (name.Length == 0 || projectData == null)
                return result;
            foreach (ToggleConfiguration other in projectData.toggles)
                if (other != null && other != toggle && (other.parameterName ?? "").Trim() == name)
                    result.Add("toggle '" + other.toggleName + "'");
            foreach (PresetConfiguration preset in projectData.presets)
                if (preset != null && (preset.parameterName ?? "").Trim() == name)
                    result.Add("preset '" + preset.presetName + "'");
            return result;
        }

        // The sync bits of a slider (VRChat SDK 3.10.6 or newer). Shown in Advanced.
        private VisualElement BuildSliderBitsPopup(ToggleConfiguration toggle)
        {
            var bitOptions = new List<string>();
            for (int bits = GameObjectToggleBuilder.MaxBits; bits >= GameObjectToggleBuilder.MinBits; bits--)
                bitOptions.Add(bits + " (" + GameObjectToggleBuilder.StepsOf(bits) + " steps)");

            int current = GameObjectToggleBuilder.ClampBits(toggle.sliderBitWidth);
            return MakeFixedPopup(bitOptions, GameObjectToggleBuilder.MaxBits - current, 120f,
                "Bits used to sync this Radial to other players. 8 = full accuracy.\n" +
                "Fewer bits use less of the sync budget (256 bits), but the Radial has fewer steps.", value =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Slider Bits", () =>
                {
                    toggle.sliderBitWidth = GameObjectToggleBuilder.MaxBits - bitOptions.IndexOf(value);
                });
            });
        }

        // The Lerp duration of a slider (VRChat SDK 3.10.6 or newer). Shown in Advanced.
        private VisualElement BuildSliderLerpField(ToggleConfiguration toggle)
        {
            var lerp = new FloatField { value = toggle.lerpDuration, isDelayed = true };
            SizeFixed(lerp, ValueWidth);
            RelaxMinWidth(lerp);
            lerp.tooltip = "Seconds to move to a new value. 0 = at once. Applies to everyone who sees the avatar.";
            lerp.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Slider Lerp", () =>
                {
                    toggle.lerpDuration = Mathf.Clamp(evt.newValue, 0f, GameObjectToggleBuilder.MaxLerp);
                });
            });
            return lerp;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The Preview button of a Choice toggle (with an option popup) and of a Preset, in the Advanced area.
    // Same button, look and row position as the Radial and Bool ones (ToggleTweakWindowPreviewButton.cs).
    // All work is done by TogglePreview. Nothing is saved.
    public partial class ToggleTweakWindow
    {
        private VisualElement BuildChoicePreviewRow(ToggleConfiguration toggle)
        {
            string id = toggle.Id;
            string reason = TogglePreview.CannotPreviewChoice(toggle, avatarRoot, out string skippedNote);

            // The toggle was edited while its preview runs: use the new data. If it cannot be previewed any more, reset.
            if (TogglePreview.IsActiveFor(id))
            {
                if (TogglePreview.ActiveMode != TogglePreview.PreviewMode.Choice || reason != null)
                    TogglePreview.Stop();
                else
                    TogglePreview.RestartChoice(avatarRoot, toggle);
            }

            VisualElement row = MakeFieldGrid();
            row.style.marginLeft = CardRowIndent;
            var button = MakePreviewButton();

            List<ChoiceOption> options = TogglePreview.ChoiceOptionsOf(toggle);
            var labels = options.Select(o => o.value + ": " + GameObjectToggleBuilder.OptionDisplayName(o)).ToList();
            if (labels.Count == 0)
                labels.Add("-");
            var popup = new PopupField<string>(labels, 0);
            popup.style.width = 170f;
            popup.style.minWidth = 100f;
            popup.style.flexShrink = 1;
            popup.style.marginLeft = 8;
            popup.tooltip = "The option to show on the avatar.";
            popup.RegisterValueChangedCallback(evt =>
            {
                int index = labels.IndexOf(evt.newValue);
                if (index >= 0 && index < options.Count)
                    TogglePreview.SetChoice(avatarRoot, toggle, options[index].value);
            });

            System.Action refresh = () =>
            {
                bool on = TogglePreview.IsActiveFor(id) && TogglePreview.ActiveMode == TogglePreview.PreviewMode.Choice;
                StylePreviewButton(button, on);
                popup.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

                int shown = on ? TogglePreview.ChoiceValue : TogglePreview.InitialChoiceValue(toggle);
                int index = options.FindIndex(o => o.value == shown);
                if (index >= 0)
                    popup.SetValueWithoutNotify(labels[index]);

                string name = index >= 0 ? labels[index] : shown.ToString();
                string tip = "Press to show option '" + name + "' on the avatar. Then you can pick another option. Nothing is saved. Press again to reset.";
                if (reason != null)
                    tip += "\nNot available: " + reason;
                else if (skippedNote != null)
                    tip += "\nSkipped: " + skippedNote + ".";
                button.tooltip = tip;
                row.tooltip = tip;
            };

            button.SetEnabled(reason == null);
            button.clicked += () =>
            {
                if (TogglePreview.IsActiveFor(id) && TogglePreview.ActiveMode == TogglePreview.PreviewMode.Choice)
                    TogglePreview.Stop();
                else
                    TogglePreview.StartChoice(avatarRoot, toggle, TogglePreview.InitialChoiceValue(toggle));
            };

            row.Add(button);
            row.Add(popup);
            refresh();

            // The row follows the preview state (a reset from elsewhere changes it without a redraw).
            row.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                TogglePreview.Changed += refresh;
                TogglePreview.ControlAttached(row, id);
                refresh();
            });
            row.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                TogglePreview.Changed -= refresh;
                TogglePreview.ControlDetached(row);
            });
            return row;
        }

        private const int PresetNotAppliedShown = 5;

        // The toggles of the preset rows that are not applied yet (each toggle once).
        private List<ToggleConfiguration> PresetNotAppliedTargets(PresetConfiguration preset)
        {
            var targets = new List<ToggleConfiguration>();
            var seen = new HashSet<string>();
            if (preset.rows != null)
            {
                foreach (PresetRow row in preset.rows)
                {
                    ToggleConfiguration target = FindPresetTarget(row);
                    if (target == null || target.applied || !seen.Add(target.Id))
                        continue;
                    targets.Add(target);
                }
            }
            return targets;
        }

        private static string PresetToggleName(ToggleConfiguration toggle)
        {
            return string.IsNullOrEmpty(toggle.toggleName) ? "(no name)" : toggle.toggleName;
        }

        // Null when every toggle, radial and Choice card of the preset rows is applied, otherwise the reason (max 5 names).
        private string PresetNotAppliedReason(PresetConfiguration preset)
        {
            List<ToggleConfiguration> targets = PresetNotAppliedTargets(preset);
            if (targets.Count == 0)
                return null;
            string list = string.Join(", ", targets.Take(PresetNotAppliedShown).Select(PresetToggleName).ToArray());
            if (targets.Count > PresetNotAppliedShown)
                list += " ... and " + (targets.Count - PresetNotAppliedShown) + " more";
            return "Apply these " + CountText(targets.Count, "toggle", "toggles") + " first: " + list;
        }

        // Under the Preview button: which toggles are not applied, each with a Show button (jumps to its card).
        private void AddPresetNotAppliedRows(VisualElement box, PresetConfiguration preset)
        {
            List<ToggleConfiguration> targets = PresetNotAppliedTargets(preset);
            if (targets.Count == 0)
                return;
            Label note = PickerLevelStyle.MakeNote("Preview needs these " + CountText(targets.Count, "toggle", "toggles") + " to be applied first.");
            note.style.marginLeft = CardRowIndent;
            box.Add(note);
            foreach (ToggleConfiguration target in targets.Take(PresetNotAppliedShown))
            {
                ToggleConfiguration captured = target;
                var row = new VisualElement();
                ToggleTweakUi.Row(row);
                row.style.marginLeft = CardRowIndent;
                var name = new Label("- " + PresetToggleName(captured));
                name.style.flexShrink = 1;
                row.Add(name);
                row.Add(ToggleTweakUi.WithLucide(MakeSmallButton("Show", "Go to this toggle in the list.", () => RevealInToggles(captured, null), 6f), "eye", "Show"));
                box.Add(row);
            }
            if (targets.Count > PresetNotAppliedShown)
            {
                Label more = PickerLevelStyle.MakeNote("... and " + (targets.Count - PresetNotAppliedShown) + " more");
                more.style.marginLeft = CardRowIndent;
                box.Add(more);
            }
        }

        // The Preview button of a Preset: shows the result of pressing the preset.
        private VisualElement BuildPresetPreviewRow(PresetConfiguration preset)
        {
            string id = preset.Id;
            string reason = TogglePreview.CannotPreviewPreset(projectData, preset, avatarRoot, out string note);

            // The preview needs every toggle of the rows to be applied (the same flag as the status dot).
            if (reason == null)
                reason = PresetNotAppliedReason(preset);

            // The preset (or a toggle it uses) was edited while its preview runs: use the new data.
            if (TogglePreview.IsActiveFor(id))
            {
                if (TogglePreview.ActiveMode != TogglePreview.PreviewMode.Preset || reason != null)
                    TogglePreview.Stop();
                else
                    TogglePreview.RestartPreset(avatarRoot, projectData, preset);
            }

            VisualElement row = MakeFieldGrid();
            row.style.marginLeft = CardRowIndent;
            var button = MakePreviewButton();

            int rowCount = preset.rows == null ? 0 : preset.rows.Count(r => r != null);
            string tip = "Preview of this preset: " + CountText(rowCount, "row", "rows");
            if (preset.turnOffRest)
                tip += " and Turn off menus (" + CountText(GameObjectToggleBuilder.GetTurnOffTargets(projectData, preset, true).Count, "toggle", "toggles") +
                       " shown Off). Toggles not on the avatar yet are skipped.";
            tip += (preset.turnOffRest ? " " : ". ") + "If two rows change the same property, the last row wins. Nothing is saved. Press again to reset.";
            if (reason != null)
                tip += "\nNot available: " + reason;
            else if (note != null)
                tip += "\nSkipped: " + note + ".";
            button.tooltip = tip;
            row.tooltip = tip;
            button.SetEnabled(reason == null);

            System.Action refresh = () =>
                StylePreviewButton(button, TogglePreview.IsActiveFor(id) && TogglePreview.ActiveMode == TogglePreview.PreviewMode.Preset);

            button.clicked += () =>
            {
                if (TogglePreview.IsActiveFor(id) && TogglePreview.ActiveMode == TogglePreview.PreviewMode.Preset)
                    TogglePreview.Stop();
                else
                    TogglePreview.StartPreset(avatarRoot, projectData, preset);
            };

            row.Add(button);
            refresh();

            row.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                TogglePreview.Changed += refresh;
                TogglePreview.ControlAttached(row, id);
                refresh();
            });
            row.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                TogglePreview.Changed -= refresh;
                TogglePreview.ControlDetached(row);
            });
            return row;
        }
    }
}

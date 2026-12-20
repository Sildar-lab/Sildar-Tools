using System.Linq;
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Window code for the kind badges (B/F/I/P), the status dot and the toggle summary text.
    public partial class ToggleTweakWindow
    {
        // Badge colors: B = Bool (blue), F = Float (purple), I = Int (green), P = Preset (red).
        internal static readonly Color BoolBadgeColor = new Color(0.28f, 0.50f, 0.85f);
        internal static readonly Color FloatBadgeColor = new Color(0.62f, 0.38f, 0.82f);
        internal static readonly Color IntBadgeColor = new Color(0.25f, 0.65f, 0.40f);
        private static readonly Color PresetBadgeColor = new Color(0.85f, 0.38f, 0.45f);

        private static VisualElement MakeStatusDot(Color color, string tooltip)
            => ToggleTweakUi.MakeStatusDot(color, tooltip);

        private static string LastPathPart(string path)
        {
            if (string.IsNullOrEmpty(path))
                return "(no target)";
            int slash = path.LastIndexOf('/');
            return slash >= 0 ? path.Substring(slash + 1) : path;
        }

        private static string DescribeShort(ToggleAction action)
        {
            string target = LastPathPart(action.targetPath);
            switch (action.actionType)
            {
                case ToggleActionType.BlendShape:
                    return "BlendShape " + action.blendShapeName + " on " + target + " (" +
                           action.onValue.ToString("0.##") + " / " + action.offValue.ToString("0.##") + ")";
                case ToggleActionType.MaterialProperty:
                    return "Material " + action.materialProperty + " on " + target;
                case ToggleActionType.Component:
                    return (action.activeWhenOn ? "Enable " : "Disable ") + GameObjectToggleBuilder.ComponentLabel(action.componentType) + " on " + target;
                case ToggleActionType.Transform:
                    return GameObjectToggleBuilder.TransformLabel(action.transformProperty) + " of " + target + " " +
                           GameObjectToggleBuilder.FormatVector(action.onVector);
                case ToggleActionType.MaterialSwap:
                    return "Swap slot " + action.materialSlot + " on " + target + " to " +
                           (action.onMaterial != null ? action.onMaterial.name : "(none)");
                default:
                    return (action.activeWhenOn ? "Show " : "Hide ") + target;
            }
        }

        // One line for a collapsed toggle: its type and what it changes.
        private string GetToggleSummary(ToggleConfiguration toggle)
        {
            ToggleParameterKind kind = GameObjectToggleBuilder.GetKind(projectData, toggle);
            if (toggle.kind == ToggleKind.Choice)
            {
                int optionCount = 0;
                if (toggle.choiceOptions != null)
                    foreach (ChoiceOption option in toggle.choiceOptions)
                        if (option != null && option.value != 0)
                            optionCount++;
                var choiceParts = new List<string>();
                foreach (ToggleAction action in toggle.actions)
                    if (action != null)
                        choiceParts.Add(DescribeShort(action) + " " + ChoiceValuesText(action));
                return "Choice card, " + CountText(optionCount, "option", "options") + ": " +
                       (choiceParts.Count == 0 ? "no actions" : string.Join("; ", choiceParts.ToArray()));
            }

            string head = kind == ToggleParameterKind.Slider ? "Radial" : "Toggle";
            if (toggle.kind == ToggleKind.Puppet)
                head = GameObjectToggleBuilder.PuppetAxisCount(toggle) + "-axis puppet";

            var parts = new List<string>();
            foreach (ToggleAction action in toggle.actions)
                if (action != null)
                    parts.Add(DescribeShort(action));

            return head + ": " + (parts.Count == 0 ? "no actions" : string.Join("; ", parts.ToArray()));
        }



        // Small badge in front of a toggle: B = Bool (toggle), F = Float (slider), I = Int (choice option).
        // The grip in front of it is the handle for drag and drop (see MakeDragBadge).
        private VisualElement MakeKindBadge(ToggleConfiguration toggle, float marginLeft = 0f)
        {
            ToggleParameterKind kind = GameObjectToggleBuilder.GetKind(projectData, toggle);
            string text;
            string description;
            Color color;
            switch (kind)
            {
                case ToggleParameterKind.Slider:
                    text = "F";
                    description = "F = Float (radial)\nA Radial from 0 to 1 (Radial Puppet control).";
                    color = FloatBadgeColor;
                    break;
                case ToggleParameterKind.Puppet:
                    text = "F";
                    description = "F = Float (puppet)\nA " + GameObjectToggleBuilder.PuppetAxisCount(toggle) +
                                  "-axis puppet control with " + GameObjectToggleBuilder.PuppetAxisCount(toggle) + " Float parameters.";
                    color = FloatBadgeColor;
                    break;
                case ToggleParameterKind.ChoiceCard:
                    text = "I";
                    description = "I = Int (Choice card)\nSeveral options of one Int parameter. One option is On at a time.";
                    color = IntBadgeColor;
                    break;
                default:
                    text = "B";
                    description = "B = Bool (toggle)\nOn or off.";
                    color = BoolBadgeColor;
                    break;
            }

            return MakeDragBadge(text, description, color, marginLeft, toggle, () => toggle.toggleName);
        }

        // The P badge of a preset, with a drag grip in front of it, like a toggle.
        private VisualElement MakePresetBadge(PresetConfiguration preset)
        {
            return MakeDragBadge("P", "P = Preset\nOne menu Button that sets several toggles at once.", PresetBadgeColor, HeaderLeftMargin, preset, () => preset.presetName);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker window, Setting and Range shots: which kinds a target allows, the row with the value / split / min / max
    // controls under the bar, and the shot of the toggle's state (one shot, or two cut into one picture).
    internal partial class IconMakerWindow
    {
        static readonly IconSplit[] Splits = { IconSplit.Diagonal, IconSplit.SideBySide };
        internal static readonly string[] SplitNames = { "Diagonal", "Side by side" };

        VisualElement stateRow;
        Label effectsHint;

        // A grey line under the bar: Kind Part (Source Shot) can not show the toggle's UV Tile Discard / dissolve effects.
        void ShowEffectsHint()
        {
            if (effectsHint == null) return;
            string names = recipe.kind == IconKind.Part && recipe.source == IconSource.Shot ? IconToggleState.EffectsPartCanNotShow(target.Toggle) : null;
            effectsHint.text = names == null ? "" : "Toggle effects (" + names + ") show with Kind Setting.";
            effectsHint.style.display = names == null ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // Part always; Setting for a toggle or a choice option; Range for an on / off or slider toggle.
        internal static IconKind[] KindsFor(IconTarget t, out string[] names)
        {
            var kinds = new List<IconKind> { IconKind.Part };
            if (t != null && t.Toggle != null)
            {
                // A Choice toggle has no state of its own: Setting needs one of its options.
                if (t.Toggle.kind != ToggleKind.Choice || t.Option != null)
                    kinds.Add(IconKind.Setting);
                if (t.Kind == IconTargetKind.Toggle && (t.Toggle.kind == ToggleKind.Toggle || t.Toggle.kind == ToggleKind.Slider))
                    kinds.Add(IconKind.Range);
            }
            var list = new List<string>();
            foreach (IconKind k in kinds)
                list.Add(KindNames[Array.IndexOf(Kinds, k)]);
            names = list.ToArray();
            return kinds.ToArray();
        }

        // The row under the bar: Setting of a slider = Value; Range = Split, Min, Max. Nothing for the other kinds.
        void ShowStateRow()
        {
            ShowEffectsHint();
            if (stateRow == null) return;
            stateRow.Clear();
            bool slider = target.Toggle != null && target.Toggle.kind == ToggleKind.Slider && target.Option == null;
            if (recipe.kind == IconKind.Setting && slider)
                stateRow.Add(StateSlider("Value", "The slider's value in the shot: 0 = Off, 1 = On.", recipe.settingValue, v => recipe.settingValue = v));
            else if (recipe.kind == IconKind.Range)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                VisualElement split = Pick("Split", "How the two shots are cut: min on the left or top left.", Splits, SplitNames, recipe.rangeStyle, v => recipe.rangeStyle = v);
                split.style.flexGrow = 1;
                split.style.flexBasis = 0;
                row.Add(split);
                row.Add(StateSlider("Min", "The value of the first shot.", recipe.rangeMin, v => recipe.rangeMin = v));
                row.Add(StateSlider("Max", "The value of the second shot.", recipe.rangeMax, v => recipe.rangeMax = v));
                stateRow.Add(row);
            }
        }

        VisualElement StateSlider(string label, string tooltip, float value, Action<float> set)
        {
            var pair = new VisualElement();
            pair.style.flexDirection = FlexDirection.Row;
            pair.style.alignItems = Align.Center;
            pair.style.flexGrow = 1;
            pair.style.flexBasis = 0;
            pair.style.marginLeft = 8;
            pair.style.marginBottom = 2;
            Label text = ToggleTweakUi.MakeSmallLabel(label, 0f);
            text.style.width = label == "Value" ? LabelWidth : 30;
            text.style.flexShrink = 0;
            pair.Add(text);
            var slider = new Slider(0f, 1f) { value = Mathf.Clamp01(value), showInputField = true };
            slider.name = "tt-iconmaker-" + label.ToLowerInvariant();
            slider.tooltip = tooltip;
            slider.style.flexGrow = 1;
            slider.style.flexShrink = 1;
            slider.RegisterValueChangedCallback(evt => { set(evt.newValue); RenderSoon(); });
            pair.Add(slider);
            return pair;
        }

        // The photo pixels of the current recipe at `size`: one shot (Part: as it is; Setting: the toggle at its value),
        // or for Range the two shots cut into one picture. notes = what the shot could not show (a locked material).
        Color32[] ShootPixels(int size, out List<string> notes)
        {
            if (studio == null)
                studio = new IconStudio(avatar);
            return IconBatch.Pixels(studio, recipe, target, size, out notes);
        }
    }
}

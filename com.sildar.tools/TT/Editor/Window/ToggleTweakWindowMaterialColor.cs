using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The color part of a material action: an On row and an Off row, each with the swatch, the hex text
    // and a grey RGBA line, then a warning when an animation already changes the color.
    public partial class ToggleTweakWindow
    {
        private const float ColorLabelWidth = 28f;
        private const float HexWidth = 92f;
        private const string AnimatedColorWarning = "Animated: this value is overwritten by the animation.";

        private bool colorRedrawPending;
        private int colorUndoGroup = -1;
        private double colorUndoTime;
        private ToggleAction colorUndoAction;
        private bool colorUndoIsOn;

        // Full-width block under the property row of a color action.
        private VisualElement BuildColorBlock(ToggleConfiguration toggle, ToggleAction action)
        {
            var block = new VisualElement();
            block.style.width = Length.Percent(100);
            block.Add(MakeColorRow(toggle, action, true));
            block.Add(MakeColorRow(toggle, action, false));

            VisualElement warning = MakeAnimatedWarning(toggle, action);
            if (warning != null)
                block.Add(warning);
            return block;
        }

        private VisualElement MakeColorRow(ToggleConfiguration toggle, ToggleAction action, bool isOn)
        {
            Color value = action.GetColor(isOn);
            var block = new VisualElement();
            block.style.marginTop = 2;

            var line = new VisualElement();
            ToggleTweakUi.Row(line);
            var label = new Label(isOn ? "On" : "Off");
            SizeFixed(label, ColorLabelWidth);
            line.Add(label);

            var swatch = new ColorField { value = value, showAlpha = true, showEyeDropper = true, hdr = value.maxColorComponent > 1f };
            swatch.tooltip = (isOn ? "Color when the toggle is on." : "Color when the toggle is off.") +
                             " Click the swatch for the picker with the alpha slider, or use the eyedropper.";
            SizeFlexible(swatch);
            RelaxMinWidth(swatch);
            line.Add(swatch);

            var hex = new TextField { value = ColorHex.Format(value), isDelayed = true };
            hex.tooltip = "Hex color #RRGGBBAA, 6 or 8 digits. With 6 digits the alpha stays.";
            SizeFixed(hex, HexWidth);
            RelaxMinWidth(hex);
            line.Add(hex);
            block.Add(line);

            var rgba = new Label(value.ToString("F3"));
            rgba.style.color = ToggleTweakStyle.Grey;
            rgba.style.marginLeft = ColorLabelWidth + 2;
            rgba.style.fontSize = 10;
            block.Add(rgba);

            WireColorRow(toggle, action, isOn, swatch, hex, rgba);
            return block;
        }

        // Swatch and hex text stay in sync. An invalid hex text is orange and ignored.
        private void WireColorRow(ToggleConfiguration toggle, ToggleAction action, bool isOn,
            ColorField swatch, TextField hex, Label rgba)
        {
            VisualElement input = hex.Q(className: TextField.inputUssClassName);
            Action<string> mark = text =>
            {
                bool valid = ColorHex.TryParse(text, action.GetColor(isOn), out Color _);
                if (input != null)
                    input.style.color = valid ? new StyleColor(StyleKeyword.Null) : new StyleColor(ToggleTweakStyle.Orange);
            };

            hex.RegisterCallback<InputEvent>(evt => mark(evt.newData));
            hex.RegisterValueChangedCallback(evt =>
            {
                if (!ColorHex.TryParse(evt.newValue, action.GetColor(isOn), out Color parsed))
                {
                    mark(evt.newValue);
                    return;
                }
                SetActionColor(toggle, action, isOn, parsed, false);
            });

            swatch.RegisterValueChangedCallback(evt =>
            {
                hex.SetValueWithoutNotify(ColorHex.Format(evt.newValue));
                mark(hex.value);
                rgba.text = evt.newValue.ToString("F3");
                SetActionColor(toggle, action, isOn, evt.newValue, true);
            });
        }

        // Changes the On or Off color. "live" = the change comes from the swatch (the picker may stay open):
        // the data changes at once, the list is drawn again when the picker is closed, and the steps of one
        // drag become one Undo step.
        private void SetActionColor(ToggleConfiguration toggle, ToggleAction action, bool isOn, Color color, bool live)
        {
            // One drag = one swatch: a change of the other swatch (or a typed hex) starts a new Undo step.
            if (!live)
                colorUndoTime = 0;
            else if (!ReferenceEquals(action, colorUndoAction) || isOn != colorUndoIsOn
                || EditorApplication.timeSinceStartup - colorUndoTime > 1.0)
            {
                colorUndoGroup = Undo.GetCurrentGroup();
                colorUndoAction = action;
                colorUndoIsOn = isOn;
            }

            EditToggle(toggle, "Toggle Tweak: Change Material Color", () =>
            {
                if (isOn)
                    action.onColor = color;
                else
                    action.offColor = color;
            }, !live);

            if (!live)
                return;
            Undo.CollapseUndoOperations(colorUndoGroup);
            colorUndoTime = EditorApplication.timeSinceStartup;
            RedrawAfterColorPicker();
        }

        private static bool IsColorPickerOpen()
        {
            EditorWindow focused = EditorWindow.focusedWindow;
            return focused != null && focused.GetType().Name.IndexOf("ColorPicker", StringComparison.Ordinal) >= 0;
        }

        // Draws the list again (status dot, validation) as soon as the color picker is closed.
        private void RedrawAfterColorPicker()
        {
            if (colorRedrawPending)
                return;
            colorRedrawPending = true;
            IVisualElementScheduledItem waiting = null;
            waiting = rootVisualElement.schedule.Execute(() =>
            {
                if (IsColorPickerOpen())
                    return;
                waiting.Pause();
                colorRedrawPending = false;
                RebuildList();
            }).Every(300);
        }

        // Orange line when a clip of the FX controller already changes this color.
        private VisualElement MakeAnimatedWarning(ToggleConfiguration toggle, ToggleAction action)
        {
            AnimatorController fx = avatarRoot != null ? AvatarDescriptorUtility.GetFxController(avatarRoot, false) : null;
            List<string> clips = GameObjectToggleBuilder.FindClipsDriving(fx, toggle, action);
            if (clips.Count == 0)
                return null;

            var warning = new Label(AnimatedColorWarning);
            warning.tooltip = "Animation clips that already change this color: " + string.Join(", ", clips.Take(8).ToArray());
            warning.style.color = ToggleTweakStyle.Orange;
            warning.style.whiteSpace = WhiteSpace.Normal;
            warning.style.marginLeft = ColorLabelWidth + 2;
            warning.style.marginTop = 2;
            return warning;
        }

        // Called when the property of a material action is chosen or typed. A Color property becomes a color
        // action: On is white, Off is the color the material has now. The same property again keeps the colors.
        private void UpdateColorKind(ToggleAction action, bool isColor, string previousProperty)
        {
            bool same = action.isColor && isColor && previousProperty == action.materialProperty;
            action.isColor = isColor;
            if (!isColor || same)
                return;

            action.onColor = Color.white;
            action.offColor = Color.white;
            Renderer renderer = GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath);
            if (GameObjectToggleBuilder.TryReadColor(renderer, action.materialProperty, out Color current))
                action.offColor = current;
        }

        // Same, for a typed name: the kind comes from the shader of the renderer.
        private void DetectColorKind(ToggleAction action, string previousProperty)
        {
            Renderer renderer = GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath);
            UpdateColorKind(action, GameObjectToggleBuilder.IsColorProperty(renderer, action.materialProperty), previousProperty);
        }
    }
}

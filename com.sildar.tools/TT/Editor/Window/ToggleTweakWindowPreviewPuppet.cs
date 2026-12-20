using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The Preview button of a puppet card with its pad (Advanced area, own row under Saved / Synced). Drag in the pad = the
    // two axes (x right, y up), release goes back to the centre. A FourAxis card uses the same pad: up = Up, right = Right,
    // down = Down, left = Left, each 0..1 from the centre. Real puppets keep their value on close; the preview does not.
    // All work is done by TogglePreview. Nothing is saved.
    public partial class ToggleTweakWindow
    {
        private const float PuppetPadSize = 96f;
        private const float PuppetDotSize = 10f;

        // True while a pad is being dragged; the Hierarchy check waits so the pad is not rebuilt under the pointer.
        private bool puppetPadDragging;

        private VisualElement BuildPuppetPreviewRow(ToggleConfiguration toggle)
        {
            string id = toggle.Id;
            string reason = TogglePreview.CannotPreviewPuppet(toggle, avatarRoot, out string skippedNote);

            // The card was edited while its preview runs: use the new data. If it cannot be previewed any more, reset.
            if (TogglePreview.IsActiveFor(id))
            {
                if (TogglePreview.ActiveMode != TogglePreview.PreviewMode.Puppet || reason != null)
                    TogglePreview.Stop();
                else
                    TogglePreview.RestartPuppet(avatarRoot, toggle);
            }

            VisualElement row = MakeFieldGrid();
            row.style.marginLeft = CardRowIndent;
            var button = MakePreviewButton();

            var pad = new VisualElement { name = "TT_PuppetPad" };
            pad.style.width = PuppetPadSize;
            pad.style.height = PuppetPadSize;
            pad.style.flexShrink = 0;
            pad.style.marginLeft = 8;
            pad.style.backgroundColor = ToggleTweakStyle.PadShade;
            SetPadBorder(pad);
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.style.position = Position.Absolute;
            dot.style.width = PuppetDotSize;
            dot.style.height = PuppetDotSize;
            dot.style.borderTopLeftRadius = PuppetDotSize / 2;
            dot.style.borderTopRightRadius = PuppetDotSize / 2;
            dot.style.borderBottomLeftRadius = PuppetDotSize / 2;
            dot.style.borderBottomRightRadius = PuppetDotSize / 2;
            dot.style.backgroundColor = ToggleTweakStyle.LevelOk;
            pad.Add(AxisLine(true));
            pad.Add(AxisLine(false));
            pad.Add(dot);
            var readout = new Label();
            readout.style.marginLeft = 8;
            readout.style.alignSelf = Align.FlexEnd;
            readout.style.unityFontStyleAndWeight = FontStyle.Normal;
            bool four = GameObjectToggleBuilder.PuppetAxisCount(toggle) == 4;
            pad.tooltip = four
                ? "Drag to preview: up = Up, right = Right, down = Down, left = Left, each 0 to 1 from the centre. Release goes back to the centre."
                : "Drag to preview: x = left / right, y = down / up (-1 to 1). Release goes back to the centre.";

            System.Action refresh = () =>
            {
                bool on = TogglePreview.IsActiveFor(id) && TogglePreview.ActiveMode == TogglePreview.PreviewMode.Puppet;
                StylePreviewButton(button, on);
                pad.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                readout.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                Vector2 value = on ? TogglePreview.PuppetPad : Vector2.zero;
                float half = (PuppetPadSize - 2f) / 2f;
                dot.style.left = half + value.x * half - PuppetDotSize / 2f;
                dot.style.top = half - value.y * half - PuppetDotSize / 2f;
                readout.text = "x " + value.x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) +
                               "  y " + value.y.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            };

            string tip = "Preview: shows this puppet on the avatar in the Scene view. Drag in the pad to move it; release goes back to the centre. " +
                         "Nothing is saved. Press again to reset.";
            if (reason != null)
                tip += "\nNot available: " + reason;
            else if (skippedNote != null)
                tip += "\nSkipped: " + skippedNote + ".";
            button.tooltip = tip;
            row.tooltip = tip;
            button.SetEnabled(reason == null);
            button.clicked += () =>
            {
                if (TogglePreview.IsActiveFor(id) && TogglePreview.ActiveMode == TogglePreview.PreviewMode.Puppet)
                    TogglePreview.Stop();
                else
                    TogglePreview.StartPuppet(avatarRoot, toggle, Vector2.zero);
            };

            bool dragging = false;
            System.Action<Vector2> moveTo = local =>
            {
                float x = Mathf.Clamp((local.x - 1f) / (PuppetPadSize - 2f) * 2f - 1f, -1f, 1f);
                float y = Mathf.Clamp(1f - (local.y - 1f) / (PuppetPadSize - 2f) * 2f, -1f, 1f);
                // Snap near the centre and the edges, so the exact positions are easy to hit.
                x = Snap(x);
                y = Snap(y);
                TogglePreview.SetPuppet(avatarRoot, toggle, new Vector2(x, y));
            };
            pad.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || !TogglePreview.IsActiveFor(id))
                    return;
                dragging = true;
                puppetPadDragging = true;
                pad.CapturePointer(evt.pointerId);
                moveTo(evt.localPosition);
                evt.StopPropagation();
            });
            pad.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (dragging)
                    moveTo(evt.localPosition);
            });
            System.Action<IPointerEvent> release = evt =>
            {
                if (!dragging)
                    return;
                dragging = false;
                puppetPadDragging = false;
                if (pad.HasPointerCapture(evt.pointerId))
                    pad.ReleasePointer(evt.pointerId);
                TogglePreview.SetPuppet(avatarRoot, toggle, Vector2.zero);
            };
            pad.RegisterCallback<PointerUpEvent>(evt => release(evt));
            pad.RegisterCallback<PointerCaptureOutEvent>(evt =>
            {
                if (!dragging)
                    return;
                dragging = false;
                puppetPadDragging = false;
                TogglePreview.SetPuppet(avatarRoot, toggle, Vector2.zero);
            });

            row.Add(button);
            row.Add(pad);
            row.Add(readout);
            refresh();

            // The row follows the preview state (a reset from elsewhere changes it without a redraw).
            row.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                TogglePreview.Changed += refresh;
                TogglePreview.ValueChanged += refresh;
                TogglePreview.ControlAttached(row, id);
                refresh();
            });
            row.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                TogglePreview.Changed -= refresh;
                TogglePreview.ValueChanged -= refresh;
                puppetPadDragging = false;
                TogglePreview.ControlDetached(row);
            });
            return row;
        }

        private static float Snap(float v)
        {
            const float zone = 0.06f;
            if (Mathf.Abs(v) < zone)
                return 0f;
            if (v > 1f - zone)
                return 1f;
            if (v < -1f + zone)
                return -1f;
            return v;
        }

        private static void SetPadBorder(VisualElement pad)
        {
            Color color = ToggleTweakStyle.Grey;
            pad.style.borderTopWidth = 1;
            pad.style.borderBottomWidth = 1;
            pad.style.borderLeftWidth = 1;
            pad.style.borderRightWidth = 1;
            pad.style.borderTopColor = color;
            pad.style.borderBottomColor = color;
            pad.style.borderLeftColor = color;
            pad.style.borderRightColor = color;
        }

        // The thin cross through the centre of the pad.
        private static VisualElement AxisLine(bool horizontal)
        {
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.style.position = Position.Absolute;
            line.style.backgroundColor = ToggleTweakStyle.PadAxis;
            float middle = (PuppetPadSize - 2f) / 2f;
            if (horizontal)
            {
                line.style.left = 0;
                line.style.right = 0;
                line.style.top = middle;
                line.style.height = 1;
            }
            else
            {
                line.style.top = 0;
                line.style.bottom = 0;
                line.style.left = middle;
                line.style.width = 1;
            }
            return line;
        }
    }
}

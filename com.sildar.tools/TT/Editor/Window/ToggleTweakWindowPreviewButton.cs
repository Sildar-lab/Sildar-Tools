using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The Preview button (and its slider) in the Advanced area of a Radial toggle. All work is done by TogglePreview.
    public partial class ToggleTweakWindow
    {
        private const string PreviewTip = "Preview: shows this Radial on the avatar in the Scene view. Nothing is saved. Press again to reset.";
        private const string PreviewSkipTip = " Only blend shape and Material property actions are shown; other actions are skipped.";

        // The Preview button lives in ToggleTweakUi (shared with Component Tweak). One-line forwarders keep the old names.
        internal static Button MakePreviewButton() => ToggleTweakUi.MakePreviewButton();

        internal static void StylePreviewButton(Button button, bool pressed) => ToggleTweakUi.StylePreviewButton(button, pressed);

        private VisualElement BuildPreviewRow(ToggleConfiguration toggle)
        {
            string id = toggle.Id;
            // The type of the toggle was changed while a Bool preview runs: reset it.
            if (TogglePreview.IsActiveFor(id) && TogglePreview.ActiveMode != TogglePreview.PreviewMode.Radial)
                TogglePreview.Stop();
            string reason = TogglePreview.CannotPreview(toggle, avatarRoot);

            // The toggle was edited while its preview runs: use the new data. If it cannot be previewed any more, reset.
            if (TogglePreview.IsActiveFor(id))
            {
                if (reason != null)
                    TogglePreview.Stop();
                else
                    TogglePreview.Restart(avatarRoot, toggle);
            }

            VisualElement row = MakeFieldGrid();
            row.style.marginLeft = CardRowIndent;
            var button = MakePreviewButton();

            var slider = new Slider(0f, 1f) { showInputField = true };
            slider.style.width = 170f;
            slider.style.minWidth = 100f;
            slider.style.flexShrink = 1;
            slider.style.marginLeft = 8;
            slider.tooltip = "Move to preview in the Scene view. 0 = Off values, 1 = On values.";
            slider.RegisterValueChangedCallback(evt => TogglePreview.SetValue(evt.newValue));

            System.Action refresh = () =>
            {
                bool on = TogglePreview.IsActiveFor(id);
                StylePreviewButton(button, on);
                slider.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (on)
                    slider.SetValueWithoutNotify(TogglePreview.Value);
            };

            string tip = reason != null ? PreviewTip + "\nNot available: " + reason : PreviewTip + PreviewSkipTip;
            button.tooltip = tip;
            row.tooltip = tip;
            button.SetEnabled(reason == null);
            button.clicked += () =>
            {
                if (TogglePreview.IsActiveFor(id))
                    TogglePreview.Stop();
                else
                    TogglePreview.Start(avatarRoot, toggle, Mathf.Clamp01(toggle.defaultSlider));
            };

            row.Add(button);
            row.Add(BuildSwapButton(toggle));
            row.Add(slider);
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

        // The "<->" button next to Preview: swaps the On and Off value of every row of the card (not the Default). One Undo step.
        private VisualElement BuildSwapButton(ToggleConfiguration toggle)
        {
            var swap = MakeSmallButton("<->",
                "Swap the On and Off values of every row of this card; the Default stays.",
                () => EditToggle(toggle, "Toggle Tweak: Swap On and Off", () => RowValueSwap.SwapAll(toggle.actions)));
            // A mouse click only: the button never keeps keyboard focus, so a later Space or Enter cannot press it again.
            swap.focusable = false;
            swap.style.marginLeft = 6;
            swap.style.marginRight = 0;
            swap.style.marginTop = 0;
            swap.style.marginBottom = 0;
            swap.style.minWidth = 32f;
            swap.style.height = 18f;
            swap.style.paddingTop = 0;
            swap.style.paddingBottom = 0;
            bool any = false;
            foreach (var action in toggle.actions)
                if (RowValueSwap.CanSwap(action))
                    any = true;
            swap.SetEnabled(any);
            return swap;
        }

        // The Preview button of a Bool toggle (Advanced area). One toggle button, no slider: it shows the Default
        // state (Default on = On look, Default off = Off look). Pressed = green. Nothing is saved.
        private VisualElement BuildBoolPreviewRow(ToggleConfiguration toggle)
        {
            string id = toggle.Id;
            bool showsOn = TogglePreview.BoolShowsOn(toggle);
            string reason = TogglePreview.CannotPreviewBool(toggle, avatarRoot, out string skippedNote);

            // The toggle was edited while its preview runs: use the new data. If it cannot be previewed any more, reset.
            if (TogglePreview.IsActiveFor(id))
            {
                if (!TogglePreview.ActiveIsBool || reason != null)
                    TogglePreview.Stop();
                else
                    TogglePreview.RestartBool(avatarRoot, toggle);
            }

            VisualElement row = MakeFieldGrid();
            row.style.marginLeft = CardRowIndent;
            var button = MakePreviewButton();

            System.Action refresh = () => StylePreviewButton(button, TogglePreview.IsActiveFor(id) && TogglePreview.ActiveIsBool);

            string tip = (showsOn ? "Shows the On state" : "Shows the Off state") +
                         (toggle.liveSetup ? " (the full look)" : " (the Default state)") + ". Nothing is saved. Press again to reset.";
            if (reason != null)
                tip += "\nNot available: " + reason;
            else if (skippedNote != null)
                tip += "\nSkipped: " + skippedNote + ".";
            button.tooltip = tip;
            row.tooltip = tip;
            button.SetEnabled(reason == null);
            button.clicked += () =>
            {
                if (TogglePreview.IsActiveFor(id) && TogglePreview.ActiveIsBool)
                    TogglePreview.Stop();
                else
                    TogglePreview.StartBool(avatarRoot, toggle);
            };

            row.Add(button);
            row.Add(BuildSwapButton(toggle));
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
    }
}

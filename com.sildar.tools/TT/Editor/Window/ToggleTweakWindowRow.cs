using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The compact row of a toggle, radial, Choice card or preset:
    // [warning, badge, fold] [name, parameter, chip: shrinks] [status, icon, "-": one piece that wraps].
    // Also the "Advanced" switch of each opened card (kept per row).
    public partial class ToggleTweakWindow
    {
        private const string AdvancedButtonName = "tt-advanced-button";
        private const float ParameterFieldWidth = 160f;
        private const float MiddleMinWidth = ToggleTweakUi.MiddleMinWidth;


        // Keys of the rows whose Advanced part is open. Serialized, so it survives a script reload.
        // A row that is not in the list is closed. Keys of deleted rows stay here; they do no harm.
        [SerializeField] private System.Collections.Generic.List<string> advancedRows = new System.Collections.Generic.List<string>();

        private static string AdvancedKeyOf(ToggleConfiguration toggle)
        {
            return "toggle:" + toggle.Id;
        }

        private static string AdvancedKeyOf(PresetConfiguration preset)
        {
            return "preset:" + preset.Id;
        }

        private bool IsAdvancedView(string key)
        {
            return advancedRows != null && advancedRows.Contains(key);
        }

        // Flips the switch of one row and redraws the list. The clicked button stays at the same place on the screen:
        // the cards above it can become taller or shorter, so the scroll position is corrected.
        private void ToggleAdvancedView(Button clicked, string key)
        {
            int index = listArea.Query<Button>(AdvancedButtonName).ToList().IndexOf(clicked);
            float top = clicked.worldBound.y;
            Vector2 offset = listArea.scrollOffset;
            if (advancedRows == null)
                advancedRows = new System.Collections.Generic.List<string>();
            if (!advancedRows.Remove(key))
                advancedRows.Add(key);
            RebuildList();
            if (index < 0)
                RestoreListScroll(listArea, offset);
            else
                KeepButtonInPlace(index, top);
        }

        // After the redraw, moves the scroll so that the index-th Advanced button is again at screen height 'top'.
        private void KeepButtonInPlace(int index, float top)
        {
            ScrollView area = listArea;
            System.Action fix = () =>
            {
                System.Collections.Generic.List<Button> buttons = area.Query<Button>(AdvancedButtonName).ToList();
                if (index >= buttons.Count)
                    return;
                float delta = buttons[index].worldBound.y - top;
                if (Mathf.Abs(delta) > 0.5f)
                    area.scrollOffset = new Vector2(area.scrollOffset.x, Mathf.Max(0f, area.scrollOffset.y + delta));
            };
            EventCallback<GeometryChangedEvent> onGeometry = null;
            onGeometry = evt =>
            {
                area.contentContainer.UnregisterCallback(onGeometry);
                fix();
            };
            area.contentContainer.RegisterCallback(onGeometry);
            area.schedule.Execute(fix).ExecuteLater(30);
        }

        // The "Advanced" arrow of an opened card. It changes only this card.
        private Button MakeAdvancedButton(string key)
        {
            Button button = null;
            button = MakeSmallButton("Advanced", "Show or hide the advanced settings of this card.",
                () => ToggleAdvancedView(button, key), 12f);
            button.name = AdvancedButtonName;
            button.style.color = Color.white; // the button is dark in both themes
            // Blue while the advanced settings of the card are shown, grey while they are hidden.
            button.style.backgroundColor = IsAdvancedView(key) ? ToggleTweakStyle.AdvancedButtonOpenBg : ToggleTweakStyle.AdvancedButtonBg;
            return button;
        }

        // The header line of a card. It wraps: the right part moves to a second line in a narrow window.
        private static VisualElement MakeCardHeader(Color background)
            => ToggleTweakUi.MakeCardHeader(background);

        // The name of a folded card: a small chip.
        private static Label MakeNameChip(string name, string tooltip)
        {
            var chip = new Label(string.IsNullOrEmpty(name) ? "(no name)" : name);
            chip.tooltip = tooltip;
            chip.style.backgroundColor = ToggleTweakStyle.NameChip;
            chip.style.unityFontStyleAndWeight = FontStyle.Bold;
            chip.style.paddingLeft = 6;
            chip.style.paddingRight = 6;
            chip.style.marginLeft = 2;
            chip.style.marginRight = 4;
            chip.style.flexShrink = 1;
            chip.style.minWidth = 30;
            ToggleTweakUi.Ellipsis(chip, true);
            ToggleTweakStyle.Round(chip, 3);
            return chip;
        }

        // The parameter name in grey. It shrinks with "..." when the row is narrow. null = no parameter yet.
        private static Label MakeParameterLabel(string parameterName)
        {
            if (string.IsNullOrEmpty(parameterName))
                return null;

            var label = new Label(parameterName);
            label.tooltip = "Parameter: " + parameterName;
            label.style.color = ToggleTweakStyle.LightGrey;
            label.style.flexShrink = 1;
            label.style.minWidth = 0;
            ToggleTweakUi.Ellipsis(label, true);
            return label;
        }

        // The middle part of the header: it takes the free width and shrinks first. Null items are skipped.
        private static VisualElement MakeRowMiddle(params VisualElement[] items)
            => ToggleTweakUi.MakeRowMiddle(items);

        // Same, with an own minimum width (an opened card: name field 80 + parent button 70).
        private static VisualElement MakeRowMiddle(float minWidth, params VisualElement[] items)
            => ToggleTweakUi.MakeRowMiddle(minWidth, items);

        // The right part of the header (status, icon, "-"). It never shrinks. When the window is
        // narrow it moves to a second line as one piece, at the right side.
        private static VisualElement MakeRowEnd(params VisualElement[] items)
            => ToggleTweakUi.MakeRowEnd(items);

        // The fixed slot of the status dot in a card header. Same width in every header, so the dot, icon and "-" stay at the same x from the right.
        private const float DotSlotWidth = ToggleTweakUi.DotSlotWidth;

        private static VisualElement MakeDotSlot(VisualElement dot)
            => ToggleTweakUi.MakeDotSlot(dot);

        // One outer look for the box of a toggle, radial, Choice card and preset (same margins and padding).
        private static void StyleCardBoxSpacing(VisualElement box)
            => ToggleTweakUi.StyleCardBoxSpacing(box);

        // A wrapping line of small fields (the opened card).
        private static VisualElement MakeFieldGrid()
            => ToggleTweakUi.MakeFieldGrid();

        // A label with its control. They wrap together as one piece.
        private static VisualElement MakeLabeled(string text, VisualElement control, float marginLeft)
            => ToggleTweakUi.MakeLabeled(text, control, marginLeft);

        // The resolved parameter name as read-only text (Advanced).
        private static VisualElement MakeParameterField(string parameterName)
        {
            var field = new TextField
            {
                value = string.IsNullOrEmpty(parameterName) ? "(made when applied)" : parameterName,
                isReadOnly = true
            };
            field.tooltip = "The parameter of this control. Made by Apply; cannot be changed here.";
            SizeFixed(field, ParameterFieldWidth);
            RelaxMinWidth(field);
            return MakeLabeled("Parameter", field, 0f);
        }
    }
}

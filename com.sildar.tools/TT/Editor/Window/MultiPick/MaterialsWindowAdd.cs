using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // One property of the Add properties list: what to add and the On / Off values of its rows.
    internal class PropertyPick
    {
        // The name before renaming (each material resolves its own final name later).
        public string baseName;
        public string label;
        public bool isColor;
        public bool isRange;
        // Int: whole numbers only. Bool: 0 or 1 only (see MaterialPickValues.Normalize).
        public bool isInt;
        public bool isBool;
        public float min;
        public float max = 1f;
        // Same defaults as the single '+ Material': On 1, Off 0 (clamped to the range); a color is On white, Off = the current color.
        public float onValue = 1f;
        public float offValue = 0f;
        public Color onColor = Color.white;
    }

    // What the window hands to the main window: the new rows (each knows its PropertyPick).
    internal class MaterialAddResult
    {
        public readonly List<PropertyPick> picks = new List<PropertyPick>();
        public readonly List<MaterialPropertyRow> rows = new List<MaterialPropertyRow>();
    }

    // The Add properties panel: the list of picked properties with On / Off, the summary and the Add button.
    // The window never writes to the project data; the main window turns the result into ToggleActions.
    internal partial class MaterialsWindow
    {
        private const int MaxSummaryLines = 200;

        private readonly List<PropertyPick> picks = new List<PropertyPick>();
        private Func<string, string, bool> isAdded;
        private Action<MaterialAddResult> onAdd;
        private VisualElement addPanelHost;
        private int lastNewCount;
        // The two Set all boxes (Off / On, or Min / Max on a Slider card) and their Set all button.
        private float setAllOff;
        private float setAllOn = 1f;

        // Off / On of a Bool or Choice card, Min / Max of a Slider card.
        private string LowWord { get { return sliderCard ? "Min" : "Off"; } }
        private string HighWord { get { return sliderCard ? "Max" : "On"; } }

        private void SetAll()
        {
            Focusable focused = rootVisualElement.focusController != null ? rootVisualElement.focusController.focusedElement : null;
            if (focused != null)
                focused.Blur();
            MaterialPickValues.SetAll(picks, false, setAllOff);
            MaterialPickValues.SetAll(picks, true, setAllOn);
            BuildAddPanel();
            Refresh();
        }

        // ------------------------------------------------------------------ properties panel

        private void BuildAddPanel()
        {
            modeHost.Clear();
            Label headerLabel;
            modeHost.Add(MakeSectionHeader("Properties (" + picks.Count + ")", ToggleTweakStyle.Blue, out headerLabel));

            var tools = new VisualElement();
            ToggleTweakUi.Row(tools);
            tools.style.marginTop = 4;
            Button add = null;
            add = ToggleTweakUi.MakeSmallButton("+ Property", "Pick a float, range, color or vector part property of the checked materials.",
                () => ShowPicker(add.worldBound, true, OnPropertyPicked));
            tools.Add(add);
            if (picks.Count > 0)
            {
                // Set all: an Off and an On (Min / Max) for every property in the list, written by the Set all button
                // (each property keeps its own limits and kind).
                tools.Add(ToggleTweakUi.MakeLabel(LowWord, null, null, false, 0f, null, null, 10f, 2f));
                var lowField = new FloatField { value = setAllOff };
                SmallField(lowField, 50f);
                lowField.RegisterValueChangedCallback(e => setAllOff = e.newValue);
                tools.Add(lowField);
                tools.Add(ToggleTweakUi.MakeLabel(HighWord, null, null, false, 0f, null, null, 6f, 2f));
                var highField = new FloatField { value = setAllOn };
                SmallField(highField, 50f);
                highField.RegisterValueChangedCallback(e => setAllOn = e.newValue);
                tools.Add(highField);
                tools.Add(ToggleTweakUi.MakeSmallButton("Set all", "Set the " + LowWord + " and " + HighWord + " of every property in the list to these two numbers.",
                    SetAll, 4f));
            }
            modeHost.Add(tools);

            addPanelHost = new VisualElement();
            modeHost.Add(addPanelHost);
            if (picks.Count == 0)
                addPanelHost.Add(ToggleTweakUi.MakeLabel("No property yet. Add one with + Property.", ToggleTweakStyle.Grey, null, true, null, null, null, 4f, 4f, 4f));
            foreach (PropertyPick pick in picks)
                addPanelHost.Add(BuildPickRow(pick));
        }

        private void OnPropertyPicked(PickerItem item)
        {
            if (closing || item == null || string.IsNullOrEmpty(item.name))
                return;
            if (picks.Any(p => p.baseName == item.name))
                return;
            var pick = new PropertyPick
            {
                baseName = item.name,
                label = string.IsNullOrEmpty(item.label) ? item.name : item.label,
                isColor = item.isColor,
                isRange = item.isRange,
                isInt = item.isInt,
                isBool = item.isBool,
                min = item.min,
                max = item.max
            };
            pick.onValue = MaterialPickValues.Normalize(pick, pick.onValue);
            pick.offValue = MaterialPickValues.Normalize(pick, pick.offValue);
            picks.Add(pick);
            BuildAddPanel();
            Refresh();
        }

        private VisualElement BuildPickRow(PropertyPick pick)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = 2;
            row.style.paddingTop = 2;
            row.style.paddingBottom = 2;
            row.style.paddingLeft = 4;
            row.style.backgroundColor = ToggleTweakStyle.BoxTint;
            ToggleTweakStyle.Round(row, 3);

            row.Add(pick.isColor
                ? ToggleTweakUi.MakeBadge("C", "A Color property: On is the color below, Off is the color now.", ToggleTweakStyle.Yellow)
                : pick.isBool
                    ? ToggleTweakUi.MakeBadge("B", "An On / Off property: Off is 0, On is 1.", ToggleTweakUi.FloatBadgeColor)
                    : pick.isInt
                        ? ToggleTweakUi.MakeBadge("I", "A whole number property (Int).", ToggleTweakUi.FloatBadgeColor)
                        : ToggleTweakUi.MakeBadge("F", "A number property (float, range or a vector part).", ToggleTweakUi.FloatBadgeColor));

            string range = pick.isBool ? "   [0 or 1]" : pick.isRange ? "   [" + pick.min.ToString("0.##") + " to " + pick.max.ToString("0.##") + "]" : "";
            Label name = ToggleTweakUi.MakeLabel(pick.label + (pick.label == pick.baseName ? "" : "   (" + pick.baseName + ")") + range,
                null, null, false, 1f, 60f, null, 2f, 6f);
            // The name keeps its text width; the free room goes to the slider (no gap between them).
            name.style.flexGrow = 0;
            name.style.flexShrink = 1;
            name.style.overflow = Overflow.Hidden;
            name.tooltip = pick.baseName;
            row.Add(name);

            if (!pick.isColor)
            {
                // Off field, slider, On field in one block (they wrap together); a drag writes the same values as typing.
                var slider = new ToggleTweakValueSlider(pick.isRange ? pick.min : 0f, pick.isRange ? pick.max : 1f, pick.onValue, pick.offValue);
                FloatField onField = MakeValueField(pick, true, slider);
                FloatField offField = MakeValueField(pick, false, slider);
                slider.TintFields(onField, offField);
                slider.onChanged = (isOn, value) =>
                {
                    value = MaterialPickValues.Normalize(pick, value);
                    if (isOn)
                        pick.onValue = value;
                    else
                        pick.offValue = value;
                    (isOn ? onField : offField).SetValueWithoutNotify(value);
                };
                VisualElement group = ToggleTweakValueSlider.MakeGroup(
                    ToggleTweakUi.MakeLabel(LowWord, null, null, false, 0f, null, null, 4f, 2f), offField, slider, onField,
                    ToggleTweakUi.MakeLabel(HighWord, null, null, false, 0f, null, null, 2f, 2f));
                group.style.flexGrow = 1;
                row.Add(group);
            }
            else
            {
                row.Add(ToggleTweakUi.MakeLabel("On", null, null, false, 0f, null, null, 4f, 2f));
                var colorField = new ColorField { value = pick.onColor, showAlpha = false };
                SmallField(colorField, 80f);
                colorField.RegisterValueChangedCallback(e => pick.onColor = e.newValue);
                row.Add(colorField);
                row.Add(ToggleTweakUi.MakeLabel("Off: each material's color now", ToggleTweakStyle.Grey, null, false, 0f, null, 10f, 6f));
            }

            PropertyPick captured = pick;
            row.Add(ToggleTweakUi.MakeSmallRemoveButton("Remove this property from the list.", () =>
            {
                picks.Remove(captured);
                BuildAddPanel();
                Refresh();
            }));
            return row;
        }

        private FloatField MakeValueField(PropertyPick pick, bool isOn, ToggleTweakValueSlider slider)
        {
            var field = new FloatField { value = isOn ? pick.onValue : pick.offValue };
            SmallField(field, 60f);
            field.RegisterValueChangedCallback(e =>
            {
                float value = MaterialPickValues.Normalize(pick, e.newValue);
                if (!Mathf.Approximately(value, e.newValue))
                    field.SetValueWithoutNotify(value);
                if (isOn)
                    pick.onValue = value;
                else
                    pick.offValue = value;
                slider.SetValues(pick.onValue, pick.offValue);
            });
            return field;
        }

        // ------------------------------------------------------------------ summary and main button

        private ToggleAction MakeRowAction(MaterialPropertyRow row, PropertyPick pick)
        {
            return new ToggleAction
            {
                actionType = ToggleActionType.MaterialProperty,
                targetPath = row.targetPath,
                rendererTypeName = row.rendererTypeName,
                materialProperty = row.property,
                isColor = pick.isColor
            };
        }

        private string ExistsWhere { get { return menuMode ? "the menu" : "the card"; } }

        // Asks the card now (isAdded is live), so the summary and the count follow Undo and edits in the main window.
        private bool RowExists(MaterialPropertyRow row)
        {
            return isAdded != null && isAdded(row.targetPath, row.property);
        }

        private void RefreshAdd()
        {
            if (summaryHost == null)
                return;
            VisualElement body = BeginSummary(menuMode ? "Will be created in " + toggleName + " (one toggle per row)" : "Will be added to " + toggleName);

            List<Material> materials = materialList.Selected;
            lastNewCount = 0;
            if (materials.Count == 0 || picks.Count == 0)
            {
                body.Add(MakeNote("Check at least one material and add a property with + Property.", false));
                UpdateMainButton();
                return;
            }

            if (markOnSave && MarkOptions[markMode] == "Renamed")
                body.Add(ToggleTweakUi.MakeLabel("Unmarked properties are renamed on Add; the final names may differ from this list.",
                    ToggleTweakStyle.Grey, null, true, null, null, 10f, null, null, 3f));

            int lines = 0;
            int hidden = 0;
            var warnings = new List<string>();
            foreach (PropertyPick pick in picks)
            {
                var notes = new List<string>();
                List<MaterialPropertyRow> rows = MaterialPropertyRows.Resolve(avatar, materials, pick.baseName, notes);
                int fresh = rows.Count(r => !RowExists(r));
                lastNewCount += fresh;
                body.Add(ToggleTweakUi.MakeLabel("  " + pick.label + "   (" + pick.baseName + ")   " + fresh + " new" +
                                                 (rows.Count > fresh ? ", " + (rows.Count - fresh) + " already in " + ExistsWhere : ""),
                    null, FontStyle.Bold, true, null, null, null, null, null, 4f));
                foreach (MaterialPropertyRow row in rows)
                {
                    bool exists = RowExists(row);
                    if (!exists)
                    {
                        string warning = MaterialPropertyRows.WarningOf(row, MakeRowAction(row, pick));
                        if (warning != null && !warnings.Contains(warning))
                            warnings.Add(warning);
                    }
                    if (lines >= MaxSummaryLines)
                    {
                        hidden++;
                        continue;
                    }
                    lines++;
                    body.Add(ToggleTweakUi.MakeLabel("      " + row.targetPath + ":  " + row.property + "  (" + row.material.name + ")" +
                                                     (exists ? "   [already in " + ExistsWhere + "]" : ""),
                        exists ? (Color?)ToggleTweakStyle.Grey : null, null, true, null, null, 10f));
                }
                // One note per property: the names of the ticked materials that do not have it.
                if (notes.Count > 0)
                {
                    List<string> names = notes.Select(n =>
                    {
                        string[] part = n.Split('\'');
                        return part.Length > 1 ? part[1] : n;
                    }).ToList();
                    body.Add(MakeNote(names.Count + (names.Count == 1 ? " checked material does not have '" : " checked materials do not have '") + pick.baseName + "': " +
                                      string.Join(", ", names.Take(8).ToArray()) + (names.Count > 8 ? ", ..." : "") + ".", false));
                }
            }
            if (hidden > 0)
                body.Add(ToggleTweakUi.MakeLabel("      ... and " + hidden + " more.", ToggleTweakStyle.Grey, null, false, null, null, 10f));
            foreach (string warning in warnings)
                body.Add(MakeNote(warning + "  (After Add, use the fix button in the validation list.)", true));
            UpdateMainButton();
        }

        private void UpdateMainButton()
        {
            if (mainButton == null)
                return;
            mainButton.text = lastNewCount > 0 ? "Add " + lastNewCount : "Add";
            mainButton.SetEnabled(lastNewCount > 0);
            Color dot = lastNewCount > 0 ? ToggleTweakStyle.Green : ToggleTweakStyle.Grey;
            barDot.style.backgroundColor = dot;
            barHint.text = lastNewCount > 0 ? "" : "Check materials and add a property first (rows already in " + ExistsWhere + " are skipped).";
            barHint.style.display = lastNewCount > 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // ------------------------------------------------------------------ Add

        private void OnMainClicked()
        {
            if (closing)
                return;
            Focusable focused = rootVisualElement.focusController != null ? rootVisualElement.focusController.focusedElement : null;
            if (focused != null)
                focused.Blur();
            if (project == null || avatar == null || onAdd == null || picks.Count == 0)
                return;
            List<Material> materials = materialList.Selected;
            if (materials.Count == 0)
                return;

            // No new row with today's marks -> no marks either: the click changes nothing (wave 2 bug 7).
            if (NewRows(materials).rows.Count == 0)
            {
                Refresh();
                return;
            }

            // Mark first (the names depend on the marks: Renamed), then resolve again.
            // The marks and the added rows are one Undo step (audit POP-4): the marks open the group, the add joins it below.
            // The marks are saved only after the add (only the marked materials); a revert below leaves no file changed.
            int markUndoGroup = -1;
            var markedMaterials = new List<Material>();
            var copyPaths = new List<string>();
            if (markOnSave)
            {
                markUndoGroup = UndoGroup.Begin("Toggle Tweak: Add Material Rows");
                // ADR 2026-11-26: the marks go on the avatar's TT_ copies, never on the creator's files.
                // Only the materials that get a mark are copied: one that is marked already, or whose shader has no marks
                // (lilToon), keeps its creator material in the slots.
                HashSet<Material> toMark = ColorRadialBuilder.MaterialsToMark(MarkRequest(materials));
                string folder = ToggleAssetManager.EnsureFolder(ToggleAssetManager.DuplicatesFolder(project, avatar));
                Dictionary<Material, Material> copies = MaterialCopies.UseCopies(avatar, materials.Where(toMark.Contains), folder, copyPaths, out string failed);
                if (copies == null)
                {
                    Undo.RevertAllDownToGroup(markUndoGroup);
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                        "Nothing was marked: could not make a TT_ copy of " + failed + ".", "OK");
                    return;
                }
                if (copyPaths.Count > 0)
                    MaterialCopies.WarnSwapBack(project, avatar, copies.Where(c => c.Key != c.Value).Select(c => c.Key));
                materials = materials.Select(m => copies.TryGetValue(m, out Material copy) ? copy : m).ToList();
                var skipped = new List<string>();
                ColorRadialBuilder.MarkUnmarked(MarkRequest(materials), MarkOptions[markMode], skipped, false, markedMaterials);
                if (skipped.Count > 0)
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                        "These properties were not marked, because the material is locked. Unlock the material, " +
                        "mark them, and lock it again:\n\n- " + string.Join("\n- ", skipped.ToArray()), "OK");
            }

            MaterialAddResult result = NewRows(materials);
            if (result.rows.Count == 0)
            {
                // Nothing is added: the marks made for it are taken back, so the click changes nothing.
                if (markUndoGroup >= 0)
                    Undo.RevertAllDownToGroup(markUndoGroup);
                MaterialCopies.DeleteCopies(copyPaths);
                Refresh();
                return;
            }

            Action<MaterialAddResult> callback = onAdd;
            closing = true;
            Close();
            callback(result);
            ColorRadialBuilder.SaveMaterials(markedMaterials);
            // The group keeps the name UndoGroup.Begin gave it (naming the current group again made an empty extra step).
            if (markUndoGroup >= 0)
                Undo.CollapseUndoOperations(markUndoGroup);
        }

        // One radial per pick on these materials: what the marks are read and written for.
        private ColorRadialRequest MarkRequest(List<Material> materials)
        {
            var request = new ColorRadialRequest();
            request.materials.AddRange(materials);
            foreach (PropertyPick pick in picks)
            {
                var spec = new RadialSpec { name = pick.label };
                spec.properties.Add(pick.baseName);
                request.radials.Add(spec);
            }
            return request;
        }

        // The rows of every pick on these materials that are not in the card yet, with today's marks.
        private MaterialAddResult NewRows(List<Material> materials)
        {
            var result = new MaterialAddResult();
            foreach (PropertyPick pick in picks)
            {
                result.picks.Add(pick);
                foreach (MaterialPropertyRow row in MaterialPropertyRows.Resolve(avatar, materials, pick.baseName, null))
                {
                    if (RowExists(row))
                        continue;
                    row.pick = pick;
                    result.rows.Add(row);
                }
            }
            return result;
        }
    }
}

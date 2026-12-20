using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // A Choice row with a value per option (redesign plan Stage 2b): what it changes on line 1, one small field per option
    // on line 2 (Default = option 0). Replaces the "on in options ..." rows for that property.
    public partial class ToggleTweakWindow
    {
        private const string OptionRowHeadName = "tt-option-row-head";

        private VisualElement BuildOptionValuesRow(ToggleConfiguration toggle, ToggleAction action)
        {
            var box = new VisualElement();
            box.style.marginLeft = CardRowIndent - 2f;
            box.style.marginTop = 2;

            // The drag grip goes into this line (ToggleBox), so the row is two lines: what it changes, then the values.
            var head = new VisualElement { name = OptionRowHeadName };
            ToggleTweakUi.Row(head);
            box.Add(head);

            // Line 1 like the other rows: type icon, object, what it changes, x.
            string what = GameObjectToggleBuilder.DescribeAction(action);
            int colon = what.IndexOf(": ", System.StringComparison.Ordinal);
            string whatText = colon > 0 ? what.Substring(0, colon) : what;
            int typeIndex = ActionTypeIndex(action);
            head.Add(MakeTypeIconBox(typeIndex));

            var target = new ObjectField
            {
                objectType = typeof(GameObject), allowSceneObjects = true,
                value = avatarRoot != null ? GameObjectToggleBuilder.ResolveTarget(avatarRoot, action.targetPath) : null
            };
            target.tooltip = whatText;
            SizeFlexible(target);
            RelaxMinWidth(target);
            target.style.minWidth = TargetMinWidth;
            target.RegisterValueChangedCallback(evt =>
            {
                GameObject chosen = evt.newValue as GameObject;
                if (chosen == null || avatarRoot == null || !IsValidTarget(chosen))
                {
                    target.SetValueWithoutNotify(evt.previousValue);
                    return;
                }
                EditToggle(toggle, "Toggle Tweak: Assign Action Target", () =>
                    action.targetPath = AvatarDescriptorUtility.PathOf(chosen.transform, avatarRoot.transform));
            });
            head.Add(target);

            var property = new Label(OptionRowPropertyText(action));
            property.tooltip = whatText + (toggle.kind == ToggleKind.Puppet
                ? "\nOne value per position (Center, Up, Right, Down, Left)."
                : "\nOne value per option (Default = option 0).");
            ToggleTweakUi.Size(property, OptionPropertyWidth, 18);
            property.style.flexShrink = 1;
            property.style.minWidth = 40;
            property.style.marginLeft = 3;
            property.style.paddingLeft = 4;
            property.style.paddingRight = 4;
            property.style.unityTextAlign = TextAnchor.MiddleLeft;
            property.style.backgroundColor = ToggleTweakStyle.ReadOnlyChipBg;
            property.style.borderTopLeftRadius = property.style.borderTopRightRadius =
                property.style.borderBottomLeftRadius = property.style.borderBottomRightRadius = 3;
            ToggleTweakUi.Ellipsis(property, true);
            head.Add(property);
            head.Add(MakeSmallRemoveButton("Remove this action from the card.", () => RemoveAction(toggle, action)));

            // Line 2: one fixed-width cell per option, so the columns line up from row to row.
            var values = new VisualElement();
            values.style.flexDirection = FlexDirection.Row;
            values.style.flexWrap = Wrap.Wrap;
            values.style.marginLeft = OptionValuesIndent;
            values.style.flexGrow = 1;
            // The row warning sits at the right end of this line, right under the "x" of line 1.
            var valuesLine = new VisualElement();
            valuesLine.style.flexDirection = FlexDirection.Row;
            valuesLine.Add(values);
            VisualElement rowWarning = MakeActionWarning(toggle, action);
            if (rowWarning != null)
            {
                // A column as wide as the "x" (same side margins), the "!" centered in it and centered on the line.
                var warnColumn = new VisualElement();
                warnColumn.style.width = ToggleTweakUi.DeleteWidth;
                warnColumn.style.flexShrink = 0;
                warnColumn.style.marginLeft = 4;
                warnColumn.style.marginRight = 5;
                warnColumn.style.alignItems = Align.Center;
                warnColumn.style.justifyContent = Justify.Center;
                rowWarning.style.marginLeft = 0;
                rowWarning.style.marginRight = 0;
                warnColumn.Add(rowWarning);
                valuesLine.style.alignItems = Align.Center;
                valuesLine.Add(warnColumn);
            }
            box.Add(valuesLine);

            // List order, same as the options line (value 0 sits where the list has it).
            var options = GameObjectToggleBuilder.CardOptions(toggle).Select(o => o.value).ToList();
            if (toggle.kind == ToggleKind.Puppet)
                options = new List<int> { 0, 1, 2, 3, 4 };   // fixed columns: Center, Up, Right, Down, Left
            if (!options.Contains(0))
                options.Insert(0, 0);
            bool onOff = IsOnOffMaterialRow(action);
            foreach (int value in options.Distinct())
                values.Add(MakeOptionValueField(toggle, action, value, onOff));
            return box;
        }

        // A Material property row whose property is an On / Off switch on the row's renderer (a Toggle in the shader, a
        // Poiyomi UDIM discard tile, a ThryMultiFloatButtons entry): its options get check boxes (ticked = 1) instead of
        // number fields. False when the renderer or the property cannot be found.
        private bool IsOnOffMaterialRow(ToggleAction action)
        {
            if (action.actionType != ToggleActionType.MaterialProperty || action.IsColorAction || avatarRoot == null)
                return false;
            GameObject target = GameObjectToggleBuilder.ResolveTarget(avatarRoot, action.targetPath);
            Renderer renderer = target != null ? target.GetComponent<Renderer>() : null;
            if (renderer == null)
                return false;
            foreach (Material material in renderer.sharedMaterials)
                if (material != null && material.HasProperty(action.materialProperty))
                    return MaterialPickValues.IsOnOffProperty(material.shader, action.materialProperty);
            return false;
        }

        private const float OptionPropertyWidth = 150f;
        private const float OptionLabelWidth = 58f;
        // Checkbox cells: the name first, then the box, 4 px between them (STYLE.md: "Text [x]"). Every cell is outlined (padding inside, 6 px between
        // cells).
        private const float OptionToggleWidth = 16f;
        private const float OptionPairGap = 4f;
        private const float OptionCellSpacing = 6f;
        private const float OptionCellPad = 3f;
        // Inner width of a stacked number cell (the outlined cell is 8 px wider: padding and border).
        private const float OptionStackedWidth = 76f;
        // Under the object field: grip + type icon.
        private const float OptionValuesIndent = 46f;

        // The width of one option cell (name + field; number cells stack the name above the field), the same in every row of that type. onOff: check box cell.
        private static float OptionCellWidth(ToggleAction action, bool onOff)
        {
            if (IsStackedFloat(action, onOff))
                return OptionStackedWidth;
            if (onOff)
                return OptionToggleWidth + OptionPairGap + OptionLabelWidth;
            switch (action.actionType)
            {
                case ToggleActionType.GameObject:
                case ToggleActionType.Component: return OptionToggleWidth + OptionPairGap + OptionLabelWidth;
                case ToggleActionType.MaterialSwap: return OptionLabelWidth + 136f;
                case ToggleActionType.Transform: return OptionLabelWidth + 200f;
                default: return OptionLabelWidth + 64f;   // a color cell (the float cells are stacked, above)
            }
        }

        // A plain number cell (blend shape, material float, ...): the name sits above its field, so six options fit on one
        // line of the default window (cell + 6 px gap = 90 px, 6 cells = 540 px of the 545 px under a row warning) and the
        // name gets 76 px instead of 58. Check box, color, material and transform cells keep the name beside the control.
        private static bool IsStackedFloat(ToggleAction action, bool onOff)
        {
            if (onOff || action.IsColorAction)
                return false;
            switch (action.actionType)
            {
                case ToggleActionType.GameObject:
                case ToggleActionType.Component:
                case ToggleActionType.MaterialSwap:
                case ToggleActionType.Transform: return false;
                default: return true;
            }
        }

        // What the row changes on its object (the second field of the other rows).
        private static string OptionRowPropertyText(ToggleAction action)
        {
            switch (action.actionType)
            {
                case ToggleActionType.GameObject: return "Shown";
                case ToggleActionType.BlendShape: return action.blendShapeName;
                case ToggleActionType.MaterialProperty: return action.materialProperty;
                case ToggleActionType.MaterialSwap: return "Slot " + action.materialSlot;
                case ToggleActionType.Component:
                    string type = action.componentType ?? "";
                    int dot = type.LastIndexOf('.');
                    return "Enabled: " + (dot >= 0 ? type.Substring(dot + 1) : type);
                case ToggleActionType.Transform:
                    int i = System.Array.IndexOf(TransformPropertyNames, action.transformProperty);
                    return i >= 0 ? TransformLabels[i] : action.transformProperty;
                default: return "";
            }
        }

        // The type icon in a box as wide as the type button of the other rows (not clickable: the type of a per-option row
        // does not change).
        private static VisualElement MakeTypeIconBox(int typeIndex)
        {
            var box = new VisualElement { tooltip = ActionTypeNames[typeIndex] };
            ToggleTweakUi.Size(box, TypeIconWidth, 18);
            box.style.flexShrink = 0;
            box.style.marginLeft = 3;
            box.style.marginRight = 3;
            box.style.alignItems = Align.Center;
            box.style.justifyContent = Justify.Center;
            box.style.backgroundColor = ToggleTweakStyle.IconBoxBg;
            box.style.borderTopLeftRadius = box.style.borderTopRightRadius =
                box.style.borderBottomLeftRadius = box.style.borderBottomRightRadius = 3;
            GUIContent icon = EditorGUIUtility.IconContent(ActionTypeIcons[typeIndex]);
            if (icon != null && icon.image != null)
            {
                var image = new Image { image = icon.image, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                ToggleTweakUi.Size(image, 14, 14);
                box.Add(image);
            }
            return box;
        }

        // "Default [field]" / "Red [field]": the row's value in one option. An option without an entry shows the Default value
        // and gets its own entry when changed.
        private VisualElement MakeOptionValueField(ToggleConfiguration toggle, ToggleAction action, int value, bool onOff)
        {
            // Each cell is a small outlined box, so the name and its field read as one pair (not the field of the next name).
            var cell = new VisualElement();
            ToggleTweakUi.Row(cell);
            cell.style.marginRight = OptionCellSpacing;
            cell.style.marginTop = 2;
            cell.style.paddingLeft = OptionCellPad;
            cell.style.paddingRight = OptionCellPad;
            cell.style.paddingTop = 1;
            cell.style.paddingBottom = 1;
            cell.style.width = OptionCellWidth(action, onOff) + 2 * (OptionCellPad + 1);
            cell.style.backgroundColor = ToggleTweakStyle.BoxTint;
            cell.style.borderTopWidth = cell.style.borderBottomWidth = cell.style.borderLeftWidth = cell.style.borderRightWidth = 1;
            cell.style.borderTopColor = cell.style.borderBottomColor = cell.style.borderLeftColor = cell.style.borderRightColor =
                ToggleTweakStyle.FoldedBoxBorder;
            ToggleTweakStyle.Round(cell, 3);

            ChoiceOption option = toggle.FindChoiceOption(value);
            string name = toggle.kind == ToggleKind.Puppet && value >= 0 && value <= 4 ? PuppetPositionLabels[value]
                : value == 0 ? "Default" : option != null ? GameObjectToggleBuilder.OptionDisplayName(option) : "Option " + value;
            bool stacked = IsStackedFloat(action, onOff);
            var label = new Label(name);
            label.style.fontSize = 11;
            label.style.color = ToggleTweakStyle.LightGrey;
            label.style.marginRight = stacked ? 0 : 3;
            label.style.width = stacked ? OptionStackedWidth : OptionLabelWidth;
            label.tooltip = name;
            ToggleTweakUi.Ellipsis(label);
            bool isToggle = onOff || action.actionType == ToggleActionType.GameObject || action.actionType == ToggleActionType.Component;
            if (stacked)
            {
                cell.style.flexDirection = FlexDirection.Column;
                cell.style.alignItems = Align.Stretch;
            }
            cell.Add(label);

            OptionValue current = action.optionValues.FirstOrDefault(o => o.value == value) ??
                                  action.optionValues.FirstOrDefault(o => o.value == 0) ?? action.optionValues[0];
            System.Action<System.Action<OptionValue>, bool> edit = (change, redraw) =>
                EditToggle(toggle, "Toggle Tweak: Change Option Value", () =>
                {
                    OptionValue entry = action.optionValues.FirstOrDefault(o => o.value == value);
                    if (entry == null)
                    {
                        entry = new OptionValue { value = value, number = current.number, color = current.color, vector = current.vector, material = current.material };
                        action.optionValues.Add(entry);
                    }
                    change(entry);
                }, redraw);
            // The list is drawn again after an edit: status dot, "n not applied" and the cells that show the Default
            // value follow (audit MENU-1). The number fields are delayed, so the redraw comes after Enter / focus out.
            System.Action<System.Action<OptionValue>> set = change => edit(change, true);

            VisualElement field;
            switch (isToggle ? ToggleActionType.GameObject : action.actionType)
            {
                case ToggleActionType.GameObject:
                case ToggleActionType.Component:
                {
                    var t = new UnityEngine.UIElements.Toggle
                    {
                        value = current.number > 0.5f,
                        tooltip = onOff ? "Checked = 1 (on) in this option, empty = 0." : "On in this option."
                    };
                    t.RegisterValueChangedCallback(evt => set(e => e.number = evt.newValue ? 1f : 0f));
                    t.style.marginLeft = OptionPairGap - 3f; // the label keeps 3 px on its right
                    t.style.marginRight = 0;
                    t.style.width = OptionToggleWidth;
                    t.style.flexShrink = 0;
                    field = t;
                    break;
                }
                case ToggleActionType.MaterialSwap:
                {
                    var m = new ObjectField { objectType = typeof(Material), allowSceneObjects = false, value = current.material };
                    m.style.width = 130;
                    m.RegisterValueChangedCallback(evt => set(e => e.material = evt.newValue as Material));
                    field = m;
                    break;
                }
                case ToggleActionType.Transform:
                {
                    field = MakeXyzFields("", current.vector, "The value in this option.", value => set(e => e.vector = value));
                    break;
                }
                default:
                    if (action.IsColorAction)
                    {
                        var c = new ColorField { value = current.color, showAlpha = true, hdr = false };
                        c.style.width = 60;
                        // Like the material color row: the picker may stay open, so one drag is one Undo step and
                        // the list is drawn again when the picker closes.
                        c.RegisterValueChangedCallback(evt =>
                        {
                            if (EditorApplication.timeSinceStartup - colorUndoTime > 1.0)
                                colorUndoGroup = Undo.GetCurrentGroup();
                            edit(e => e.color = evt.newValue, false);
                            Undo.CollapseUndoOperations(colorUndoGroup);
                            colorUndoTime = EditorApplication.timeSinceStartup;
                            RedrawAfterColorPicker();
                        });
                        field = c;
                    }
                    else
                    {
                        var f = new FloatField { value = current.number, isDelayed = true };
                        if (stacked)
                            f.style.width = OptionStackedWidth - 6f;   // the field's own 3 px side margins
                        else
                            f.style.width = 50;
                        f.RegisterValueChangedCallback(evt => set(e => e.number = evt.newValue));
                        field = f;
                    }
                    break;
            }
            cell.Add(field);
            return cell;
        }
    }
}

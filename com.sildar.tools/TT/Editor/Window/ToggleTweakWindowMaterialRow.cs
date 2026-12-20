using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Window code for the action type popup and the material property action row.
    public partial class ToggleTweakWindow
    {
        // The property name field gives up width first.
        private const float PropertyMinWidth = 40f;
        // Smallest width of the renderer field inside the renderer pair of a material row.
        private const float RendererMinWidth = 80f;
        // Preferred width of that field (it shows only the renderer name).
        private const float RendererBasisWidth = 96f;

        // The action types, their names and icons (the same icons as the "+" buttons below the rows).
        internal static readonly string[] ActionTypeNames = { "GameObject", "BlendShape", "Material", "Material swap", "Component", "Transform" };
        internal static readonly string[] ActionTypeIcons =
            { "GameObject Icon", "SkinnedMeshRenderer Icon", "Material Icon", "d_PreMatSphere", "cs Script Icon", "Transform Icon" };

        internal static int ActionTypeIndex(ToggleAction action)
        {
            return action.actionType == ToggleActionType.BlendShape ? 1
                : action.actionType == ToggleActionType.MaterialProperty ? 2
                : action.actionType == ToggleActionType.MaterialSwap ? 3
                : action.actionType == ToggleActionType.Component ? 4
                : action.actionType == ToggleActionType.Transform ? 5 : 0;
        }

        // The type of a row: its icon (saves room; the name is in the tooltip and in the menu). Click = change the type.
        private Button MakeTypePopup(ToggleConfiguration toggle, ToggleAction action)
        {
            int index = ActionTypeIndex(action);
            Button button = null;
            button = new Button(() =>
            {
                var menu = new GenericMenu();
                for (int i = 0; i < ActionTypeNames.Length; i++)
                {
                    string name = ActionTypeNames[i];
                    menu.AddItem(new GUIContent(name), i == index, () => ChangeActionType(toggle, action, name));
                }
                menu.DropDown(button.worldBound);
            });
            button.tooltip = ActionTypeNames[index] + " (click to change the type)";
            SizeFixed(button, TypeIconWidth);
            ToggleTweakUi.SetButtonIcon(button, ActionTypeIcons[index], null, 14f);
            return button;
        }

        private void ChangeActionType(ToggleConfiguration toggle, ToggleAction action, string newType)
        {
            if (newType == ActionTypeNames[ActionTypeIndex(action)])
                return;
            EditToggle(toggle, "Toggle Tweak: Change Action Type", () =>
            {
                if (newType == "BlendShape")
                    action.actionType = ToggleActionType.BlendShape;
                else if (newType == "Component")
                {
                    action.actionType = ToggleActionType.Component;
                    ChooseFirstComponent(action, GameObjectToggleBuilder.ResolveTarget(avatarRoot, action.targetPath));
                }
                else if (newType == "Material swap")
                {
                    action.actionType = ToggleActionType.MaterialSwap;
                    Renderer swapRenderer = GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath);
                    string swapType = GameObjectToggleBuilder.GetRendererTypeName(swapRenderer);
                    if (swapType != null)
                        action.rendererTypeName = swapType;
                    SetSwapSlot(action, swapRenderer, 0);
                }
                else if (newType == "Transform")
                {
                    action.actionType = ToggleActionType.Transform;
                    SetTransformFromScene(action);
                }
                else if (newType == "Material")
                {
                    action.actionType = ToggleActionType.MaterialProperty;
                    string detected = GameObjectToggleBuilder.GetRendererTypeName(
                        GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath));
                    if (detected != null)
                        action.rendererTypeName = detected;
                }
                else
                    action.actionType = ToggleActionType.GameObject;
            });
        }

        private const float TypeIconWidth = 28f;

        // The "x" of an action row. Named, so a Choice card's value button is placed right before it.
        private const string ActionRemoveName = "tt-action-remove";

        private Button MakeActionRemoveButton(ToggleConfiguration toggle, ToggleAction action)
        {
            Button button = MakeSmallRemoveButton("Remove this action from the toggle.", () => RemoveAction(toggle, action));
            button.name = ActionRemoveName;
            return button;
        }

        // The renderer field of a material row and a material swap row. The object must be under the avatar and have
        // a SkinnedMeshRenderer or MeshRenderer. "onAssigned" (optional) runs after the path is saved, before the redraw.
        private ObjectField MakeRendererField(ToggleConfiguration toggle, ToggleAction action, Renderer current,
            string tooltip, string undoName, System.Action<Renderer> onAssigned)
        {
            var target = new ObjectField { objectType = typeof(Renderer), allowSceneObjects = true, value = current };
            target.tooltip = tooltip;
            SizeFlexible(target);
            RelaxMinWidth(target);
            target.RegisterValueChangedCallback(evt =>
            {
                Renderer chosen = evt.newValue as Renderer;
                string typeName = GameObjectToggleBuilder.GetRendererTypeName(chosen);
                if (chosen != null && (!IsValidTarget(chosen.gameObject) || typeName == null))
                {
                    EditorUtility.DisplayDialog(
                        ToggleTweakUi.DialogTitle,
                        "Choose a SkinnedMeshRenderer or MeshRenderer inside the avatar.",
                        "OK");
                    target.SetValueWithoutNotify(evt.previousValue);
                    return;
                }

                SetActionRenderer(toggle, action, chosen, undoName, onAssigned);
            });
            ShowNameOnly(target);
            return target;
        }

        // Unity writes "Name (Type)" in an object field; this shows only the name. The text is set again after each redraw
        // of the field (new value, layout change). The type stays in the tooltip.
        private static void ShowNameOnly(ObjectField field)
        {
            // The small type icon in front of the name is hidden too: the name needs the room more.
            VisualElement icon = field.Q(className: "unity-object-field-display__icon");
            if (icon != null)
                icon.style.display = DisplayStyle.None;
            System.Action fix = () =>
            {
                VisualElement shownIcon = field.Q(className: "unity-object-field-display__icon");
                if (shownIcon != null && shownIcon.resolvedStyle.display != DisplayStyle.None)
                    shownIcon.style.display = DisplayStyle.None;
                Label label = field.Q<Label>(className: "unity-object-field-display__label");
                UnityEngine.Object value = field.value;
                if (label != null && value != null && label.text != value.name)
                    label.text = value.name;
            };
            field.RegisterCallback<GeometryChangedEvent>(evt => fix());
            field.RegisterValueChangedCallback(evt => field.schedule.Execute(fix).ExecuteLater(0));
            field.schedule.Execute(fix).ExecuteLater(0);
        }

        // Saves the renderer of an action (path and type), then redraws.
        private void SetActionRenderer(ToggleConfiguration toggle, ToggleAction action, Renderer chosen, string undoName,
            System.Action<Renderer> onAssigned)
        {
            EditToggle(toggle, undoName, () =>
            {
                action.targetPath = chosen != null
                    ? AvatarDescriptorUtility.PathOf(chosen.transform, avatarRoot.transform)
                    : "";
                string typeName = GameObjectToggleBuilder.GetRendererTypeName(chosen);
                if (typeName != null)
                    action.rendererTypeName = typeName;
                if (onAssigned != null)
                    onAssigned(chosen);
            });
        }

        // Row of a material property action: type, renderer, property name, picker, On value, slider, Off value, remove.
        private VisualElement BuildMaterialRow(ToggleConfiguration toggle, ToggleAction action, VisualElement row)
        {
            row.Add(MakeTypePopup(toggle, action));

            // The row wraps when it is narrow; the two flexible fields keep a usable width. The value block does not break the row.
            row.style.flexWrap = Wrap.Wrap;
            ObjectField renderer = MakeRendererField(toggle, action,
                GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath),
                "The renderer (SkinnedMeshRenderer or MeshRenderer) whose material is changed.",
                "Toggle Tweak: Assign Material Renderer", null);
            // The field shows only the name now, so it keeps a modest width and the property name gets the room that is left.
            renderer.style.minWidth = RendererMinWidth;
            renderer.style.flexGrow = 0;
            renderer.style.flexBasis = RendererBasisWidth;
            row.Add(renderer);

            // Property name (typed or picked).
            var property = new TextField { value = action.materialProperty, isDelayed = true };
            property.tooltip = "Shader property name without spaces, for example _UDIMDiscardRow0_1. Or pick with '...'.";
            SizeFlexible(property);
            RelaxMinWidth(property);
            property.style.minWidth = PropertyMinWidth;
            property.style.flexShrink = 100;
            property.style.flexGrow = 4;
            property.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Material Property", () =>
                {
                    string previous = action.materialProperty;
                    action.materialProperty = (evt.newValue ?? "").Trim();
                    DetectColorKind(action, previous);
                });
            });
            row.Add(property);

            Button pick = ToggleTweakUi.MakePickButton("Pick a float, range or color property from the shaders of this renderer.",
                b => ShowMaterialPropertyMenu(toggle, action, b.worldBound), PickWidth);
            row.Add(pick);

            // The value block and the remove button stay in one piece: the "x" never wraps alone.
            var tail = ToggleTweakValueSlider.MakeGroup();
            // A Color property has an On and an Off color row below; other properties have two number fields.
            if (!action.isColor)
            {
                tail.Add(MakeMaterialValueGroup(toggle, action));
            }

            VisualElement rowWarning = MakeActionWarning(toggle, action);
            if (rowWarning != null)
                tail.Add(rowWarning);
            tail.Add(MakeActionRemoveButton(toggle, action));
            // Room left over goes between the values and the "x", so the "x" lines up with the other rows.
            tail.style.justifyContent = Justify.SpaceBetween;
            ToggleTweakValueSlider.FitWidth(tail);
            tail.style.maxWidth = StyleKeyword.Null;
            row.Add(tail);

            if (action.isColor)
                row.Add(BuildColorBlock(toggle, action));
            return row;
        }

        // Picks a slot; Off becomes the slot's current material (the original one).
        private static void SetSwapSlot(ToggleAction action, Renderer renderer, int slot)
        {
            action.materialSlot = Mathf.Max(0, slot);
            Material[] slots = renderer != null ? renderer.sharedMaterials : new Material[0];
            action.offMaterial = action.materialSlot < slots.Length ? slots[action.materialSlot] : null;
        }

        // Row of a material swap action: type, renderer, slot, Off material, On material, remove.
        private VisualElement BuildMaterialSwapRow(ToggleConfiguration toggle, ToggleAction action, VisualElement row)
        {
            row.Add(MakeTypePopup(toggle, action));

            Renderer renderer = GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath);
            row.Add(MakeRendererField(toggle, action, renderer,
                "The renderer (SkinnedMeshRenderer or MeshRenderer) whose material slot is swapped.",
                "Toggle Tweak: Assign Swap Renderer",
                chosen => SetSwapSlot(action, chosen, 0)));

            // Slot: "0: Tube Top", "1: Bra" ...
            Material[] slots = renderer != null ? renderer.sharedMaterials : new Material[0];
            var slotOptions = new List<string>();
            for (int i = 0; i < slots.Length; i++)
                slotOptions.Add(i + ": " + (slots[i] != null ? slots[i].name : "(empty)"));
            if (slotOptions.Count == 0 || action.materialSlot >= slotOptions.Count)
                slotOptions.Add(action.materialSlot + ": (missing)");
            int slotIndex = Mathf.Clamp(action.materialSlot, 0, slotOptions.Count - 1);
            var slot = new PopupField<string>("", slotOptions, slotIndex);
            slot.tooltip = "The material slot to swap. Off is the material now in the slot.";
            SizeFixed(slot, 110f);
            RelaxMinWidth(slot);
            slot.RegisterValueChangedCallback(evt =>
            {
                int picked = slot.index;
                // The "N: (missing)" entry is not a real slot: picking it changes nothing.
                if (picked < 0 || picked >= slots.Length)
                    return;
                EditToggle(toggle, "Toggle Tweak: Change Swap Slot", () =>
                {
                    SetSwapSlot(action, renderer, picked);
                });
            });
            row.Add(slot);

            // Off on the left, On on the right, like the value fields and the slider (low to high).
            row.Add(MakeSwapMaterialField(toggle, action, false));
            row.Add(MakeSwapMaterialField(toggle, action, true));

            row.Add(MakeActionRemoveButton(toggle, action));
            return row;
        }

        private ObjectField MakeSwapMaterialField(ToggleConfiguration toggle, ToggleAction action, bool isOn)
        {
            var field = new ObjectField { objectType = typeof(Material), allowSceneObjects = false, value = isOn ? action.onMaterial : action.offMaterial };
            field.tooltip = isOn
                ? "Material when the toggle is on. Drag a material here."
                : "Material when the toggle is off (normally the slot's original material).";
            SizeFlexible(field);
            RelaxMinWidth(field);
            field.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Swap Material", () =>
                {
                    if (isOn) action.onMaterial = evt.newValue as Material;
                    else action.offMaterial = evt.newValue as Material;
                });
            });
            return field;
        }

        private FloatField MakeMaterialValueField(ToggleConfiguration toggle, ToggleAction action, bool isOnValue)
        {
            var field = new FloatField { value = isOnValue ? action.onValue : action.offValue, isDelayed = true };
            field.tooltip = isOnValue
                ? "Value of the material property when the toggle is on."
                : "Value of the material property when the toggle is off.";
            SizeFixed(field, ValueWidth);
            RelaxMinWidth(field);
            field.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Material Value", () =>
                {
                    if (isOnValue) action.onValue = evt.newValue;
                    else action.offValue = evt.newValue;
                });
            });
            return field;
        }

        // The On field, the slider and the Off field in one inline block. A drag writes the values like the
        // fields do (same Undo name, applied false, MarkDirty) as ONE Undo step; the list is built again when the drag ends.
        private VisualElement MakeMaterialValueGroup(ToggleConfiguration toggle, ToggleAction action)
        {
            float min = 0f;
            float max = 1f;
            ToggleTweakValueSlider.TryGetShaderRange(
                GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath), action.materialProperty, ref min, ref max);
            return MakeSliderGroup(toggle, action, MakeMaterialValueField(toggle, action, true),
                MakeMaterialValueField(toggle, action, false), min, max, "Toggle Tweak: Change Material Value");
        }

        // [Off field][slider][On field] for an action with an On and an Off number (material property, BlendShape).
        private VisualElement MakeSliderGroup(ToggleConfiguration toggle, ToggleAction action, FloatField onField,
            FloatField offField, float min, float max, string undoName)
        {
            var slider = new ToggleTweakValueSlider(min, max, action.onValue, action.offValue);
            slider.TintFields(onField, offField);
            int undoGroup = 0;
            slider.onBegin = () =>
            {
                Undo.IncrementCurrentGroup();
                undoGroup = Undo.GetCurrentGroup();
            };
            slider.onChanged = (isOn, value) =>
            {
                EditToggle(toggle, undoName, () =>
                {
                    if (isOn) action.onValue = value;
                    else action.offValue = value;
                }, false);
                (isOn ? onField : offField).SetValueWithoutNotify(value);
            };
            slider.onEnd = () =>
            {
                Undo.CollapseUndoOperations(undoGroup);
                slider.schedule.Execute(() => RebuildList());
            };
            // Off on the left, On on the right, like the track (low to high).
            return ToggleTweakValueSlider.MakeGroup(offField, slider, onField);
        }

        // Lists float and range properties of the shaders of the renderer, with their display names.
        // For a known shader (Poiyomi) the common properties are shown first. Hidden properties are skipped.
        // If the property field already has text, only properties whose name or label contain it are listed.
        // The property picker.
        //   Top: properties marked Animated or Renamed in the materials of this renderer (Poiyomi).
        //        A Renamed property is listed with the name it has after locking, for example _X_TubeTop.
        //   "All properties": every other float or range property (common ones first).
        // If the property field has text, a flat list of the properties that contain it is shown instead.
        private void ShowMaterialPropertyMenu(ToggleConfiguration toggle, ToggleAction action, Rect buttonBounds)
        {
            Renderer renderer = GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath);
            if (renderer == null)
            {
                EditorUtility.DisplayDialog(
                    ToggleTweakUi.DialogTitle,
                    "Pick the renderer first, then open the property list.",
                    "OK");
                return;
            }

            // The shared picker (also used by Multi-Radial (Shader)), with the final names of this renderer.
            List<PickerItem> items = PropertyPicker.ForRenderer(renderer, out bool anyMarks);

            // The text in the property field filters the list; a complete property name is the current choice.
            string filter = (action.materialProperty ?? "").Trim();
            if (items.Any(i => i.name == filter))
                filter = "";

            PropertyPicker.Show(buttonBounds, items, filter, anyMarks, true, action.materialProperty, item =>
            {
                EditToggle(toggle, "Toggle Tweak: Pick Material Property", () =>
                {
                    string previous = action.materialProperty;
                    action.materialProperty = item.name;
                    UpdateColorKind(action, item.isColor, previous);
                    // Keep the On/Off values inside the range of the property.
                    if (item.isRange)
                    {
                        action.onValue = Mathf.Clamp(action.onValue, item.min, item.max);
                        action.offValue = Mathf.Clamp(action.offValue, item.min, item.max);
                    }
                });
                UpdateValidation();
            }, true, renderer.sharedMaterials, () => this != null && renderer != null);
        }
    }
}

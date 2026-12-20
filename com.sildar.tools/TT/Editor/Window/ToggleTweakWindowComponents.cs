using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Window code for the Component action row: object, component, on/off mode.
    public partial class ToggleTweakWindow
    {
        private const string EnableWhenOn = "On when on";
        private const string DisableWhenOn = "Off when on";

        // Uses the first component that can be turned on and off, when none is chosen yet.
        private static void ChooseFirstComponent(ToggleAction action, GameObject target)
        {
            List<Component> components = GameObjectToggleBuilder.ToggleableComponents(target);
            if (components.Count == 0)
            {
                action.componentType = "";
                return;
            }
            if (!components.Any(c => c.GetType().FullName == action.componentType))
                action.componentType = components[0].GetType().FullName;
        }

        // The name of a component type in the popup: the short name, or the full name when another type in the list has the
        // same short name (Unity's popup menu shows two equal labels as one entry, so the second type could not be picked).
        internal static string PopupComponentName(string type, IEnumerable<string> types)
        {
            string shortName = GameObjectToggleBuilder.ComponentLabel(type);
            bool clash = types.Any(other => other != type && GameObjectToggleBuilder.ComponentLabel(other) == shortName);
            return clash ? type : shortName;
        }

        // Row of a component action: type, object, component, mode, remove.
        private VisualElement BuildComponentRow(ToggleConfiguration toggle, ToggleAction action, VisualElement row)
        {
            row.Add(MakeTypePopup(toggle, action));

            GameObject targetObject = GameObjectToggleBuilder.ResolveTarget(avatarRoot, action.targetPath);
            var target = new ObjectField { objectType = typeof(GameObject), allowSceneObjects = true, value = targetObject };
            target.tooltip = "The object that has the component.";
            SizeFlexible(target);
            RelaxMinWidth(target);
            target.RegisterValueChangedCallback(evt =>
            {
                GameObject chosen = evt.newValue as GameObject;
                if (chosen != null && !IsValidTarget(chosen))
                {
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                        "Choose an object inside the avatar, not the avatar root.", "OK");
                    target.SetValueWithoutNotify(evt.previousValue);
                    return;
                }
                EditToggle(toggle, "Toggle Tweak: Assign Component Target", () =>
                {
                    action.targetPath = chosen != null ? AvatarDescriptorUtility.PathOf(chosen.transform, avatarRoot.transform) : "";
                    ChooseFirstComponent(action, chosen);
                });
            });
            row.Add(target);

            // Component list: one entry per type. When the object has several components of one type,
            // the label says so: an animation cannot tell them apart, and Unity changes the first one.
            List<Component> components = GameObjectToggleBuilder.ToggleableComponents(targetObject);
            var types = components.Select(c => c.GetType().FullName).Distinct().ToList();
            bool missing = !string.IsNullOrEmpty(action.componentType) && !types.Contains(action.componentType);
            if (missing)
                types.Add(action.componentType);
            var labels = types.Select(t =>
            {
                int count = components.Count(c => c.GetType().FullName == t);
                return PopupComponentName(t, types) + (missing && t == action.componentType ? " (missing)"
                    : count > 1 ? " (" + count + ", the first one)" : "");
            }).ToList();
            if (types.Count == 0)
            {
                types.Add("");
                labels.Add(targetObject == null ? "Choose an object" : "No component to turn on/off");
            }
            int index = Mathf.Max(0, types.IndexOf(action.componentType));
            var popup = new PopupField<string>("", labels, index);
            popup.tooltip = "The component to turn on and off. With several of one type, the first is used.";
            SizeFlexible(popup);
            RelaxMinWidth(popup);
            popup.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Component", () =>
                {
                    action.componentType = types[popup.index];
                });
            });
            row.Add(popup);

            var mode = new PopupField<string>("", new List<string> { EnableWhenOn, DisableWhenOn }, action.activeWhenOn ? 0 : 1);
            mode.tooltip = "On when on: the component is on with the toggle.\nOff when on: it is off with the toggle.";
            SizeFixed(mode, ModeWidth);
            RelaxMinWidth(mode);
            mode.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Component Mode", () =>
                {
                    action.activeWhenOn = evt.newValue == EnableWhenOn;
                });
            });
            row.Add(mode);

            row.Add(MakeActionRemoveButton(toggle, action));
            return row;
        }
    }
}

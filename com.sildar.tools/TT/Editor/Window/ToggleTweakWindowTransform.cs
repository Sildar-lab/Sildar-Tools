using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Transform rows (position, rotation or scale of an object) and the "Edit in Animation window" buttons of a card.
    // Redesign plan Stage 2a, dcain 2026-11-10.
    public partial class ToggleTweakWindow
    {
        private static readonly List<string> TransformLabels = new List<string> { "Position", "Rotation", "Scale" };
        private static readonly string[] TransformPropertyNames = { "m_LocalPosition", "localEulerAnglesRaw", "m_LocalScale" };

        // On and Off = the object's current value of the row's property (a new row, or after changing object/property).
        private void SetTransformFromScene(ToggleAction action)
        {
            GameObject target = avatarRoot != null ? GameObjectToggleBuilder.ResolveTarget(avatarRoot, action.targetPath) : null;
            if (target == null)
                return;
            Transform t = target.transform;
            Vector3 value = action.transformProperty == "m_LocalPosition" ? t.localPosition
                : action.transformProperty == "localEulerAnglesRaw" ? t.localEulerAngles
                : t.localScale;
            action.onVector = value;
            action.offVector = value;
        }

        private VisualElement BuildTransformRow(ToggleConfiguration toggle, ToggleAction action, VisualElement row)
        {
            row.style.flexWrap = Wrap.Wrap;
            row.Add(MakeTypePopup(toggle, action));

            var target = new ObjectField
            {
                objectType = typeof(GameObject), allowSceneObjects = true,
                value = GameObjectToggleBuilder.ResolveTarget(avatarRoot, action.targetPath)
            };
            target.tooltip = "The object to move, rotate or scale (for example a bone).";
            SizeFlexible(target);
            RelaxMinWidth(target);
            target.style.minWidth = TargetMinWidth;
            target.RegisterValueChangedCallback(evt =>
            {
                GameObject chosen = evt.newValue as GameObject;
                if (chosen != null && !IsValidTarget(chosen))
                {
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Choose an object inside the avatar, not the avatar root.", "OK");
                    target.SetValueWithoutNotify(evt.previousValue);
                    return;
                }
                EditToggle(toggle, "Toggle Tweak: Assign Transform Target", () =>
                {
                    action.targetPath = chosen != null ? AvatarDescriptorUtility.PathOf(chosen.transform, avatarRoot.transform) : "";
                    SetTransformFromScene(action);
                });
            });
            row.Add(target);

            int index = Mathf.Max(0, System.Array.IndexOf(TransformPropertyNames, action.transformProperty));
            var property = new PopupField<string>("", TransformLabels, index);
            property.tooltip = "Position and rotation are local (relative to the parent); rotation in degrees.";
            SizeFixed(property, TypeWidth);
            RelaxMinWidth(property);
            property.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Transform Property", () =>
                {
                    action.transformProperty = TransformPropertyNames[TransformLabels.IndexOf(evt.newValue)];
                    SetTransformFromScene(action);
                });
            });
            row.Add(property);

            row.Add(MakeActionRemoveButton(toggle, action));

            // On and Off below, one under the other, so X, Y and Z line up.
            var values = new VisualElement();
            values.style.width = Length.Percent(100);
            values.style.paddingLeft = 22;
            values.Add(MakeTransformField(toggle, action, true));
            values.Add(MakeTransformField(toggle, action, false));
            row.Add(values);
            return row;
        }

        private VisualElement MakeTransformField(ToggleConfiguration toggle, ToggleAction action, bool on)
        {
            return MakeXyzFields(on ? "On" : "Off", action.GetVector(on),
                on ? "The value when the toggle is on." : "The value when the toggle is off (normally the object's own value).",
                value => EditToggle(toggle, "Toggle Tweak: Change Transform Value", () =>
                {
                    if (on)
                        action.onVector = value;
                    else
                        action.offVector = value;
                }, false));
        }

        // "On X [ ] Y [ ] Z [ ]" in one line (Unity's Vector3Field got squeezed in a card and showed only X).
        // Each number changes on Enter or focus loss, not on every key.
        internal static VisualElement MakeXyzFields(string label, Vector3 value, string tooltip, System.Action<Vector3> changed)
        {
            var row = new VisualElement { tooltip = tooltip };
            ToggleTweakUi.Row(row);
            row.style.flexShrink = 0;
            row.style.marginRight = 6;
            row.style.marginTop = 1;
            if (!string.IsNullOrEmpty(label))
            {
                var name = new Label(label);
                name.style.width = 24;
                row.Add(name);
            }
            var fields = new FloatField[3];
            string[] axes = { "X", "Y", "Z" };
            for (int i = 0; i < 3; i++)
            {
                var axis = new Label(axes[i]);
                axis.style.fontSize = 10;
                axis.style.color = ToggleTweakStyle.LightGrey;
                axis.style.marginLeft = i == 0 ? 0 : 3;
                axis.style.marginRight = 1;
                row.Add(axis);
                fields[i] = new FloatField { value = value[i], isDelayed = true };
                fields[i].style.width = 52;
                fields[i].style.marginLeft = 0;
                fields[i].style.marginRight = 0;
                fields[i].RegisterValueChangedCallback(evt =>
                    changed(new Vector3(fields[0].value, fields[1].value, fields[2].value)));
                row.Add(fields[i]);
            }
            return row;
        }

        // One "Animation window" button: its label, its clip, and the Radial step it came from (null for Off, On, options).
        internal class EditClipButton
        {
            public string label;
            public AnimationClip clip;
            public RadialStep step;
        }

        // The buttons of the "Animation window" row. Only a button built from a Radial step carries that step, so only it
        // gets the remove "x" (matching by clip would also hit Off / On when they share a step's clip).
        internal static List<EditClipButton> EditClipButtons(ToggleConfiguration toggle)
        {
            var clips = new List<EditClipButton>();
            if (GameObjectToggleBuilder.UsesOptions(toggle))
            {
                foreach (ChoiceOption option in toggle.choiceOptions)
                    if (option != null && option.clip != null)
                        clips.Add(new EditClipButton { label = GameObjectToggleBuilder.IsPuppet(toggle) ? GameObjectToggleBuilder.PuppetPositionLabel(option) : (string.IsNullOrEmpty(option.optionName) ? "V" + option.value : option.optionName), clip = option.clip });
            }
            else
            {
                if (toggle.offClip != null)
                    clips.Add(new EditClipButton { label = "Off", clip = toggle.offClip });
                if (toggle.kind == ToggleKind.Slider && toggle.radialSteps != null)
                    foreach (RadialStep step in toggle.radialSteps)
                        if (step != null && step.clip != null)
                            clips.Add(new EditClipButton { label = step.threshold.ToString("0.##"), clip = step.clip, step = step });
                if (toggle.onClip != null)
                    clips.Add(new EditClipButton { label = "On", clip = toggle.onClip });
            }
            return clips;
        }

        // "Animation window: Off | On" (Choice: one button per option). Opens the state's clip in Unity's Animation window;
        // what you change there shows up as rows, or as clip extras when no row type fits. Null when the card has no clips yet.
        private VisualElement BuildEditClipRow(ToggleConfiguration toggle)
        {
            List<EditClipButton> clips = EditClipButtons(toggle);
            if (clips.Count == 0)
                return null;

            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginLeft = 4;
            row.style.marginTop = 2;

            var label = new Label("Animation window:");
            label.tooltip = "Open a state's clip in the Animation window. Changes show up as rows or clip extras.";
            label.style.fontSize = 11;
            label.style.color = ToggleTweakStyle.LightGrey;
            label.style.marginRight = 4;
            row.Add(label);
            foreach (EditClipButton clip in clips)
            {
                AnimationClip captured = clip.clip;
                row.Add(MakeSmallButton(clip.label, "Open '" + captured.name + "' in the Animation window.", () => OpenClipInAnimationWindow(captured)));
                // A Radial's middle step can be removed (the slider then blends straight from Off to On there).
                RadialStep step = clip.step;
                if (step != null)
                    row.Add(MakeSmallRemoveButton("Remove this middle step. Off and On stay; the clip file stays.",
                        () => EditToggle(toggle, "Toggle Tweak: Remove Radial Step", () => toggle.radialSteps.Remove(step)), 0f, 4f));
            }
            return row;
        }
    }
}

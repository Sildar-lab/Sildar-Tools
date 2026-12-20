using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Colliders tab, Add Body Colliders: hand placement of one part row (dcain, 2026-11-16). "Edit Mode" opens sliders under
    // the row (X / Y / Z Offset in cm along the avatar's axes, Size, Height, Direction), "Lock" closes them, "Reset" goes back
    // to the measured shape. The edits are saved in the avatar's CT data (ComponentTweakProjectData.bodyEdits) and applied on
    // top of every measure (BodyFit.Measure, ApplyEdit). A left / right pair row edits both sides, X mirrored (+ = outward).
    // While editing, Preview is on and the edited collider is drawn yellow.
    public partial class ComponentTweakWindow
    {
        private const string BodyEditUndoName = "Component Tweak: Edit body collider";
        private static readonly List<string> BodyDirections = new List<string> { "As measured", "Up-down", "Left-right", "Front-back" };

        // The saved hand edits by part (unknown part names are skipped).
        private Dictionary<BodyPart, BodyColliderEdit> BodyEdits()
        {
            var map = new Dictionary<BodyPart, BodyColliderEdit>();
            if (projectData == null || projectData.bodyEdits == null)
                return map;
            foreach (BodyColliderEdit e in projectData.bodyEdits)
            {
                BodyPart p;
                if (e != null && Enum.TryParse(e.part, out p) && !map.ContainsKey(p))
                    map[p] = e;
            }
            return map;
        }

        private BodyColliderEdit FindBodyEdit(BodyPart p)
        {
            if (projectData == null || projectData.bodyEdits == null)
                return null;
            string key = p.ToString();
            return projectData.bodyEdits.Find(e => e != null && e.part == key);
        }

        // -1 for a left part (the avatar's left is -x), +1 for a right part, 0 for the middle.
        internal static float BodySide(BodyPart p)
        {
            string n = BodyFit.NameOf(p);
            return n.EndsWith(" L") ? -1f : n.EndsWith(" R") ? 1f : 0f;
        }

        private void StartBodyEdit(List<FitPart> fps)
        {
            if (projectData == null)
                return;
            if (bodyEditParts.Count > 0)
                CloseBodyEdit();
            foreach (FitPart x in fps)
                bodyEditParts.Add(x.part);
            bodyShowScene = true;
            Undo.IncrementCurrentGroup();
            bodyEditGroup = Undo.GetCurrentGroup();
            SceneView.RepaintAll();
            FillCollidersBody();
        }

        // Ends edit mode when it is open. Called before any other change (Make, Balance, Apply all suggestions), on a tab switch
        // and when the window closes, so the slider steps stay one Undo step of their own (audit COL-1).
        private void EndBodyEditIfOpen()
        {
            if (bodyEditParts.Count > 0 || bodyEditGroup >= 0)
                CloseBodyEdit();
        }

        // Ends edit mode: the slider steps become one Undo step, the data is saved.
        private void CloseBodyEdit()
        {
            if (bodyEditGroup >= 0)
            {
                Undo.CollapseUndoOperations(bodyEditGroup);
                bodyEditGroup = -1;
            }
            bodyEditParts.Clear();
            if (projectData != null && AssetDatabase.Contains(projectData))
                AssetDatabase.SaveAssetIfDirty(projectData);
        }

        private void LockBodyEdit()
        {
            CloseBodyEdit();
            ActionLog.Add("Add Body Colliders", "hand placement locked", ActionLevel.Ok);
            MeasureBody();
        }

        private void ResetBodyEdit(List<FitPart> fps)
        {
            if (projectData == null || projectData.bodyEdits == null)
                return;
            Undo.RecordObject(projectData, BodyEditUndoName);
            foreach (FitPart x in fps)
            {
                string key = x.part.ToString();
                projectData.bodyEdits.RemoveAll(e => e == null || e.part == key);
            }
            EditorUtility.SetDirty(projectData);
            MeasureBody();
        }

        // Changes one value of the row's edits (both sides of a pair), then measures again once the slider rests a moment
        // (no rebuild of the list: the slider being dragged stays).
        private void SetBodyEdit(List<FitPart> fps, Action<BodyColliderEdit, float> set)
        {
            if (projectData == null)
                return;
            Undo.RecordObject(projectData, BodyEditUndoName);
            if (projectData.bodyEdits == null)
                projectData.bodyEdits = new List<BodyColliderEdit>();
            foreach (FitPart x in fps)
            {
                BodyColliderEdit e = FindBodyEdit(x.part);
                if (e == null)
                {
                    e = new BodyColliderEdit { part = x.part.ToString() };
                    projectData.bodyEdits.Add(e);
                }
                set(e, fps.Count == 2 ? BodySide(x.part) : 1f);
            }
            EditorUtility.SetDirty(projectData);
            bodyRemeasure?.Pause();
            // Once the slider rests: measure again and save the data (also when edit mode is left another way than Lock).
            ComponentTweakProjectData data = projectData;
            bodyRemeasure = collidersScroll.schedule.Execute(() =>
            {
                RunBodyFit();
                SceneView.RepaintAll();
                if (data != null && AssetDatabase.Contains(data))
                    AssetDatabase.SaveAssetIfDirty(data);
            }).StartingIn(30);
        }

        // The sliders under the row being edited.
        private VisualElement MakeBodyEditPanel(List<FitPart> fps, int level)
        {
            BodyColliderEdit e = FindBodyEdit(fps[0].part) ?? new BodyColliderEdit();
            bool pair = fps.Count == 2;
            // A pair shows X as "outward" (its first part's side); a single part along the avatar's x (its right).
            float side = pair ? BodySide(fps[0].part) : 1f;
            var panel = new VisualElement();
            panel.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
            // Under the name of the part row: where the rows start, the row's level, then box + gap, dot slot + gap.
            panel.style.marginLeft = BodyListLeft + ToggleTweakUi.PickBoxX(BodyRowLevel + level, false) + ToggleTweakUi.PickStep
                + ToggleTweakUi.DotSlotWidth + ToggleTweakUi.PickBoxGap;
            panel.style.marginRight = 6;
            panel.style.marginBottom = 4;
            panel.style.paddingLeft = 6;
            panel.style.borderLeftWidth = 2;
            panel.style.borderLeftColor = CtStyle.EditYellow;
            panel.Add(ToggleTweakUi.MakeLabel(pair ? "Placement (cm). X: + = outward on both sides, Y: up, Z: forward."
                : "Placement (cm along the avatar). X: its right, Y: up, Z: forward.", ToggleTweakStyle.Grey, wrap: true));
            float max = BodyFit.EditMaxOffset * 100f;
            panel.Add(MakeBodyEditSlider("X Offset", "Left / right, in cm.", -max, max, e.offset.x * 100f * side,
                (v) => SetBodyEdit(fps, (x, s) => x.offset.x = v / 100f * s)));
            panel.Add(MakeBodyEditSlider("Y Offset", "Up / down, in cm.", -max, max, e.offset.y * 100f,
                (v) => SetBodyEdit(fps, (x, s) => x.offset.y = v / 100f)));
            panel.Add(MakeBodyEditSlider("Z Offset", "Forward / back, in cm.", -max, max, e.offset.z * 100f,
                (v) => SetBodyEdit(fps, (x, s) => x.offset.z = v / 100f)));
            panel.Add(MakeBodyEditSlider("Size", "Thicker or thinner (x the measured radius).", BodyFit.EditMinScale, BodyFit.EditMaxScale, e.size,
                (v) => SetBodyEdit(fps, (x, s) => x.size = v)));
            panel.Add(MakeBodyEditSlider("Height", "Longer or shorter (x the length). Above 1, a sphere becomes a capsule.", BodyFit.EditMinScale,
                BodyFit.EditMaxScale, e.height, (v) => SetBodyEdit(fps, (x, s) => x.height = v)));
            var dir = new PopupField<string>("Direction", BodyDirections, Mathf.Clamp(e.direction, 0, BodyDirections.Count - 1));
            dir.tooltip = "Which way the capsule lies. A sphere stays round until Height is above 1.";
            dir.labelElement.style.minWidth = 80;
            dir.labelElement.style.width = 80;
            dir.RegisterValueChangedCallback(evt =>
            {
                int i = BodyDirections.IndexOf(evt.newValue);
                if (i >= 0)
                    SetBodyEdit(fps, (x, s) => x.direction = i);
            });
            panel.Add(dir);
            return panel;
        }

        private static VisualElement MakeBodyEditSlider(string caption, string tip, float min, float max, float value, Action<float> set)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.tooltip = tip;
            Label label = ToggleTweakUi.MakeLabel(caption);
            label.style.width = 80;
            label.style.flexShrink = 0;
            row.Add(label);
            var slider = new Slider(min, max) { value = Mathf.Clamp(value, min, max) };
            // Grows into the free space only (its own default width pushed the number out of the window).
            slider.style.flexGrow = 1;
            slider.style.flexShrink = 1;
            slider.style.flexBasis = 0;
            slider.style.minWidth = 60;
            slider.style.marginLeft = 0;
            var number = new FloatField { value = (float)Math.Round(value, 2), isDelayed = true };
            number.style.width = 50;
            number.style.flexShrink = 0;
            Action<float> apply = v =>
            {
                v = (float)Math.Round(Mathf.Clamp(v, min, max), 2);
                slider.SetValueWithoutNotify(v);
                number.SetValueWithoutNotify(v);
                set(v);
            };
            slider.RegisterValueChangedCallback(evt => apply(evt.newValue));
            number.RegisterValueChangedCallback(evt => apply(evt.newValue));
            row.Add(slider);
            row.Add(number);
            return row;
        }
    }
}

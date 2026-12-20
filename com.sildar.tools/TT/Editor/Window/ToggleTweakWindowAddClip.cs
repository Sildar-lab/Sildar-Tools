using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Animation tab, add a clip to a toggle (tt-animation-tab P2): drop zones on the toggle rows and clip rows, the "Add clip..."
    // button, and the small preview dialog (AddClipWindow) that shows what ClipToCard would do before it does it. The logic is ClipToCard.
    public partial class ToggleTweakWindow
    {
        // The clip a drag carries (the first AnimationClip), else null. Only clips are accepted.
        private static AnimationClip DraggedClip()
        {
            UnityEngine.Object[] refs = DragAndDrop.objectReferences;
            if (refs == null)
                return null;
            foreach (UnityEngine.Object o in refs)
            {
                var clip = o as AnimationClip;
                if (clip != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(clip)))
                    return clip;
            }
            return null;
        }

        // A clip dropped on this element opens the dialog for that card and target (target null = the dialog's first target).
        private void RegisterAnimClipDrop(VisualElement element, ToggleConfiguration card, ClipTarget target)
        {
            Color normal = element.style.backgroundColor.value;
            element.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                bool ok = DraggedClip() != null;
                DragAndDrop.visualMode = ok ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                element.style.backgroundColor = ok ? ToggleTweakStyle.DropTint : normal;
                evt.StopPropagation();
            });
            element.RegisterCallback<DragLeaveEvent>(evt => element.style.backgroundColor = normal);
            element.RegisterCallback<DragExitedEvent>(evt => element.style.backgroundColor = normal);
            element.RegisterCallback<DragPerformEvent>(evt =>
            {
                element.style.backgroundColor = normal;
                AnimationClip clip = DraggedClip();
                if (clip == null)
                    return;
                DragAndDrop.AcceptDrag();
                evt.StopPropagation();
                OpenAddClipDialog(card, target, clip);
            });
        }

        private void OpenAddClipDialog(ToggleConfiguration card, ClipTarget target, AnimationClip clip)
        {
            if (projectData == null || card == null)
                return;
            AddClipWindow.Open(projectData, card, avatarRoot, target, clip, () =>
            {
                if (this == null)
                    return;
                RebuildList();
            });
        }
    }

    // The preview dialog: the card, the clip (a field, so "Add clip..." can pick one), the target (a menu), then what would happen.
    internal class AddClipWindow : EditorWindow
    {
        private ToggleTweakProjectData project;
        private ToggleConfiguration card;
        private GameObject avatar;
        private Action onDone;
        private AnimationClip clip;
        private int targetIndex;
        private List<ClipTarget> targets;
        private List<string> targetLabels;

        private VisualElement report;
        private Button addButton;
        private ClipToCardPlan plan;

        public static void Open(ToggleTweakProjectData project, ToggleConfiguration card, GameObject avatar, ClipTarget target, AnimationClip clip, Action onDone)
        {
            var window = CreateInstance<AddClipWindow>();
            window.titleContent = new GUIContent("Add clip");
            window.project = project;
            window.card = card;
            window.avatar = avatar;
            window.onDone = onDone;
            window.clip = clip;
            window.ListTargets();
            window.targetIndex = window.IndexOf(target);
            window.minSize = new Vector2(440, 300);
            window.Build();
            window.ShowUtility();
        }

        // After a script reload Unity reopens the window without its card and data: close it (audit POP-11).
        private void OnEnable()
        {
            EditorApplication.delayCall += () =>
            {
                if (this != null && (card == null || project == null))
                    Close();
            };
        }

        private void ListTargets()
        {
            targets = new List<ClipTarget>();
            targetLabels = new List<string>();
            if (GameObjectToggleBuilder.UsesOptions(card))
            {
                foreach (ChoiceOption option in card.choiceOptions ?? new List<ChoiceOption>())
                {
                    if (option == null)
                        continue;
                    targets.Add(ClipTarget.Option(option.value));
                    targetLabels.Add((GameObjectToggleBuilder.IsPuppet(card) ? "Position " : "Option ") + option.value + ": " + (GameObjectToggleBuilder.IsPuppet(card) ? GameObjectToggleBuilder.PuppetPositionLabel(option) : (string.IsNullOrEmpty(option.optionName) ? "(no name)" : option.optionName)));
                }
                return;
            }
            bool radial = card.kind == ToggleKind.Slider;
            targets.Add(ClipTarget.On());
            targetLabels.Add(radial ? "At 1 (On)" : "On");
            targets.Add(ClipTarget.Off());
            targetLabels.Add(radial ? "At 0 (Off)" : "Off");
            if (radial && card.radialSteps != null)
            {
                for (int i = 0; i < card.radialSteps.Count; i++)
                {
                    if (card.radialSteps[i] == null)
                        continue;
                    targets.Add(ClipTarget.Step(i));
                    targetLabels.Add("Step at " + card.radialSteps[i].threshold.ToString("0.##"));
                }
            }
        }

        private int IndexOf(ClipTarget target)
        {
            if (target == null)
                return GameObjectToggleBuilder.UsesOptions(card) && targets.Count > 1 && targets[0].index == 0 ? 1 : 0;   // option 0 is the default look: start on the next one
            for (int i = 0; i < targets.Count; i++)
                if (targets[i].kind == target.kind && targets[i].index == target.index)
                    return i;
            return 0;
        }

        private void Build()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.style.paddingLeft = 8;
            root.style.paddingRight = 8;
            root.style.paddingTop = 6;
            root.style.paddingBottom = 6;

            string name = string.IsNullOrEmpty(card.toggleName) ? "(no name)" : card.toggleName;
            var title = new Label("Add a clip to \"" + name + "\"");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginBottom = 4;
            root.Add(title);

            var clipField = new ObjectField("Clip") { objectType = typeof(AnimationClip), allowSceneObjects = false, value = clip };
            clipField.tooltip = "The clip to read. Its curves become rows of this card.";
            clipField.RegisterValueChangedCallback(evt =>
            {
                clip = evt.newValue as AnimationClip;
                Refresh();
            });
            root.Add(clipField);

            if (targets.Count > 0)
            {
                var targetField = new DropdownField("Goes to", targetLabels, targetIndex);
                targetField.tooltip = "Where the clip goes: the card's On or Off state, a Radial step or a Choice option.";
                targetField.RegisterValueChangedCallback(evt =>
                {
                    targetIndex = Mathf.Max(0, targetLabels.IndexOf(evt.newValue));
                    Refresh();
                });
                root.Add(targetField);
            }

            var scroll = new ScrollView();
            scroll.style.flexGrow = 1;
            scroll.style.marginTop = 6;
            report = scroll;
            root.Add(scroll);

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.justifyContent = Justify.FlexEnd;
            buttons.style.marginTop = 6;
            addButton = ToggleTweakUi.MakeSmallButton("Add", "Add the clip's curves to the card as rows (one Undo step).", AddClicked);
            ToggleTweakUi.StyleApplyButton(addButton);
            var cancel = ToggleTweakUi.MakeSmallButton("Cancel", "Close without adding anything.", Close);
            buttons.Add(cancel);
            buttons.Add(addButton);
            root.Add(buttons);

            Refresh();
        }

        // Plan again (nothing is changed) and list the result.
        private void Refresh()
        {
            report.Clear();
            plan = null;
            if (targets.Count == 0)
                AddLine("This card has no target for a clip.", true);
            else if (clip == null)
                AddLine("Pick or drop an animation clip.", true);
            else
            {
                plan = ClipToCard.Plan(project, card, clip, targets[targetIndex], avatar);
                if (plan.error.Length > 0)
                    AddLine(plan.error, true);
                else
                {
                    AddSection("Rows", plan.rowLines, "No rows (the clip holds nothing this card can use).");
                    AddSection("Skipped", plan.skipped, null);
                    AddSection("Extra curves added to the card's clip", plan.extraLines, null);
                    AddSection("Not added", plan.notAdded, null);
                    AddSection("Also written (Write Defaults off)", plan.completedLines, null);
                    if (!plan.HasChanges)
                        AddLine("Nothing would change.", true);
                }
            }
            addButton.SetEnabled(plan != null && plan.HasChanges);
        }

        private void AddSection(string title, List<string> lines, string whenEmpty)
        {
            if (lines.Count == 0 && whenEmpty == null)
                return;
            var head = new Label(title + (lines.Count > 0 ? " (" + lines.Count + ")" : ""));
            head.style.unityFontStyleAndWeight = FontStyle.Bold;
            head.style.marginTop = 4;
            report.Add(head);
            if (lines.Count == 0)
                AddLine(whenEmpty, true);
            foreach (string line in lines)
                AddLine(line, false);
        }

        private void AddLine(string text, bool dim)
        {
            var label = new Label(text);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginLeft = 8;
            if (dim)
                label.style.opacity = 0.75f;
            report.Add(label);
        }

        private void AddClicked()
        {
            if (plan == null || !plan.HasChanges)
                return;
            // The window is not modal: the data may have changed since the plan (Undo makes new card objects, a row was
            // edited). Find the card again and plan again, so Run never writes into an old card (audit ANIM-1).
            ToggleConfiguration live = project != null ? project.toggles.FirstOrDefault(t => t != null && t.Id == card.Id) : null;
            if (live == null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The card '" + card.toggleName + "' is gone. Nothing was changed.", "OK");
                Close();
                return;
            }
            card = live;
            plan = ClipToCard.Plan(project, card, clip, targets[targetIndex], avatar);
            if (!plan.HasChanges)
            {
                Refresh();
                return;
            }
            bool ok;
            string result = ClipToCard.Run(plan, out ok);
            ActionLog.Add("Add clip", "\"" + card.toggleName + "\": " + result, ok ? ActionLevel.Ok : ActionLevel.Error);
            if (!ok)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot add the clip.\n\n" + result, "OK");  // audit ANIM-2
                Refresh();
                return;
            }
            Action done = onDone;
            Close();
            if (done != null)
                done();
        }
    }
}

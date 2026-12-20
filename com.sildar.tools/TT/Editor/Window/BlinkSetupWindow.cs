using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // The Eyes setup dialog (Settings): a Blink part (the blink .anim, the menu place and one Build button; a short list when two creator
    // layers qualify, a Convert button for an older TT blink card, the refusal text and the result list) and a Reactions part
    // (BlinkSetupWindowReactions.cs). All work is GameObjectToggleBuilder.
    internal partial class BlinkSetupWindow : EditorWindow
    {
        private GameObject avatar;
        private ToggleTweakProjectData project;
        private Func<bool> sameTarget;
        private Func<Func<string>, Func<List<string>>, Action<string>, VisualElement> makePicker;
        private Func<string, string, string> resolveTarget;
        private Action<BlinkSetupResult> onBuilt;

        private AnimationClip loop;
        private AnimationClip autoLoop;     // the clip the field was filled with (kept as null in the request when unchanged)
        // Make from shapes (instead of a .anim): the eyelid shapes, how often the blink repeats and how long the eyes stay closed.
        private bool makeFromShapes;
        private readonly ClipChoice blinkShapes = new ClipChoice
        {
            shapes = new List<ReactionShape> { new ReactionShape { shape = "Eye Closed", value = 100f } }
        };
        private float blinkEvery = GameObjectToggleBuilder.DefaultBlinkEvery;
        private float blinkClosed = GameObjectToggleBuilder.DefaultBlinkClosed;
        private string groupId = "";
        private string layerName = "";
        private BlinkSetupResult result;
        // Hand gestures that pause the blink while held (bit n = gesture value n), one mask per hand.
        private int pauseLeft;
        private int pauseRight;

        private static readonly string[] GestureNames = { "Fist", "Open", "Point", "Victory", "Rock", "Gun", "Thumbs up" };

        internal static BlinkSetupWindow Open(GameObject avatar, ToggleTweakProjectData project, Func<bool> sameTarget,
            Func<Func<string>, Func<List<string>>, Action<string>, VisualElement> makePicker, Func<string, string, string> resolveTarget,
            Action<BlinkSetupResult> onBuilt, Action<ReactionSetupResult> onReactionsBuilt = null)
        {
            var window = CreateInstance<BlinkSetupWindow>();
            window.titleContent = new GUIContent("Eyes setup");
            window.onReactionsBuilt = onReactionsBuilt;
            window.avatar = avatar;
            window.project = project;
            window.sameTarget = sameTarget;
            window.makePicker = makePicker;
            window.resolveTarget = resolveTarget;
            window.onBuilt = onBuilt;
            window.groupId = FunGroupId(project);
            window.minSize = new Vector2(480, 420);
            window.autoLoop = window.loop = window.FoundLoop();
            // The creator's clip is used when there is one; without a clip the person makes it from shapes.
            window.makeFromShapes = window.autoLoop == null;
            ToggleConfiguration built = window.BuiltCard();
            if (built != null)
            {
                window.pauseLeft = built.pauseGesturesLeft;
                window.pauseRight = built.pauseGesturesRight;
            }
            window.InitReactions();
            window.Build();
            window.ShowUtility();
            return window;
        }

        // The "Fun!" menu when the avatar has one (Fun! is the first use), else the root menu.
        private static string FunGroupId(ToggleTweakProjectData data)
        {
            ToggleGroup fun = data == null || data.groups == null ? null
                : data.groups.FirstOrDefault(g => g != null && g.groupName != null && g.groupName.Trim().TrimEnd('!').Equals("Fun", StringComparison.OrdinalIgnoreCase));
            return fun != null ? fun.Id : "";
        }

        private AnimatorController Fx()
        {
            return AvatarDescriptorUtility.GetFxController(AvatarDescriptorUtility.GetDescriptor(avatar), false);
        }

        private LoopLayerFindResult Found()
        {
            AnimatorController fx = Fx();
            return fx == null ? new LoopLayerFindResult() : LoopLayerFind.Find(fx, AvatarDescriptorUtility.GetDescriptor(avatar), project);
        }

        // The loop of the only candidate, or of the older card when there is one; null otherwise.
        private AnimationClip FoundLoop()
        {
            List<LoopLayerCandidate> candidates = Found().candidates;
            if (candidates.Count == 1)
                return candidates[0].loopClip;
            ToggleConfiguration old = OlderCards().FirstOrDefault();
            return old != null ? old.onClip : null;
        }

        // The Blink setup card when the blink is already set up (the dialog is then in Update mode), else null.
        private ToggleConfiguration BuiltCard()
        {
            return project == null || project.toggles == null ? null
                : project.toggles.FirstOrDefault(t => t != null && t.loopSetup && t.parameterName == GameObjectToggleBuilder.BlinkParameterName);
        }

        // Older TT blink cards (Import made them): not a Blink setup card, On clip is a BlendShape loop.
        private List<ToggleConfiguration> OlderCards()
        {
            return GameObjectToggleBuilder.OlderBlinkCards(project);
        }

        private BlinkSetupRequest Request(ToggleConfiguration convert)
        {
            return new BlinkSetupRequest
            {
                loop = makeFromShapes ? null : loop != autoLoop ? loop : null,
                shapes = makeFromShapes ? blinkShapes.shapes : null,
                blinkEvery = blinkEvery,
                blinkClosed = blinkClosed,
                groupId = groupId ?? "",
                layerName = layerName ?? "",
                convert = convert,
                pauseGesturesLeft = pauseLeft,
                pauseGesturesRight = pauseRight
            };
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            Undo.undoRedoPerformed += OnUndoRedo;
            // After a script reload the delegates (sameTarget, makePicker, resolveTarget, onBuilt) are gone: close, like the
            // Materials window does.
            // Open() sets the delegates right after CreateInstance (which runs OnEnable), so look one tick later.
            EditorApplication.delayCall += () =>
            {
                if (this != null && sameTarget == null)
                    Close();
            };
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            if (TogglePreview.IsAnyReactionActive())
                TogglePreview.Stop();
        }

        // The card as the dialog last saw it: an Undo or Redo that does not change it (a scene edit) leaves the dialog alone.
        private string cardKey = "";

        private string CardKey()
        {
            ToggleConfiguration card = BuiltCard();
            return (card == null ? "none" : card.layerName + "/" + card.pauseGesturesLeft + "/" + card.pauseGesturesRight) + "|" + ReactionsKey();
        }

        // Ctrl+Z / Ctrl+Y while the dialog is open: the card may have changed (Build or Update undone or redone), so the ticks
        // follow the saved picks and a shown "Done" list (now stale) goes away. No card yet: the person's own ticks stay.
        private void OnUndoRedo()
        {
            if (sameTarget == null || project == null || avatar == null || rootVisualElement == null)
                return;
            gestureLooks = null;
            // A shown Reactions "Done" list is stale after any Undo (an Update changes clips, not the card key).
            if (CardKey() == cardKey && reactionResult == null)
                return;
            ToggleConfiguration card = BuiltCard();
            if (card != null)
            {
                pauseLeft = card.pauseGesturesLeft;
                pauseRight = card.pauseGesturesRight;
            }
            result = null;
            reactionResult = null;
            gestureLooks = null;
            InitReactions();
            Build();
        }

        private void Build()
        {
            cardKey = CardKey();
            VisualElement root = rootVisualElement;
            // Every tick and every field change builds the dialog again: keep where the person had scrolled to.
            ScrollView previous = root.Q<ScrollView>();
            Vector2 offset = previous != null ? previous.scrollOffset : Vector2.zero;
            root.Clear();
            root.style.paddingLeft = 8;
            root.style.paddingRight = 8;
            root.style.paddingTop = 6;
            root.style.paddingBottom = 6;

            var scroll = new ScrollView();
            scroll.style.flexGrow = 1;
            root.Add(scroll);

            // Part 1: the Blink (its own box, its own Build / Update button).
            VisualElement blinkBox = ToggleTweakUi.MakeSettingsSection("Blink", "Replaces the creator's blink with a Blink toggle.");
            blinkBox.name = "EyesBlinkPart";
            blinkBox.style.marginTop = 0;
            scroll.Add(blinkBox);
            BuildBlinkPart(blinkBox);

            // Part 2: the headpat and eye poke reactions.
            VisualElement reactionsBox = ToggleTweakUi.MakeSettingsSection("Reactions", "Headpat and eye poke close the eyelids. Needs the contact receivers on the avatar.");
            reactionsBox.name = "EyesReactionsPart";
            scroll.Add(reactionsBox);
            BuildReactionsPart(reactionsBox);

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.justifyContent = Justify.FlexEnd;
            buttons.style.marginTop = 6;
            root.Add(buttons);
            Button close = ToggleTweakUi.MakeSmallButton(result == null && reactionResult == null ? "Cancel" : "Close",
                result == null && reactionResult == null ? "Close without changing anything." : "Close this window.", Close);
            close.name = "BlinkClose";
            buttons.Add(close);

            // The dialog is built again after every tick: put the scroll position back once the new content has its size.
            if (offset.y > 0f)
            {
                EventCallback<GeometryChangedEvent> restore = null;
                restore = evt =>
                {
                    scroll.contentContainer.UnregisterCallback(restore);
                    scroll.scrollOffset = offset;
                };
                scroll.contentContainer.RegisterCallback(restore);
            }
        }

        private void BuildBlinkPart(VisualElement scroll)
        {
            ToggleConfiguration existing = BuiltCard();
            bool update = existing != null;
            LoopLayerFindResult found = Found();
            // The avatar's own blink can not be replaced: say it once and hide every row that needs a Blink build.
            bool blocked = !update && result == null && found.Refusal != null;
            if (!(update && result != null) && !blocked)
                scroll.Add(Text(update
                    ? "The blink is set up (the card '" + existing.toggleName + "'). Here you can change which hand gestures reset it. Ctrl+Z undoes it."
                    : "Replaces the creator's blink layer in the TT_ copy with a Blink toggle (parameter " +
                      GameObjectToggleBuilder.BlinkParameterName + "). The original files are never changed. Ctrl+Z undoes it.", true));

            List<ToggleConfiguration> older = OlderCards();

            if (result != null)
            {
                AddResult(scroll);
            }
            else if (update)
            {
                AddPauseRow(scroll);
            }
            else if (blocked)
            {
                var box = new HelpBox("Toggle Tweak can not build a Blink here. " + found.Refusal + " Reactions below still work.", HelpBoxMessageType.Warning) { name = "BlinkBlocked" };
                box.style.marginTop = 2;
                scroll.Add(box);
                if (older.Count > 0)
                    AddOlderCards(scroll, older);
            }
            else
            {
                AddFound(scroll, found);

                scroll.Add(Title("Blink animation"));
                AddBlinkClipRows(scroll);

                AddPauseRow(scroll);

                if (found.candidates.Count > 1)
                    AddCandidateList(scroll, found);
                if (older.Count > 0)
                    AddOlderCards(scroll, older);
                AddMenuPlace(scroll, "BlinkMenuPlace", "Where the Blink control goes in the menu.", () => groupId, v => groupId = v);
            }

            blinkRefusalBox = null;
            blinkActionButton = null;
            blinkUpdateMode = update;
            if (blocked)
                return;
            string refusal = result == null ? (update ? UpdateRefusal() : Refusal(null)) : "";
            if (result == null)
            {
                blinkRefusalBox = new HelpBox(refusal ?? "", HelpBoxMessageType.Warning) { name = "BlinkRefusal" };
                blinkRefusalBox.style.marginTop = 6;
                blinkRefusalBox.style.display = refusal != null ? DisplayStyle.Flex : DisplayStyle.None;
                scroll.Add(blinkRefusalBox);
            }

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.justifyContent = Justify.FlexEnd;
            buttons.style.marginTop = 6;
            scroll.Add(buttons);
            if (result == null && update)
            {
                Button updateButton = ToggleTweakUi.MakeSmallButton("Update", refusal != null ? refusal
                    : "Save the picked gestures and rebuild the blink transitions (also after a hand edit). Ctrl+Z undoes it.", RunUpdate);
                updateButton.name = "BlinkUpdate";
                ToggleTweakUi.StyleApplyButton(updateButton);
                updateButton.SetEnabled(refusal == null);
                blinkActionButton = updateButton;
                buttons.Add(updateButton);
            }
            else if (result == null)
            {
                Button build = ToggleTweakUi.MakeSmallButton("Build", refusal != null ? refusal
                    : "Replace the blink layer and add the Blink toggle. Ctrl+Z undoes it.", () => Run(null));
                build.name = "BlinkBuild";
                ToggleTweakUi.StyleApplyButton(build);
                build.SetEnabled(refusal == null);
                blinkActionButton = build;
                buttons.Add(build);
            }
        }

        // The bold "Menu place" title and the "Menu" picker row; Blink and Reactions share it as the last row before their Build bar.
        internal void AddMenuPlace(VisualElement parent, string name, string tooltip, Func<string> get, Action<string> set)
        {
            parent.Add(Title("Menu place"));
            var place = new VisualElement();
            place.style.flexDirection = FlexDirection.Row;
            place.style.alignItems = Align.Center;
            place.Add(new Label("Menu"));
            place.Add(makePicker(
                () => get() ?? "",
                () =>
                {
                    var ids = new List<string> { "" };
                    ids.AddRange(project.groups.Where(g => g != null).Select(g => g.Id));
                    return ids;
                },
                picked =>
                {
                    string resolved = resolveTarget(get(), picked);
                    if (resolved != null)
                        set(resolved);
                }));
            place.tooltip = tooltip;
            place.name = name;
            parent.Add(place);
        }

        private HelpBox blinkRefusalBox;
        private Button blinkActionButton;
        private bool blinkUpdateMode;

        // A gesture tick does not rebuild the dialog (a rebuild would eat the click): the Blink refusal and its button follow here.
        private void RefreshBlinkState()
        {
            if (blinkRefusalBox == null || blinkActionButton == null)
                return;
            string refusal = blinkUpdateMode ? UpdateRefusal() : Refusal(null);
            blinkRefusalBox.text = refusal ?? "";
            blinkRefusalBox.style.display = refusal != null ? DisplayStyle.Flex : DisplayStyle.None;
            blinkActionButton.SetEnabled(refusal == null);
            blinkActionButton.tooltip = refusal ?? (blinkUpdateMode
                ? "Save the picked gestures and rebuild the blink transitions (also after a hand edit). Ctrl+Z undoes it."
                : "Replace the blink layer and add the Blink toggle. Ctrl+Z undoes it.");
        }

        private string UpdateRefusal()
        {
            if (avatar == null || project == null)
                return "Select the avatar first.";
            return GameObjectToggleBuilder.BlinkPauseUpdateRefusal(project, avatar, pauseLeft, pauseRight);
        }

        // The question before Update. UpdateBlinkPauses makes no FX backup (only an Undo step), so the text names no backup.
        internal static string UpdateQuestion(string cardName)
        {
            return "Update the gestures that reset the blink of the card '" + cardName + "'?\n\nCtrl+Z undoes it.";
        }

        private void RunUpdate()
        {
            if (!sameTarget())
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar or its Avatar Data changed while this window was open. Nothing was changed.", "OK");
                Close();
                return;
            }
            if (UpdateRefusal() != null)
            {
                Build();
                return;
            }
            ToggleConfiguration built = BuiltCard();
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, UpdateQuestion(built != null ? built.toggleName : GameObjectToggleBuilder.BlinkCardName), "Update", "Cancel"))
                return;
            BlinkSetupResult updated = GameObjectToggleBuilder.UpdateBlinkPauses(project, avatar, pauseLeft, pauseRight);
            result = updated;
            onBuilt(updated);
            Build();
        }

        // "Reset blink on gestures": a Left and a Right hand row of seven gesture ticks (Neutral is never offered).
        private void AddPauseRow(VisualElement parent)
        {
            parent.Add(Title("Reset blink on gestures"));
            parent.Add(Text("Check the gestures that change the eyes. Click a name to see it on the avatar. When one starts or ends, the eyelids open for one frame and the blink starts again, so nothing stays stuck.", true, 8));
            AddHandRow(parent, "Left hand", () => pauseLeft, value => { pauseLeft = value; RefreshBlinkState(); });
            AddHandRow(parent, "Right hand", () => pauseRight, value => { pauseRight = value; RefreshBlinkState(); });
        }

        // What each hand gesture does to the face, read once per window open and after Undo / Redo (not on every Build).
        private GestureLooks gestureLooks;

        private GestureLooks Looks()
        {
            if (gestureLooks == null && avatar != null)
                gestureLooks = GesturePreview.Find(Fx(), avatar);
            return gestureLooks;
        }

        // The grid's name: click it to show the gesture on the avatar (face only, this hand only); the box ticks on its own.
        private Label MakeGestureName(string text, bool left, int gesture, string id)
        {
            var name = new Label(text);
            GestureLook look = Looks() != null ? Looks().Look(left, gesture) : null;
            string reason = avatar == null ? "Select the avatar first." : look == null ? GesturePreview.NoFxReason : look.reason;
            name.style.marginRight = 4;
            name.style.paddingLeft = 2;
            name.style.paddingRight = 2;
            Action refresh = () =>
            {
                bool shown = TogglePreview.IsReactionActive(id);
                name.style.backgroundColor = shown ? (StyleColor)ToggleTweakUi.PreviewPressedColor : new StyleColor(StyleKeyword.Null);
                name.style.color = shown ? (StyleColor)ToggleTweakUi.PreviewPressedTextColor : new StyleColor(StyleKeyword.Null);
            };
            if (reason.Length > 0)
            {
                name.tooltip = reason;
                name.SetEnabled(false);
                return name;
            }
            name.tooltip = "Click to see this gesture on the avatar (face only, this hand only). Click again to reset the face.";
            name.RegisterCallback<ClickEvent>(evt =>
            {
                if (TogglePreview.IsReactionActive(id))
                {
                    TogglePreview.Stop();
                    return;
                }
                TogglePreview.StartReaction(avatar, id, GesturePreview.Clip(look, avatar));
            });
            name.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                TogglePreview.Changed += refresh;
                TogglePreview.ControlAttached(name, id);
                refresh();
            });
            name.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                TogglePreview.Changed -= refresh;
                TogglePreview.ControlDetached(name);
            });
            refresh();
            return name;
        }

        private void AddHandRow(VisualElement parent, string label, Func<int> get, Action<int> set, string prefix = "BlinkPause", string effect = null)
        {
            string hand = label.Split(' ')[0];
            var row = new VisualElement { name = prefix + hand };
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.alignItems = Align.Center;
            row.style.marginLeft = 8;
            var title = new Label(label);
            title.style.minWidth = 80;
            row.Add(title);
            for (int i = 0; i < GestureNames.Length; i++)
            {
                int bit = 1 << (i + 1);
                string cellName = prefix + hand + "_" + GestureNames[i].Replace(" ", "");
                var cell = new VisualElement();
                cell.style.flexDirection = FlexDirection.Row;
                cell.style.alignItems = Align.Center;
                cell.style.marginRight = 6;
                Label gestureName = MakeGestureName(GestureNames[i], hand == "Left", i + 1, TogglePreview.ReactionIdPrefix + "gesture:" + cellName);
                gestureName.name = cellName + "Name";
                cell.Add(gestureName);
                var tick = new Toggle { name = cellName, value = (get() & bit) != 0 };
                tick.tooltip = effect ?? "Reset the blink (eyelids open for one frame) when the " + label.ToLowerInvariant() + " starts or ends this gesture.";
                ToggleTweakUi.CompactLabeledToggle(tick);
                tick.RegisterValueChangedCallback(evt => set(evt.newValue ? get() | bit : get() & ~bit));
                cell.Add(tick);
                row.Add(cell);
            }
            parent.Add(row);
        }

        private bool IsLoopCleared => !makeFromShapes && loop == null && autoLoop != null;

        // "Use clip / Make from shapes" and the rows of the chosen one.
        private void AddBlinkClipRows(VisualElement scroll)
        {
            var modes = new List<string> { "Use clip", "Make from shapes" };
            var modeGroup = new RadioButtonGroup(null, modes) { name = "BlinkClipMode" };
            modeGroup.tooltip = "Use clip plays your own blink .anim. Make from shapes builds the looping blink from the eyelid blend shapes you pick.";
            modeGroup.SetValueWithoutNotify(makeFromShapes ? 1 : 0);
            modeGroup.RegisterValueChangedCallback(evt =>
            {
                makeFromShapes = evt.newValue == 1;
                Build();
            });
            scroll.Add(modeGroup);

            if (!makeFromShapes)
            {
                var field = new ObjectField("Animation (.anim)") { objectType = typeof(AnimationClip), allowSceneObjects = false, value = loop };
                field.name = "BlinkLoopField";
                field.tooltip = "The looping blink clip. Filled in from the creator's blink layer when one is found.";
                field.RegisterValueChangedCallback(evt =>
                {
                    loop = evt.newValue as AnimationClip;
                    Build();
                });
                scroll.Add(field);
                return;
            }

            AddShapeRows(scroll, blinkShapes, "Blink", 0);
            var timing = new VisualElement { name = "BlinkTiming" };
            timing.style.marginTop = 4;
            var every = new FloatField("Blink every (s)") { value = blinkEvery, isDelayed = true, name = "BlinkEvery" };
            every.tooltip = "Seconds between two blinks (the loop length). At most 60.";
            every.RegisterValueChangedCallback(evt => { blinkEvery = evt.newValue; RefreshBlinkState(); });
            var closed = new FloatField("Eyes closed for (s)") { value = blinkClosed, isDelayed = true, name = "BlinkClosed" };
            closed.tooltip = "Seconds the eyes take to close, and the same to open again.";
            closed.RegisterValueChangedCallback(evt => { blinkClosed = evt.newValue; RefreshBlinkState(); });
            timing.Add(every);
            timing.Add(closed);
            scroll.Add(timing);
        }

        // Null when the Build would go ahead (nothing is changed by asking).
        private string Refusal(ToggleConfiguration convert)
        {
            if (avatar == null || project == null)
                return "Select the avatar first.";
            // The person cleared a field that was filled in (the creator's clip): Build waits for a clip, it never falls back to the old one.
            if (convert == null && IsLoopCleared)
                return "Pick the blink animation.";
            return GameObjectToggleBuilder.BlinkSetupRefusal(project, avatar, Request(convert));
        }

        private void AddFound(VisualElement parent, LoopLayerFindResult found)
        {
            parent.Add(Title("Found"));
            if (found.candidates.Count == 1)
            {
                LoopLayerCandidate c = found.candidates[0];
                parent.Add(Text("Creator blink layer '" + c.layerName + "' (" + c.curves.Count + " BlendShape" + (c.curves.Count == 1 ? "" : "s") +
                                "). It will be replaced.", false, 8));
            }
            else if (found.candidates.Count > 1)
                parent.Add(Text(found.candidates.Count + " blink layers qualify. Pick the one to replace below.", false, 8));
            else if (found.descriptorBlink || found.refused.Count > 0)
                parent.Add(Text(found.Refusal, false, 8));
            else
                parent.Add(Text("No blink layer found. Pick a blink animation to build a new one.", false, 8));
            foreach (LoopLayerCandidate c in found.candidates.Take(1))
                foreach (LoopLayerOtherWriter w in c.otherWriters.Take(3))
                    parent.Add(Text("Also written by '" + w.layerName + "' (" + (w.before ? "before" : "after") + " it). Kept as it is.", true, 8));
        }

        private void AddCandidateList(VisualElement parent, LoopLayerFindResult found)
        {
            parent.Add(Title("Layer to replace"));
            List<string> names = found.candidates.Select(c => c.layerName).ToList();
            if (!names.Contains(layerName))
                layerName = "";
            var group = new RadioButtonGroup(null, names) { name = "BlinkCandidates" };
            group.tooltip = "Two or more layers look like a blink. Pick the one to replace.";
            group.SetValueWithoutNotify(names.IndexOf(layerName));
            group.RegisterValueChangedCallback(evt =>
            {
                layerName = evt.newValue >= 0 && evt.newValue < names.Count ? names[evt.newValue] : "";
                LoopLayerCandidate chosen = found.candidates.FirstOrDefault(c => c.layerName == layerName);
                if (chosen != null && loop == autoLoop)
                    autoLoop = loop = chosen.loopClip;
                Build();
            });
            parent.Add(group);
        }

        private void AddOlderCards(VisualElement parent, List<ToggleConfiguration> older)
        {
            parent.Add(Title("Older blink card"));
            foreach (ToggleConfiguration card in older)
            {
                ToggleConfiguration target = card;
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginLeft = 8;
                var label = new Label("'" + card.toggleName + "' loops a blink animation.");
                label.style.flexGrow = 1;
                label.style.flexShrink = 1;
                row.Add(label);
                string refusal = Refusal(target);
                Button convert = ToggleTweakUi.MakeSmallButton("Convert",
                    refusal ?? "Turn this card into the Blink setup. Ctrl+Z undoes it.", () => Run(target));
                convert.name = "BlinkConvert";
                convert.SetEnabled(refusal == null);
                row.Add(convert);
                parent.Add(row);
            }
        }

        private void Run(ToggleConfiguration convert)
        {
            if (!sameTarget())
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar or its Avatar Data changed while this window was open. Nothing was changed.", "OK");
                Close();
                return;
            }
            string refusal = Refusal(convert);
            if (refusal != null)
            {
                Build();
                return;
            }
            string what = convert != null ? "Convert the card '" + convert.toggleName + "' to the Blink setup?"
                : "Replace the creator's blink layer with the Blink toggle?";
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, what + "\n\nThe FX is backed up first. Ctrl+Z undoes it.", "Build", "Cancel"))
                return;
            BlinkSetupResult built = GameObjectToggleBuilder.BuildBlinkSetup(project, avatar, Request(convert));
            result = built;
            onBuilt(built);
            Build();
        }

        private void AddResult(VisualElement parent)
        {
            parent.Add(Title(result.ok ? "Done" : "Not done"));
            if (!result.ok)
            {
                var box = new HelpBox(result.error, HelpBoxMessageType.Error);
                box.name = "BlinkResultError";
                parent.Add(box);
                return;
            }
            AddLines(parent, "Replaced", result.replaced);
            AddLines(parent, "Built", result.built);
            AddLines(parent, "Removed", result.removed);
            AddLines(parent, "Kept", result.kept);
            if (result.copiesMade)
                parent.Add(Text("TT_ copies were made for this. Ctrl+Z puts the avatar back on the old files; the copy files stay.", true, 8));
            if (!string.IsNullOrEmpty(result.backup))
                parent.Add(Text("Backup: " + result.backup, true, 8));
        }

        private void AddLines(VisualElement parent, string title, List<string> lines)
        {
            if (lines.Count == 0)
                return;
            parent.Add(Title(title));
            foreach (string line in lines)
                parent.Add(Text(line, false, 8));
        }

        private static Label Title(string text)
        {
            var label = new Label(text);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginTop = 8;
            label.style.marginBottom = 2;
            return label;
        }

        private static Label Text(string text, bool dim, float indent = 0f)
        {
            var label = new Label(text);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginLeft = indent;
            if (dim)
                label.style.opacity = 0.75f;
            return label;
        }
    }
}

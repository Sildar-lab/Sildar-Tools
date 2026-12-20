using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Eyes setup dialog, Reactions part: per reaction (headpat, left poke, right poke) a pick box, the contact receiver, Keep / Replace for
    // a creator layer, the clip (Create from a shape list or Use clip, Make editable copy), the menu place and one Build / Update button.
    // The window only collects the choices; all work is GameObjectToggleBuilder.BuildReactions.
    internal partial class BlinkSetupWindow
    {
        private sealed class ClipChoice
        {
            public bool useClip;
            public AnimationClip clip;
            public List<ReactionShape> shapes = new List<ReactionShape>();
            // The shapes were changed here (or the mode switched): they are written. Untouched = the card's own clip stays as it is.
            public bool edited;
        }

        private sealed class PartChoice
        {
            public EyeReactionKind kind;
            public bool on;
            public string parameter = "";
            public string receiverPath = "";
            public ReactionExisting existing;
            public string sourceLayer = "";
            // The card already replaced a creator layer for this part: it stays (Remove brings it back).
            public bool locked;
            public readonly ClipChoice clip = new ClipChoice();
        }

        private static readonly EyeReactionKind[] ReactionKinds = { EyeReactionKind.Headpat, EyeReactionKind.PokeLeft, EyeReactionKind.PokeRight };

        private Action<ReactionSetupResult> onReactionsBuilt;
        private PartChoice[] partChoices;
        private readonly ClipChoice bothChoice = new ClipChoice();
        private string reactionGroupId = "";
        private ReactionSetupResult reactionResult;
        // Gestures that change the eyes (one mask per hand): while one is held no reaction starts.
        private int reactionPauseLeft;
        private int reactionPauseRight;
        private Button reactionBuildButton;
        private HelpBox reactionRefusalBox;

        private ToggleConfiguration ReactionsCard()
        {
            return project == null || project.toggles == null ? null : project.toggles.FirstOrDefault(t => t != null && t.reactionSetup);
        }

        // What the Undo / Redo check looks at: the Reactions card's entries.
        private string ReactionsKey()
        {
            ToggleConfiguration card = ReactionsCard();
            if (card == null)
                return "none";
            return card.layerName + "/" + card.pauseGesturesLeft + "/" + card.pauseGesturesRight + "/" + string.Join(",", (card.eyeReactions ?? new List<EyeReaction>()).Where(r => r != null)
                .Select(r => r.kind + ":" + r.parameter + ":" + (r.clip != null ? r.clip.name : "")));
        }

        private EyeReactionFindResult Eyes()
        {
            return EyeReactionFind.Find(Fx(), AvatarDescriptorUtility.GetDescriptor(avatar), project);
        }

        private static EyeReactionPart PartOf(EyeReactionKind kind)
        {
            return kind == EyeReactionKind.Headpat ? EyeReactionPart.Headpat : kind == EyeReactionKind.PokeLeft ? EyeReactionPart.PokeLeft : EyeReactionPart.PokeRight;
        }

        internal static string ReactionName(EyeReactionKind kind)
        {
            return kind == EyeReactionKind.Headpat ? "Headpat" : kind == EyeReactionKind.PokeLeft ? "Poke left eye" : kind == EyeReactionKind.PokeRight ? "Poke right eye" : "Both eyes poked";
        }

        // The picks start from the Reactions card when there is one (Update), else from the receivers the avatar has.
        private void InitReactions()
        {
            partChoices = new PartChoice[ReactionKinds.Length];
            if (avatar == null || project == null)
            {
                for (int i = 0; i < partChoices.Length; i++)
                    partChoices[i] = new PartChoice { kind = ReactionKinds[i] };
                return;
            }
            EyeReactionFindResult eyes = Eyes();
            ToggleConfiguration card = ReactionsCard();
            for (int i = 0; i < ReactionKinds.Length; i++)
            {
                var choice = new PartChoice { kind = ReactionKinds[i] };
                partChoices[i] = choice;
                choice.clip.shapes = GameObjectToggleBuilder.DefaultReactionShapes(choice.kind);
                EyeReaction entry = card == null || card.eyeReactions == null ? null : card.eyeReactions.FirstOrDefault(r => r != null && r.kind == choice.kind);
                if (entry != null)
                {
                    choice.on = true;
                    choice.parameter = entry.parameter ?? "";
                    choice.receiverPath = entry.receiverPath ?? "";
                    if (entry.clip == null)
                        choice.existing = ReactionExisting.Keep;
                    else if (!string.IsNullOrEmpty(entry.sourceLayer))
                    {
                        choice.existing = ReactionExisting.Replace;
                        choice.sourceLayer = entry.sourceLayer;
                        choice.locked = true;
                    }
                    if (entry.clip != null)
                        LoadClipChoice(choice.clip, entry);
                    continue;
                }
                EyeReceiver receiver = eyes.Single(PartOf(choice.kind));
                if (receiver != null)
                {
                    choice.on = card == null;
                    choice.parameter = receiver.parameter;
                    choice.receiverPath = receiver.path;
                    choice.existing = eyes.readers.Any(r => r.parameter == receiver.parameter) ? ReactionExisting.Keep : ReactionExisting.Build;
                }
            }
            EyeReaction both = card == null || card.eyeReactions == null ? null : card.eyeReactions.FirstOrDefault(r => r != null && r.kind == EyeReactionKind.PokeBoth);
            bothChoice.useClip = false;
            bothChoice.clip = null;
            bothChoice.edited = false;
            bothChoice.shapes = GameObjectToggleBuilder.DefaultReactionShapes(EyeReactionKind.PokeBoth);
            if (both != null && both.clip != null)
                LoadClipChoice(bothChoice, both);
            ToggleConfiguration blinkCard = BuiltCard();
            // The gestures the person already picked for the blink are the ones that change the eyes: start from those.
            reactionPauseLeft = card != null ? card.pauseGesturesLeft : blinkCard != null ? blinkCard.pauseGesturesLeft : 0;
            reactionPauseRight = card != null ? card.pauseGesturesRight : blinkCard != null ? blinkCard.pauseGesturesRight : 0;
            reactionGroupId = card != null ? card.groupId ?? "" : blinkCard != null ? blinkCard.groupId ?? "" : FunGroupId(project);
        }

        private static void LoadClipChoice(ClipChoice choice, EyeReaction entry)
        {
            choice.edited = false;
            if (entry.created)
            {
                choice.useClip = false;
                choice.clip = null;
                List<ReactionShape> shapes = ShapesOfClip(entry.clip);
                if (shapes.Count > 0)
                    choice.shapes = shapes;
            }
            else
            {
                choice.useClip = true;
                choice.clip = entry.clip;
            }
        }

        // The blend shapes a clip holds (one entry per shape name, the value at time 0).
        private static List<ReactionShape> ShapesOfClip(AnimationClip clip)
        {
            var list = new List<ReactionShape>();
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (!binding.propertyName.StartsWith("blendShape.", StringComparison.Ordinal))
                    continue;
                string name = binding.propertyName.Substring("blendShape.".Length);
                if (list.Any(s => s.shape == name))
                    continue;
                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
                list.Add(new ReactionShape { shape = name, value = curve != null && curve.length > 0 ? curve.Evaluate(0f) : 0f });
            }
            return list;
        }

        private bool BothPokes()
        {
            PartChoice left = partChoices.First(p => p.kind == EyeReactionKind.PokeLeft);
            PartChoice right = partChoices.First(p => p.kind == EyeReactionKind.PokeRight);
            return left.on && right.on && left.existing != ReactionExisting.Keep && right.existing != ReactionExisting.Keep;
        }

        private ReactionSetupRequest ReactionRequest()
        {
            var request = new ReactionSetupRequest { groupId = reactionGroupId ?? "", pauseGesturesLeft = reactionPauseLeft, pauseGesturesRight = reactionPauseRight };
            foreach (PartChoice p in partChoices.Where(x => x.on))
            {
                bool keep = p.existing == ReactionExisting.Keep;
                request.parts.Add(new ReactionPartRequest
                {
                    kind = p.kind,
                    parameter = p.parameter ?? "",
                    receiverPath = p.receiverPath ?? "",
                    clip = !keep && p.clip.useClip ? p.clip.clip : null,
                    shapes = !keep && !p.clip.useClip && p.clip.edited ? p.clip.shapes.Select(s => new ReactionShape { shape = s.shape, value = s.value }).ToList() : null,
                    existing = p.existing,
                    sourceLayer = p.existing == ReactionExisting.Replace ? p.sourceLayer ?? "" : ""
                });
            }
            if (BothPokes())
            {
                request.bothClip = bothChoice.useClip ? bothChoice.clip : null;
                request.bothShapes = !bothChoice.useClip && bothChoice.edited ? bothChoice.shapes.Select(s => new ReactionShape { shape = s.shape, value = s.value }).ToList() : null;
            }
            return request;
        }

        // Null when the Build would go ahead (nothing is changed by asking).
        private string ReactionsRefusal()
        {
            if (avatar == null || project == null)
                return "Select the avatar first.";
            if (!partChoices.Any(p => p.on))
                return "Check at least one reaction.";
            foreach (PartChoice p in partChoices.Where(x => x.on && x.existing != ReactionExisting.Keep && x.clip.useClip && x.clip.clip == null))
                return "Pick the animation of the " + ReactionName(p.kind).ToLowerInvariant() + ".";
            if (BothPokes() && bothChoice.useClip && bothChoice.clip == null)
                return "Pick the animation of both eyes poked.";
            return GameObjectToggleBuilder.ReactionSetupRefusal(project, avatar, ReactionRequest());
        }

        private void BuildReactionsPart(VisualElement box)
        {
            ToggleConfiguration card = ReactionsCard();
            bool update = card != null;
            reactionBuildButton = null;
            reactionRefusalBox = null;
            previewButtons.Clear();
            if (reactionResult != null)
            {
                AddReactionResult(box);
                return;
            }
            EyeReactionFindResult eyes = Eyes();
            box.Add(Text(update
                ? "The reactions are set up (the card '" + card.toggleName + "'). Change them here, then Update. Ctrl+Z undoes it."
                : "Headpat and eye pokes close the eyelids. One switch (parameter " + GameObjectToggleBuilder.ReactionsParameterName +
                  ") turns them all off. The original files are never changed. Ctrl+Z undoes it.", true));
            if (eyes.vrcFury)
                box.Add(Text("VRCFury is on the avatar: its own eye or headpat parts cannot be seen here.", true));
            if (eyes.receivers.Count == 0)
                box.Add(Text("No contact receiver found on the avatar. Add one, then open this window again.", false));

            foreach (PartChoice choice in partChoices)
                AddPartRow(box, choice, eyes);
            if (BothPokes())
            {
                box.Add(Title("Both eyes poked"));
                AddClipRows(box, bothChoice, EyeReactionKind.PokeBoth, "ReactionBoth", 8);
            }

            AddReactionGestureRows(box);

            if (!update)
                AddMenuPlace(box, "ReactionsMenuPlace", "Where the Reactions control goes in the menu.", () => reactionGroupId, v => reactionGroupId = v);

            reactionRefusalBox = new HelpBox("", HelpBoxMessageType.Warning) { name = "ReactionsRefusal" };
            reactionRefusalBox.style.marginTop = 6;
            box.Add(reactionRefusalBox);

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.justifyContent = Justify.FlexEnd;
            buttons.style.marginTop = 6;
            box.Add(buttons);
            reactionBuildButton = ToggleTweakUi.MakeSmallButton(update ? "Update" : "Build", "", RunReactions);
            reactionBuildButton.name = update ? "ReactionsUpdate" : "ReactionsBuild";
            ToggleTweakUi.StyleApplyButton(reactionBuildButton);
            buttons.Add(reactionBuildButton);
            RefreshReactionState();
        }

        // Field edits do not rebuild the dialog (a rebuild would eat the click that ended the edit): the refusal and the button follow here.
        private void RefreshReactionState()
        {
            RefreshBlinkState();
            RestartReactionPreview();
            foreach (KeyValuePair<Button, ClipChoice> pair in previewButtons)
                StylePreviewAvailability(pair.Key, pair.Value);
            if (reactionBuildButton == null)
                return;
            string refusal = ReactionsRefusal();
            bool update = ReactionsCard() != null;
            reactionBuildButton.SetEnabled(refusal == null);
            reactionBuildButton.tooltip = refusal ?? (update ? "Save the reactions and rebuild their layer. Ctrl+Z undoes it."
                : "Add the Reactions toggle and its layer. Ctrl+Z undoes it.");
            reactionRefusalBox.text = refusal ?? "";
            reactionRefusalBox.style.display = refusal != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static string ReceiverLabel(EyeReceiver r)
        {
            return r.path + " (" + r.parameter + ")";
        }

        // Why a reaction starts unchecked; null when the person unticked it by hand (one receiver fits, no card).
        private string UncheckedNote(PartChoice choice, EyeReactionFindResult eyes)
        {
            EyeReactionPart part = PartOf(choice.kind);
            ToggleConfiguration card = ReactionsCard();
            bool inCard = card != null && card.eyeReactions != null && card.eyeReactions.Any(r => r != null && r.kind == choice.kind);
            if (inCard || (card == null && !string.IsNullOrEmpty(choice.parameter)))
                return null;
            if (eyes.IsAmbiguous(part))
                return "Two receivers fit: tick it and pick one.";
            if (eyes.Single(part) == null)
                return "No receiver found for it.";
            return card != null ? "Not in the Reactions card." : null;
        }

        // A reaction with no receiver on the avatar: one click adds it (Contacts object, on the head or the eye) and ticks the reaction on it.
        private void AddReceiverButton(VisualElement box, PartChoice choice)
        {
            string refusal = EyeReceiverAdd.Refusal(avatar, PartOf(choice.kind));
            Button add = ToggleTweakUi.MakeSmallButton("Add receiver", refusal ?? "Adds a contact receiver under a Contacts object at the avatar root: on top of the head (Hand) or just in front of the eye (Finger), sized to the avatar, Proximity, Self and Others. Ctrl+Z undoes it.", () =>
            {
                EyeReceiverAdd.Result added = EyeReceiverAdd.Add(avatar, PartOf(choice.kind));
                if (added.ok)
                {
                    choice.on = true;
                    choice.parameter = added.parameter;
                    choice.receiverPath = added.path;
                    choice.existing = ReactionExisting.Build;
                    choice.sourceLayer = "";
                }
                else
                    Debug.LogWarning("Toggle Tweak: " + added.error);
                Build();
            });
            add.name = "Reaction" + choice.kind + "AddReceiver";
            add.SetEnabled(refusal == null);
            add.style.alignSelf = Align.FlexStart;
            add.style.marginLeft = ToggleTweakUi.PickBoxWidth + ToggleTweakUi.PickBoxGap;
            box.Add(add);
        }

        private void AddPartRow(VisualElement box, PartChoice choice, EyeReactionFindResult eyes)
        {
            string key = choice.kind.ToString();
            ToggleTweakUi.PickRow row = ToggleTweakUi.MakePickRow(0, false);
            row.Root.name = "Reaction" + key;
            row.Root.style.marginTop = 6;
            row.Box.SetValueWithoutNotify(choice.on);
            row.Box.name = "Reaction" + key + "Box";
            row.Box.tooltip = "Build this reaction.";
            row.Box.RegisterValueChangedCallback(evt =>
            {
                choice.on = evt.newValue;
                Build();
            });
            row.Name.text = ReactionName(choice.kind);
            row.Name.style.unityFontStyleAndWeight = FontStyle.Bold;
            box.Add(row.Root);
            if (!choice.on)
            {
                string note = UncheckedNote(choice, eyes);
                if (note != null)
                {
                    Label noteLabel = Text(note, true, ToggleTweakUi.PickBoxWidth + ToggleTweakUi.PickBoxGap);
                    noteLabel.name = "Reaction" + key + "Note";
                    box.Add(noteLabel);
                }
                if (!eyes.IsAmbiguous(PartOf(choice.kind)) && eyes.Single(PartOf(choice.kind)) == null)
                    AddReceiverButton(box, choice);
                return;
            }

            float indent = ToggleTweakUi.PickBoxWidth + ToggleTweakUi.PickBoxGap;
            // Receiver: every contact receiver of the avatar (the guess for this part first), never picked for the person when two fit.
            var receivers = eyes.receivers.Where(r => r.parameter.Length > 0).GroupBy(r => r.parameter + "|" + r.path).Select(g => g.First()).ToList();
            receivers = receivers.OrderBy(r => r.part == PartOf(choice.kind) ? 0 : 1).ToList();
            var labels = new List<string> { "(none)" };
            labels.AddRange(receivers.Select(ReceiverLabel));
            int at = receivers.FindIndex(r => r.parameter == choice.parameter && r.path == choice.receiverPath);
            if (at < 0 && !string.IsNullOrEmpty(choice.parameter))
            {
                at = receivers.FindIndex(r => r.parameter == choice.parameter);
                if (at < 0)
                {
                    labels.Add(choice.parameter);
                    at = labels.Count - 2;
                }
            }
            var receiverField = new DropdownField(labels, at + 1) { name = "Reaction" + key + "Receiver" };
            receiverField.tooltip = "The contact receiver this reaction reads. It is never changed.";
            receiverField.style.minWidth = 180;
            receiverField.style.flexShrink = 1;
            receiverField.RegisterValueChangedCallback(evt =>
            {
                int picked = labels.IndexOf(evt.newValue) - 1;
                if (picked < 0 || picked >= receivers.Count)
                {
                    choice.parameter = picked < 0 ? "" : choice.parameter;
                    if (picked < 0)
                        choice.receiverPath = "";
                }
                else
                {
                    choice.parameter = receivers[picked].parameter;
                    choice.receiverPath = receivers[picked].path;
                }
                if (!choice.locked)
                {
                    bool creator = eyes.readers.Any(r => r.parameter == choice.parameter);
                    choice.existing = creator ? ReactionExisting.Keep : ReactionExisting.Build;
                    choice.sourceLayer = "";
                }
                Build();
            });
            VisualElement receiverRow = ToggleTweakUi.MakeLabeled("Receiver", receiverField, indent);
            receiverRow.style.flexShrink = 1;
            box.Add(receiverRow);
            if (string.IsNullOrEmpty(choice.parameter) && eyes.IsAmbiguous(PartOf(choice.kind)))
                box.Add(Text("More than one receiver looks like this reaction. Pick the right one.", true, indent));
            foreach (EyeReceiver local in eyes.receivers.Where(r => r.localOnly && !string.IsNullOrEmpty(choice.parameter) && r.parameter == choice.parameter).Take(1))
            {
                Label warn = Text("The receiver '" + local.path + "' is Local Only: other players would not see this reaction.", false, indent);
                warn.style.color = ToggleTweakStyle.WarningText;
                box.Add(warn);
            }

            // A creator layer already reads this receiver: Keep or Replace.
            List<EyeParameterReader> readers = eyes.readers.Where(r => r.parameter == choice.parameter && !string.IsNullOrEmpty(choice.parameter)).ToList();
            if (choice.locked)
            {
                box.Add(Text("This reaction replaced the creator layer '" + choice.sourceLayer + "'. Remove the card to bring it back.", true, indent));
            }
            else if (readers.Count > 0)
            {
                var modes = new List<string> { "Keep it", "Replace it" };
                var modeField = new DropdownField(modes, choice.existing == ReactionExisting.Replace ? 1 : 0) { name = "Reaction" + key + "Existing" };
                modeField.tooltip = "Keep leaves the creator's layer as it is. Replace takes it out of the TT_ copy (Remove brings it back).";
                modeField.RegisterValueChangedCallback(evt =>
                {
                    choice.existing = evt.newValue == modes[1] ? ReactionExisting.Replace : ReactionExisting.Keep;
                    if (choice.existing == ReactionExisting.Replace && string.IsNullOrEmpty(choice.sourceLayer))
                        choice.sourceLayer = readers[0].layerName;
                    Build();
                });
                box.Add(ToggleTweakUi.MakeLabeled("Creator layer '" + string.Join("', '", readers.Select(r => r.layerName).Distinct()) + "'", modeField, indent));
                if (choice.existing == ReactionExisting.Replace && readers.Select(r => r.layerName).Distinct().Count() > 1)
                {
                    List<string> layerNames = readers.Select(r => r.layerName).Distinct().ToList();
                    var layerField = new DropdownField(layerNames, Math.Max(0, layerNames.IndexOf(choice.sourceLayer))) { name = "Reaction" + key + "Layer" };
                    layerField.tooltip = "The creator layer to replace.";
                    layerField.RegisterValueChangedCallback(evt =>
                    {
                        choice.sourceLayer = evt.newValue;
                        RefreshReactionState();
                    });
                    box.Add(ToggleTweakUi.MakeLabeled("Layer to replace", layerField, indent));
                }
            }

            if (choice.existing == ReactionExisting.Keep)
            {
                box.Add(Text(choice.kind == EyeReactionKind.Headpat && !string.IsNullOrEmpty(choice.parameter)
                    ? "Kept as it is. The eye pokes wait while this headpat plays."
                    : "Kept as it is. Nothing is built for it.", true, indent));
                return;
            }
            AddClipRows(box, choice.clip, choice.kind, "Reaction" + key, indent);
        }

        // "Animation: Create / Use clip" with the shape list or the clip field.
        private void AddClipRows(VisualElement box, ClipChoice clipChoice, EyeReactionKind kind, string prefix, float indent)
        {
            var modes = new List<string> { "Create", "Use clip" };
            var modeField = new DropdownField(modes, clipChoice.useClip ? 1 : 0) { name = prefix + "ClipMode" };
            modeField.tooltip = "Create makes a TT_ clip from the shape list. Use clip plays your own .anim.";
            modeField.RegisterValueChangedCallback(evt =>
            {
                clipChoice.useClip = evt.newValue == modes[1];
                // Back to Create: the shape list is written again, so the clip matches what is shown.
                clipChoice.edited = true;
                Build();
            });
            modeField.style.width = 120;
            var animRow = new VisualElement();
            ToggleTweakUi.Row(animRow);
            animRow.Add(ToggleTweakUi.MakeLabeled("Animation", modeField, indent));
            animRow.Add(MakeReactionPreviewButton(animRow, clipChoice, prefix));
            box.Add(animRow);

            if (clipChoice.useClip)
            {
                var field = new ObjectField { objectType = typeof(AnimationClip), allowSceneObjects = false, value = clipChoice.clip, name = prefix + "ClipField" };
                field.tooltip = "A clip of blend shapes only. It is never changed.";
                field.style.flexGrow = 1;
                field.RegisterValueChangedCallback(evt =>
                {
                    clipChoice.clip = evt.newValue as AnimationClip;
                    Build();
                });
                VisualElement fieldRow = ToggleTweakUi.MakeLabeled("Clip (.anim)", field, indent);
                box.Add(fieldRow);
                if (clipChoice.clip != null && !GameObjectToggleBuilder.IsTtReactionClip(project, clipChoice.clip))
                {
                    Button copy = ToggleTweakUi.MakeSmallButton("Make editable copy",
                        "Make a TT_ copy of this clip to edit. The original stays as it is.", () =>
                        {
                            TogglePreview.Stop();
                            try
                            {
                                clipChoice.clip = GameObjectToggleBuilder.MakeEditableReactionCopy(project, clipChoice.clip);
                                AssetDatabase.SaveAssets();
                            }
                            catch (Exception exception)
                            {
                                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, exception.Message, "OK");
                            }
                            Build();
                        }, indent);
                    copy.name = prefix + "EditableCopy";
                    copy.style.alignSelf = Align.FlexStart;
                    box.Add(copy);
                }
                return;
            }

            AddShapeRows(box, clipChoice, prefix, indent);
            if (kind == EyeReactionKind.Headpat)
                box.Add(Text("Extra shapes (a smile) win over a gesture face while patted.", true, indent + 8));
        }

        // The shape rows (name, "...", value, remove) and "+ Shape" of one clip choice; shared by Reactions and Blink (Make from shapes).
        private void AddShapeRows(VisualElement box, ClipChoice clipChoice, string prefix, float indent)
        {
            List<string> choices = GameObjectToggleBuilder.ReactionShapeChoices(avatar);
            for (int i = 0; i < clipChoice.shapes.Count; i++)
            {
                ReactionShape shape = clipChoice.shapes[i];
                var row = new VisualElement { name = prefix + "Shape" + i };
                ToggleTweakUi.Row(row);
                row.style.marginLeft = indent + 8;
                row.style.marginTop = 2;
                var nameField = new TextField { value = shape.shape, isDelayed = true, name = prefix + "ShapeName" + i };
                nameField.tooltip = "The blend shape name on the avatar's mesh. Type it or pick with '...'.";
                nameField.style.flexGrow = 1;
                nameField.style.flexShrink = 1;
                nameField.style.flexBasis = 60;
                nameField.style.minWidth = 60;
                nameField.style.marginLeft = 0;
                nameField.style.marginRight = 4;
                nameField.RegisterValueChangedCallback(evt =>
                {
                    shape.shape = evt.newValue.Trim();
                    clipChoice.edited = true;
                    RefreshReactionState();
                });
                row.Add(nameField);
                Button pick = ToggleTweakUi.MakePickButton(null, b => ShowReactionShapePicker(clipChoice, shape, b.worldBound), ReactionPickWidth);
                pick.name = prefix + "ShapePick" + i;
                pick.style.marginRight = 4;
                pick.SetEnabled(choices.Count > 0);
                pick.tooltip = choices.Count > 0 ? "Pick a blend shape of the avatar's meshes (search and groups)." :
                    avatar == null ? "Select the avatar first." : "No mesh of the avatar has blend shapes to pick.";
                row.Add(pick);
                var valueField = new FloatField { value = shape.value, isDelayed = true, name = prefix + "ShapeValue" + i };
                valueField.tooltip = "How far the shape is set, 0 to 100.";
                valueField.style.width = 52;
                valueField.style.flexShrink = 0;
                valueField.RegisterValueChangedCallback(evt =>
                {
                    shape.value = evt.newValue;
                    clipChoice.edited = true;
                    RefreshReactionState();
                });
                row.Add(valueField);
                int at = i;
                Button remove = ToggleTweakUi.MakeSmallRemoveButton("Remove this blend shape.", () =>
                {
                    clipChoice.shapes.RemoveAt(at);
                    clipChoice.edited = true;
                    Build();
                });
                remove.name = prefix + "ShapeRemove" + i;
                row.Add(remove);
                box.Add(row);
            }
            Button add = ToggleTweakUi.MakeSmallButton("+ Shape", "Add a blend shape to this clip.", () =>
            {
                clipChoice.shapes.Add(new ReactionShape { shape = "", value = 100f });
                clipChoice.edited = true;
                Build();
            }, indent + 8);
            add.name = prefix + "ShapeAdd";
            add.style.alignSelf = Align.FlexStart;
            add.style.marginTop = 2;
            box.Add(add);
        }

        private const float ReactionPickWidth = 26f;

        // The "..." of a shape row: the BlendShape picker (search and groups) with the shapes of every mesh of the avatar,
        // the face mesh (the descriptor's viseme mesh) first.
        // The typed name filters the list; a complete name is the current choice.
        private void ShowReactionShapePicker(ClipChoice clipChoice, ReactionShape shape, Rect buttonBounds)
        {
            // The face mesh's shapes first, in their own open section; the other meshes' shapes in a folded one.
            SkinnedMeshRenderer face = GameObjectToggleBuilder.ReactionFaceMesh(avatar);
            var faceShapes = new HashSet<string>();
            for (int i = 0; face != null && face.sharedMesh != null && i < face.sharedMesh.blendShapeCount; i++)
                faceShapes.Add(face.sharedMesh.GetBlendShapeName(i));
            List<PickerItem> items = GameObjectToggleBuilder.ReactionShapeChoices(avatar)
                .Select(n => new PickerItem
                {
                    name = n, display = n, label = n,
                    section = face == null ? "" : faceShapes.Contains(n) ? "Face mesh (" + face.name + ")" : "Other meshes"
                }).ToList();
            if (items.Count == 0)
                return;
            string filter = (shape.shape ?? "").Trim();
            if (items.Any(i => i.name == filter))
                filter = "";
            PropertyPicker.ShowBlendShapes(buttonBounds, items, filter, shape.shape, item =>
            {
                shape.shape = item.name;
                clipChoice.edited = true;
                Build();
            });
        }

        // ---------------------------------------------------------------- Preview (Scene view, nothing saved)

        private string previewId = "";
        private ClipChoice previewChoice;
        // The preview buttons of the current build of the dialog: their enabled state and tooltip follow the shape edits.
        private readonly List<KeyValuePair<Button, ClipChoice>> previewButtons = new List<KeyValuePair<Button, ClipChoice>>();

        private void StylePreviewAvailability(Button button, ClipChoice choice)
        {
            string reason = ReactionPreviewReason(choice);
            button.tooltip = "Shows this reaction on the avatar in the Scene view. Nothing is saved. Press again to reset." +
                             (reason != null ? "\nNot available: " + reason : "");
            button.SetEnabled(reason == null);
        }

        // Null when this clip choice can be shown on the avatar, else why not (the tooltip of the disabled button).
        private string ReactionPreviewReason(ClipChoice choice)
        {
            if (avatar == null)
                return "Select the avatar first.";
            string basic = TogglePreview.CannotPreviewReaction(avatar);
            if (basic != null)
                return basic;
            if (choice.useClip)
                return choice.clip == null ? "Pick the animation first." : GameObjectToggleBuilder.ReactionPreviewRefusal(choice.clip, avatar);
            return GameObjectToggleBuilder.ReactionShapesRefusal(choice.shapes, avatar);
        }

        // A fresh clip in memory for the preview: the shape list, or a copy of the picked clip (the preview destroys its clip).
        private AnimationClip ReactionPreviewClipOf(ClipChoice choice)
        {
            return choice.useClip ? GameObjectToggleBuilder.ReactionPreviewCopy(choice.clip) : GameObjectToggleBuilder.ReactionPreviewClip(avatar, choice.shapes);
        }

        private Button MakeReactionPreviewButton(VisualElement owner, ClipChoice choice, string prefix)
        {
            string id = TogglePreview.ReactionIdPrefix + prefix;
            Button button = ToggleTweakUi.MakePreviewButton();
            button.name = prefix + "Preview";
            Action refresh = () => ToggleTweakUi.StylePreviewButton(button, TogglePreview.IsReactionActive(id));
            StylePreviewAvailability(button, choice);
            previewButtons.Add(new KeyValuePair<Button, ClipChoice>(button, choice));
            // A rebuild of the dialog that keeps the same preview running (same id) hands it the new choice object.
            if (TogglePreview.IsReactionActive(id))
                previewChoice = choice;
            button.clicked += () =>
            {
                if (TogglePreview.IsReactionActive(id))
                {
                    TogglePreview.Stop();
                    return;
                }
                if (ReactionPreviewReason(choice) != null)
                    return;
                previewId = id;
                previewChoice = choice;
                TogglePreview.StartReaction(avatar, id, ReactionPreviewClipOf(choice));
            };
            owner.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                TogglePreview.Changed += refresh;
                TogglePreview.ControlAttached(owner, id);
                refresh();
            });
            owner.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                TogglePreview.Changed -= refresh;
                TogglePreview.ControlDetached(owner);
            });
            refresh();
            return button;
        }

        // A shape or value edit while the preview runs: it shows the new look at once (or stops when the list can not be shown).
        private void RestartReactionPreview()
        {
            if (previewChoice == null || !TogglePreview.IsReactionActive(previewId))
                return;
            if (ReactionPreviewReason(previewChoice) != null)
                TogglePreview.Stop();
            else
                TogglePreview.StartReaction(avatar, previewId, ReactionPreviewClipOf(previewChoice));
        }

        // "Eyes change on gestures": the gestures during which no reaction starts (a gesture that closes the eyes keeps them closed).
        private void AddReactionGestureRows(VisualElement box)
        {
            box.Add(Title("Eyes change on gestures"));
            box.Add(Text("Check the gestures that change the eyes. Click a name to see it on the avatar. While one is held, pat and poke do nothing and the gesture's eyes stay.", true, 8));
            const string effect = "While this gesture is held no pat or poke starts, and one in progress ends.";
            AddHandRow(box, "Left hand", () => reactionPauseLeft, value => { reactionPauseLeft = value; RefreshReactionState(); }, "ReactionGesture", effect);
            AddHandRow(box, "Right hand", () => reactionPauseRight, value => { reactionPauseRight = value; RefreshReactionState(); }, "ReactionGesture", effect);
        }

        // The question before Build / Update.
        internal static string ReactionsQuestion(bool update)
        {
            return (update ? "Update the headpat and eye poke reactions?" : "Add the headpat and eye poke reactions?") + "\n\nThe FX is backed up first. Ctrl+Z undoes it.";
        }

        private void RunReactions()
        {
            if (!sameTarget())
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar or its Avatar Data changed while this window was open. Nothing was changed.", "OK");
                Close();
                return;
            }
            if (ReactionsRefusal() != null)
            {
                Build();
                return;
            }
            bool update = ReactionsCard() != null;
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, ReactionsQuestion(update), update ? "Update" : "Build", "Cancel"))
                return;
            ReactionSetupResult built = GameObjectToggleBuilder.BuildReactions(project, avatar, ReactionRequest());
            reactionResult = built;
            if (onReactionsBuilt != null)
                onReactionsBuilt(built);
            Build();
        }

        private void AddReactionResult(VisualElement parent)
        {
            parent.Add(Title(reactionResult.ok ? "Done" : "Not done"));
            if (!reactionResult.ok)
            {
                var errorBox = new HelpBox(reactionResult.error, HelpBoxMessageType.Error) { name = "ReactionsResultError" };
                parent.Add(errorBox);
                return;
            }
            AddLines(parent, "Replaced", reactionResult.replaced);
            AddLines(parent, "Built", reactionResult.built);
            AddLines(parent, "Kept", reactionResult.kept);
            AddLines(parent, "Check", reactionResult.warnings);
            if (reactionResult.copiesMade)
                parent.Add(Text("TT_ copies were made for this. Ctrl+Z puts the avatar back on the old files; the copy files stay.", true, 8));
            if (!string.IsNullOrEmpty(reactionResult.backup))
                parent.Add(Text("Backup: " + reactionResult.backup, true, 8));
        }
    }
}

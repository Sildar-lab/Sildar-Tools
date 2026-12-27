using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Blink setup (Settings): the card that replaces the creator's blink layer (LoopLayerFind finds it). The card has no rows:
    // its On clip is a copy of the creator's loop (the loop setting kept), its Off clip resets every BlendShape of the loop to 0
    // for one frame. Its layer is Off / Idle / On: On and Idle both play the loop (Idle = a picked gesture is held), Off writes the
    // reset once and sits between them, so the blink never stops and a gesture change restarts it from open eyelids. Parameter TT_Blink (Bool, saved, synced, default on); a TT_Blink that is
    // something else refuses the setup (never a TT_Blink_xxxx).
    internal static partial class GameObjectToggleBuilder
    {
        internal const string BlinkCardName = "Blink";
        internal const string BlinkParameterName = "TT_Blink";
        internal const string IdleStateName = "Idle";
        internal const string GestureLeftParameter = "GestureLeft";
        internal const string GestureRightParameter = "GestureRight";
        // Bits 1..7 of a pause mask (bit 0, Neutral, is never offered: always paused would be "blink off").
        internal const int PauseGestureMask = 0xFE;

        // The (parameter, gesture value) pairs a Blink card pauses on, left hand first. Empty = no pause.
        private static List<KeyValuePair<string, int>> PausePairs(ToggleConfiguration toggle)
        {
            var pairs = new List<KeyValuePair<string, int>>();
            for (int n = 1; n <= 7; n++)
                if ((toggle.pauseGesturesLeft & PauseGestureMask & (1 << n)) != 0)
                    pairs.Add(new KeyValuePair<string, int>(GestureLeftParameter, n));
            for (int n = 1; n <= 7; n++)
                if ((toggle.pauseGesturesRight & PauseGestureMask & (1 << n)) != 0)
                    pairs.Add(new KeyValuePair<string, int>(GestureRightParameter, n));
            return pairs;
        }

        // "No picked gesture is held": one NotEqual per pair, all on one transition (an AND).
        private static void AddNoneHeld(AnimatorStateTransition transition, List<KeyValuePair<string, int>> pairs)
        {
            foreach (KeyValuePair<string, int> pair in pairs)
                transition.AddCondition(AnimatorConditionMode.NotEqual, pair.Value, pair.Key);
        }

        // Null when the gesture parameters the card needs are free or already Int, else why not (a changed type is never guessed).
        internal static string GestureParameterBlocker(AnimatorController fx, int left, int right)
        {
            foreach (var check in new[] { new KeyValuePair<string, int>(GestureLeftParameter, left & PauseGestureMask),
                                          new KeyValuePair<string, int>(GestureRightParameter, right & PauseGestureMask) })
            {
                if (check.Value == 0)
                    continue;
                AnimatorControllerParameter existing = fx.parameters.FirstOrDefault(p => p.name == check.Key);
                if (existing != null && existing.type != AnimatorControllerParameterType.Int)
                    return "The FX has a parameter '" + check.Key + "' that is not an Int, so the gesture reset cannot read it.";
            }
            return null;
        }

        // Adds the Int gesture parameters the card reads when the FX lacks them (VRChat fills them in; no Expression Parameter).
        private static void EnsureGestureParameters(AnimatorController fx, ToggleConfiguration toggle, BlinkSetupResult result)
        {
            foreach (string name in PausePairs(toggle).Select(p => p.Key).Distinct())
            {
                if (fx.parameters.Any(p => p.name == name))
                    continue;
                Undo.RecordObject(fx, UndoName);
                fx.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Int });
                EditorUtility.SetDirty(fx);
                result.built.Add("FX parameter '" + name + "' (Int, filled in by VRChat).");
            }
        }

        // Null when TT_Blink is free (or already a Blink setup card's), else who has it.
        internal static string BlinkParameterBlocker(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor)
        {
            if (project != null && project.toggles != null)
            {
                ToggleConfiguration other = project.toggles.FirstOrDefault(t => t != null && !t.loopSetup && t.parameterName == BlinkParameterName);
                if (other != null)
                    return "The card '" + other.toggleName + "' already uses the parameter '" + BlinkParameterName + "'.";
            }
            bool ours = project != null && project.toggles != null &&
                        project.toggles.Any(t => t != null && t.loopSetup && t.parameterName == BlinkParameterName);
            if (ours)
                return null;
            AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
            if (fx != null && fx.parameters.Any(p => p.name == BlinkParameterName))
                return "The FX already has a parameter '" + BlinkParameterName + "' that is not a Blink setup card's.";
            if (descriptor != null && descriptor.expressionParameters != null && descriptor.expressionParameters.parameters != null &&
                descriptor.expressionParameters.parameters.Any(p => p != null && p.name == BlinkParameterName))
                return "The Expression Parameters already have '" + BlinkParameterName + "' and it is not a Blink setup card's.";
            return null;
        }

        // A new Blink setup card (not added to the project: the Build adds it with Undo). loop = the blink .anim (must loop and
        // animate BlendShapes only). sourceLayer / sourceParameter = the creator layer it replaces and its Bool ("" for a new
        // layer). Null with error set when refused; the clips are made only when nothing refuses.
        internal static ToggleConfiguration BlinkCard(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, AnimationClip loop,
                                                      string groupId, string sourceLayer, string sourceParameter, out string error)
        {
            error = null;
            if (project == null)
                error = "No Toggle Tweak data.";
            else if (loop == null)
                error = "Pick the blink animation (.anim).";
            else if (!AnimationUtility.GetAnimationClipSettings(loop).loopTime)
                error = "The animation '" + loop.name + "' does not loop (Loop Time is off).";
            else if (!LoopLayerFind.IsBlendShapeLoop(loop))
                error = "The animation '" + loop.name + "' must animate BlendShapes only and move them (a blink closes and opens the eyelids).";
            else
                error = BlinkParameterBlocker(project, descriptor);
            if (error != null)
                return null;

            string folder = ToggleAssetManager.EnsureFolder(project.assetRoot.TrimEnd('/') + "/Animations");
            AnimationClip onSource = Object.Instantiate(loop); // keeps the clip settings (Loop Time)
            AnimationClip on = SaveBlinkClip(project, onSource, folder, BlinkCardName + "_On");

            var offSource = new AnimationClip();
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(on))
                AnimationUtility.SetEditorCurve(offSource, binding, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(1f / 60f, 0f)));
            AnimationClip off = SaveBlinkClip(project, offSource, folder, BlinkCardName + "_Off");

            var card = new ToggleConfiguration
            {
                toggleName = BlinkCardName,
                kind = ToggleKind.Toggle,
                defaultEnabled = true,
                saved = true,
                synced = true,
                parameterName = BlinkParameterName,
                groupId = groupId,
                onClip = on,
                offClip = off,
                loopSetup = true,
                loopSourceLayer = sourceLayer ?? "",
                loopSourceParameter = sourceParameter ?? ""
            };
            card.EnsureId();
            return card;
        }

        // Saves a Blink clip at folder/name.anim. The clip files are not part of Undo, so a Build undone with Ctrl+Z leaves them:
        // a file there that no card of the project uses is such a leftover and gets the new content (same file, same GUID)
        // instead of a new Blink_On 1, Blink_On 2, ... A file a card still uses is never touched (a new unique file then).
        private static AnimationClip SaveBlinkClip(ToggleTweakProjectData project, AnimationClip source, string folder, string name)
        {
            string path = folder + "/" + name + ".anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            bool used = existing != null && project.toggles != null &&
                        project.toggles.Any(t => t != null && (t.onClip == existing || t.offClip == existing));
            if (existing != null && !used)
            {
                EditorUtility.CopySerialized(source, existing);
                existing.name = name;
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(source);
                return existing;
            }
            source.name = name;
            AssetDatabase.CreateAsset(source, existing != null ? AssetDatabase.GenerateUniqueAssetPath(path) : path);
            return source;
        }

        // ------------------------------------------------------------ Remove: the creator's layer comes back

        // Where the creator's blink layer is copied from.
        internal sealed class RestoreSource
        {
            public AnimatorController controller;
            public AnimatorControllerLayer layer;
            public string origin = "";
            public bool changed;   // the original FX's layer differs from the one the Build replaced (the backup's copy)
        }

        // Test hook: the creator's original FX when the avatar has no prefab source (null = read it from the prefab source).
        internal static AnimatorController RestoreOriginalFxOverride;

        // The creator's layer of a Blink setup card: the ORIGINAL FX first (never changed by TT), else the newest Trash backup the
        // Build made. Null with `problem` set when there is nothing to restore or nothing to restore from.
        internal static RestoreSource FindRestoreSource(ToggleTweakProjectData project, ToggleConfiguration toggle, VRCAvatarDescriptor descriptor,
                                                        AnimatorController fx, out string problem)
        {
            problem = null;
            string name = toggle.loopSourceLayer;
            if (fx.layers.Any(l => l.name == name))
            {
                problem = "the FX already has a layer named '" + name + "'";
                return null;
            }

            AnimatorController original = RestoreOriginalFxOverride;
            if (original == null && descriptor != null)
            {
                VRCAvatarDescriptor source = AvatarCopies.PrefabSourceDescriptor(descriptor.gameObject);
                original = source != null ? AvatarDescriptorUtility.GetFxController(source, false) : null;
            }
            AnimatorControllerLayer fromOriginal = original != null && original != fx ? original.layers.FirstOrDefault(l => l.name == name) : null;

            AnimatorControllerLayer fromBackup = null;
            string backupPath = "";
            string trash = ToggleAssetManager.TrashFolder(project);
            if (AssetDatabase.IsValidFolder(trash))
            {
                foreach (string path in AssetDatabase.FindAssets("t:AnimatorController", new[] { trash })
                             .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("_before_blinksetup")).OrderByDescending(p => p))
                {
                    var backup = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
                    AnimatorControllerLayer layer = backup != null ? backup.layers.FirstOrDefault(l => l.name == name) : null;
                    if (layer == null)
                        continue;
                    fromBackup = layer;
                    backupPath = path;
                    break;
                }
            }

            if (fromOriginal != null)
            {
                return new RestoreSource
                {
                    controller = original, layer = fromOriginal, origin = "the original FX '" + original.name + "'",
                    changed = fromBackup != null && LayerSignature(fromBackup) != LayerSignature(fromOriginal)
                };
            }
            if (fromBackup != null)
                return new RestoreSource { controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(backupPath), layer = fromBackup, origin = "the backup " + backupPath };
            problem = "the layer '" + name + "' is not in the original FX and there is no backup of it";
            return null;
        }

        // Names, motions, Write Defaults and transitions of a layer: two layers with the same text work the same.
        private static string LayerSignature(AnimatorControllerLayer layer)
        {
            var sb = new System.Text.StringBuilder();
            if (layer.stateMachine == null)
                return "";
            foreach (ChildAnimatorState child in layer.stateMachine.states.OrderBy(s => s.state.name))
            {
                AnimatorState state = child.state;
                sb.Append(state.name).Append(':').Append(state.motion != null ? state.motion.name : "-").Append(state.writeDefaultValues ? "wd" : "").Append(';');
                foreach (AnimatorStateTransition t in state.transitions)
                {
                    sb.Append('>').Append(t.destinationState != null ? t.destinationState.name : "?").Append(t.hasExitTime ? "x" : "");
                    foreach (AnimatorCondition c in t.conditions)
                        sb.Append('[').Append(c.parameter).Append(c.mode).Append(c.threshold).Append(']');
                }
            }
            return sb.ToString();
        }

        // The TT layer at `index` becomes the creator's layer (a copy of the source layer, same place; mask, blending and weight
        // from the source). Layer Controls and synced layers point at the place, which does not change. False: nothing changed.
        private static bool RestoreCreatorLayer(AnimatorController fx, int index, string name, RestoreSource source)
        {
            AnimatorControllerLayer clone = ControllerMerge.CloneLayerOnly(source.layer, fx, name);
            if (clone == null)
                return false;
            AnimatorControllerLayer[] layers = fx.layers;
            AnimatorStateMachine old = layers[index].stateMachine;
            RecordNow(fx);
            layers[index] = clone;
            fx.layers = layers;
            if (old != null)
            {
                foreach (ChildAnimatorState child in old.states.ToArray())
                    old.RemoveState(child.state);
                Undo.DestroyObjectImmediate(old);
            }
            EditorUtility.SetDirty(fx);
            return true;
        }

        // The creator's Bool (Animator + Expression Parameter) comes back, default on. A name something else already uses stays as
        // it is and is listed. Returns the lines for the Remove message.
        private static List<string> RestoreCreatorParameter(AnimatorController fx, VRCExpressionParameters parameters, string name)
        {
            var lines = new List<string>();
            if (string.IsNullOrEmpty(name))
                return lines;
            AnimatorControllerParameter animator = fx.parameters.FirstOrDefault(p => p.name == name);
            if (animator == null)
            {
                RecordNow(fx);
                fx.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Bool, defaultBool = true });
                EditorUtility.SetDirty(fx);
                lines.Add("Animator parameter '" + name + "' (Bool, default on) is back.");
            }
            else if (animator.type != AnimatorControllerParameterType.Bool)
                lines.Add("Animator parameter '" + name + "' exists as " + animator.type + " and was kept as it is.");

            if (parameters != null && parameters.parameters != null && !parameters.parameters.Any(p => p != null && p.name == name))
            {
                if (AvatarCopies.IsTtCopy(parameters))
                {
                    Undo.RecordObject(parameters, UndoName);
                    parameters.parameters = parameters.parameters.Concat(new[]
                    {
                        new VRCExpressionParameters.Parameter
                            { name = name, valueType = VRCExpressionParameters.ValueType.Bool, saved = true, defaultValue = 1f, networkSynced = true }
                    }).ToArray();
                    EditorUtility.SetDirty(parameters);
                    lines.Add("Expression Parameter '" + name + "' (Bool, saved, synced, default on) is back.");
                }
                else
                    lines.Add("Expression Parameter '" + name + "' was not added (the Parameters asset is not a TT_ copy).");
            }
            return lines;
        }

        // The transitions of the Off / Idle / On layer. Idle is "a picked gesture is held": it plays the same blink loop as On, so
        // the blink never stops. Entering it (On -> Off) and leaving it (Idle -> Off) both pass through Off, the reset frame that
        // sets the eyelids to 0, so nothing stays frozen when the gesture changes. Off -> On first (the blink is on and no picked
        // gesture is held, an AND); else Off -> Idle by exit time while the blink is on. A held picked gesture sends On -> Off,
        // one transition per pair (an OR). With the Bool off every state ends in Off and stays there.
        private static void AddLoopTransitions(AnimatorState off, AnimatorState idle, AnimatorState on, string parameterName,
                                               List<KeyValuePair<string, int>> pairs)
        {
            AddNoneHeld(AddBoolTransition(off, on, parameterName, true), pairs);
            AnimatorStateTransition toIdle = AddTransitionForUndo(off, idle);
            toIdle.hasExitTime = true;
            toIdle.exitTime = 1f;
            toIdle.hasFixedDuration = true;
            toIdle.duration = 0f;
            toIdle.interruptionSource = TransitionInterruptionSource.None;
            toIdle.AddCondition(AnimatorConditionMode.If, 0f, parameterName);
            AddBoolTransition(idle, off, parameterName, false);
            if (pairs.Count > 0)
                AddNoneHeld(AddInstantTransition(idle, off), pairs);
            AddBoolTransition(on, off, parameterName, false);
            foreach (KeyValuePair<string, int> pair in pairs)
                AddInstantTransition(on, off).AddCondition(AnimatorConditionMode.Equals, pair.Value, pair.Key);
        }

        // ------------------------------------------------------------ Update: change the pause picks of a built Blink card

        private static string TransitionKey(AnimatorStateTransition t)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return (t.destinationState != null ? t.destinationState.name : "?") + "|" +
                   (t.hasExitTime ? "x" + t.exitTime.ToString(inv) : "-") + "|" +
                   t.duration.ToString(inv) + "|" + t.interruptionSource + "|" +
                   string.Join(",", t.conditions.Select(c => c.parameter + ":" + c.mode + ":" + c.threshold.ToString(inv))) + "|" +
                   TransitionExtras(t);
        }

        // The settings TT never sets: a hand edit of any of them is also "changed by hand".
        private static string TransitionExtras(AnimatorStateTransition t)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return t.hasFixedDuration + "/" + t.offset.ToString(inv) + "/" + t.mute + "/" + t.solo + "/" + t.orderedInterruption + "/" + t.canTransitionToSelf;
        }

        // What AddInstantTransition / AddLoopTransitions leave in those settings (read from a fresh transition, not guessed).
        private static string ExpectedTransitionExtras()
        {
            var fresh = new AnimatorStateTransition { hasFixedDuration = true };
            string extras = TransitionExtras(fresh);
            Object.DestroyImmediate(fresh);
            return extras;
        }

        // The transitions AddLoopTransitions builds for these picks, as keys per state (same format as TransitionKey).
        private static Dictionary<string, List<string>> ExpectedKeys(string parameter, List<KeyValuePair<string, int>> pairs)
        {
            string none = string.Concat(pairs.Select(p => "," + p.Key + ":NotEqual:" + p.Value));
            string extras = "|" + ExpectedTransitionExtras();
            var keys = new Dictionary<string, List<string>>
            {
                [OffStateName] = new List<string> { OnStateName + "|-|0|None|" + parameter + ":If:0" + none + extras, IdleStateName + "|x1|0|None|" + parameter + ":If:0" + extras },
                [IdleStateName] = new List<string> { OffStateName + "|-|0|None|" + parameter + ":IfNot:0" + extras },
                [OnStateName] = new List<string> { OffStateName + "|-|0|None|" + parameter + ":IfNot:0" + extras }
            };
            if (pairs.Count > 0)
                keys[IdleStateName].Add(OffStateName + "|-|0|None|" + none.Substring(1) + extras);
            foreach (KeyValuePair<string, int> pair in pairs)
                keys[OnStateName].Add(OffStateName + "|-|0|None|" + pair.Key + ":Equals:" + pair.Value + extras);
            return keys;
        }

        private static string PauseUpdatePlan(ToggleTweakProjectData project, GameObject avatar, int left, int right,
                                              out ToggleConfiguration card, out AnimatorController fx, out AnimatorStateMachine machine)
        {
            card = null; fx = null; machine = null;
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (project == null || descriptor == null)
                return "Select the avatar first.";
            card = project.toggles == null ? null : project.toggles.FirstOrDefault(t => t != null && t.loopSetup && t.parameterName == BlinkParameterName);
            if (card == null)
                return "There is no Blink setup card to update.";
            fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
            if (fx == null)
                return "The avatar has no FX controller.";
            string layerName = card.layerName;
            AnimatorControllerLayer layer = fx.layers.FirstOrDefault(l => l.name == layerName);
            if (layer == null || layer.stateMachine == null)
                return "The layer '" + card.layerName + "' is not in the FX.";
            machine = layer.stateMachine;
            AnimatorState off = FindState(machine, OffStateName);
            AnimatorState idle = FindState(machine, IdleStateName);
            AnimatorState on = FindState(machine, OnStateName);
            if (machine.states.Length != 3 || off == null || idle == null || on == null)
                return "The layer '" + card.layerName + "' has a different structure than expected. It was left unchanged.";
            string blocker = GestureParameterBlocker(fx, left, right);
            if (blocker != null)
                return blocker;

            // Update always rebuilds the three states' transitions from the picks, also after a hand edit or with the same picks
            // (that is how a layer made by an older version or edited by hand is brought back).
            return null;
        }

        // True when the card's layer in the FX has exactly the transitions TT builds for the card's picks (the Build checks this
        // after Apply, so a card never says "pauses on X" while its layer does not).
        internal static bool LayerMatchesPicks(AnimatorController fx, ToggleConfiguration card)
        {
            AnimatorControllerLayer layer = fx.layers.FirstOrDefault(l => l.name == card.layerName);
            if (layer == null || layer.stateMachine == null)
                return false;
            Dictionary<string, List<string>> expected = ExpectedKeys(card.parameterName, PausePairs(card));
            foreach (string name in new[] { OffStateName, IdleStateName, OnStateName })
            {
                AnimatorState state = FindState(layer.stateMachine, name);
                if (state == null || !state.transitions.Select(TransitionKey).SequenceEqual(expected[name]))
                    return false;
            }
            return true;
        }

        // Null when Update can go ahead, else why not (only a missing card / layer / state or a clashing parameter). Nothing is changed.
        internal static string BlinkPauseUpdateRefusal(ToggleTweakProjectData project, GameObject avatar, int left, int right)
        {
            return PauseUpdatePlan(project, avatar, left, right, out _, out _, out _);
        }

        // Changes only the pause picks of a built Blink card: its gesture parameters and the transitions of the three states.
        // States, motions, the default state and the clips are never touched. One Undo step.
        internal static BlinkSetupResult UpdateBlinkPauses(ToggleTweakProjectData project, GameObject avatar, int left, int right)
        {
            var result = new BlinkSetupResult();
            string refusal = PauseUpdatePlan(project, avatar, left, right, out ToggleConfiguration card, out AnimatorController fx, out AnimatorStateMachine machine);
            if (refusal != null)
            {
                result.error = refusal;
                return result;
            }
            TogglePreview.Stop();
            int group = UndoGroup.Begin("Toggle Tweak: Blink pause gestures");
            try
            {
                Undo.RecordObject(project, UndoName);
                card.pauseGesturesLeft = left & PauseGestureMask;
                card.pauseGesturesRight = right & PauseGestureMask;
                EditorUtility.SetDirty(project);
                EnsureGestureParameters(fx, card, result);

                AnimatorState off = FindState(machine, OffStateName);
                AnimatorState idle = FindState(machine, IdleStateName);
                AnimatorState on = FindState(machine, OnStateName);
                foreach (AnimatorState state in new[] { off, idle, on })
                    foreach (AnimatorStateTransition t in state.transitions.ToArray())
                    {
                        RecordNow(state);
                        state.RemoveTransition(t);
                    }
                AddLoopTransitions(off, idle, on, card.parameterName, PausePairs(card));
                EditorUtility.SetDirty(machine);

                RecordFinalState(project, fx);
                AssetDatabase.SaveAssets();
                FxLayerCache.Invalidate();
                int count = PausePairs(card).Count;
                result.built.Add(count == 0 ? "The blink no longer resets on gestures."
                    : "The blink resets (eyelids open for one frame) when " + count + " picked gesture" + (count == 1 ? " starts or ends." : "s start or end."));
                result.card = card;
                result.ok = true;
            }
            catch (System.Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                Debug.LogException(exception);
                result.ok = false;
                result.error = "The update failed and was undone: " + exception.Message;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
            return result;
        }

        // The Off / Idle / On layer of a Blink setup card. An empty machine is built; a machine with the three states only gets
        // empty motions filled and the default state set (a second Apply changes nothing). Anything else is left as it is.
        private static void EnsureLoopStates(AnimatorStateMachine machine, ToggleConfiguration toggle, string parameterName,
                                             bool writeDefaults, string layerName)
        {
            AnimatorState off = FindState(machine, OffStateName);
            AnimatorState idle = FindState(machine, IdleStateName);
            AnimatorState on = FindState(machine, OnStateName);

            if (machine.states.Length == 0)
            {
                off = AddStateForUndo(machine, OffStateName, new Vector3(300f, 0f, 0f));
                idle = AddStateForUndo(machine, IdleStateName, new Vector3(550f, 0f, 0f));
                on = AddStateForUndo(machine, OnStateName, new Vector3(300f, 100f, 0f));
                SetMotion(off, toggle.offClip);
                SetMotion(idle, toggle.onClip);   // the held state keeps blinking
                SetMotion(on, toggle.onClip);
                off.writeDefaultValues = writeDefaults;
                idle.writeDefaultValues = writeDefaults;
                on.writeDefaultValues = writeDefaults;

                AddLoopTransitions(off, idle, on, parameterName, PausePairs(toggle));
            }
            else if (off != null && idle != null && on != null && machine.states.Length == 3)
            {
                if (off.motion == null) SetMotion(off, toggle.offClip);
                if (on.motion == null) SetMotion(on, toggle.onClip);
                if (idle.motion == null) SetMotion(idle, toggle.onClip);
            }
            else
            {
                Debug.LogWarning("Toggle Tweak: layer '" + layerName + "' has a different structure than expected. It was left unchanged.");
                return;
            }

            SetDefaultState(machine, toggle.defaultEnabled ? on : off);
            EditorUtility.SetDirty(machine);
        }
    }
}

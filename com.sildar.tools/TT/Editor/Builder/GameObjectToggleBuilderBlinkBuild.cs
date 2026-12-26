using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // What the person chose in the Blink setup dialog. Everything else is automatic.
    internal sealed class BlinkSetupRequest
    {
        // The blink .anim. Null: the looping clip of the creator's layer (replace) or of the card (convert).
        public AnimationClip loop;
        // Menu place (a TT group id), "" = the root menu.
        public string groupId = "";
        // Which creator layer to replace when there are two or more candidates (never guessed).
        public string layerName = "";
        // An existing TT blink card to convert (Test 2: 'Blink Anim' on Anims/Blink). Null: a new Blink card.
        public ToggleConfiguration convert;
        // The creator's original FX (never changed by TT). Null: read from the avatar's prefab source.
        public AnimatorController originalFx;
        // Hand gestures that pause the blink while held, one mask per hand (bit n = gesture value n, see ToggleConfiguration). 0 = none.
        public int pauseGesturesLeft;
        public int pauseGesturesRight;
        // Make from shapes: the eyelid blend shapes (value = how far they close, 0..100) the blink loop is made of, when no
        // clip is picked. Null: use `loop` / the creator's clip. blinkEvery = seconds per loop, blinkClosed = seconds of one blink.
        public List<ReactionShape> shapes;
        public float blinkEvery = GameObjectToggleBuilder.DefaultBlinkEvery;
        public float blinkClosed = GameObjectToggleBuilder.DefaultBlinkClosed;
    }

    // What the Blink setup did: short lists for the dialog, nothing is written when ok is false.
    internal sealed class BlinkSetupResult
    {
        public bool ok;
        public string error = "";
        public ToggleConfiguration card;
        public string backup = "";
        public bool copiesMade;
        public readonly List<string> replaced = new List<string>();
        public readonly List<string> built = new List<string>();
        public readonly List<string> removed = new List<string>();
        public readonly List<string> kept = new List<string>();
    }

    // Blink setup (Settings): the Build. Replaces the creator's blink layer in the TT_ FX copy (same place, weight, mask), or
    // builds a new TT Blink layer after the hand gesture layers, or converts an older TT blink card, then removes the leftovers
    // (old parameter, its sync bit, the old menu button). One Undo step; every refusal is checked before anything is changed.
    internal static partial class GameObjectToggleBuilder
    {
        internal const string BlinkLayerName = LayerPrefix + BlinkCardName;

        private sealed class BlinkPlan
        {
            public AnimatorController fx;
            public LoopLayerCandidate candidate;   // the creator layer to replace (null for convert / new layer)
            public ToggleConfiguration convert;
            public AnimationClip loop;
            public AnimationClip made;             // Make from shapes: the loop made in memory (destroyed after the check / Build)
            public string sourceLayer = "";
            public string sourceParameter = "";
            public string placeAfter = "";         // convert: the layer that came before the creator's blink layer in the original FX
            public string cardParameter = "";      // convert: the old card's own parameter (cleaned too when it is not the creator's)
        }

        // Older TT blink cards (Import made them): not a Blink setup card, On clip is a BlendShape loop. The dialog offers Convert.
        internal static List<ToggleConfiguration> OlderBlinkCards(ToggleTweakProjectData project)
        {
            if (project == null || project.toggles == null || project.toggles.Any(t => t != null && t.loopSetup))
                return new List<ToggleConfiguration>();
            return project.toggles.Where(t => t != null && !t.loopSetup && LoopLayerFind.IsBlendShapeLoop(t.onClip)).ToList();
        }

        // Null when the setup can be built, else why not. Nothing is changed.
        internal static string BlinkSetupRefusal(ToggleTweakProjectData project, GameObject avatar, BlinkSetupRequest request)
        {
            string refusal = Plan(project, avatar, request, out BlinkPlan plan);
            DestroyMadeLoop(plan);
            return refusal;
        }

        private static string Plan(ToggleTweakProjectData project, GameObject avatar, BlinkSetupRequest request, out BlinkPlan plan)
        {
            plan = new BlinkPlan();
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (project == null || descriptor == null)
                return "Select the avatar first.";
            if (project.toggles != null && project.toggles.Any(t => t != null && t.loopSetup))
                return "The blink is already set up (the card '" + project.toggles.First(t => t != null && t.loopSetup).toggleName + "'). Remove that card first.";
            AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
            if (fx == null)
                return "The avatar has no FX controller.";
            if (descriptor.expressionParameters == null || descriptor.expressionsMenu == null)
                return "Assign an Expression Parameters asset and an Expressions Menu in the Avatar Descriptor.";
            plan.fx = fx;
            plan.convert = request.convert;

            string blocker = BlinkParameterBlocker(project, descriptor);
            if (blocker != null)
                return blocker;
            string gestureBlocker = GestureParameterBlocker(fx, request.pauseGesturesLeft, request.pauseGesturesRight);
            if (gestureBlocker != null)
                return gestureBlocker;

            LoopLayerFindResult found = LoopLayerFind.Find(fx, descriptor, project);
            if (request.convert != null)
                return PlanConvert(project, avatar, descriptor, request, found, plan);

            // Make from shapes: the loop clip is made here in memory; the card keeps its own copy (BlinkCard), so no file is made for it.
            AnimationClip picked = request.loop;
            if (request.shapes != null)
            {
                string shapesRefusal = BlinkShapesRefusal(request.shapes, avatar, request.blinkEvery, request.blinkClosed);
                if (shapesRefusal != null)
                    return shapesRefusal;
                picked = plan.made = MakeBlinkLoopClip(avatar, request.shapes, request.blinkEvery, request.blinkClosed);
            }

            if (found.candidates.Count > 0)
            {
                if (!string.IsNullOrEmpty(request.layerName))
                    plan.candidate = found.candidates.FirstOrDefault(c => c.layerName == request.layerName);
                else if (found.candidates.Count == 1)
                    plan.candidate = found.candidates[0];
                else
                    return "There are " + found.candidates.Count + " blink layers (" + string.Join(", ", found.candidates.Select(c => "'" + c.layerName + "'")) +
                           "). Pick the one to replace.";
                if (plan.candidate == null)
                    return "The layer '" + request.layerName + "' is not a blink layer that can be replaced.";
                plan.sourceLayer = plan.candidate.layerName;
                plan.sourceParameter = plan.candidate.parameter;
                plan.loop = picked != null ? picked : plan.candidate.loopClip;
            }
            else
            {
                string refusal = found.Refusal;
                if (refusal != null)
                    return refusal;
                if (picked == null)
                {
                    List<ToggleConfiguration> older = OlderBlinkCards(project);
                    return older.Count > 0
                        ? "The card '" + older[0].toggleName + "' already loops a blink animation. Use its Convert button (Older blink card)."
                        : "The avatar has no blink layer. Pick the blink animation (.anim) to build a new one.";
                }
                plan.loop = picked;
            }
            if (fx.layers.Any(l => l.name == BlinkLayerName) && (plan.candidate == null || plan.candidate.layerName != BlinkLayerName))
                return "A layer named '" + BlinkLayerName + "' is already in the FX.";
            // An older blink card that loops the same shapes would stay next to the new layer: two blink layers.
            if (plan.loop != null)
            {
                var shapes = new HashSet<string>(LoopLayerFind.CurveKeys(plan.loop));
                ToggleConfiguration twin = OlderBlinkCards(project).FirstOrDefault(t => LoopLayerFind.CurveKeys(t.onClip).Any(shapes.Contains));
                if (twin != null)
                    return "The card '" + twin.toggleName + "' already loops the same BlendShapes, so the Build would leave two blink layers. " +
                           "Convert that card (Older blink card), or remove it first.";
            }
            return LoopClipRefusal(plan.loop) ?? BlinkMenuRefusal(project, descriptor, request.groupId, plan);
        }

        // Null when the Blink control fits in the picked menu, else why not (Apply would stop there and the Build be undone).
        // The old buttons that RemoveLeftovers takes out first do not count: those in a TT_ copy, or in the menu the Build
        // copies first.
        private static string BlinkMenuRefusal(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, string groupId, BlinkPlan plan)
        {
            bool menuCopied = AvatarCopies.Read(descriptor).copyMenu;
            var leftovers = new HashSet<string>(new[] { plan.sourceParameter, plan.cardParameter }
                .Where(p => !string.IsNullOrEmpty(p) && p != BlinkParameterName));
            string problem = MenuRoomProblem(project, descriptor.expressionsMenu, FindGroup(project, groupId),
                (page, control) => control != null && control.parameter != null && leftovers.Contains(control.parameter.name) &&
                                   (menuCopied || AvatarCopies.IsTtCopy(page)));
            return problem == null ? null : problem + " Pick another Menu place for the Blink control.";
        }

        private static string LoopClipRefusal(AnimationClip loop)
        {
            if (loop == null)
                return "Pick the blink animation (.anim).";
            if (!AnimationUtility.GetAnimationClipSettings(loop).loopTime)
                return "The animation '" + loop.name + "' does not loop (Loop Time is off).";
            if (!LoopLayerFind.IsBlendShapeLoop(loop))
                return "The animation '" + loop.name + "' must animate BlendShapes only and move them (a blink closes and opens the eyelids).";
            return null;
        }

        private static string PlanConvert(ToggleTweakProjectData project, GameObject avatar, VRCAvatarDescriptor descriptor,
                                          BlinkSetupRequest request, LoopLayerFindResult found, BlinkPlan plan)
        {
            ToggleConfiguration card = request.convert;
            if (card.loopSetup || !project.toggles.Contains(card))
                return "The card '" + card.toggleName + "' is not an older blink card of this avatar.";
            // A card in the combined DBT has its blend tree child there, not a layer: Convert would leave that child (and the old
            // loop) behind. Nothing is changed.
            if (card.inDbt)
                return "The card '" + card.toggleName + "' is in the combined DBT. Move it to its own layer first (Settings, DBT), then Convert.";
            plan.cardParameter = card.parameterName ?? "";
            // The copy still holds the creator's blink layer next to the old card: Convert would leave two blink layers and keep the
            // creator's Bool. Nothing is changed; Remove the old card first, then the Build replaces the creator's layer.
            if (found.candidates.Count > 0)
                return "The FX still has the creator's blink layer " + string.Join(", ", found.candidates.Select(c => "'" + c.layerName + "'")) +
                       ". Convert would leave two blink layers. Remove the card '" + card.toggleName + "' first, then run Blink setup: it replaces the creator's layer.";
            AnimationClip cardLoop = card.onClip != null && LoopLayerFind.IsBlendShapeLoop(card.onClip) ? card.onClip : null;

            // The creator's blink layer in the ORIGINAL FX (TT never changes it): its loop and its place.
            AnimatorController original = request.originalFx;
            if (original == null)
            {
                VRCAvatarDescriptor source = AvatarCopies.PrefabSourceDescriptor(avatar);
                original = source != null ? AvatarDescriptorUtility.GetFxController(source, false) : null;
            }
            LoopLayerCandidate creator = null;
            if (original != null && original != plan.fx)
            {
                // No project: a card that took over the creator's layer name must not hide that layer in the original FX.
                LoopLayerFindResult originalFound = LoopLayerFind.Find(original, descriptor, null);
                creator = originalFound.candidates.FirstOrDefault();
            }
            if (creator != null)
            {
                plan.sourceLayer = creator.layerName;
                plan.sourceParameter = creator.parameter;
                plan.placeAfter = creator.index > 0 ? original.layers[creator.index - 1].name : "";
            }
            else
            {
                plan.sourceParameter = card.parameterName ?? "";
            }
            plan.loop = request.loop != null ? request.loop : creator != null ? creator.loopClip : cardLoop;
            if (plan.loop == null)
                return "The blink animation of the card '" + card.toggleName + "' does not loop any more. Pick the blink animation (.anim).";
            int own = string.IsNullOrEmpty(card.layerName) ? -1 : FindLayerIndex(plan.fx, card.layerName);
            if (plan.fx.layers.Where((l, i) => i != own).Any(l => l.name == BlinkLayerName))
                return "A layer named '" + BlinkLayerName + "' is already in the FX.";
            return LoopClipRefusal(plan.loop) ?? BlinkMenuRefusal(project, descriptor, request.groupId, plan);
        }

        // Builds the setup. Refusals come first and change nothing; a failure while building is rolled back with Undo.
        internal static BlinkSetupResult BuildBlinkSetup(ToggleTweakProjectData project, GameObject avatar, BlinkSetupRequest request)
        {
            var result = new BlinkSetupResult();
            string refusal = Plan(project, avatar, request, out BlinkPlan plan);
            if (refusal != null)
            {
                DestroyMadeLoop(plan);
                result.error = refusal;
                return result;
            }
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            TogglePreview.Stop();

            int group = UndoGroup.Begin("Toggle Tweak: Blink setup");
            ToggleConfiguration card = null;
            var newClips = new List<AnimationClip>(); // the clips this Build made (deleted again when it fails)
            bool batch = false;
            try
            {
                MakeCopiesIfNeeded(project, avatar, descriptor, result);
                AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
                if (result.copiesMade)
                {
                    // The layers of the copy: find the creator layer again by name (the numbers are the copy's own).
                    LoopLayerFindResult again = LoopLayerFind.Find(fx, descriptor, project);
                    if (plan.candidate != null)
                    {
                        plan.candidate = again.candidates.FirstOrDefault(c => c.layerName == plan.candidate.layerName);
                        if (plan.candidate == null)
                            throw new InvalidOperationException("The blink layer '" + plan.sourceLayer + "' is not in the TT_ copy.");
                    }
                }
                plan.fx = fx;
                result.backup = BackupController(project, fx, "blinksetup");

                // Everything the Build can change is recorded once before, so one Undo brings it all back.
                var menuPages = new List<VRCExpressionsMenu>();
                CollectMenuPages(descriptor.expressionsMenu, menuPages, new HashSet<VRCExpressionsMenu>());
                var before = new List<UnityEngine.Object> { project, descriptor.expressionParameters, fx };
                before.AddRange(menuPages.Cast<UnityEngine.Object>());
                RecordFinalState(before.ToArray());

                string oldParameter = plan.sourceParameter;
                string layerName = BlinkLayerName;
                int index;
                if (plan.convert != null)
                {
                    card = ConvertCardFields(project, descriptor, plan, request, result, out index);
                }
                else
                {
                    card = BlinkCard(project, descriptor, plan.loop, request.groupId, plan.sourceLayer, plan.sourceParameter, out string cardError);
                    if (card == null)
                        throw new InvalidOperationException(cardError);
                    index = plan.candidate != null ? plan.candidate.index : -1;
                    if (index >= 0)
                        result.replaced.Add("Creator layer '" + plan.candidate.layerName + "' (place " + index + ") is now the layer '" + layerName + "'.");
                }

                newClips.Add(card.onClip);
                newClips.Add(card.offClip);
                if (index >= 0)
                {
                    RenameAndEmptyLayer(fx, index, layerName);
                }
                else
                {
                    index = AddLayerFullWeight(fx, layerName);
                    result.built.Add("New layer '" + layerName + "'.");
                }
                if (plan.convert != null || plan.candidate == null)
                    PlaceLayer(fx, FindLayerIndex(fx, layerName), plan, result);

                card.layerName = layerName;
                card.parameterName = BlinkParameterName;
                Undo.RecordObject(project, UndoName);
                card.pauseGesturesLeft = request.pauseGesturesLeft & PauseGestureMask;
                card.pauseGesturesRight = request.pauseGesturesRight & PauseGestureMask;
                EnsureGestureParameters(fx, card, result);
                if (!project.toggles.Contains(card))
                    project.toggles.Add(card);
                EditorUtility.SetDirty(project);

                // Leftovers first: the old menu button would otherwise be found by name and reused.
                RemoveLeftovers(project, descriptor, fx, oldParameter, plan, menuPages, result);
                // Convert: the old card's own parameter (and its button) when it was not the creator's Bool.
                if (plan.convert != null && !string.IsNullOrEmpty(plan.cardParameter) && plan.cardParameter != oldParameter)
                    RemoveLeftovers(project, descriptor, fx, plan.cardParameter, plan, menuPages, result);

                BeginSaveBatch();
                batch = true;
                bool applied = Apply(project, card, avatar, out string message);
                EndSaveBatch();
                batch = false;
                if (BatchEndFailed)
                    throw new InvalidOperationException("The layers could not be finished (see the Console).");
                if (!applied)
                    throw new InvalidOperationException(message);
                if ((card.pauseGesturesLeft | card.pauseGesturesRight) != 0 && !LayerMatchesPicks(fx, card))
                    throw new InvalidOperationException("The layer '" + card.layerName + "' did not get the gesture reset (it already had its own states).");
                result.built.Add("Parameter '" + BlinkParameterName + "' (Bool, saved, synced, default on), menu control '" + card.toggleName + "'.");

                var targets = new List<UnityEngine.Object> { project, descriptor.expressionParameters, fx };
                CollectMenuPages(descriptor.expressionsMenu, menuPages, new HashSet<VRCExpressionsMenu>());
                targets.AddRange(menuPages.Cast<UnityEngine.Object>());
                RecordFinalState(targets.ToArray());
                AssetDatabase.SaveAssets();
                FxLayerCache.Invalidate();
                result.card = card;
                result.ok = true;
            }
            catch (Exception exception)
            {
                if (batch)
                    EndSaveBatch();
                Debug.LogException(exception);
                Undo.RevertAllDownToGroup(group);
                // A new card goes; the person's own card (Convert) stays, the revert gave it its old fields back.
                if (card != null && plan.convert == null)
                {
                    project.toggles.Remove(card);
                    EditorUtility.SetDirty(project);
                }
                foreach (AnimationClip clip in newClips)
                    if (clip != null)
                        AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(clip));
                result.ok = false;
                result.error = "The Blink setup failed and was undone: " + exception.Message;
            }
            finally
            {
                DestroyMadeLoop(plan);
                Undo.CollapseUndoOperations(group);
            }
            return result;
        }

        private static void DestroyMadeLoop(BlinkPlan plan)
        {
            if (plan != null && plan.made != null)
                UnityEngine.Object.DestroyImmediate(plan.made);
        }

        // No TT_ copies yet: make them here (not the Settings dialog) and switch the descriptor, inside the Build's Undo group.
        // Only the descriptor goes back with Ctrl+Z; the copy files stay (as with Settings 'Make TT copies').
        private static void MakeCopiesIfNeeded(ToggleTweakProjectData project, GameObject avatar, VRCAvatarDescriptor descriptor, BlinkSetupResult result)
        {
            AvatarCopies.Summary summary = AvatarCopies.Read(descriptor);
            if (summary.NothingToCopy)
                return;
            string folder = ToggleAssetManager.EnsureFolder(ToggleAssetManager.DuplicatesFolder(project, avatar));
            AvatarCopies.Made made = AvatarCopies.Make(summary, folder, true, true);
            if (made.Failed)
                throw new InvalidOperationException(AvatarCopies.FailedText(made, folder));

            Undo.RecordObjects(new UnityEngine.Object[] { descriptor, project }, UndoName);
            if (made.fx != null)
            {
                VRCAvatarDescriptor.CustomAnimLayer[] layers = descriptor.baseAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0];
                for (int i = 0; i < layers.Length; i++)
                {
                    if (layers[i].type != VRCAvatarDescriptor.AnimLayerType.FX)
                        continue;
                    layers[i].animatorController = made.fx;
                    layers[i].isDefault = false;
                }
                descriptor.baseAnimationLayers = layers;
                descriptor.customizeAnimationLayers = true;
            }
            if (made.parameters != null)
            {
                descriptor.expressionParameters = made.parameters;
                descriptor.customExpressions = true;
            }
            if (made.menu != null)
            {
                if (project.rootOverflowPages != null && project.rootOverflowPages.Count > 0)
                    project.rootOverflowPages.Clear();
                descriptor.expressionsMenu = made.menu;
                descriptor.customExpressions = true;
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(descriptor);
            EditorUtility.SetDirty(descriptor);
            EditorUtility.SetDirty(project);
            result.copiesMade = true;
            result.built.Add("TT_ copies of the FX, Parameters and Menu in " + folder + " (Ctrl+Z switches the avatar back; the files stay).");
        }

        // The older card becomes the Blink setup card: new clips, parameter TT_Blink, no rows. Returns it and the index of its layer.
        private static ToggleConfiguration ConvertCardFields(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, BlinkPlan plan,
                                                            BlinkSetupRequest request, BlinkSetupResult result, out int index)
        {
            ToggleConfiguration card = plan.convert;
            ToggleConfiguration fresh = BlinkCard(project, descriptor, plan.loop, request.groupId, plan.sourceLayer, plan.sourceParameter, out string error);
            if (fresh == null)
                throw new InvalidOperationException(error);
            index = string.IsNullOrEmpty(card.layerName) ? -1 : FindLayerIndex(plan.fx, card.layerName);

            Undo.RecordObject(project, UndoName);
            string oldName = card.toggleName;
            card.toggleName = fresh.toggleName;
            card.kind = fresh.kind;
            card.defaultEnabled = true;
            card.saved = true;
            card.synced = true;
            card.groupId = fresh.groupId;
            card.onClip = fresh.onClip;
            card.offClip = fresh.offClip;
            card.actions.Clear();
            card.appliedBindings.Clear();
            card.importedDriver = "";
            card.parameterIsExternal = false;
            card.inDbt = false;
            card.loopSetup = true;
            card.loopSourceLayer = plan.sourceLayer;
            card.loopSourceParameter = plan.sourceParameter;
            result.replaced.Add("The card '" + oldName + "' is now the Blink setup card (parameter " + BlinkParameterName + ", no rows).");
            return card;
        }

        // The layer gets the TT name and an empty state machine (EnsureLayer builds Off / Idle / On into it). Index, weight, mask and
        // blending stay as they are.
        private static void RenameAndEmptyLayer(AnimatorController fx, int index, string name)
        {
            AnimatorControllerLayer[] layers = fx.layers;
            AnimatorStateMachine machine = layers[index].stateMachine;
            RecordNow(fx);
            layers[index].name = name;
            fx.layers = layers;
            RecordNow(machine);
            machine.name = name;
            foreach (ChildAnimatorState child in machine.states.ToArray())
                machine.RemoveState(child.state);
            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(fx);
        }

        // New layer (or converted card) goes right after the creator's blink place, else right after the hand gesture layers.
        private static void PlaceLayer(AnimatorController fx, int from, BlinkPlan plan, BlinkSetupResult result)
        {
            int after = -1;
            if (!string.IsNullOrEmpty(plan.placeAfter))
                after = FindLayerIndex(fx, plan.placeAfter);
            string why = "where the creator's blink layer was";
            if (after < 0 || after == from)
            {
                after = LastGestureIndex(fx);
                why = "right after the hand gesture layers";
                // Another layer that writes the same shapes (DBT plays Headpat.anim, which writes Eye Closed) would win if it came after.
                int writer = LastWriterIndex(fx, from, plan.loop);
                if (writer > after)
                {
                    after = writer;
                    why = "after '" + fx.layers[writer].name + "', which writes the same shapes";
                }
            }
            int to = from > after ? after + 1 : after;
            if (to == from)
                return;
            MoveLayerKeepControls(fx, from, to);
            result.built.Add("Layer '" + BlinkLayerName + "' placed " + why + " (place " + to + ").");
        }

        // The last layer (other than the blink layer itself) with a clip that writes a curve of the blink loop; -1 = none.
        private static int LastWriterIndex(AnimatorController fx, int own, AnimationClip loop)
        {
            if (loop == null)
                return -1;
            var mine = new HashSet<string>(LoopLayerFind.CurveKeys(loop));
            int last = -1;
            AnimatorControllerLayer[] layers = fx.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                if (i == own || layers[i].stateMachine == null)
                    continue;
                foreach (AnimatorState state in MenuImportScanner.AllStates(layers[i].stateMachine))
                {
                    if (AllClips(state.motion, 0).Any(c => LoopLayerFind.CurveKeys(c).Any(mine.Contains)))
                    {
                        last = i;
                        break;
                    }
                }
            }
            return last;
        }

        internal static IEnumerable<AnimationClip> AllClips(Motion motion, int depth)
        {
            if (motion is AnimationClip clip)
                yield return clip;
            else if (motion is BlendTree tree && depth < 8)
                foreach (ChildMotion child in tree.children)
                    foreach (AnimationClip c in AllClips(child.motion, depth + 1))
                        yield return c;
        }

        // The last layer that is a VRChat or gesture layer (the creator's layers come after them); 0 = the base layer.
        private static int LastGestureIndex(AnimatorController fx)
        {
            HashSet<string> menuParameters = new HashSet<string>();
            int last = 0;
            for (int i = 1; i < fx.layers.Length; i++)
            {
                AvatarPartKind kind = AvatarPartKinds.LayerKind(fx, i, menuParameters);
                if (kind == AvatarPartKind.Gestures || kind == AvatarPartKind.Vrchat)
                    last = i;
            }
            return last;
        }

        // The old Animator parameter (only when nothing else uses it), its Expression Parameter (1 sync bit) and the old menu button.
        // A button in a menu that is not a TT_ copy is never changed: it keeps the parameter and is listed.
        private static void RemoveLeftovers(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, AnimatorController fx, string oldParameter,
                                            BlinkPlan plan, List<VRCExpressionsMenu> menuPages, BlinkSetupResult result)
        {
            if (string.IsNullOrEmpty(oldParameter) || oldParameter == BlinkParameterName)
                return;

            bool stillInMenu = false;
            foreach (VRCExpressionsMenu page in menuPages)
            {
                foreach (VRCExpressionsMenu.Control control in page.controls.ToList())
                {
                    if (control == null || control.parameter == null || control.parameter.name != oldParameter)
                        continue;
                    if (AvatarCopies.IsTtCopy(page))
                    {
                        Undo.RecordObject(page, UndoName);
                        page.controls.Remove(control);
                        EditorUtility.SetDirty(page);
                        result.removed.Add("Menu button '" + control.name + "' in " + page.name + ".");
                    }
                    else
                    {
                        stillInMenu = true;
                        result.kept.Add("Menu button '" + control.name + "' in " + page.name + " (not a TT_ copy, not changed).");
                    }
                }
            }

            // The layers of the creator's blink layer are gone now: users = what still reads the parameter.
            List<string> users = FindParameterUsers(descriptor, fx, oldParameter, -1);
            // The Blink card's own layer never reads the old parameter (it is TT_Blink), so no layer is excluded.
            if (users.Count > 0 || stillInMenu)
            {
                result.kept.Add("Parameter '" + oldParameter + "' stays" + (users.Count > 0 ? ": still used by " + string.Join(", ", users) : ": a menu button still uses it") + ".");
                return;
            }

            AnimatorControllerParameter animatorParameter = fx.parameters.FirstOrDefault(p => p.name == oldParameter);
            if (animatorParameter != null)
            {
                RecordNow(fx);
                fx.RemoveParameter(animatorParameter);
                EditorUtility.SetDirty(fx);
                result.removed.Add("Animator parameter '" + oldParameter + "'.");
            }
            VRCExpressionParameters parameters = descriptor.expressionParameters;
            if (parameters != null && parameters.parameters != null && AvatarCopies.IsTtCopy(parameters) &&
                parameters.parameters.Any(p => p != null && p.name == oldParameter))
            {
                Undo.RecordObject(parameters, UndoName);
                parameters.parameters = parameters.parameters.Where(p => p != null && p.name != oldParameter).ToArray();
                EditorUtility.SetDirty(parameters);
                result.removed.Add("Expression Parameter '" + oldParameter + "' (1 sync bit).");
            }
            else if (parameters != null && parameters.parameters != null && parameters.parameters.Any(p => p != null && p.name == oldParameter))
            {
                result.kept.Add("Expression Parameter '" + oldParameter + "' (not a TT_ copy, not changed).");
            }
        }

        private static void CollectMenuPages(VRCExpressionsMenu menu, List<VRCExpressionsMenu> pages, HashSet<VRCExpressionsMenu> seen)
        {
            pages.Clear();
            Collect(menu, pages, seen);
        }

        private static void Collect(VRCExpressionsMenu menu, List<VRCExpressionsMenu> pages, HashSet<VRCExpressionsMenu> seen)
        {
            if (menu == null || menu.controls == null || !seen.Add(menu))
                return;
            pages.Add(menu);
            foreach (VRCExpressionsMenu.Control control in menu.controls)
                if (control != null && control.subMenu != null)
                    Collect(control.subMenu, pages, seen);
        }
    }
}

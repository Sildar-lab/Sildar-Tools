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
    // What to do with a part (headpat, poke L, poke R) the avatar already has a creator layer for.
    internal enum ReactionExisting
    {
        // Nothing to replace: a new reaction (or the Update of the card's own).
        Build,
        // The creator layer that reads the receiver parameter is removed from the TT_ copy; Remove puts it back.
        Replace,
        // The creator layer stays untouched; the part is not part of the Reactions card.
        Keep
    }

    // One reaction the person chose in the Eyes setup dialog.
    internal sealed class ReactionPartRequest
    {
        // Headpat, PokeLeft or PokeRight (Poke Both is made when both pokes are built).
        public EyeReactionKind kind;
        // The contact receiver's parameter the layer reads (never changed on the receiver).
        public string parameter = "";
        public string receiverPath = "";
        // Use clip (read only, checked). Null = Create from `shapes`, or keep the card's own clip on an Update.
        public AnimationClip clip;
        public List<ReactionShape> shapes;
        public ReactionExisting existing;
        // Replace: the creator layer ("" = the only layer that reads the parameter).
        public string sourceLayer = "";
    }

    internal sealed class ReactionSetupRequest
    {
        // Menu place (a TT group id), "" = the root menu. Only used when the card is new.
        public string groupId = "";
        public readonly List<ReactionPartRequest> parts = new List<ReactionPartRequest>();
        // The clip of "both eyes poked" (same rules as a part's clip).
        public AnimationClip bothClip;
        public List<ReactionShape> bothShapes;
        // Gestures (one mask per hand, bit n = VRChat gesture value n) during which no reaction starts: the gesture's eyes win.
        public int pauseGesturesLeft;
        public int pauseGesturesRight;
    }

    // What the Eyes setup (Reactions) did: short lists for the dialog; nothing is written when ok is false.
    internal sealed class ReactionSetupResult
    {
        public bool ok;
        public string error = "";
        public ToggleConfiguration card;
        public string backup = "";
        public bool copiesMade;
        public readonly List<string> replaced = new List<string>();
        public readonly List<string> built = new List<string>();
        public readonly List<string> kept = new List<string>();
        public readonly List<string> warnings = new List<string>();
    }

    // Eyes setup, Reactions: the Build / Update. A new card (or the existing one, same id) gets the chosen reactions; a creator layer
    // that is Replaced leaves the TT_ copy of the FX (Remove puts it back); a Kept one is never touched. The layer is placed right
    // after the last layer that writes its shapes (the Blink layer, the gestures). One Undo step; every refusal comes first.
    internal static partial class GameObjectToggleBuilder
    {
        private sealed class ResolvedReactionPart
        {
            public ReactionPartRequest request;
            public EyeReaction old;
            public string sourceLayer = "";
            // The creator layer to take out of the FX (Replace and the layer is still there).
            public bool removeLayer;
        }

        private sealed class ReactionPlan
        {
            public ToggleConfiguration card;
            public EyeReactionFindResult found;
            public readonly List<ResolvedReactionPart> parts = new List<ResolvedReactionPart>();
            public EyeReaction oldBoth;
        }

        private static readonly EyeReactionKind[] ReactionBuildOrder =
            { EyeReactionKind.Headpat, EyeReactionKind.PokeLeft, EyeReactionKind.PokeRight };

        private static string ReactionPartName(EyeReactionKind kind) =>
            kind == EyeReactionKind.Headpat ? "headpat" : kind == EyeReactionKind.PokeLeft ? "left eye poke" : kind == EyeReactionKind.PokeRight ? "right eye poke" : "both eyes poked";

        // Null when the setup can be built, else why not. Nothing is changed.
        internal static string ReactionSetupRefusal(ToggleTweakProjectData project, GameObject avatar, ReactionSetupRequest request)
        {
            return PlanReactions(project, avatar, request, out _);
        }

        // Null when TT_Contacts is free (or already the Reactions card's), else who has it.
        internal static string ReactionParameterBlocker(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, AnimatorController fx)
        {
            ToggleConfiguration other = project.toggles == null ? null
                : project.toggles.FirstOrDefault(t => t != null && !t.reactionSetup && t.parameterName == ReactionsParameterName);
            if (other != null)
                return "The card '" + other.toggleName + "' already uses the parameter '" + ReactionsParameterName + "'.";
            bool ours = project.toggles != null && project.toggles.Any(t => t != null && t.reactionSetup);
            if (ours)
                return null;
            if (fx.parameters.Any(p => p.name == ReactionsParameterName))
                return "The FX already has a parameter '" + ReactionsParameterName + "' that is not a Reactions card's.";
            if (descriptor.expressionParameters != null && descriptor.expressionParameters.parameters != null &&
                descriptor.expressionParameters.parameters.Any(p => p != null && p.name == ReactionsParameterName))
                return "The Expression Parameters already have '" + ReactionsParameterName + "' and it is not a Reactions card's.";
            return null;
        }

        private static string PlanReactions(ToggleTweakProjectData project, GameObject avatar, ReactionSetupRequest request, out ReactionPlan plan)
        {
            plan = new ReactionPlan();
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (project == null || descriptor == null)
                return "Select the avatar first.";
            AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
            if (fx == null)
                return "The avatar has no FX controller.";
            if (descriptor.expressionParameters == null || descriptor.expressionsMenu == null)
                return "Assign an Expression Parameters asset and an Expressions Menu in the Avatar Descriptor.";
            if (request == null || request.parts.Count == 0)
                return "Pick at least one reaction.";

            string blocker = ReactionParameterBlocker(project, descriptor, fx);
            if (blocker != null)
                return blocker;
            string gestureBlocker = GestureParameterBlocker(fx, request.pauseGesturesLeft, request.pauseGesturesRight);
            if (gestureBlocker != null)
                return gestureBlocker;
            EyeReactionFindResult found = EyeReactionFind.Find(fx, descriptor, project);
            plan.found = found;
            plan.card = found.reactionsCard;
            if (plan.card != null && !plan.card.reactionSetup)
                return "The card '" + plan.card.toggleName + "' is not a Reactions card.";

            int layerAt = FindLayerIndex(fx, EyeReactionFind.ReactionsLayerName);
            if (plan.card == null && layerAt >= 0)
                return "A layer named '" + EyeReactionFind.ReactionsLayerName + "' is already in the FX and it is not a Reactions card's.";
            if (plan.card != null && layerAt >= 0 && !HasExpectedLayerStructure(fx.layers[layerAt], false, true))
                return "The layer '" + EyeReactionFind.ReactionsLayerName + "' was changed by hand. Remove the Reactions card first.";

            var kinds = new HashSet<EyeReactionKind>();
            var parameters = new HashSet<string>();
            foreach (ReactionPartRequest part in request.parts)
            {
                if (part == null || !ReactionBuildOrder.Contains(part.kind))
                    return "A reaction is not headpat, left eye poke or right eye poke.";
                string name = ReactionPartName(part.kind);
                if (!kinds.Add(part.kind))
                    return "The " + name + " is in the list twice.";
                if (part.existing == ReactionExisting.Keep)
                {
                    // A kept headpat with a receiver becomes a blocker entry: the pokes wait for it.
                    if (part.kind == EyeReactionKind.Headpat && !string.IsNullOrEmpty(part.parameter))
                    {
                        if (part.parameter == ReactionsParameterName)
                            return "The receiver of the " + name + " cannot use '" + ReactionsParameterName + "'.";
                        if (!parameters.Add(part.parameter))
                            return "Two reactions read the same receiver parameter '" + part.parameter + "'.";
                    }
                    continue;
                }
                if (string.IsNullOrEmpty(part.parameter))
                    return "Pick the contact receiver of the " + name + ".";
                if (part.parameter == ReactionsParameterName)
                    return "The receiver of the " + name + " cannot use '" + ReactionsParameterName + "'.";
                if (!parameters.Add(part.parameter))
                    return "Two reactions read the same receiver parameter '" + part.parameter + "'.";
            }
            if (request.parts.All(p => p.existing == ReactionExisting.Keep))
                return "Nothing to build: every reaction is kept.";

            ToggleConfiguration existingCard = plan.card;
            EyeReaction oldFor(EyeReactionKind kind) =>
                existingCard == null || existingCard.eyeReactions == null ? null : existingCard.eyeReactions.FirstOrDefault(r => r != null && r.kind == kind);
            plan.oldBoth = oldFor(EyeReactionKind.PokeBoth);

            foreach (ReactionPartRequest part in request.parts.Where(p => p.existing != ReactionExisting.Keep))
            {
                string name = ReactionPartName(part.kind);
                var resolved = new ResolvedReactionPart { request = part, old = oldFor(part.kind) };
                string clipProblem = ReactionClipProblem(project, avatar, part.clip, part.shapes, resolved.old, part.kind);
                if (clipProblem != null)
                    return "The " + name + ": " + clipProblem;
                if (part.existing == ReactionExisting.Replace)
                {
                    string problem = ResolveReplacedLayer(project, fx, part, resolved);
                    if (problem != null)
                        return problem;
                }
                else if (resolved.old != null)
                    resolved.sourceLayer = resolved.old.sourceLayer ?? "";
                plan.parts.Add(resolved);
            }
            bool hasBoth = plan.parts.Any(p => p.request.kind == EyeReactionKind.PokeLeft) && plan.parts.Any(p => p.request.kind == EyeReactionKind.PokeRight);
            if (hasBoth)
            {
                string bothProblem = ReactionClipProblem(project, avatar, request.bothClip, request.bothShapes, plan.oldBoth, EyeReactionKind.PokeBoth);
                if (bothProblem != null)
                    return "Both eyes poked: " + bothProblem;
            }

            // A reaction that replaced a creator layer cannot be dropped here: Remove would not know the layer any more.
            if (plan.card != null && plan.card.eyeReactions != null)
                foreach (EyeReaction old in plan.card.eyeReactions.Where(r => r != null && !string.IsNullOrEmpty(r.sourceLayer)))
                    if (!plan.parts.Any(p => p.request.kind == old.kind))
                        return "The " + ReactionPartName(old.kind) + " replaced the creator layer '" + old.sourceLayer + "'. Remove the Reactions card first to bring it back.";

            if (plan.card == null)
            {
                string room = MenuRoomProblem(project, descriptor.expressionsMenu, FindGroup(project, request.groupId), null);
                if (room != null)
                    return room + " Pick another Menu place for the Reactions control.";
            }
            return null;
        }

        // Null when the clip choice of a part works: a Use clip is checked; shapes are checked; nothing given = keep the card's own
        // clip or make the default one.
        private static string ReactionClipProblem(ToggleTweakProjectData project, GameObject avatar, AnimationClip clip, List<ReactionShape> shapes,
                                                  EyeReaction old, EyeReactionKind kind)
        {
            if (clip != null)
                return ReactionClipRefusal(clip);
            if (shapes != null)
                return ReactionShapesRefusal(shapes, avatar);
            if (old != null && old.clip != null)
                return null;
            return ReactionShapesRefusal(DefaultReactionShapes(kind), avatar);
        }

        // The creator layers (not Toggle Tweak's) that read the parameter, found in the FX itself (a receiver on the avatar is not needed).
        private static List<string> CreatorLayersReading(ToggleTweakProjectData project, AnimatorController fx, string parameter)
        {
            var ttLayers = new HashSet<string>(project.toggles.Where(t => t != null && !string.IsNullOrEmpty(t.layerName)).Select(t => t.layerName));
            return fx.layers.Where(l => l.stateMachine != null && !l.name.StartsWith(LayerPrefix, StringComparison.Ordinal) && !ttLayers.Contains(l.name) &&
                                        CleanScanner.CollectLayerParameters(fx, l).Contains(parameter)).Select(l => l.name).Distinct().ToList();
        }

        private static string ResolveReplacedLayer(ToggleTweakProjectData project, AnimatorController fx, ReactionPartRequest part, ResolvedReactionPart resolved)
        {
            string name = ReactionPartName(part.kind);
            // Already replaced by an earlier Build of this card (the creator layer is gone): it stays remembered.
            if (resolved.old != null && !string.IsNullOrEmpty(resolved.old.sourceLayer) && fx.layers.All(l => l.name != resolved.old.sourceLayer))
            {
                resolved.sourceLayer = resolved.old.sourceLayer;
                return null;
            }
            List<string> readers = CreatorLayersReading(project, fx, part.parameter);
            string layer = part.sourceLayer;
            if (string.IsNullOrEmpty(layer))
            {
                if (readers.Count == 0)
                    return "No creator layer reads '" + part.parameter + "', so there is no " + name + " layer to replace. Choose Build instead.";
                if (readers.Count > 1)
                    return "There are " + readers.Count + " layers that read '" + part.parameter + "' (" + string.Join(", ", readers.Select(r => "'" + r + "'")) +
                           "). Pick the layer to replace for the " + name + ".";
                layer = readers[0];
            }
            else if (!readers.Contains(layer))
                return "The layer '" + layer + "' does not read '" + part.parameter + "' or is not a creator layer.";
            resolved.sourceLayer = layer;
            resolved.removeLayer = true;
            return null;
        }

        // Builds the setup. Refusals come first and change nothing; a failure while building is rolled back with Undo.
        internal static ReactionSetupResult BuildReactions(ToggleTweakProjectData project, GameObject avatar, ReactionSetupRequest request)
        {
            var result = new ReactionSetupResult();
            string refusal = PlanReactions(project, avatar, request, out ReactionPlan plan);
            if (refusal != null)
            {
                result.error = refusal;
                return result;
            }
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            TogglePreview.Stop();

            int group = UndoGroup.Begin("Toggle Tweak: Eyes setup (Reactions)");
            ToggleConfiguration card = plan.card;
            bool newCard = card == null;
            var newClips = new List<AnimationClip>();
            bool batch = false;
            reactionsBuilding = true;
            try
            {
                var copies = new BlinkSetupResult();
                MakeCopiesIfNeeded(project, avatar, descriptor, copies);
                result.copiesMade = copies.copiesMade;
                result.built.AddRange(copies.built);
                AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
                result.backup = BackupController(project, fx, "reactionsetup");

                var menuPages = new List<VRCExpressionsMenu>();
                CollectMenuPages(descriptor.expressionsMenu, menuPages, new HashSet<VRCExpressionsMenu>());
                var before = new List<UnityEngine.Object> { project, descriptor.expressionParameters, fx };
                before.AddRange(menuPages.Cast<UnityEngine.Object>());
                RecordFinalState(before.ToArray());

                // Replace: the creator layers leave the TT_ copy (Remove brings them back from the original FX or the backup).
                foreach (string layerName in plan.parts.Where(p => p.removeLayer).Select(p => p.sourceLayer).Distinct())
                {
                    int at = FindLayerIndex(fx, layerName);
                    if (at < 0)
                        throw new InvalidOperationException("The creator layer '" + layerName + "' is not in the TT_ copy.");
                    RemoveLayerWithTrees(fx, at);
                    result.replaced.Add("Creator layer '" + layerName + "' is replaced by the layer '" + EyeReactionFind.ReactionsLayerName + "'.");
                }

                var entries = new List<EyeReaction>();
                foreach (ResolvedReactionPart part in plan.parts)
                {
                    EyeReaction entry = ReactionEntry(project, avatar, plan, part.request.kind, part.request.clip, part.request.shapes, part.old, newClips);
                    entry.parameter = part.request.parameter;
                    entry.receiverPath = !string.IsNullOrEmpty(part.request.receiverPath) ? part.request.receiverPath
                        : plan.found.receivers.Where(r => r.parameter == part.request.parameter).Select(r => r.path).FirstOrDefault() ?? "";
                    entry.sourceLayer = part.sourceLayer;
                    entries.Add(entry);
                }
                // Kept creator headpat: an entry with the receiver parameter and no clip (the layer has no Headpat state, only a wait).
                ReactionPartRequest keptPat = request.parts.FirstOrDefault(p => p.existing == ReactionExisting.Keep && p.kind == EyeReactionKind.Headpat &&
                                                                                  !string.IsNullOrEmpty(p.parameter));
                if (keptPat != null)
                    entries.Insert(0, new EyeReaction
                    {
                        kind = EyeReactionKind.Headpat,
                        parameter = keptPat.parameter,
                        receiverPath = !string.IsNullOrEmpty(keptPat.receiverPath) ? keptPat.receiverPath
                            : plan.found.receivers.Where(r => r.parameter == keptPat.parameter).Select(r => r.path).FirstOrDefault() ?? ""
                    });
                if (plan.parts.Any(p => p.request.kind == EyeReactionKind.PokeLeft) && plan.parts.Any(p => p.request.kind == EyeReactionKind.PokeRight))
                    entries.Add(ReactionEntry(project, avatar, plan, EyeReactionKind.PokeBoth, request.bothClip, request.bothShapes, plan.oldBoth, newClips));

                if (newCard)
                {
                    card = new ToggleConfiguration
                    {
                        toggleName = ReactionsCardName,
                        kind = ToggleKind.Toggle,
                        defaultEnabled = true,
                        saved = true,
                        synced = true,
                        parameterName = ReactionsParameterName,
                        groupId = request.groupId ?? "",
                        reactionSetup = true
                    };
                    card.EnsureId();
                }
                Undo.RecordObject(project, UndoName);
                foreach (EyeReaction old in card.eyeReactions.Where(o => o != null && o.created && o.clip != null && !entries.Any(e => e.clip == o.clip)))
                    result.kept.Add("Clip '" + old.clip.name + "' is not used by the card any more and stays in the project.");
                card.eyeReactions = entries;
                card.pauseGesturesLeft = request.pauseGesturesLeft & PauseGestureMask;
                card.pauseGesturesRight = request.pauseGesturesRight & PauseGestureMask;
                if (!project.toggles.Contains(card))
                    project.toggles.Add(card);
                EditorUtility.SetDirty(project);

                // Update: the layer is built again from the card (the same layer, the same place).
                int existing = FindLayerIndex(fx, EyeReactionFind.ReactionsLayerName);
                if (existing >= 0)
                    RenameAndEmptyLayer(fx, existing, EyeReactionFind.ReactionsLayerName);

                BeginSaveBatch();
                batch = true;
                bool applied = Apply(project, card, avatar, out string message);
                EndSaveBatch();
                batch = false;
                if (BatchEndFailed)
                    throw new InvalidOperationException("The layers could not be finished (see the Console).");
                if (!applied)
                    throw new InvalidOperationException(message);

                PlaceReactionsLayer(project, descriptor, fx, result);
                result.built.Add((newCard ? "Reactions card" : "Reactions card updated") + " with parameter '" + ReactionsParameterName +
                                 "' (Bool, saved, synced, default on), layer '" + EyeReactionFind.ReactionsLayerName + "'.");
                AddReactionWarnings(plan, request, result);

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
                if (newCard && card != null)
                {
                    project.toggles.Remove(card);
                    EditorUtility.SetDirty(project);
                }
                foreach (AnimationClip clip in newClips)
                    if (clip != null)
                        AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(clip));
                result.ok = false;
                result.error = "The Eyes setup failed and was undone: " + exception.Message;
            }
            finally
            {
                reactionsBuilding = false;
                Undo.CollapseUndoOperations(group);
            }
            return result;
        }

        // The card's entry for one reaction: a Use clip as it is, shapes written into the card's own TT clip (or a new one), the
        // card's own clip kept when nothing is given, else the default clip of the part.
        private static EyeReaction ReactionEntry(ToggleTweakProjectData project, GameObject avatar, ReactionPlan plan, EyeReactionKind kind,
                                                 AnimationClip useClip, List<ReactionShape> shapes, EyeReaction old, List<AnimationClip> newClips)
        {
            var entry = new EyeReaction { kind = kind };
            if (useClip != null)
            {
                entry.clip = useClip;
                // A clip another toggle also uses is never the card's own (Remove would move it away, an Update would rewrite it).
                entry.created = IsTtReactionClip(project, useClip) && !project.toggles.Any(t => t != null && t != plan.card && ClipsOf(t).Contains(useClip));
                return entry;
            }
            if (shapes == null && old != null && old.clip != null)
            {
                // A card's own clip that lost its curves (removed by hand) is written again from the defaults of its part.
                if (old.created && IsTtReactionClip(project, old.clip) && AnimationUtility.GetCurveBindings(old.clip).Length == 0)
                {
                    RewriteReactionClip(project, old.clip, avatar, DefaultReactionShapes(kind));
                    entry.clip = old.clip;
                    entry.created = true;
                    return entry;
                }
                entry.clip = old.clip;
                entry.created = old.created;
                return entry;
            }
            if (shapes != null && old != null && old.clip != null && old.created && IsTtReactionClip(project, old.clip))
            {
                RewriteReactionClip(project, old.clip, avatar, shapes);
                entry.clip = old.clip;
                entry.created = true;
                return entry;
            }
            entry.clip = CreateReactionClip(project, avatar, kind, shapes ?? DefaultReactionShapes(kind));
            entry.created = true;
            newClips.Add(entry.clip);
            return entry;
        }

        private static void AddReactionWarnings(ReactionPlan plan, ReactionSetupRequest request, ReactionSetupResult result)
        {
            EyeReactionFindResult found = plan.found;
            foreach (ResolvedReactionPart part in plan.parts)
                foreach (EyeReceiver receiver in found.receivers.Where(r => r.parameter == part.request.parameter && r.localOnly))
                    result.warnings.Add("The contact receiver '" + receiver.path + "' is Local Only: other players would not trigger the " + ReactionPartName(part.request.kind) + ".");
            if (found.vrcFury)
                result.warnings.Add("VRCFury is on the avatar: its own eye or headpat parts cannot be seen here.");
            bool patBuilt = plan.parts.Any(p => p.request.kind == EyeReactionKind.Headpat);
            foreach (ReactionPartRequest kept in request.parts.Where(p => p.existing == ReactionExisting.Keep))
            {
                result.kept.Add("Creator " + ReactionPartName(kept.kind) + " layer is kept as it is.");
                if (kept.kind == EyeReactionKind.Headpat && !string.IsNullOrEmpty(kept.parameter) && plan.parts.Count > 0)
                    result.warnings.Add("The creator's headpat layer is kept: the eye pokes wait while its parameter '" + kept.parameter + "' is on.");
                if (patBuilt && kept.kind != EyeReactionKind.Headpat)
                    result.warnings.Add("The creator's " + ReactionPartName(kept.kind) + " layer is kept next to the Toggle Tweak headpat: both may close the eyes at once.");
            }
        }

        // The layer goes right after the last layer that writes its shapes (the Blink layer and the gestures too), so it wins
        // while it plays. Nothing writes the shapes: it stays where Apply put it.
        private static void PlaceReactionsLayer(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, AnimatorController fx, ReactionSetupResult result)
        {
            int from = FindLayerIndex(fx, EyeReactionFind.ReactionsLayerName);
            OrderReactionLayers(project, descriptor, fx);
            int to = FindLayerIndex(fx, EyeReactionFind.ReactionsLayerName);
            if (to != from && to > 0)
                result.built.Add("Layer '" + EyeReactionFind.ReactionsLayerName + "' placed after '" + fx.layers[to - 1].name + "'.");
        }

        // True while BuildReactions runs: its own Apply must not move the layers (the Build places them and says so).
        private static bool reactionsBuilding;

        // Every Apply of any card: the Reaction layers (Eyes setup and the Reaction cards) that no longer stand where they win
        // or lose as wanted move (a toggle built later that writes Eye Closed, a Blink built again, a hand move).
        private static void KeepReactionsLayerLast(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, AnimatorController fx)
        {
            if (!reactionsBuilding)
                OrderReactionLayers(project, descriptor, fx);
        }

        // Moves only the Reaction layers that stand wrong (WantedLayerOrder) and returns how many moved.
        internal static int OrderReactionLayers(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, AnimatorController fx)
        {
            if (project == null || project.toggles == null || descriptor == null || fx == null ||
                !project.toggles.Any(t => t != null && (t.reactionSetup || t.liveSetup)))
                return 0;
            List<int> wanted = WantedLayerOrder(project, descriptor, fx, out HashSet<int> managed);
            List<int> current = Enumerable.Range(0, wanted.Count).ToList();
            int moves = 0;
            for (int i = 1; i < wanted.Count; i++)
            {
                // In the wanted order, each Reaction layer goes right behind the layer before it.
                if (!managed.Contains(wanted[i]))
                    continue;
                int from = current.IndexOf(wanted[i]);
                int before = current.IndexOf(wanted[i - 1]);
                int to = from > before ? before + 1 : before;
                if (to == from)
                    continue;
                MoveLayerKeepControls(fx, from, to);
                current.RemoveAt(from);
                current.Insert(to, wanted[i]);
                moves++;
            }
            return moves;
        }

        // The last layer that writes an eyelid shape or is the blink layer, not counting Reaction layers; -1 when none.
        private static int EyelidWriterIndex(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, AnimatorController fx)
        {
            EyeReactionFindResult now = EyeReactionFind.Find(fx, descriptor, project);
            ToggleConfiguration blink = project.toggles.FirstOrDefault(t => t != null && t.loopSetup);
            string blinkLayer = blink != null ? blink.layerName : now.blinkLayerName;
            int last = now.LastWriterIndex();
            return string.IsNullOrEmpty(blinkLayer) ? last : Math.Max(last, FindLayerIndex(fx, blinkLayer));
        }

        // ------------------------------------------------------------ Remove: the creator layers come back

        internal sealed class ReactionRestore
        {
            public string layerName = "";
            public RestoreSource source;
        }

        // Where a creator layer a Reactions card replaced is copied from: the ORIGINAL FX first (never changed by TT), else the newest
        // backup the Build made. Null with `problem` set when there is nothing to restore it from.
        private static RestoreSource FindReactionRestoreSource(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, AnimatorController fx,
                                                               string name, out string problem)
        {
            problem = null;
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
            if (fromOriginal != null)
                return new RestoreSource { controller = original, layer = fromOriginal, origin = "the original FX '" + original.name + "'" };

            string trash = ToggleAssetManager.TrashFolder(project);
            if (AssetDatabase.IsValidFolder(trash))
                foreach (string path in AssetDatabase.FindAssets("t:AnimatorController", new[] { trash })
                             .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("_before_reactionsetup")).OrderByDescending(p => p))
                {
                    var backup = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
                    AnimatorControllerLayer layer = backup != null ? backup.layers.FirstOrDefault(l => l.name == name) : null;
                    if (layer != null)
                        return new RestoreSource { controller = backup, layer = layer, origin = "the backup " + path };
                }
            problem = "the layer '" + name + "' is not in the original FX and there is no backup of it";
            return null;
        }

        // The restores of a Reactions card (one per distinct creator layer it replaced) and what could not be found.
        private static List<ReactionRestore> ReactionRestores(ToggleTweakProjectData project, ToggleConfiguration toggle, VRCAvatarDescriptor descriptor,
                                                              AnimatorController fx, List<string> problems)
        {
            var restores = new List<ReactionRestore>();
            if (toggle.eyeReactions == null)
                return restores;
            foreach (string name in toggle.eyeReactions.Where(r => r != null && !string.IsNullOrEmpty(r.sourceLayer)).Select(r => r.sourceLayer).Distinct())
            {
                RestoreSource source = FindReactionRestoreSource(project, descriptor, fx, name, out string problem);
                if (source != null)
                    restores.Add(new ReactionRestore { layerName = name, source = source });
                else
                    problems.Add(problem);
            }
            return restores;
        }

        // The Reactions layer at `index` becomes the first creator layer; the others are put in right after it. A receiver parameter the
        // Build made a Float comes back as a Bool when a restored layer reads it as one. Returns the names restored (empty: nothing changed).
        private static List<string> RestoreReactionLayers(AnimatorController fx, ToggleConfiguration toggle, int index, List<ReactionRestore> restores)
        {
            var restored = new List<string>();
            int at = index;
            foreach (ReactionRestore restore in restores)
            {
                if (restored.Count == 0)
                {
                    if (!RestoreCreatorLayer(fx, index, restore.layerName, restore.source))
                        continue;
                }
                else
                {
                    AnimatorControllerLayer clone = ControllerMerge.CloneLayerOnly(restore.source.layer, fx, restore.layerName);
                    if (clone == null)
                        continue;
                    RecordNow(fx);
                    fx.AddLayer(clone);
                    at++;
                    MoveLayerKeepControls(fx, fx.layers.Length - 1, at);
                }
                restored.Add(restore.layerName);
            }
            if (restored.Count > 0)
                RestoreReactionParameterTypes(fx, toggle);
            return restored;
        }

        private static void RestoreReactionParameterTypes(AnimatorController fx, ToggleConfiguration toggle)
        {
            foreach (string name in toggle.eyeReactions.Where(r => r != null && !string.IsNullOrEmpty(r.parameter)).Select(r => r.parameter).Distinct())
            {
                AnimatorControllerParameter[] all = fx.parameters;
                int at = Array.FindIndex(all, p => p.name == name);
                if (at < 0 || all[at].type == AnimatorControllerParameterType.Bool || !ReadAsBoolByOtherLayer(fx, name, ""))
                    continue;
                RecordNow(fx);
                all[at].type = AnimatorControllerParameterType.Bool;
                all[at].defaultBool = false;
                fx.parameters = all;
            }
        }
    }
}

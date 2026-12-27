using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // What a batch Apply (Apply all, Apply menu, Apply with VRC build) is going to do: the pending cards, presets and
    // menus, and the problems that stop it. Built by BatchApply.Collect. No dialog, no window.
    internal sealed class BatchPlan
    {
        public List<ToggleConfiguration> members = new List<ToggleConfiguration>();
        public List<ToggleConfiguration> skippedEmpty = new List<ToggleConfiguration>();
        public List<PresetConfiguration> presets = new List<PresetConfiguration>();
        // Applied cards and presets that were only moved (menu, order): Apply changes the menu assets only, no FX.
        public List<ToggleConfiguration> menuMoves = new List<ToggleConfiguration>();
        public List<PresetConfiguration> presetMenuMoves = new List<PresetConfiguration>();
        public List<ToggleGroup> newMenus = new List<ToggleGroup>();
        public List<ApplyPlan> plans = new List<ApplyPlan>();
        // Problems as (message, name of the card / preset / menu).
        public List<KeyValuePair<string, string>> toggleProblems = new List<KeyValuePair<string, string>>();
        public List<KeyValuePair<string, string>> presetProblems = new List<KeyValuePair<string, string>>();
        public List<KeyValuePair<string, string>> menuProblems = new List<KeyValuePair<string, string>>();

        public bool IsEmpty { get { return members.Count == 0 && presets.Count == 0 && newMenus.Count == 0 && menuMoves.Count == 0 && presetMenuMoves.Count == 0; } }
        public bool HasProblems { get { return toggleProblems.Count + presetProblems.Count + menuProblems.Count > 0; } }
    }

    // What a batch Apply did. A crashed card stops the batch, which is then undone (full-review TT-5).
    internal sealed class BatchResult
    {
        public List<KeyValuePair<string, string>> toggleFailures = new List<KeyValuePair<string, string>>();
        public List<KeyValuePair<string, string>> presetFailures = new List<KeyValuePair<string, string>>();
        public List<KeyValuePair<string, string>> menuFailures = new List<KeyValuePair<string, string>>();
        public string crashedToggle;
        public string crashMessage;
        // The batch's Undo group: Apply all adds the rules to it (one Ctrl+Z for cards and rules).
        public int undoGroup;

        public bool Crashed { get { return crashedToggle != null; } }
        public List<KeyValuePair<string, string>> Failures
        {
            get { return toggleFailures.Concat(presetFailures).Concat(menuFailures).ToList(); }
        }
    }

    // The part of Apply all that needs no window: which cards are pending, the plan and its problems, and the apply
    // itself. The window (ToggleTweakWindowApply.cs) adds its dialogs around it; the build hook (BuildApplyCallback.cs)
    // calls it without any.
    internal static class BatchApply
    {
        // Pending = Apply would change something: not applied, or applied but its clip data changed since that Apply
        // (signature) or a clip file is gone.
        internal static bool IsPendingToggle(ToggleTweakProjectData project, GameObject avatar, ToggleConfiguration toggle)
        {
            if (GameObjectToggleBuilder.GetStatus(toggle, avatar) != ToggleStatus.Applied)
                return true;
            return IsOutOfDateApplied(project, toggle);
        }

        // Pending only because the card was moved (menu, order): the avatar's FX is fine and the clips match.
        // Apply then changes the menu assets only.
        internal static bool IsMenuMoveOnly(ToggleTweakProjectData project, GameObject avatar, ToggleConfiguration toggle)
        {
            // A Reaction card's place in the list is its layer's place in the FX, so a move needs a full Apply.
            if (toggle.liveSetup)
                return false;
            // A card in the DBT layer that the move makes ineligible (for example a 'Turn off menus' preset now covers its
            // menu) needs its own FX layer: that is a full Apply, not a menu-only one.
            if (toggle.inDbt && GameObjectToggleBuilder.GetDbtBlocker(project, toggle).Length > 0)
                return false;
            return toggle.applied && toggle.menuMoved && !string.IsNullOrEmpty(toggle.parameterName) &&
                   GameObjectToggleBuilder.GetStatus(toggle, avatar, true) == ToggleStatus.Applied &&
                   !IsOutOfDateApplied(project, toggle);
        }

        // A preset that was moved after its Apply and has nothing else to apply.
        internal static bool IsMenuMoveOnly(PresetConfiguration preset)
        {
            return preset.applied && preset.menuMoved && !string.IsNullOrEmpty(preset.parameterName);
        }

        // Applied, but the clips no longer match the card (changed after Apply, or a clip file is missing).
        internal static bool IsOutOfDateApplied(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            if (!string.IsNullOrEmpty(toggle.appliedSignature) &&
                GameObjectToggleBuilder.SignatureDiffers(toggle.appliedSignature, GameObjectToggleBuilder.BuildClipSignature(project, toggle)))
                return true;
            return HasMissingClip(project, toggle);
        }

        // A clip is missing when the reference is empty or the asset file is gone. A card that was never applied has no clips yet.
        internal static bool HasMissingClip(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            var clips = new List<AnimationClip>();
            ToggleParameterKind kind = GameObjectToggleBuilder.GetKind(project, toggle);
            if (kind == ToggleParameterKind.ChoiceCard || kind == ToggleParameterKind.Puppet)   // a puppet card keeps its position clips in choiceOptions
            {
                if (toggle.choiceOptions != null)
                    foreach (ChoiceOption option in toggle.choiceOptions)
                        if (option != null)
                            clips.Add(option.clip);
            }
            else if (kind == ToggleParameterKind.Slider)
            {
                clips.Add(toggle.onClip);
                clips.Add(toggle.offClip);
                if (toggle.radialSteps != null)
                    foreach (RadialStep step in toggle.radialSteps)
                        if (step != null)
                            clips.Add(step.clip);
            }
            else
            {
                clips.Add(toggle.onClip);
                clips.Add(toggle.offClip);
            }

            if (!toggle.applied && clips.All(c => c == null))
                return false;
            return clips.Any(c => c == null || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(c)));
        }

        internal static List<ToggleConfiguration> PendingToggles(ToggleTweakProjectData project, GameObject avatar)
        {
            return project.toggles.Where(t => t != null && IsPendingToggle(project, avatar, t)).ToList();
        }

        internal static List<PresetConfiguration> PendingPresets(ToggleTweakProjectData project)
        {
            return project.presets.Where(p => p != null && p.NeedsApply).ToList();
        }

        // The plan of a batch: cards without actions are skipped (they stay "not applied"), menus on the way to a card
        // are created by its apply, and the problems of every part are collected. Changes nothing.
        internal static BatchPlan Collect(ToggleTweakProjectData project, GameObject avatar, List<ToggleConfiguration> members,
            List<PresetConfiguration> presets, List<ToggleGroup> menuScope)
        {
            var plan = new BatchPlan();

            // A card or preset that was only moved takes the menu-only path: no FX layer, no clips, no plan errors of the FX.
            plan.menuMoves = members.Where(t => t != null && IsMenuMoveOnly(project, avatar, t)).ToList();
            members = members.Except(plan.menuMoves).ToList();
            plan.presetMenuMoves = presets.Where(p => p != null && IsMenuMoveOnly(p)).ToList();
            presets = presets.Except(plan.presetMenuMoves).ToList();

            // Cards with no actions yet (and no imported clip that does the work) are skipped, not a reason to stop the batch
            // (dcain, 2026-11-10).
            plan.skippedEmpty = members
                .Where(t => t != null && (t.actions == null || t.actions.Count == 0) && !GameObjectToggleBuilder.HasClipOnlyContent(t))
                .ToList();
            plan.members = members.Except(plan.skippedEmpty).ToList();
            plan.presets = presets.ToList();

            // Menus on the way to a toggle or preset of this batch are created by its apply, so they are left out here.
            var covered = new HashSet<string>();
            // A card without a menu switch puts nothing in its menu, so it creates none.
            foreach (string groupId in plan.members.Where(t => !GameObjectToggleBuilder.IsSwitchless(t)).Select(t => t.groupId)
                         .Concat(plan.presets.Select(p => p.groupId)))
            {
                ToggleGroup current = GameObjectToggleBuilder.FindGroup(project, groupId);
                while (current != null && covered.Add(current.Id ?? ""))
                    current = GameObjectToggleBuilder.FindGroup(project, current.parentGroupId);
            }
            plan.newMenus = GameObjectToggleBuilder.GetMenusToCreate(project, avatar, menuScope)
                .Where(g => !covered.Contains(g.Id ?? ""))
                .ToList();

            if (plan.IsEmpty)
                return plan;

            // Moved cards must still have a place to go: a menu that cannot be resolved is a problem, found here.
            foreach (ToggleConfiguration moved in plan.menuMoves)
                if (GameObjectToggleBuilder.FindGroup(project, moved.groupId) == null && !string.IsNullOrEmpty(moved.groupId))
                    plan.toggleProblems.Add(new KeyValuePair<string, string>("The menu of this card was not found. Choose another menu.", moved.toggleName));
            foreach (PresetConfiguration moved in plan.presetMenuMoves)
                if (GameObjectToggleBuilder.FindGroup(project, moved.groupId) == null && !string.IsNullOrEmpty(moved.groupId))
                    plan.presetProblems.Add(new KeyValuePair<string, string>("The menu of this preset was not found. Choose another menu.", PresetLabel(moved)));

            // ... and room: a move into a full menu would throw halfway in AddToChain (TT-R1).
            foreach (ToggleConfiguration moved in plan.menuMoves)
            {
                string room = MoveRoomProblem(project, avatar, moved.groupId, moved.parameterName, moved.choiceMenu);
                if (room != null)
                    plan.toggleProblems.Add(new KeyValuePair<string, string>(room, moved.toggleName));
            }
            foreach (PresetConfiguration moved in plan.presetMenuMoves)
            {
                string room = MoveRoomProblem(project, avatar, moved.groupId, moved.parameterName, null);
                if (room != null)
                    plan.presetProblems.Add(new KeyValuePair<string, string>(room, PresetLabel(moved)));
            }

            foreach (ToggleConfiguration member in plan.members)
            {
                ApplyPlan memberPlan = GameObjectToggleBuilder.BuildPlan(project, member, avatar);
                plan.plans.Add(memberPlan);
                if (memberPlan.HasErrors)
                    foreach (string error in memberPlan.errors)
                        plan.toggleProblems.Add(new KeyValuePair<string, string>(error, member.toggleName));
            }

            var pendingIds = new HashSet<string>(plan.members.Select(t => t.Id));
            foreach (PresetConfiguration preset in plan.presets)
                foreach (string problem in GameObjectToggleBuilder.GetPresetBatchProblems(project, preset, avatar, pendingIds))
                    plan.presetProblems.Add(new KeyValuePair<string, string>(problem, PresetLabel(preset)));

            plan.menuProblems = GameObjectToggleBuilder.GetMenuProblems(project, avatar, plan.newMenus);
            return plan;
        }

        // Null when the moved control fits in its new menu. Its own control (this parameter, or its choice sub-menu) leaves
        // its old page first, so it does not count against the room.
        internal static string MoveRoomProblem(ToggleTweakProjectData project, GameObject avatar, string groupId, string parameterName,
            VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu choiceMenu)
        {
            var descriptor = avatar.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
            if (descriptor == null || descriptor.expressionsMenu == null)
                return null;
            return GameObjectToggleBuilder.MenuRoomProblem(project, descriptor.expressionsMenu, GameObjectToggleBuilder.FindGroup(project, groupId),
                (page, control) => control != null &&
                                   ((control.parameter != null && !string.IsNullOrEmpty(parameterName) && control.parameter.name == parameterName) ||
                                    (choiceMenu != null && control.subMenu == choiceMenu)));
        }

        internal static string PresetLabel(PresetConfiguration preset)
        {
            return string.IsNullOrEmpty(preset.presetName) ? "(no name)" : "'" + preset.presetName + "'";
        }

        // Applies the plan: the cards first, then the menus are created and sorted, then the presets (they need their cards).
        // One Undo step for the whole batch. A card that stops on an exception stops the batch, and the whole batch is
        // undone (result.Crashed). The caller shows the result.
        //
        // undoOnException: an exception outside a card's Apply (menus, sorting, presets) is handled like a crashed card: the
        // batch is undone and result.Crashed says where. Without it the exception goes on to the caller (the window).
        internal static BatchResult Execute(ToggleTweakProjectData project, GameObject avatar, BatchPlan plan, string undoName,
            bool undoOnException = false)
        {
            var result = new BatchResult();
            // Every card's Apply makes its own Undo group; they are collapsed into this one at the end.
            int batchUndoGroup = UndoGroup.Begin(undoName);
            result.undoGroup = batchUndoGroup;

            // Save the files once at the end (faster than once for each card). The files are also imported once, at the end
            // of the asset batch: in a big project each import refresh costs ~80 ms, and every new clip made one (20 cards:
            // 4.1 s -> 1.1 s, Test 2, 2026-11-25).
            // Renamed menus: their files are renamed first, a rename inside the asset batch leaves a second file.
            GameObjectToggleBuilder.SyncMenuFileNames(project, plan.members.Concat(plan.menuMoves).Select(t => t.groupId)
                .Concat(plan.presets.Concat(plan.presetMenuMoves).Select(p => p.groupId)).Concat(plan.newMenus.Select(g => g.Id)).ToList());
            GameObjectToggleBuilder.BeginSaveBatch();
            ToggleAssetManager.BeginAssetBatch();
            try
            {
                foreach (ToggleConfiguration member in plan.members)
                {
                    if (!GameObjectToggleBuilder.Apply(project, member, avatar, out string message))
                    {
                        result.toggleFailures.Add(new KeyValuePair<string, string>(message, member.toggleName));
                        if (GameObjectToggleBuilder.LastApplyThrew)
                        {
                            result.crashedToggle = member.toggleName;
                            result.crashMessage = message;
                            break;
                        }
                    }
                }
                if (result.Crashed)
                    return result; // the finally below ends the batch, then undoes it

                // Cards that were only moved: the menu assets change, nothing else.
                foreach (ToggleConfiguration moved in plan.menuMoves)
                {
                    if (!GameObjectToggleBuilder.ApplyMenuMove(project, moved, avatar, out string moveMessage))
                    {
                        result.toggleFailures.Add(new KeyValuePair<string, string>(moveMessage, moved.toggleName));
                        if (GameObjectToggleBuilder.LastApplyThrew)
                        {
                            result.crashedToggle = moved.toggleName;
                            result.crashMessage = moveMessage;
                            break;
                        }
                    }
                }
                if (result.Crashed)
                    return result;
                foreach (PresetConfiguration moved in plan.presetMenuMoves)
                {
                    if (!GameObjectToggleBuilder.ApplyPresetMenuMove(project, moved, avatar, out string moveMessage))
                    {
                        result.presetFailures.Add(new KeyValuePair<string, string>(moveMessage, PresetLabel(moved)));
                        if (GameObjectToggleBuilder.LastApplyThrew)
                        {
                            result.crashedToggle = PresetLabel(moved);
                            result.crashMessage = moveMessage;
                            break;
                        }
                    }
                }
                if (result.Crashed)
                    return result;
                if (AfterCardsForTest != null)
                    AfterCardsForTest();

                // Menus without cards: create their menu files and link them in their parent menus.
                if (plan.newMenus.Count > 0)
                {
                    string menuMessage;
                    if (!GameObjectToggleBuilder.CreateMenus(project, avatar, plan.newMenus, out menuMessage))
                        foreach (ToggleGroup menu in plan.newMenus)
                            result.menuFailures.Add(new KeyValuePair<string, string>(menuMessage, menu.groupName));
                }

                // Put every menu in the order of the Toggles tab (also sub-menus of groups without own cards).
                GameObjectToggleBuilder.SortAllMenus(project, avatar);

                // A 'Turn off Menu(s)' preset that must now also turn off a card of this batch is applied too.
                foreach (PresetConfiguration outdated in project.presets)
                    if (outdated != null && !plan.presets.Contains(outdated) && GameObjectToggleBuilder.IsTurnOffOutdated(project, outdated))
                        plan.presets.Add(outdated);

                foreach (PresetConfiguration preset in plan.presets)
                {
                    if (!GameObjectToggleBuilder.ApplyPreset(project, preset, avatar, out string presetMessage))
                        result.presetFailures.Add(new KeyValuePair<string, string>(presetMessage, PresetLabel(preset)));
                }
            }
            catch (Exception exception) when (undoOnException)
            {
                Debug.LogException(exception);
                result.crashedToggle = "menus and presets";
                result.crashMessage = exception.Message;
            }
            finally
            {
                try
                {
                    try
                    {
                        GameObjectToggleBuilder.EndSaveBatch();
                        // The end of the batch threw (layers, final Undo record): report it like a crashed card, so it is undone.
                        if (GameObjectToggleBuilder.BatchEndFailed && !result.Crashed)
                        {
                            result.crashedToggle = "end of the batch";
                            result.crashMessage = "The layers could not be finished (see the Console).";
                        }
                    }
                    finally
                    {
                        // Always ended, also on an exception: while it runs Unity imports nothing. Before the Undo below,
                        // so a crashed batch is undone on imported files.
                        ToggleAssetManager.EndAssetBatch();
                    }
                    if (!result.Crashed)
                        GameObjectToggleBuilder.RemoveEmptyExtraPages(project, avatar);
                }
                finally
                {
                    Undo.CollapseUndoOperations(batchUndoGroup);
                    Undo.SetCurrentGroupName(undoName);
                    if (result.Crashed)
                    {
                        // Also when ending the batch threw: the avatar is as it was before the batch.
                        Undo.RevertAllDownToGroup(batchUndoGroup);
                        AssetDatabase.SaveAssets();
                    }
                }
            }
            return result;
        }

        // Tests only: runs after the cards were applied, so a test can make the rest of the batch throw.
        internal static Action AfterCardsForTest;

        // One short line for each problem, as "name: message". Used where there is no window (the build hook).
        internal static List<string> ProblemLines(IEnumerable<KeyValuePair<string, string>> problems)
        {
            return problems.Select(p => (string.IsNullOrEmpty(p.Value) ? "(no name)" : p.Value) + ": " + p.Key).ToList();
        }
    }
}

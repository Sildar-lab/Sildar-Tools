using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // "Apply Menu" (one menu and the menus inside it) and "Apply All" (every menu and the presets).
    // Both apply only what is pending: toggles that are not applied, or were changed after the last apply.
    // Apply All and Reapply all also apply the pending rules, in the same confirm and Undo step (ApplyRulesAfterBatch).
    // The action bar dot, and the list again when the avatar was edited outside TT (AvatarStamp, RefreshIfAvatarChanged).
    public partial class ToggleTweakWindow
    {
        private const int ApplyListLimit = 15;
        private const int DialogLineLimit = 24;
        private const int DialogLineLength = 160;   // lines in an Apply dialog, so its buttons stay on screen
        private const int DialogNameLimit = 5;    // names shown for each kind of problem

        // The dot in the action bar (ToggleTweakWindowActionBar.cs). Set by UpdateApplyAllDot.
        private VisualElement applyAllDot;

        // Green: everything is applied. Orange: something waits for Apply All. Grey: nothing to apply yet.
        // One counting rule for both dots.
        private void UpdateApplyAllDot()
        {
            drawnAvatarStamp = AvatarStamp();
            UpdateActionBarAvatar();
            if (projectData == null || applyAllDot == null || applyCountLabel == null)
                return;

            int toggleCount = projectData.toggles.Count(t => t != null);
            int presetCount = projectData.presets.Count(p => p != null);
            int pendingToggles = projectData.toggles.Count(t => t != null && IsPendingToggle(t));
            int pendingPresets = projectData.presets.Count(p => p != null && p.NeedsApply);

            // Menus Apply would create (no menu file yet, or not linked). Cheap: only groups with a sub-menu walk the menu tree.
            int pendingMenus = avatarRoot != null ? GameObjectToggleBuilder.GetMenusToCreate(projectData, avatarRoot, projectData.groups).Count : 0;

            Color color;
            string tip;
            if (toggleCount + presetCount + pendingMenus == 0)
            {
                color = ToggleTweakStyle.Grey;
                tip = "No toggles, presets or new menus yet.";
            }
            else if (pendingToggles + pendingPresets + pendingMenus == 0)
            {
                color = ToggleTweakStyle.Green;
                tip = "Everything is applied.";
            }
            else
            {
                color = ToggleTweakStyle.Orange;
                tip = "Not applied yet - toggles: " + pendingToggles + ", presets: " + pendingPresets + ", new menus: " + pendingMenus + ".";
            }

            SetApplyDot(applyAllDot, color, tip);
            int pending = pendingToggles + pendingPresets + pendingMenus;
            applyCountLabel.text = pending > 0 ? pending + " not applied" : toggleCount + presetCount > 0 ? "All applied" : "Nothing to apply";
            applyCountLabel.tooltip = tip;
        }

        // The avatar parts the dots read (FX controller and its layers, Expression Parameters, menu pages) as one text of
        // their change counts, saved when the dots are drawn. A hand edit outside TT (a layer or a menu control deleted)
        // changes it, and RefreshIfAvatarChanged draws the dots again.
        private string drawnAvatarStamp;
        private IVisualElementScheduledItem avatarStampCheck;
        private const long AvatarStampCheckMs = 1000;

        private string AvatarStamp()
        {
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null)
                return "";
            var sb = new System.Text.StringBuilder();
            UnityEditor.Animations.AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, true);
            AppendStamp(sb, fx);
            if (fx != null)
                foreach (UnityEditor.Animations.AnimatorControllerLayer layer in fx.layers)
                    AppendStamp(sb, layer.stateMachine);
            AppendStamp(sb, descriptor.expressionParameters);
            var seen = new HashSet<VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu>();
            var pages = new Stack<VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu>();
            pages.Push(descriptor.expressionsMenu);
            while (pages.Count > 0)
            {
                VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu page = pages.Pop();
                if (page == null || !seen.Add(page))
                    continue;
                AppendStamp(sb, page);
                if (page.controls != null)
                    foreach (VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control control in page.controls)
                        if (control != null && control.subMenu != null)
                            pages.Push(control.subMenu);
            }
            return sb.ToString();
        }

        private static void AppendStamp(System.Text.StringBuilder sb, UnityEngine.Object asset)
        {
            if (asset == null)
                sb.Append("-;");
            else
                sb.Append(asset.GetInstanceID()).Append(':').Append(EditorUtility.GetDirtyCount(asset)).Append(';');
        }

        // On focus, on a project change and once a second (CreateGUI): when the avatar parts changed outside TT since the
        // dots were drawn, the list (Menus, Tree Menu, Animation tab) and the action bar dot are drawn again. Other tabs
        // only get the action bar dot (their own rows are not drawn again, so their scroll and edits stay).
        private void RefreshIfAvatarChanged()
        {
            if (content == null || projectData == null || drawnAvatarStamp == null ||
                EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                return;
            if (AvatarStamp() == drawnAvatarStamp)
                return;
            if (listArea != null)
                RebuildListAfterClick();   // not under a held pointer (a card drag)
            UpdateApplyAllDot();
        }

        private void StartAvatarStampCheck()
        {
            if (avatarStampCheck != null)
                avatarStampCheck.Pause();
            avatarStampCheck = rootVisualElement.schedule.Execute(RefreshIfAvatarChanged).Every(AvatarStampCheckMs);
        }

        private static void SetApplyDot(VisualElement dot, Color color, string tip)
        {
            if (dot == null)
                return;
            dot.style.backgroundColor = color;
            dot.tooltip = tip;
        }

        // Pending = Apply would change something: not applied, or applied but its clip data changed since that Apply
        // (signature) or a clip file is gone. The last two make the Animation tab dot orange with "Apply again", so
        // Apply All / Apply Menu must take them too (they said "Nothing to Apply" while the dot was orange).
        private bool IsPendingToggle(ToggleConfiguration toggle)
        {
            return BatchApply.IsPendingToggle(projectData, avatarRoot, toggle);
        }

        // Applied, but the clips no longer match the card (changed after Apply, or a clip file is missing).
        private bool IsOutOfDateApplied(ToggleConfiguration toggle)
        {
            return BatchApply.IsOutOfDateApplied(projectData, toggle);
        }

        private void ApplyMenu(ToggleGroup group)
        {
            HashSet<string> subtree = GetSubtreeGroupIds(group);
            List<ToggleConfiguration> members = projectData.toggles
                .Where(t => t != null && subtree.Contains(t.groupId ?? "") && IsPendingToggle(t))
                .ToList();
            List<PresetConfiguration> presets = projectData.presets
                .Where(p => p != null && subtree.Contains(p.groupId ?? "") && p.NeedsApply)
                .ToList();
            List<ToggleGroup> menuScope = projectData.groups.Where(g => g != null && subtree.Contains(g.Id)).ToList();
            ApplyBatch("the menu '" + group.groupName + "' and the menus inside it", members, presets, menuScope);
        }

        private void ApplyAll()
        {
            List<ToggleConfiguration> members = projectData.toggles.Where(t => t != null && IsPendingToggle(t)).ToList();
            List<PresetConfiguration> presets = projectData.presets.Where(p => p != null && p.NeedsApply).ToList();
            ApplyBatch("all menus", members, presets, projectData.groups.Where(g => g != null).ToList(), true);
        }

        // Apply All / Reapply all: the rules that are not applied yet (same test as the Rules dot and the Check tab),
        // null when none. A report with problems is kept too: the confirm says why the rules are not applied.
        private RuleReport PendingRules()
        {
            if (avatarRoot == null)
                return null;
            RuleReport report;
            string tip;
            if (GetRulesState(out report, out tip) == CheckLevel.Ok || (report.plans.Count == 0 && !report.HasProblems))
                return null;
            return report;
        }

        // Nothing for Apply All to do: no pending card, preset or menu, and no rules it can apply.
        internal static bool NothingToApply(BatchPlan plan, RuleReport rules)
        {
            return plan.IsEmpty && (rules == null || rules.HasProblems);
        }

        // The first line of the first problem.
        private static string FirstRuleProblem(RuleReport report)
        {
            return report.problems.Count > 0 ? (report.problems[0] ?? "").Split('\n')[0].Trim() : "";
        }

        // "Rules not applied: <first problem> (see Rules > Preview)".
        internal static string RulesProblemText(RuleReport report)
        {
            return "Rules not applied: " + FirstRuleProblem(report) + " (see Rules > Preview)";
        }

        // The confirm window's line for the pending rules; null when no rules are pending. A problem can go away once the
        // batch's cards are applied (a rule on a card that is not applied yet), so with cards pending the rules are only
        // checked again after them (ApplyRulesAfterBatch).
        internal static string RulesConfirmLine(RuleReport rules, bool cardsPending)
        {
            if (rules == null)
                return null;
            if (rules.HasProblems)
                return cardsPending
                    ? "Rules: checked again after the cards (now: " + FirstRuleProblem(rules) + ")"
                    : RulesProblemText(rules);
            return "Rules: " + CountText(rules.plans.Count, "new layer", "new layers") + " (" + rules.oldLayerCount + " old " +
                   GameObjectToggleBuilder.RuleLayerPrefix + " layers replaced)";
        }

        // After the batch: applies the pending rules into the batch's Undo step (group), so one Ctrl+Z undoes cards and
        // rules. result null = only the rules were pending (no batch ran). A crashed batch (already undone) applies no
        // rules. The rules are checked again first: the cards this batch applied can change the result.
        // Returns the text for the action log and the result dialog (null = no rules pending); applied = rules written.
        internal static string ApplyRulesAfterBatch(ToggleTweakProjectData project, GameObject avatar,
            Func<ToggleRule, List<string>> getWarnings, RuleReport pending, BatchResult result, int group, string undoName, out bool applied)
        {
            applied = false;
            if (pending == null || (result != null && result.Crashed))
                return null;
            RuleReport now = GameObjectToggleBuilder.CheckRules(project, avatar, getWarnings);
            if (now.HasProblems)
                return RulesProblemText(now);
            string message;
            applied = GameObjectToggleBuilder.ApplyRules(project, avatar, getWarnings, out message);
            Undo.SetCurrentGroupName(undoName);   // before the collapse: after it, the name opens an empty Undo step
            Undo.CollapseUndoOperations(group);
            return applied ? message : "Rules not applied: " + message;
        }

        // One confirm window for the whole batch. Nothing is changed when a toggle or a preset has a problem.
        // The toggles are applied first, then the menus are sorted, then the presets (they need their toggles).
        // menuScope: the menus of this batch. Menus without a menu file or link are created too, also when they have no toggles.
        // withRules (Apply All, Reapply all): the pending rules are applied after the cards, in the same confirm and Undo step.
        // Returns true only when a real apply finished (not on nothing to apply, problems or cancel).
        private bool ApplyBatch(string scope, List<ToggleConfiguration> members, List<PresetConfiguration> presets, List<ToggleGroup> menuScope,
            bool withRules = false, bool reapply = false)
        {
            if (projectData == null)
                return false;
            string action = BatchActionName(scope, reapply);
            RuleReport rules = withRules ? PendingRules() : null;

            // The plan: pending cards, presets and menus, with the problems of each. Cards with no actions yet are skipped, not a
            // reason to stop the batch (dcain, 2026-11-10). They stay "not applied" and show a warning in the Menus and Tree Menu tabs.
            BatchPlan plan = BatchApply.Collect(projectData, avatarRoot, members, presets, menuScope);
            List<ToggleConfiguration> skippedEmpty = plan.skippedEmpty;
            members = plan.members;
            presets = plan.presets;
            List<ToggleGroup> newMenus = plan.newMenus;
            string rulesLine = RulesConfirmLine(rules, !plan.IsEmpty);
            string skippedText = skippedEmpty.Count > 0
                ? "\nSkipped (no actions yet): " + LimitedList(skippedEmpty.Select(t => string.IsNullOrEmpty(t.toggleName) ? "(no name)" : t.toggleName), ", ", DialogNameLimit)
                : "";

            if (NothingToApply(plan, rules))
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Everything in " + scope + " is already applied." + skippedText + (rulesLine != null ? "\n" + rulesLine : ""), "OK");
                return false;
            }

            if (StopOnBatchProblems(plan, scope, action))
                return false;

            int movedCount = plan.menuMoves.Count + plan.presetMenuMoves.Count;
            string text = BatchConfirmText(plan, scope, members, presets, newMenus, movedCount, skippedText, rulesLine);
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, FitDialog(text), "Apply", "Cancel"))
                return false;

            // One Undo step for the whole batch: every toggle's Apply makes its own group, and they are collapsed
            // into this one at the end, so one Ctrl+Z undoes all of Apply All / Apply Menu (not only the last toggle).
            string undoName = "Toggle Tweak: " + action;
            // Only the rules pending: no batch, the rules get an Undo step of their own with the batch's name.
            BatchResult result = plan.IsEmpty ? null : BatchApply.Execute(projectData, avatarRoot, plan, undoName, true);
            presets = plan.presets; // a 'Turn off' preset that was out of date is applied too
            if (result != null && result.Crashed)
            {
                StopBatch(action, result.crashedToggle, result.crashMessage); // the batch is already undone
                return false;
            }
            // The rules join the batch's Undo group (one Ctrl+Z for cards and rules).
            int undoGroup = result == null ? UndoGroup.Begin(undoName) : result.undoGroup;
            bool rulesApplied;
            string rulesText = ApplyRulesAfterBatch(projectData, avatarRoot, GetRuleWarnings, rules, result, undoGroup, undoName, out rulesApplied);
            ReportBatchResult(scope, action, plan, result, rules, rulesText, rulesApplied, members, presets, newMenus, movedCount, skippedEmpty);
            return true;
        }

        // Problems in the plan: log them, show them and return true (nothing was changed).
        private bool StopOnBatchProblems(BatchPlan plan, string scope, string action)
        {
            List<KeyValuePair<string, string>> toggleProblems = plan.toggleProblems;
            List<KeyValuePair<string, string>> presetProblems = plan.presetProblems;
            List<KeyValuePair<string, string>> menuProblems = plan.menuProblems;

            var problems = new List<string>();
            problems.AddRange(GroupProblems(toggleProblems, "toggle", "toggles"));
            problems.AddRange(GroupProblems(presetProblems, "preset", "presets"));
            problems.AddRange(GroupProblems(menuProblems, "menu", "menus"));
            if (problems.Count > 0)
            {
                List<KeyValuePair<string, string>> allProblems = toggleProblems.Concat(presetProblems).Concat(menuProblems).ToList();
                LogFullList("cannot apply " + scope + ".", allProblems.Select(p => p.Value + ": " + p.Key));
                ActionLog.Add(action,
                    "Cannot apply: " + CountText(allProblems.Count, "problem", "problems") + ". See the Console.", ActionLevel.Warning);
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    FitDialog("Cannot apply: nothing was changed.\n\n" + string.Join("\n\n", problems.ToArray())), "OK");
                return true;
            }
            return false;
        }

        // The confirm text of a batch: what is applied, where, menu files, empty menus, skipped cards, rules, warnings.
        private string BatchConfirmText(BatchPlan plan, string scope, List<ToggleConfiguration> members, List<PresetConfiguration> presets,
            List<ToggleGroup> newMenus, int movedCount, string skippedText, string rulesLine)
        {
            List<ApplyPlan> plans = plan.plans;
            List<string> menuChanges = plans
                .SelectMany(p => p.create.Concat(p.modify))
                .Where(s => s.IndexOf("enu", StringComparison.Ordinal) >= 0)
                .Distinct()
                .ToList();
            List<string> warnings = plans.SelectMany(p => p.warnings).Distinct().ToList();

            // Short text: what is applied, and in which menus (the direct menu of each toggle and preset).
            var what = new List<string>();
            if (members.Count > 0)
                what.Add(CountText(members.Count, "toggle", "toggles"));
            if (presets.Count > 0)
                what.Add(CountText(presets.Count, "preset", "presets"));
            if (newMenus.Count > 0)
                what.Add(CountText(newMenus.Count, "empty menu", "empty menus"));
            if (movedCount > 0)
                what.Add(CountText(movedCount, "moved card (menu only)", "moved cards (menu only)"));
            string text = what.Count == 0
                ? "Apply the toggle rules?"   // only the rules are pending
                : "Apply " + string.Join(" and ", what.ToArray()) + (scope == "all menus" ? "?" : " in " + scope + "?");

            List<string> where = members.Select(t => t.groupId).Concat(presets.Select(p => p.groupId))
                .Concat(plan.menuMoves.Select(t => t.groupId)).Concat(plan.presetMenuMoves.Select(p => p.groupId))
                .Select(id =>
                {
                    ToggleGroup group = GameObjectToggleBuilder.FindGroup(projectData, id);
                    return group != null ? group.groupName : "Main menu";
                })
                .GroupBy(name => name)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key + " (" + g.Count() + ")")
                .ToList();
            if (where.Count > 0)
                text += "\nWhere: " + LimitedList(where, ", ", 8);
            if (menuChanges.Count > 0)
                text += "\nMenu files that change: " + menuChanges.Count;
            if (newMenus.Count > 0)
                text += "\nEmpty menus (new, renamed or moved): " + LimitedList(newMenus.Select(g => g.groupName), ", ", DialogNameLimit);
            text += skippedText;
            if (rulesLine != null)
                text += "\n" + rulesLine;
            if (warnings.Count > 0)
                text += "\n\nWarnings (" + warnings.Count + "):\n  - " + LimitedList(warnings, "\n  - ", DialogNameLimit);
            return text;
        }

        // After the batch ran: refresh, then the Recent actions line and the failures / rules dialog or the Console line.
        private void ReportBatchResult(string scope, string action, BatchPlan plan, BatchResult result, RuleReport rules, string rulesText,
            bool rulesApplied, List<ToggleConfiguration> members, List<PresetConfiguration> presets, List<ToggleGroup> newMenus,
            int movedCount, List<ToggleConfiguration> skippedEmpty)
        {
            bool rulesNotApplied = rulesText != null && !rulesApplied;
            List<KeyValuePair<string, string>> toggleFailures = result != null ? result.toggleFailures : new List<KeyValuePair<string, string>>();
            List<KeyValuePair<string, string>> presetFailures = result != null ? result.presetFailures : new List<KeyValuePair<string, string>>();
            List<KeyValuePair<string, string>> menuFailures = result != null ? result.menuFailures : new List<KeyValuePair<string, string>>();

            List<KeyValuePair<string, string>> failures = toggleFailures.Concat(presetFailures).Concat(menuFailures).ToList();
            if (rules != null)
                UpdateRulesDot();
            string cardsText = plan.IsEmpty ? "" : (failures.Count > 0 ? CountText(failures.Count, "item", "items") + " could not be applied." : "Applied. Toggles: " + members.Count + ", presets: " + presets.Count + ", menus: " + newMenus.Count + (movedCount > 0 ? ", moved: " + movedCount : "") + ".") +
                (skippedEmpty.Count > 0 ? " Skipped without actions: " + skippedEmpty.Count + "." : "");
            string logText = rulesText == null ? cardsText : (cardsText.Length > 0 ? cardsText + " " : "") + rulesText;
            ActionLog.Add(action, logText,
                failures.Count > 0 ? ActionLevel.Error : rulesNotApplied ? ActionLevel.Warning : ActionLevel.Ok);
            RefreshOpenTab(); // after the log line, so Check > Recent actions shows this Apply (audit T7)

            if (failures.Count > 0)
            {
                var failureLines = new List<string>();
                failureLines.AddRange(GroupProblems(toggleFailures, "toggle", "toggles"));
                failureLines.AddRange(GroupProblems(presetFailures, "preset", "presets"));
                failureLines.AddRange(GroupProblems(menuFailures, "menu", "menus"));
                if (rulesText != null)
                    failureLines.Add(rulesText);
                LogFullList("some items could not be applied in " + scope + ".", failures.Select(f => f.Value + ": " + f.Key));
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    FitDialog("Some items could not be applied. The rest was applied.\n\n" + string.Join("\n\n", failureLines.ToArray())), "OK");
            }
            else if (rulesNotApplied)
            {
                Debug.LogWarning("Toggle Tweak: " + logText);
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, FitDialog((cardsText.Length > 0 ? cardsText + "\n\n" : "") + rulesText), "OK");
            }
            else
                Debug.Log("Toggle Tweak: applied " + scope + " (toggles: " + members.Count + ", presets: " + presets.Count + ", menus: " + newMenus.Count + ")." +
                          (rulesText != null ? " " + rulesText : ""));
        }

        // The name of a batch in Check > Recent actions and in the Undo menu ("Toggle Tweak: " + name): Reapply all has its own, so
        // the two "all menus" batches can be told apart.
        internal static string BatchActionName(string scope, bool reapply)
        {
            return reapply ? "Reapply all" : scope == "all menus" ? "Apply All" : "Apply Menu";
        }

        // A toggle of Apply All / Apply Menu stopped on an exception: BatchApply.Execute undid the whole batch, so the avatar
        // is as it was before the click (full-review TT-5). This shows it.
        private void StopBatch(string action, string toggleName, string message)
        {
            ActionLog.Add(action, "Stopped at '" + toggleName + "'. Nothing was changed.", ActionLevel.Error);
            RefreshOpenTab();
            EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, FitDialog("Apply stopped at '" + toggleName + "' and was undone: nothing was changed.\n\n" +
                (message ?? "") + "\n\nThe full error is in the Unity Console."), "OK");
        }

        // Groups problems by kind (key = message, value = name). Each kind becomes one line: the count, a short
        // reason with the fix, and the first names. The full messages go to the Console (LogFullList).
        private static List<string> GroupProblems(List<KeyValuePair<string, string>> items, string one, string many)
        {
            var lines = new List<string>();
            foreach (IGrouping<string, KeyValuePair<string, string>> group in items.GroupBy(i => ProblemKind(i.Key)))
            {
                List<string> names = group.Select(i => string.IsNullOrEmpty(i.Value) ? "(no name)" : i.Value).Distinct().ToList();
                lines.Add(CountText(names.Count, one, many) + ": " + group.Key + "\n  " + LimitedList(names, ", ", DialogNameLimit));
            }
            return lines;
        }

        // A short "reason. fix." for a known problem message, so messages that differ only by a name are grouped.
        // Any other message: its first line (without "Cannot apply:" and the leading "- ").
        private static string ProblemKind(string message)
        {
            string known = ApplyProblems.Kind(message);
            if (known != null)
                return known;
            string text = message ?? "";

            foreach (string line in text.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("- ", StringComparison.Ordinal))
                    trimmed = trimmed.Substring(2).Trim();
                if (trimmed.Length > 0 && trimmed != "Cannot apply:")
                    return trimmed;
            }
            return text.Trim();
        }

        // Keeps a dialog text short enough that its buttons stay on screen.
        private static string FitDialog(string text)
        {
            // A long line (a long name or message) is cut, so it cannot push the buttons off the screen.
            string[] lines = (text ?? "").Split('\n').Select(l => l.Length > DialogLineLength ? l.Substring(0, DialogLineLength - 3) + "..." : l).ToArray();
            if (lines.Length <= DialogLineLimit)
                return string.Join("\n", lines);
            return string.Join("\n", lines.Take(DialogLineLimit - 1).ToArray()) + "\nSee the Unity Console for the full list.";
        }

        // The full list for the Console, in one warning.
        private static void LogFullList(string title, IEnumerable<string> lines)
        {
            Debug.LogWarning("Toggle Tweak: " + title + "\n  - " + string.Join("\n  - ", lines.ToArray()));
        }

        // A list for a dialog: the first items, then "and N more".
        private static string LimitedList(IEnumerable<string> items, string separator, int limit = ApplyListLimit)
        {
            List<string> all = items.ToList();
            string result = string.Join(separator, all.Take(limit).ToArray());
            if (all.Count > limit)
                result += separator + "... and " + (all.Count - limit) + " more";
            return result;
        }
    }
}

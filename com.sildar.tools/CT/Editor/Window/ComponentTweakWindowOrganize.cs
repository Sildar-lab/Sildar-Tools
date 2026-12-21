using System;
using System.Collections.Generic;
using System.Linq;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Avatar tab, Organize part (M2a): the Groups / Back to bones / Organize buttons, the summary above the list, Organize and Back to
    // bones, and the group editor. Group choices and the group list are saved in the data asset (one Undo step each).
    // The list rows (group popup, state dot) are in ComponentTweakWindowTree.cs / ComponentTweakWindowTreeRow.cs.
    public partial class ComponentTweakWindow
    {
        [NonSerialized] private Button organizeApplyButton, organizeMoveBackButton;
        // The result line of the last Organize / Back to bones (shown on top until the next one).
        [NonSerialized] private string organizeMessage;
        [NonSerialized] private bool organizeMessageIsError;

        // Groups... goes into 'top' (the Organize line, above the list).
        private void AddOrganizeButtons(VisualElement top)
        {
            Button groups = ToggleTweakUi.MakeSmallButton(organizeEditGroups ? "Close groups" : "Groups...",
                null, () =>
                {
                    organizeEditGroups = !organizeEditGroups;
                    RebuildContent();
                });
            top.Add(groups);
        }

        // Organize and Back to bones go into the bottom bar under the list (ADR 2026-11-20-ct-main-action-below-list), Organize first.
        private void AddOrganizeActionButtons(VisualElement bar)
        {
            organizeApplyButton = ToggleTweakUi.MakeSmallButton("Organize",
                "Moves the green rows under '" + OrganizePlanner.PhysBoneRootName + "' and '" + OrganizePlanner.ColliderRootName + "'.", ApplyOrganize);
            // The same dark green as Toggle Tweak's Apply buttons.
            ToggleTweakUi.StyleApplyButton(organizeApplyButton);
            organizeApplyButton.SetEnabled(false);
            bar.Add(organizeApplyButton);

            organizeMoveBackButton = ToggleTweakUi.MakeSmallButton("Back to bones",
                null, MoveBackOrganize);
            organizeMoveBackButton.SetEnabled(false);
            bar.Add(organizeMoveBackButton);
        }

        // The line above the list: what Move would move, the last result, and the buttons' state.
        private void FillOrganizeSummary()
        {
            if (organizeApplyButton != null)
                organizeApplyButton.SetEnabled(false);
            if (organizeMoveBackButton != null)
                organizeMoveBackButton.SetEnabled(false);
            if (treeSummary == null)
                return;
            treeSummary.Clear();
            OrganizePlan plan = organizePlan;
            if (plan == null)
                return;

            int moveCount = plan.Count(plan.physBones, MoveState.Ready) + plan.Count(plan.colliders, MoveState.Ready);
            int blocked = plan.Count(plan.physBones, MoveState.Blocked) + plan.Count(plan.colliders, MoveState.Blocked);
            int done = plan.Count(plan.physBones, MoveState.Organized) + plan.Count(plan.colliders, MoveState.Organized);
            bool playing = EditorApplication.isPlayingOrWillChangePlaymode;
            if (organizeApplyButton != null)
                organizeApplyButton.SetEnabled(!playing && moveCount + plan.RegroupCount > 0);
            if (organizeMoveBackButton != null)
                organizeMoveBackButton.SetEnabled(!playing && done > 0);

            if (!string.IsNullOrEmpty(organizeMessage))
                treeSummary.Add(ToggleTweakUi.MakeLabel(organizeMessage, organizeMessageIsError ? ToggleTweakStyle.Red : ToggleTweakStyle.OkText,
                    FontStyle.Bold, wrap: true, marginLeft: 3));

            string text = moveCount == 0 && blocked == 0 && done > 0 ? "Organize: everything is organized."
                // In the colours of the row dots, so the line is their legend.
                : string.Format("Organize: {0}  ·  {1}  ·  {2}", InColor(moveCount, " to move", ToggleTweakStyle.OkText),
                      InColor(blocked, " blocked", ToggleTweakStyle.WarningText), InColor(done, " done", ToggleTweakStyle.Blue)) +
                  (plan.RegroupCount > 0 ? "  ·  " + plan.RegroupCount + " change group" : "");
            Label line = ToggleTweakUi.MakeLabel(text, ToggleTweakStyle.LightGrey, wrap: true, marginLeft: 3);
            treeSummary.Add(line);
            if (plan.animationError != null)
                treeSummary.Add(ToggleTweakUi.MakeLabel("Could not read the avatar's animations: " + plan.animationError +
                    ". Components that depend on them stay where they are (blocked).", ToggleTweakStyle.NoteText, wrap: true, marginLeft: 3));
        }

        // A zero stays in the normal text colour: nothing to look at.
        private static string InColor(int count, string words, Color color)
        {
            string text = count + words;
            return count == 0 ? text : "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">" + text + "</color>";
        }

        // ------------------------------------------------------------- Organize / Back to bones (change the avatar)

        private void ApplyOrganize()
        {
            if (avatarRoot == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            RunScan(false); // The plan must match the avatar as it is now.
            if (scan == null)
                return;
            OrganizePlan plan = OrganizePlanner.Build(scan, projectData);
            int pbs = plan.Count(plan.physBones, MoveState.Ready);
            int cols = plan.Count(plan.colliders, MoveState.Ready);
            int regroup = plan.RegroupCount;
            int blocked = plan.Count(plan.physBones, MoveState.Blocked) + plan.Count(plan.colliders, MoveState.Blocked);
            if (pbs + cols + regroup == 0)
                return;

            string text = "Move " + CountText.Of(pbs, "PhysBone") + " and " + CountText.Of(cols, "collider") + " onto objects under '" + OrganizePlanner.PhysBoneRootName +
                "' and '" + OrganizePlanner.ColliderRootName + "'?" +
                (regroup > 0 ? "\n" + CountText.Of(regroup, "organized PhysBone") + (regroup == 1 ? " changes" : " change") + " group." : "") +
                (blocked > 0 ? "\n" + CountText.Of(blocked, "blocked row") + (blocked == 1 ? " stays." : " stay.") : "") +
                "\n\nCtrl+Z undoes it." + PrefabNote();
            if (!EditorUtility.DisplayDialog(DialogTitle, text, "Organize", "Cancel"))
                return;

            int[] before = StatsOf(scan);
            Organizer.Result r = Organizer.Apply(avatarRoot, plan, projectData);
            ReportOrganize("Organize", r, before,
                CountText.Of(r.physBones, "PhysBone") + " and " + CountText.Of(r.colliders, "collider") + " moved" + (r.regrouped > 0 ? ", " + r.regrouped + " changed group" : ""));
        }

        private void MoveBackOrganize()
        {
            if (avatarRoot == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            RunScan(false);
            if (scan == null)
                return;
            OrganizePlan plan = OrganizePlanner.Build(scan, projectData);
            // Organized items that something uses (toggle, animation, MA / VRCFury) stay where they are.
            var keep = new HashSet<Component>(plan.physBones.Concat(plan.colliders)
                .Where(e => e.state == MoveState.Organized && e.moveBlocker != null && e.Component != null).Select(e => e.Component));
            // Organized items that are switched off (or EditorOnly) stay too: on their bone they would run (audit AV-1).
            int off = plan.physBones.Concat(plan.colliders).Count(e => e.state == MoveState.Organized && e.Component != null &&
                !keep.Contains(e.Component) && Organizer.OffOrEditorOnly(e.Component.transform, avatarRoot));
            // Items with no bone to go back to stay too (audit AV-4).
            int noBone = plan.physBones.Concat(plan.colliders).Count(e => e.state == MoveState.Organized && e.Component != null &&
                !keep.Contains(e.Component) && !Organizer.OffOrEditorOnly(e.Component.transform, avatarRoot) && Organizer.NoBoneToGoBack(e.Component));
            int done = plan.Count(plan.physBones, MoveState.Organized) + plan.Count(plan.colliders, MoveState.Organized) - keep.Count - off - noBone;
            string stay = MoveBackStayText(keep.Count, off, noBone);
            if (done <= 0)
            {
                if (stay.Length > 0)   // W11: noBone alone also says why nothing moved
                    EditorUtility.DisplayDialog(DialogTitle, "Nothing moves back onto its bone.\n" + stay, "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog(DialogTitle,
                "Move " + done + " organized PhysBones and colliders back onto their bones?" +
                (stay.Length > 0 ? "\n" + stay : "") +
                "\n\nCtrl+Z undoes it." + PrefabNote(), "Back to bones", "Cancel"))
                return;

            int[] before = StatsOf(scan);
            Organizer.Result r = Organizer.MoveBack(avatarRoot, keep, projectData);
            ReportOrganize("Back to bones", r, before,
                CountText.Of(r.physBones, "PhysBone") + " and " + CountText.Of(r.colliders, "collider") + " moved back, " + CountText.Of(r.removedObjects, "empty object") + " removed" +
                (r.stayedOff > 0 ? ", " + r.stayedOff + " switched off / EditorOnly stayed" : ""));
        }

        // Why organized items stay on Back to bones, one line per reason ("" when none stay). No leading empty line.
        internal static string MoveBackStayText(int keep, int off, int noBone)
        {
            var lines = new List<string>();
            if (keep > 0)
                lines.Add(keep + " stay: a toggle, an animation or another tool uses their objects.");
            if (off > 0)
                lines.Add(off + " stay: they are switched off or EditorOnly (on their bone they would run).");
            if (noBone > 0)
                lines.Add(noBone + " stay: their Root Transform is empty, so there is no bone to go back to.");
            return string.Join("\n", lines);
        }

        private string PrefabNote() => PrefabNoteFor(avatarRoot);

        // The note for the avatar a tab works on (the Copy tab's own target may differ from avatarRoot, and either can be
        // empty: no avatar, no note, and no exception that stops the Copy button before its dialog).
        internal static string PrefabNoteFor(GameObject root)
        {
            return root != null && PrefabUtility.IsPartOfPrefabInstance(root)
                ? "\nPrefab instance: the changes are overrides; the prefab itself stays."
                : "";
        }

        private static int[] StatsOf(ScanResult s)
        {
            return new[] { s.sdkComponents, s.sdkTransforms, s.sdkColliders, s.sdkChecks };
        }

        // Scans again, checks that the four stats did not change, and writes the result line and the action log (Settings).
        private void ReportOrganize(string action, Organizer.Result r, int[] before, string summary)
        {
            if (r.error != null)
            {
                // A refusal before any change (an off CT folder) says so; a failure halfway was undone.
                organizeMessage = action + (r.error.Contains("nothing was moved") ? " stopped: " : " failed and was undone: ") + r.error;
                organizeMessageIsError = true;
                ActionLog.Add(action, "Failed: " + r.error, ActionLevel.Error);
                EditorUtility.DisplayDialog(DialogTitle, action + " failed and nothing was changed.\n\n" + r.error, "OK");
                RunScan(false);
                return;
            }

            RunScan(false);
            int[] after = scan != null ? StatsOf(scan) : before;
            bool same = before[0] == after[0] && before[1] == after[1] && before[2] == after[2] && before[3] == after[3];
            string stats = after[0] + " / " + after[1] + " / " + after[2] + " / " + after[3];
            if (same)
            {
                organizeMessage = null; // The tree shows it; the result is in the Settings log.
                organizeMessageIsError = false;
                ActionLog.Add(action, summary + "; " + StatsChange(before, after), ActionLevel.Ok);
            }
            else
            {
                organizeMessage = action + ": " + summary + ", but the stats changed from " + before[0] + " / " + before[1] + " / " +
                    before[2] + " / " + before[3] + " to " + stats + ". Press Ctrl+Z to undo.";
                organizeMessageIsError = true;
                ActionLog.Add(action, summary + "; " + StatsChange(before, after) + " (should not change)", ActionLevel.Warning);
            }
            RefreshTree();
        }

        // ------------------------------------------------------------- data changes (one Undo step each)

        // The group of one row (both sides of a pair row), one Undo step.
        private void SetPicks(List<PhysBoneInfo> pbs, string group)
        {
            if (projectData == null || pbs.Count == 0)
                return;
            Undo.RecordObject(projectData, "Component Tweak: Change Group");
            foreach (PhysBoneInfo pb in pbs)
            {
                if (pb.bonePath == null)
                    continue;
                projectData.picks.RemoveAll(p => p == null || p.bonePath == pb.bonePath);
                // Picking the group the keywords give removes the pick, so the row follows later keyword changes.
                if (group != KeywordGroups.GroupOf(pb.DisplayName, projectData))
                    projectData.picks.Add(new OrganizePick { bonePath = pb.bonePath, group = group });
            }
            SaveData();
            RefreshTree();
        }

        // The question before Reset choices (n = group choices that are forgotten).
        internal static string ResetPicksQuestion(int n)
        {
            return "Forget " + CleanFinder.Count(n, "group choice", "group choices") + " (the bold ones)? Ctrl+Z undoes it.";
        }

        // The question before a group's "x" (k = group choices for that group; 0 leaves that sentence out).
        internal static string RemoveGroupQuestion(string name, int k)
        {
            string choices = k > 0
                ? " " + CleanFinder.Count(k, "group choice", "group choices") + " for it " + (k == 1 ? "is" : "are") + " removed too."
                : "";
            return "Remove the group '" + name + "'?" + choices + " Ctrl+Z undoes it.";
        }

        private void ResetPicks()
        {
            if (projectData == null || projectData.picks.Count == 0)
                return;
            if (!EditorUtility.DisplayDialog(DialogTitle, ResetPicksQuestion(projectData.picks.Count), "Reset", "Cancel"))
                return;
            Undo.RecordObject(projectData, "Component Tweak: Reset Group Choices");
            int n = projectData.picks.Count;
            projectData.picks.Clear();
            SaveData();
            ActionLog.Add("Reset group choices", n + " choices removed", ActionLevel.Ok);
            RebuildContent();
        }

        // Before the first edit the default table is copied into the data asset.
        private void EnsureOwnGroups()
        {
            if (!KeywordGroups.HasOwnGroups(projectData))
                projectData.groups = KeywordGroups.DefaultGroups();
        }

        // The group list: name and keywords per group, in the order they are tried.
        private VisualElement BuildGroupEditor()
        {
            var box = new VisualElement();
            ToggleTweakStyle.StyleBox(box);
            box.style.marginTop = 6;
            box.style.paddingLeft = 6;
            box.style.paddingRight = 6;
            box.style.paddingTop = 4;
            box.style.paddingBottom = 4;

            box.Add(ToggleTweakUi.MakeLabel(
                "Top to bottom, the first keyword in the bone name wins. No match = Unsorted.",
                ToggleTweakStyle.LightGrey, wrap: true));

            List<OrganizeGroup> groups = KeywordGroups.HasOwnGroups(projectData) ? projectData.groups : KeywordGroups.DefaultGroups();
            for (int i = 0; i < groups.Count; i++)
            {
                int index = i;
                OrganizeGroup g = groups[i];
                var line = new VisualElement();
                line.style.flexDirection = FlexDirection.Row;
                line.style.alignItems = Align.Center;
                line.style.marginTop = 2;

                var nameField = new TextField { value = g.name, isDelayed = true };
                nameField.tooltip = "Press Enter to rename.";
                nameField.style.width = 120;
                nameField.style.flexShrink = 0;
                nameField.RegisterValueChangedCallback(evt => RenameGroup(index, evt.previousValue, evt.newValue, nameField));
                line.Add(nameField);

                var keyField = new TextField { value = g.keywords, isDelayed = true };
                keyField.tooltip = "Separate keywords with commas. Press Enter to save.";
                keyField.style.flexGrow = 1;
                keyField.style.flexShrink = 1;
                ToggleTweakUi.RelaxMinWidth(keyField);
                keyField.RegisterValueChangedCallback(evt => EditGroups("Component Tweak: Change Keywords", () =>
                    projectData.groups[index].keywords = evt.newValue ?? ""));
                line.Add(keyField);

                Button remove = ToggleTweakUi.MakeSmallButton("x", null, () =>
                {
                    if (projectData == null)
                        return;
                    int choices = projectData.picks.Count(p => p != null && p.group == g.name);
                    if (!EditorUtility.DisplayDialog(DialogTitle, RemoveGroupQuestion(g.name, choices), "Remove", "Cancel"))
                        return;
                    EditGroups("Component Tweak: Remove Group", () =>
                    {
                        string removed = projectData.groups[index].name;
                        projectData.groups.RemoveAt(index);
                        projectData.picks.RemoveAll(p => p == null || p.group == removed);
                    });
                }, 4f);
                remove.SetEnabled(groups.Count > 1);
                ToggleTweakStyle.StyleColorBold(remove, ToggleTweakStyle.Red, Color.white);
                ToggleTweakUi.SetButtonIcon(remove, "d_winbtn_win_close");
                line.Add(remove);
                box.Add(line);
            }

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.marginTop = 4;
            buttons.Add(ToggleTweakUi.MakeSmallButton("+ Add group", null, () =>
                EditGroups("Component Tweak: Add Group", () =>
                {
                    List<string> names = KeywordGroups.AllGroupNames(projectData);
                    string name = "New group";
                    for (int n = 2; names.Contains(name); n++)
                        name = "New group " + n;
                    projectData.groups.Add(new OrganizeGroup { name = name, keywords = "" });
                })));
            Button reset = ToggleTweakUi.MakeSmallButton("Reset choices",
                "Forget your group picks (the bold ones).", ResetPicks, 4f);
            reset.SetEnabled(projectData.picks != null && projectData.picks.Count > 0);
            buttons.Add(reset);
            Button defaults = ToggleTweakUi.MakeSmallButton("Reset to defaults",
                null, () =>
                {
                    if (!EditorUtility.DisplayDialog(DialogTitle, "Use the default groups and keywords again?", "Reset", "Cancel"))
                        return;
                    Undo.RecordObject(projectData, "Component Tweak: Reset Groups");
                    projectData.groups.Clear();
                    SaveData();
                    RebuildContent();
                }, 4f);
            defaults.SetEnabled(KeywordGroups.HasOwnGroups(projectData));
            buttons.Add(defaults);
            box.Add(buttons);
            return box;
        }

        private void EditGroups(string undoName, Action change)
        {
            if (projectData == null)
                return;
            Undo.RecordObject(projectData, undoName);
            EnsureOwnGroups();
            change();
            SaveData();
            RebuildContent();
        }

        private void RenameGroup(int index, string oldName, string newName, TextField field)
        {
            newName = (newName ?? "").Trim();
            string problem = newName.Length == 0 ? "A group needs a name."
                : newName == KeywordGroups.Unsorted ? "'" + KeywordGroups.Unsorted + "' is kept for PhysBones no group matches."
                : newName != oldName && KeywordGroups.AllGroupNames(projectData).Contains(newName) ? "There is already a group '" + newName + "'."
                : null;
            if (problem != null)
            {
                field.SetValueWithoutNotify(oldName);
                ShowNotification(new GUIContent(problem), 3.0);
                return;
            }
            if (newName == oldName)
                return;
            EditGroups("Component Tweak: Rename Group", () =>
            {
                projectData.groups[index].name = newName;
                foreach (OrganizePick p in projectData.picks)
                    if (p != null && p.group == oldName)
                        p.group = newName;
                int f = organizeFolded.IndexOf(oldName);
                if (f >= 0)
                    organizeFolded[f] = newName;
            });
        }
    }
}

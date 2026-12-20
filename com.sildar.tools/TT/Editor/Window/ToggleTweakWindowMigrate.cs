using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The "DBT" section of the Settings tab: the DBT switch, the "Sync DBT" button with its status dot, and the list of toggles by folder.
    public partial class ToggleTweakWindow
    {
        private Label dbtSyncLabel;
        private VisualElement dbtSyncDot;
        private VisualElement dbtListBox;
        // Result of the last check (UpdateDbtSyncState): the sync plan has changes. The Validation box reads it.
        private bool dbtOutOfDate;
        // Fold state of the DBT list. Memory only (not saved). Default: the list is open, every folder is folded.
        private bool dbtListCollapsed;
        private readonly HashSet<string> dbtOpenFolders = new HashSet<string>();

        private const string DbtSyncUndoName = GameObjectToggleBuilder.DbtSyncUndoName;

        private void BuildSyncButton(VisualElement row)
        {
            // A status label, not a button: the orange Sync DBT in the action bar (and the Check line) runs the sync.
            dbtSyncLabel = ToggleTweakUi.MakeLabel("Sync DBT", ToggleTweakStyle.LightGrey, null, false, null, null, null, 4f, 0f);
            dbtSyncLabel.style.alignSelf = Align.Center;

            dbtSyncDot = MakeStatusDot(ToggleTweakStyle.Grey, "");
            dbtSyncDot.style.alignSelf = Align.Center;
            dbtSyncDot.style.marginLeft = 6;
            dbtSyncDot.style.marginRight = 6;

            row.Add(dbtSyncLabel);
            row.Add(dbtSyncDot);
            // Collapse / Expand All first in the row, at the far left above the DBT list.
            InsertFoldAllButtons(row, 0,
                () => SetDbtListFolds(true), () => SetDbtListFolds(false));
            UpdateMigrateButtons();
        }

        // The "Combined DBT" check box (the label sits left of the box, STYLE.md).
        private Toggle BuildDbtToggle()
        {
            dbtToggle = ToggleTweakUi.MakeLabeledCheck("Combined DBT", projectData != null && projectData.combinedDbt,
                "DBT (Direct Blend Tree): toggles that can share one FX layer join it on Apply. Default: off.");
            dbtToggle.RegisterValueChangedCallback(evt =>
            {
                if (projectData != null && evt.newValue != projectData.combinedDbt)
                    ToggleCombinedDbt();
            });
            UpdateDbtButton();
            return dbtToggle;
        }

        // The switch flips Combined DBT. When the avatar's sync plan then has changes, one window shows it: "Apply now" runs
        // the same sync as Sync DBT and the flip + the sync are one Undo step; "Later" leaves it (the dot turns orange).
        private void ToggleCombinedDbt()
        {
            if (projectData == null)
                return;
            int switchGroup = UndoGroup.Begin("Toggle Tweak: Combined DBT");
            Undo.RecordObject(projectData, "Toggle Tweak: Combined DBT");
            projectData.combinedDbt = !projectData.combinedDbt;
            EditorUtility.SetDirty(projectData);
            UpdateMigrateButtons();
            RebuildList();

            if (avatarRoot == null)
                return;
            DbtSyncPlan plan = null;
            try
            {
                plan = GameObjectToggleBuilder.BuildDbtSyncPlan(projectData, avatarRoot);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Toggle Tweak: the DBT switch changed, but the Sync DBT plan failed:" + e.Message + "\n" + e);
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The DBT switch changed, but the DBT sync plan failed: " + e.Message
                    + "\nCheck the Console, then press Sync DBT when it is fixed.", "OK");
                return;
            }
            if (plan == null || plan.HasErrors || plan.IsEmpty)
                return;

            Debug.Log("Toggle Tweak: Sync DBT plan\n" + plan.ToText());
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, FitDialog(DbtSwitchText(projectData.combinedDbt, plan.ToSummaryText())), "Apply now", "Later"))
                return;
            RunDbtSync(plan);
            Undo.CollapseUndoOperations(switchGroup);
        }

        // The text of the window after the DBT switch: the new state, the plan summary, the Undo note.
        internal static string DbtSwitchText(bool on, string summary)
        {
            return (on ? "DBT is now on." : "DBT is now off.") + "\n\n" + summary + "\n\nCtrl+Z undoes the switch and the sync together.";
        }

        private void UpdateDbtButton()
        {
            if (dbtToggle != null)
            {
                dbtToggle.SetEnabled(projectData != null);
                dbtToggle.SetValueWithoutNotify(projectData != null && projectData.combinedDbt);
            }
            UpdateDbtSyncState();
        }

        // The orange "Sync DBT" button in the Menus header (shown only while the DBT is out of date).
        private Button headerSyncDbtButton;

        private void UpdateMigrateButtons()
        {
            UpdateDbtButton();
        }

        // Green = the sync plan is empty. Orange = the plan has changes or warnings. Grey = no avatar, or the DBT is off and unused.
        // Reads only (BuildDbtSyncPlan changes nothing). Called from the same refresh points as the other dots.
        private void UpdateDbtSyncState()
        {
            dbtOutOfDate = false;
            Color color = ToggleTweakStyle.Grey;
            string tip;

            if (projectData == null || avatarRoot == null)
            {
                tip = "No avatar selected.";
            }
            else if (!projectData.combinedDbt && !projectData.toggles.Any(t => t != null && t.inDbt))
            {
                tip = "DBT is off.";
            }
            else
            {
                DbtSyncPlan plan = null;
                string failure = null;
                try
                {
                    plan = GameObjectToggleBuilder.BuildDbtSyncPlan(projectData, avatarRoot);
                }
                catch (Exception exception)
                {
                    failure = exception.Message;
                }

                if (plan == null)
                {
                    color = ToggleTweakStyle.Orange;
                    tip = "Cannot check the DBT: " + failure;
                }
                else if (plan.HasErrors)
                {
                    bool used = projectData.toggles.Any(t => t != null && t.inDbt);
                    color = used ? ToggleTweakStyle.Orange : ToggleTweakStyle.Grey;
                    tip = "Cannot check the DBT: " + plan.errors[0];
                }
                else if (plan.IsEmpty && plan.skipped.Count == 0)
                {
                    color = ToggleTweakStyle.Green;
                    tip = "DBT is up to date.";
                }
                else
                {
                    color = ToggleTweakStyle.Orange;
                    dbtOutOfDate = !plan.IsEmpty;
                    var parts = new List<string>();
                    if (plan.toDbt.Count > 0)
                        parts.Add(CountText(plan.toDbt.Count, "toggle would", "toggles would") + " move into the DBT");
                    if (plan.toLayer.Count > 0)
                        parts.Add(CountText(plan.toLayer.Count, "toggle would move back to its own layer", "toggles would move back to their own layer"));
                    if (plan.structure.Count > 0)
                        parts.Add(CountText(plan.structure.Count, "change", "changes") + " in DBT folders");
                    if (plan.clearFlag.Count > 0)
                        parts.Add(CountText(plan.clearFlag.Count, "stale DBT mark", "stale DBT marks") + " would be cleared");
                    if (plan.skipped.Count > 0)
                        parts.Add(CountText(plan.skipped.Count, "toggle cannot", "toggles cannot") + " be changed");
                    tip = "Press Sync DBT: " + string.Join(", ", parts.ToArray()) + ".";
                }
            }

            if (headerSyncDbtButton != null)
            {
                headerSyncDbtButton.style.display = dbtOutOfDate ? DisplayStyle.Flex : DisplayStyle.None;
                headerSyncDbtButton.tooltip = tip + "\nShows the plan first. Nothing changes until you confirm.";
            }
            if (dbtSyncDot != null)
            {
                dbtSyncDot.style.backgroundColor = color;
                dbtSyncDot.tooltip = tip;
            }
            if (dbtSyncLabel != null)
                dbtSyncLabel.tooltip = tip;
            RefreshDbtList();
        }

        // The toggles by DBT folder: one line each with In DBT / Layer. The reason is the tooltip. When the DBT is off and unused: one grey line.
        // The toggles by DBT folder, as bands by hierarchy level (PickerLevelStyle: darker = parent, lighter = deeper).
        // Fold state is kept in memory only: the whole list (dbtListCollapsed) and each folder path (dbtOpenFolders).
        // Default: the list is open and every folder is folded.
        private void RefreshDbtList()
        {
            if (dbtListBox == null)
                return;

            dbtListBox.Clear();
            if (projectData == null)
            {
                dbtListBox.Add(MakeDbtLine("No Avatar Data", ToggleTweakStyle.Grey, FontStyle.Normal));
                return;
            }

            // With the FX controller: the same rules as Apply / Sync DBT (stale DBT mark, hand-made readers).
            List<DbtToggleStatus> all = GameObjectToggleBuilder.GetDbtStatusList(projectData,
                avatarRoot != null ? AvatarDescriptorUtility.GetFxController(avatarRoot, false) : null);
            if (!projectData.combinedDbt && !all.Any(s => s.isInDbt || s.staleFlag))
            {
                dbtListBox.Add(MakeDbtLine("DBT is off", ToggleTweakStyle.Grey, FontStyle.Normal));
                return;
            }

            int inCount = all.Count(s => s.isInDbt);
            int goneCount = all.Count(s => s.staleFlag);
            VisualElement top = MakeDbtBand(0);
            top.Add(MakeFoldButton(dbtListCollapsed, () =>
            {
                dbtListCollapsed = !dbtListCollapsed;
                RefreshDbtList();
            }));
            top.Add(MakeDbtLine("In DBT: " + inCount + "   Own layer: " + (all.Count - inCount - goneCount) +
                                (goneCount > 0 ? "   DBT entry gone: " + goneCount : ""), ToggleTweakStyle.LightGrey, FontStyle.Bold));
            dbtListBox.Add(top);
            if (dbtListCollapsed)
                return;

            foreach (string folder in OrderedDbtFolderPaths(all))
            {
                string[] parts = DbtPathParts(folder);
                if (!DbtParentsOpen(parts))
                    continue;

                int level = folder.Length == 0 ? 1 : parts.Length;
                bool open = dbtOpenFolders.Contains(folder);
                string captured = folder;
                int count = all.Count(s => s.folder == captured);

                VisualElement header = MakeDbtBand(level);
                header.style.marginTop = 1;
                header.tooltip = folder.Length == 0 ? "Toggles that are in no menu." : folder;
                header.Add(MakeFoldButton(!open, () =>
                {
                    if (!dbtOpenFolders.Remove(captured))
                        dbtOpenFolders.Add(captured);
                    RefreshDbtList();
                }));
                header.Add(MakeDbtLine(folder.Length == 0 ? "(no menu)" : parts[parts.Length - 1], ToggleTweakStyle.LightGrey, FontStyle.Bold));
                if (count > 0)
                {
                    Label number = MakeDbtLine("  " + count, ToggleTweakStyle.Grey, FontStyle.Normal);
                    number.style.flexShrink = 0;
                    header.Add(number);
                }
                dbtListBox.Add(header);

                if (!open)
                    continue;
                foreach (DbtToggleStatus status in all.Where(s => s.folder == captured))
                    dbtListBox.Add(MakeDbtToggleRow(status, level + 1));
            }
        }

        private static string[] DbtPathParts(string path)
        {
            return string.IsNullOrEmpty(path) ? new string[0] : path.Split(new[] { " / " }, StringSplitOptions.None);
        }

        // A folder row is shown when every folder above it is open.
        private bool DbtParentsOpen(string[] parts)
        {
            for (int i = 1; i < parts.Length; i++)
                if (!dbtOpenFolders.Contains(string.Join(" / ", parts.Take(i).ToArray())))
                    return false;
            return true;
        }

        // Every folder path of the list, parents included, in tree order: the root first, then each folder followed by its sub-folders.
        private static List<string> OrderedDbtFolderPaths(List<DbtToggleStatus> all)
        {
            var found = new List<string>();
            foreach (DbtToggleStatus status in all)
            {
                string[] parts = DbtPathParts(status.folder);
                for (int i = 1; i <= parts.Length; i++)
                {
                    string prefix = string.Join(" / ", parts.Take(i).ToArray());
                    if (!found.Contains(prefix))
                        found.Add(prefix);
                }
            }

            var ordered = new List<string>();
            if (all.Any(s => s.folder.Length == 0))
                ordered.Add("");
            AddDbtChildPaths(found, null, ordered);
            return ordered;
        }

        private static void AddDbtChildPaths(List<string> found, string parent, List<string> into)
        {
            foreach (string path in found)
            {
                int cut = path.LastIndexOf(" / ", StringComparison.Ordinal);
                string parentOf = cut < 0 ? null : path.Substring(0, cut);
                if (parentOf != parent)
                    continue;
                into.Add(path);
                AddDbtChildPaths(found, path, into);
            }
        }

        // A full-width row with the grey of its hierarchy level.
        private static VisualElement MakeDbtBand(int level)
        {
            var band = new VisualElement();
            ToggleTweakUi.Row(band);
            PickerLevelStyle.StyleLevelBand(band, level, false);
            return band;
        }

        private void SetDbtListFolds(bool collapsed)
        {
            dbtListCollapsed = collapsed;
            dbtOpenFolders.Clear();
            if (!collapsed && projectData != null)
                foreach (string path in OrderedDbtFolderPaths(GameObjectToggleBuilder.GetDbtStatusList(projectData)))
                    dbtOpenFolders.Add(path);
            RefreshDbtList();
        }
        private static VisualElement MakeDbtToggleRow(DbtToggleStatus status, int level)
        {
            ToggleConfiguration toggle = status.toggle;
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.paddingLeft = PickerLevelStyle.PickerIndent(level);
            row.style.paddingRight = 4;
            row.style.backgroundColor = PickerLevelStyle.LevelColor(level, 0f);

            string stateText;
            Color stateColor;
            string tip;
            if (status.staleFlag)
            {
                stateText = "Gone";
                stateColor = ToggleTweakStyle.Orange;
                tip = "Marked as DBT, but its DBT entry is gone. Sync DBT clears the mark, then Apply builds it again.";
            }
            else if (status.isInDbt)
            {
                stateText = "In DBT";
                stateColor = DbtIndicator.TealColor;
                tip = status.shouldBeInDbt ? "In the DBT layer 'TT DBT'." : "In the DBT, but it must have its own layer: " + status.reason;
            }
            else if (!string.IsNullOrEmpty(toggle.layerName))
            {
                stateText = "Layer";
                stateColor = ToggleTweakStyle.Grey;
                tip = status.shouldBeInDbt ? "Own FX layer, but it belongs in the DBT." : "Own FX layer: " + status.reason;
            }
            else
            {
                stateText = "New";
                stateColor = ToggleTweakStyle.Grey;
                tip = status.shouldBeInDbt
                    ? "Not applied yet. It joins the DBT when you Apply."
                    : "Not applied yet. It gets its own FX layer: " + status.reason;
            }

            var state = new Label(stateText);
            state.style.color = stateColor;
            state.style.width = 46;
            state.style.minWidth = 46;
            state.style.flexShrink = 0;
            row.Add(state);
            row.Add(MakeDbtLine(string.IsNullOrWhiteSpace(toggle.toggleName) ? "(no name)" : toggle.toggleName, ToggleTweakStyle.LightGrey, FontStyle.Normal));

            if (toggle.applied && status.isInDbt != status.shouldBeInDbt &&
                (status.isInDbt || !string.IsNullOrEmpty(toggle.layerName)))
            {
                Label sync = MakeDbtLine("  Sync needed", ToggleTweakStyle.Orange, FontStyle.Normal);
                sync.style.flexShrink = 0;
                row.Add(sync);
            }
            row.tooltip = tip;
            return row;
        }

        // The "DBT" section of the Settings tab.
        private VisualElement BuildDbtBox()
        {
            VisualElement box = MakeSettingsSection("DBT", "The direct blend tree that drives the toggles in the FX controller.");

            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.flexWrap = Wrap.Wrap;
            row.Add(BuildDbtToggle());
            BuildSyncButton(row);
            box.Add(row);

            dbtListBox = new VisualElement();
            dbtListBox.style.marginTop = 4;
            dbtListBox.style.flexShrink = 1;
            box.Add(dbtListBox);
            RefreshDbtList();
            return box;
        }

        // The one line in the Validation box when the DBT does not match the data. It does not run the sync.
        private void AddDbtOutOfDateLine()
        {
            if (!dbtOutOfDate || validationArea == null)
                return;
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.marginLeft = 8;
            var line = new Label("DBT is out of date.");
            line.style.color = ToggleTweakStyle.Orange;
            line.style.flexShrink = 1;
            line.style.whiteSpace = WhiteSpace.Normal;
            line.tooltip = "Click to open the Settings tab, where Sync DBT is.";
            line.RegisterCallback<ClickEvent>(evt => SelectTab("setting"));
            row.Add(line);
            validationArea.Add(row);
        }

        // Plan -> one confirm window -> run -> refresh. Nothing changes before the user presses "Apply plan".
        private void SyncDbt()
        {
            if (projectData == null)
                return;

            if (avatarRoot == null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Select the avatar in the Settings tab first.", "OK");
                return;
            }

            DbtSyncPlan plan = GameObjectToggleBuilder.BuildDbtSyncPlan(projectData, avatarRoot);
            if (plan.HasErrors)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot sync DBT.\n\n" + plan.ToText(), "OK");
                return;
            }

            if (plan.IsEmpty)
            {
                string upToDate = "DBT is up to date.";
                if (plan.skipped.Count > 0)
                    upToDate += "\n\nNot changed (" + plan.skipped.Count + "):\n  - " + string.Join("\n  - ", plan.skipped.ToArray());
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, upToDate, "OK");
                UpdateMigrateButtons();
                return;
            }

            // The window shows counts (a long avatar has one line per toggle); the full list goes to the Console.
            Debug.Log("Toggle Tweak: Sync DBT plan\n" + plan.ToText());
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, FitDialog("Sync DBT now?\n\n" + plan.ToSummaryText() + "\n\nCtrl+Z undoes it."), "Apply plan", "Cancel"))
                return;

            RunDbtSync(plan);
        }

        // Runs a checked plan (backup, one Undo group), refreshes the window and shows the result.
        private void RunDbtSync(DbtSyncPlan plan)
        {
            bool ok = GameObjectToggleBuilder.ApplyDbtSyncPlan(projectData, avatarRoot, plan, out string message);

            RefreshOpenTab();
            UpdateMigrateButtons();

            ActionLog.Add("Sync DBT", message, ok ? ActionLevel.Ok : ActionLevel.Error);
            if (ok)
                Debug.Log("Toggle Tweak: " + message);
            EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, ok ? message + "\n\nCtrl+Z undoes it." : "DBT was not synced.\n\n" + message, "OK");
        }
    }
}

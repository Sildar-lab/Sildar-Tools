using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Colliders tab: the stat bar on top (now -> after the open Balance view's unchecked rows), a [Body colliders | Balance]
    // switch under it (only the open view is built and draws in the Scene view), then Add Body Colliders or the Balance group
    // (a grey suggestion count and, when there is one, "Apply all suggestions" for the whole avatar on its header; a By
    // PhysBone / By collider switch: one PhysBone -> its colliders, or one collider -> its PhysBones; the dropdowns show
    // "N to drop"). The two Balance views are in ComponentTweakWindowColliderHelper.cs.
    public partial class ComponentTweakWindow
    {
        // The old "Suggestions" group's key: a saved fold state stays.
        private const string BalanceFoldKey = "ColSuggestions";
        // Balance shows By collider (true) or By PhysBone (false, the default). Window field, not data.
        [SerializeField] private bool balanceByCollider;
        // The tab shows Balance (true) or Add Body Colliders (false, the default): the [Body colliders | Balance] switch
        // under the stat bar. Window field, not data.
        [SerializeField] private bool collidersBalanceView;
        // Every suggestion of the whole avatar (ColliderHelper.AllSuggestions), counted once per refill: the Balance
        // header and the "N to drop" of the Balance dropdowns read it.
        [NonSerialized] private List<CleanFinding> allSuggestions = new List<CleanFinding>();
        [NonSerialized] private ScrollView collidersScroll;
        [NonSerialized] private VisualElement collidersStatHost;
        [NonSerialized] private Button applyAllSuggestionsButton;
        // A failed action of this tab (red, on top until the next one). Results that worked are in the stat boxes and the
        // Settings log only.
        [NonSerialized] private string collidersMessage;

        private VisualElement BuildCollidersTab()
        {
            // No title row; Apply all suggestions is on the header of the Balance group (FillCollidersBody).
            var area = MakeTabArea();
            applyAllSuggestionsButton = ToggleTweakUi.MakeSmallButton("Apply all suggestions",
                "Remove every suggested collider from the PhysBone lists. The colliders stay.", ApplyAllSuggestions);
            ToggleTweakStyle.StyleColorBold(applyAllSuggestionsButton, ToggleTweakStyle.Red, Color.white);
            applyAllSuggestionsButton.SetEnabled(false);

            collidersStatHost = new VisualElement();
            collidersStatHost.style.flexShrink = 0;
            area.Add(collidersStatHost);

            collidersScroll = new ScrollView(ScrollViewMode.Vertical);
            collidersScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            collidersScroll.style.flexGrow = 1;
            collidersScroll.style.flexShrink = 1;
            area.Add(collidersScroll);

            // The tab is not in the window yet, so a scan here can't refresh it (RefreshColliders): fill it ourselves.
            ScanIfNeeded();
            FillCollidersBody();
            return area;
        }

        // After a scan: redraw the Colliders tab if it is open.
        private void RefreshColliders()
        {
            if (collidersScroll != null && collidersScroll.panel != null)
                FillCollidersBody();
        }

        private void FillCollidersBody()
        {
            if (collidersScroll == null)
                return;
            Vector2 offset = collidersScroll.scrollOffset;
            VisualElement body = collidersScroll.contentContainer;
            body.Clear();
            if (collidersStatHost != null)
                collidersStatHost.Clear();
            UpdateApplyAllButton();

            if (avatarRoot == null || scan == null)
            {
                helperAnalysis = null;
                if (avatarRoot != null && EditorApplication.isPlayingOrWillChangePlaymode)
                    body.Add(new HelpBox("Paused in Play mode.", HelpBoxMessageType.Info));
                else
                    body.Add(MakeNoAvatarBox("No avatar chosen yet. Click Change... in the bar above."));
                return;
            }

            if (!string.IsNullOrEmpty(collidersMessage))
            {
                Label message = ToggleTweakUi.MakeLabel(collidersMessage, ToggleTweakStyle.Red, FontStyle.Bold, wrap: true);
                message.style.marginBottom = 2;
                body.Add(message);
            }

            // Only the open view is built: Add Body Colliders, or the Balance group (the switch is under the stat bar).
            helperAnalysis = null;
            bool balanceOpen = collidersBalanceView && !cleanFolded.Contains(BalanceFoldKey);
            if (!collidersBalanceView)
            {
                AddBodyColliders(body);
                SceneView.RepaintAll(); // the Balance Scene drawing stops
            }
            else
            {
                // The Balance group: a grey count on its header, and Apply all suggestions only when there is one.
                VisualElement groupBar = MakeSectionHeader(cleanFolded, BalanceFoldKey, "Balance",
                    "Drop colliders a PhysBone can't reach or doesn't need, by PhysBone or by collider.",
                    ToggleTweakStyle.Green, BalanceNote(allSuggestions.Count), FillCollidersBody);
                if (allSuggestions.Count > 0)
                    groupBar.Add(applyAllSuggestionsButton);
                body.Add(groupBar);
                if (!balanceOpen)
                    SceneView.RepaintAll();
                else
                {
                    var inner = new VisualElement();
                    inner.style.marginLeft = 10;
                    inner.Add(MakeBalanceSwitch());
                    if (balanceByCollider)
                    {
                        AddColliderUsers(inner);
                        SceneView.RepaintAll(); // the By PhysBone Scene drawing stops
                    }
                    else
                        AddColliderHelper(inner);
                    body.Add(inner);
                }
            }

            // The stat boxes: now, and after the unchecked rows of the open view (built last, so the drops are known).
            var drops = new List<CleanFinding>();
            if (helperAnalysis != null && helperAnalysis.pb != null && helperAnalysis.pb.component != null)
                foreach (VRCPhysBoneColliderBase c in helperDrop)
                    if (c != null)
                        drops.Add(new CleanFinding { rule = CleanRule.RedundantCollider, pb = helperAnalysis.pb.component, collider = c });
            if (balanceOpen && balanceByCollider && usersCollider != null && usersDropFor == usersCollider)
                foreach (VRCPhysBoneBase pb in usersDrop)
                    if (pb != null)
                        drops.Add(new CleanFinding { rule = CleanRule.RedundantCollider, pb = pb, collider = usersCollider });
            if (collidersStatHost != null)
            {
                collidersStatHost.Add(MakeStatBar(PredictClean(drops),
                    drops.Count > 0 ? "After: without the " + CleanFinder.Count(drops.Count, "unchecked row", "unchecked rows") +
                                      " in Balance." : null));
                collidersStatHost.Add(MakeCollidersViewSwitch());
            }
            collidersScroll.schedule.Execute(() => collidersScroll.scrollOffset = offset);
        }

        // The grey note on the Balance header: how many suggestions the whole avatar has.
        internal static string BalanceNote(int suggestions)
        {
            return suggestions == 0 ? "nothing to drop" : CleanFinder.Count(suggestions, "suggestion", "suggestions");
        }

        // [Body colliders | Balance] under the stat bar: a view switch (ToggleTweakUi.MakeViewSwitch), the open view green.
        // A switch starts the new view at its top, and ends body Edit Mode (its slider steps become one Undo step).
        private VisualElement MakeCollidersViewSwitch()
        {
            VisualElement row = ToggleTweakUi.MakeViewSwitch(new[] { "Body colliders", "Balance" },
                new[] { "Make one collider per body part and pick the chains that use them.", "Drop colliders a PhysBone can't reach or doesn't need." },
                collidersBalanceView ? 1 : 0, pick =>
                {
                    if (collidersBalanceView == (pick == 1))
                        return;
                    EndBodyEditIfOpen();
                    collidersBalanceView = pick == 1;
                    if (collidersScroll != null)
                        collidersScroll.scrollOffset = Vector2.zero;
                    FillCollidersBody();
                });
            row.style.marginTop = 4;
            row.style.marginBottom = 2;
            row[0].name = "CollidersBodyView";
            row[1].name = "CollidersBalanceView";
            return row;
        }

        // The By PhysBone / By collider switch: a view switch (ToggleTweakUi.MakeViewSwitch), the open view green.
        private VisualElement MakeBalanceSwitch()
        {
            VisualElement row = ToggleTweakUi.MakeViewSwitch(new[] { "By PhysBone", "By collider" },
                new[] { "Pick one PhysBone and drop the colliders it can't reach.", "Pick one collider and drop it from chains that can't reach it." },
                balanceByCollider ? 1 : 0, pick =>
                {
                    if (balanceByCollider == (pick == 1))
                        return;
                    balanceByCollider = pick == 1;
                    FillCollidersBody();
                });
            row.style.marginTop = 4;
            row[0].name = "BalanceByPhysBone";
            row[1].name = "BalanceByCollider";
            return row;
        }

        // The top button: how many suggestions the whole avatar has, and what removing them all would give.
        private void UpdateApplyAllButton()
        {
            if (applyAllSuggestionsButton == null)
                return;
            List<CleanFinding> all = scan != null && avatarRoot != null ? ColliderHelper.AllSuggestions(scan) : new List<CleanFinding>();
            allSuggestions = all;
            applyAllSuggestionsButton.text = "Apply all suggestions (" + all.Count + ")";
            applyAllSuggestionsButton.SetEnabled(all.Count > 0 && !EditorApplication.isPlayingOrWillChangePlaymode);
            if (all.Count == 0)
            {
                applyAllSuggestionsButton.tooltip = "Nothing to remove. Toggled chains are never included.";
                return;
            }
            int[] now = StatsOf(scan), after = PredictClean(all);
            applyAllSuggestionsButton.tooltip = "Remove every suggested collider from the PhysBone lists. The colliders stay.\nCollision checks " + now[3] + " -> " + after[3] + ".";
        }

        private void ApplyAllSuggestions()
        {
            if (avatarRoot == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            EndBodyEditIfOpen();
            RunScan(false); // The suggestions must match the avatar as it is now.
            List<CleanFinding> all = ColliderHelper.AllSuggestions(scan);
            if (all.Count == 0)
                return;
            var pbs = new HashSet<Component>();
            foreach (CleanFinding f in all)
                pbs.Add(f.pb);
            int[] before = StatsOf(scan), predicted = PredictClean(all);
            if (!EditorUtility.DisplayDialog(DialogTitle,
                    "Remove " + CleanFinder.Count(all.Count, "suggested collider", "suggested colliders") + " from the lists of " +
                    CleanFinder.Count(pbs.Count, "PhysBone", "PhysBones") + "? The colliders stay.\n\nStats: " +
                    string.Join(" / ", Array.ConvertAll(before, x => x.ToString())) + " -> " + string.Join(" / ", Array.ConvertAll(predicted, x => x.ToString())) +
                    "\n\nCtrl+Z undoes it." + PrefabNote(), "Apply", "Cancel"))
                return;

            string summary = "Apply all suggestions: " + CleanFinder.Count(all.Count, "collider", "colliders") + " removed from " +
                             CleanFinder.Count(pbs.Count, "list", "lists");
            Cleaner.Result r = Cleaner.Apply(avatarRoot, all, projectData, summary);
            if (r.error != null)
            {
                collidersMessage = "Apply all suggestions failed and was undone: " + r.error;
                ActionLog.Add("Apply all suggestions", "Failed: " + r.error, ActionLevel.Error);
                RunScan(false);
                return;
            }
            helperDropFor = null;
            usersDropFor = null;
            RunScan(false);
            string change = StatsChange(before, scan != null ? StatsOf(scan) : before);
            NoteStatsInLastReport(change);
            ActionLog.Add("Apply all suggestions", summary + "; " + change, ActionLevel.Ok);
            collidersMessage = null;
            FillCollidersBody();
        }
    }
}

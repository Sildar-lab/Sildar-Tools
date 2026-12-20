using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Colliders tab: "Add Body Colliders" (plans/ct-body-colliders.md, never in git, phases P1 - P4; Boobs / Butt parts 2026-11-16). Body mesh, Size and "Same left and right",
    // then Measure fits one sphere or capsule per body part (BodyFit) and lists them; Preview draws them in the Scene view.
    // Nothing is measured before Measure (the tab stays fast). P2: the old colliders on the ticked parts (BodyColliderPlanner)
    // and "Make N body colliders" (BodyColliderMaker, one Undo step). P3: the chains pick list (which PhysBones get them; one region at a time).
    // P4: the Floor column (a plane at the avatar root, never on by default) and "Ignore shrink blendshapes".
    public partial class ComponentTweakWindow
    {
        private const string BodyFoldKey = "BodyColliders";

        // Window state only (not data); OutputDump resets these for its fixed-state dump.
        [NonSerialized] private BodyFitResult bodyFit;
        [NonSerialized] private GameObject bodyFitAvatar;
        // Empty = auto; else the chosen meshes. The renderers, not paths: two same-named siblings stay apart.
        [NonSerialized] private List<SkinnedMeshRenderer> bodyMeshes = new List<SkinnedMeshRenderer>();
        [NonSerialized] private ScanResult bodyFitScan;       // the scan of the last measure (a new scan measures again)
        private const float BodyCaptionWidth = 72f;
        [NonSerialized] private bool bodySame = true;
        [NonSerialized] private bool bodyNoShrink;            // measure as if the 'shrink' blendshapes were 0
        [NonSerialized] private bool bodyShowScene;
        [NonSerialized] private readonly HashSet<BodyPart> bodyTicked = new HashSet<BodyPart>();
        [NonSerialized] private IVisualElementScheduledItem bodyRemeasure;
        // Old colliders whose tick the user changed from the default (P2), and the plan of the last fill (for the preview).
        [NonSerialized] private readonly HashSet<VRCPhysBoneColliderBase> bodyFlipped = new HashSet<VRCPhysBoneColliderBase>();
        [NonSerialized] private BodyColliderPlan bodyPlan;
        // The plan with every measured part ticked: who would use each part (the part rows, Reachable parts).
        [NonSerialized] private BodyColliderPlan bodyAllPlan;
        // P3 chains table: the cells the user set (chain -> region -> on); a cell set back to its default is removed.
        [NonSerialized] private readonly Dictionary<VRCPhysBoneBase, Dictionary<string, bool>> bodyCells =
            new Dictionary<VRCPhysBoneBase, Dictionary<string, bool>>();
        private const string BodyChainsOpenKey = "BodyChainsOpen\n"; // + group: in cleanFolded = OPEN (groups start folded)
        // The region the chains pick list shows (null = the first region with a chain).
        [NonSerialized] private string bodyChainRegion;
        // Hand edit (Edit / Lock on a part row): the parts of the row being edited (empty = none) and the Undo group its
        // slider steps collapse into on Lock. The edits themselves live in projectData.bodyEdits.
        [NonSerialized] private readonly HashSet<BodyPart> bodyEditParts = new HashSet<BodyPart>();
        [NonSerialized] private int bodyEditGroup = -1;

        private void AddBodyColliders(VisualElement body)
        {
            body.Add(MakeSectionHeader(cleanFolded, BodyFoldKey, "Add Body Colliders",
                "One collider per body part, fitted to the body mesh. Make replaces the old ones on the checked parts.",
                ToggleTweakStyle.Green, "from the body mesh", FillCollidersBody));
            bodyPlan = null;
            bodyAllPlan = null;
            if (bodyFitAvatar != avatarRoot)
            {
                bodyFit = null;
                bodyMeshes.Clear();
                bodyNoShrink = false;
                bodyTicked.Clear();
                bodyFlipped.Clear();
                bodyCells.Clear();
                bodyChainRegion = null;
                CloseBodyEdit(); // edit mode ends with the avatar (its slider steps become one Undo step)
                bodyFitAvatar = avatarRoot;
            }
            if (cleanFolded.Contains(BodyFoldKey))
                return;

            Animator animator = avatarRoot.GetComponent<Animator>();
            if (animator == null || !animator.isHuman)
            {
                body.Add(ToggleTweakUi.MakeLabel("Not Humanoid: body colliders need the Humanoid rig.", ToggleTweakStyle.WarningText, wrap: true, marginTop: 2));
                return;
            }

            // Measured on its own (fast: 10-60 ms) when the section shows, for a new avatar and after every scan (an edit of the
            // avatar); the user then edits the meshes, size and ticks.
            if (!EditorApplication.isPlayingOrWillChangePlaymode && (bodyFit == null || bodyFitScan != scan))
                RunBodyFit();

            // Row 1: the measured meshes (auto or the user's) and Choose.
            VisualElement meshRow = MakeBodyMeshRow();

            // Reachable parts, Preview and Make sit on a bar right above the part list (added below; the plan is built here, so Make knows
            // its count). ADR 2026-11-20-ct-main-action-below-list.
            bool fitOk = bodyFit != null && bodyFit.error == null;
            VisualElement partsBar = null;
            List<OldBodyCollider> replaced = null;
            List<FitPart> make = null;
            if (fitOk)
            {
                Dictionary<Transform, HumanBodyBones> human = BodyFit.HumanBones(avatarRoot);
                bodyPlan = BodyColliderPlanner.Build(scan, bodyFit, bodyTicked, SafetyChecks.For(scan), human, BodyFit.ChainRoots(avatarRoot, human), projectData, bodyCells);
                bodyAllPlan = BuildAllBodyPlan(human);
                replaced = BodyColliderPlanner.Chosen(bodyPlan, bodyFlipped);
                make = BodyColliderPlanner.PartsToMake(bodyPlan, replaced);
                partsBar = MakeBodyPartsBar(replaced, make);
            }
            body.Add(meshRow);

            // Row 2: Same left and right. (The global Size slider is gone, dcain 2026-11-16: each part has its own Size
            // in Edit Mode. Rescan in the header measures again.)
            VisualElement row = MakeBodySameRow();
            body.Add(row);

            if (bodyFit == null)
            {
                SceneView.RepaintAll();
                return;
            }
            if (!fitOk)
            {
                body.Add(ToggleTweakUi.MakeLabel(bodyFit.error, ToggleTweakStyle.WarningText, wrap: true, marginTop: 2));
                return;
            }
            foreach (string w in bodyFit.warnings)
                body.Add(ToggleTweakUi.MakeLabel(w, ToggleTweakStyle.NoteText, wrap: true, marginTop: 2));
            body.Add(partsBar);
            AddBodyPartGroups(body);

            Label oldTitle = ToggleTweakUi.MakeLabel(bodyPlan.old.Count == 0 ? "Old colliders on these parts: none."
                : "Old colliders on these parts (" + bodyPlan.old.Count + "):", ToggleTweakStyle.LightGrey, FontStyle.Bold, marginTop: 4);
            body.Add(oldTitle);
            AddOldBodyGroups(body, replaced);
            var notMade = new List<string>();
            foreach (FitPart fp in bodyFit.parts)
                if (fp.ok && bodyTicked.Contains(fp.part) && !make.Contains(fp))
                    notMade.Add(fp.name);
            if (notMade.Count > 0)
                body.Add(ToggleTweakUi.MakeLabel("Not made (no PhysBone uses them): " + string.Join(", ", notMade.ToArray()) + ".",
                    ToggleTweakStyle.Grey, wrap: true, marginTop: 2));
            AddBodyChains(body, replaced);
            SceneView.RepaintAll();
        }

        // Row 1 of Add Body Colliders: the measured meshes (auto or the user's) and Choose.
        private VisualElement MakeBodyMeshRow()
        {
            var meshRow = new VisualElement();
            meshRow.style.flexDirection = FlexDirection.Row;
            meshRow.style.alignItems = Align.Center;
            meshRow.style.flexWrap = Wrap.Wrap;
            meshRow.style.marginTop = 4;
            Label meshCaption = ToggleTweakUi.MakeLabel("Body mesh");
            meshCaption.style.width = BodyCaptionWidth;
            meshCaption.style.flexShrink = 0;
            meshRow.Add(meshCaption);
            Label meshValue = ToggleTweakUi.MakeLabel((bodyMeshes.Count == 0 ? "Auto: " : "") + BodyMeshText(), null, FontStyle.Bold);
            meshValue.style.flexShrink = 1;
            meshValue.style.whiteSpace = WhiteSpace.Normal;
            meshValue.tooltip = "The meshes measured. Auto picks the body mesh and the face.";
            meshRow.Add(meshValue);
            Button choose = ToggleTweakUi.MakeSmallButton("Choose...", "Pick one or more meshes to measure.", ShowBodyMeshMenu, 8f);
            choose.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
            meshRow.Add(choose);
            return meshRow;
        }

        // Reachable parts, Preview and Make: the bar right above the part list.
        private VisualElement MakeBodyPartsBar(List<OldBodyCollider> replaced, List<FitPart> make)
        {
            var partsBar = new VisualElement();
            partsBar.style.flexDirection = FlexDirection.Row;
            partsBar.style.alignItems = Align.Center;
            partsBar.style.flexWrap = Wrap.Wrap;
            partsBar.style.marginTop = 4;
            Button auto = ToggleTweakUi.MakeSmallButton("Reachable parts",
                "Check only the parts a PhysBone can reach. Those PhysBones get the new collider.", AutoBodyParts, 0f);
            auto.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
            partsBar.Add(auto);
            Button preview = ToggleTweakUi.MakePreviewButton();
            preview.tooltip = "Show in the Scene view: new green, replaced red, kept grey.";
            preview.style.marginLeft = 8;
            preview.clicked += () =>
            {
                bodyShowScene = !bodyShowScene;
                SceneView.RepaintAll();
                FillCollidersBody();
            };
            ToggleTweakUi.StylePreviewButton(preview, bodyShowScene);
            partsBar.Add(preview);
            // Parts whose collider is already what Make would give do not count (nothing to do for them).
            List<FitPart> change = BodyColliderPlanner.PartsToChange(bodyPlan, replaced);
            int toChange = change.Count;
            // Nothing new is created, only PhysBone lists change: "Update".
            bool listsOnly = toChange > 0 && change.TrueForAll(fp => BodyColliderPlanner.Existing(bodyPlan, replaced, fp) != null);
            Button makeButton = ToggleTweakUi.MakeSmallButton(toChange == 0 && make.Count > 0 ? "Up to date"
                    : (listsOnly ? "Update " : "Make ") + CleanFinder.Count(toChange, "collider", "colliders"),
                MakeButtonTip(toChange, make.Count, listsOnly, EditorApplication.isPlayingOrWillChangePlaymode), MakeBodyColliders, 4f);
            ToggleTweakStyle.StyleColorBold(makeButton, ToggleTweakStyle.Red, Color.white);
            makeButton.SetEnabled(toChange > 0 && !EditorApplication.isPlayingOrWillChangePlaymode);
            partsBar.Add(makeButton);
            return partsBar;
        }

        // Row 2 of Add Body Colliders: Same left and right (and Ignore shrink blendshapes when a mesh has them on).
        private VisualElement MakeBodySameRow()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = 2;
            Toggle same = ToggleTweakUi.MakeLabeledCheck("Same left and right", bodySame, "Left and right get the same size.");
            same.style.marginLeft = 0;
            same.RegisterValueChangedCallback(evt =>
            {
                bodySame = evt.newValue;
                MeasureBody();
            });
            row.Add(same);
            // Only when a measured mesh has 'shrink' blendshapes on (they hide the body under clothes).
            if (bodyFit != null && bodyFit.shrinkOn)
            {
                Toggle noShrink = ToggleTweakUi.MakeLabeledCheck("Ignore shrink blendshapes", bodyNoShrink,
                    "Measure the body with its 'shrink' blendshapes at 0. Off: as it looks now. The avatar is not changed.");
                noShrink.style.marginLeft = 12;
                noShrink.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
                noShrink.RegisterValueChangedCallback(evt =>
                {
                    bodyNoShrink = evt.newValue;
                    MeasureBody();
                });
                row.Add(noShrink);
            }
            return row;
        }

        // The part rows by body region (Head / Torso / Arms / Legs / Floor). With "Same left and right" a left / right pair is
        // one row. A region with 2+ rows gets a foldable header (Boobs / Butt are rows of Torso) with a tick for the whole region (fold keys in cleanFolded,
        // open by default).
        private void AddBodyPartGroups(VisualElement body)
        {
            var shown = bodyFit.parts.FindAll(fp => fp.bone != null); // a part the rig has no bone for (often the upper chest) is not shown
            foreach (string region in BodyFit.ListRegions)
            {
                var rows = new List<List<FitPart>>();
                var done = new HashSet<FitPart>();
                foreach (FitPart fp in shown)
                {
                    if (BodyFit.ListRegionOf(fp.part) != region || done.Contains(fp))
                        continue;
                    BodyPart m = BodyFit.Mirror(fp.part);
                    FitPart twin = bodySame && m != fp.part ? shown.Find(x => x.part == m) : null;
                    var row = new List<FitPart> { fp };
                    if (twin != null)
                        row.Add(twin);
                    done.UnionWith(row);
                    rows.Add(row);
                }
                if (rows.Count == 0)
                    continue;
                if (rows.Count == 1)
                {
                    body.Add(MakeBodyPartRow(rows[0], 0));
                    continue;
                }
                var parts = new List<FitPart>(done);
                var ok = parts.FindAll(fp => fp.ok);
                var users = new HashSet<PhysBoneInfo>();
                foreach (FitPart fp in parts)
                    users.UnionWith(BodyUsers(fp));
                string key = BodyFoldKey + "\n" + region;
                body.Add(MakeBodyGroupHeader(key, region,
                    ok.FindAll(fp => bodyTicked.Contains(fp.part)).Count + " of " + ok.Count + " · " +
                    (users.Count == 0 ? "no users" : "used by " + users.Count),
                    ok.FindAll(fp => bodyTicked.Contains(fp.part)).Count, ok.Count, on =>
                    {
                        foreach (FitPart fp in ok)
                            if (on) bodyTicked.Add(fp.part);
                            else bodyTicked.Remove(fp.part);
                        FillCollidersBody();
                    }));
                if (!cleanFolded.Contains(key))
                    foreach (List<FitPart> row in rows)
                        body.Add(MakeBodyPartRow(row, 1));
            }
        }

        // A region bar inside Body colliders: fold arrow, a tick for the whole region (mixed when some are checked), the
        // region name and its totals. A click outside the tick folds or opens it.
        // Pick list indents (STYLE.md "Pick lists"), only from the shared numbers: the region bars (and the chain group
        // bars) are a list under the "Add Body Colliders" bar, so they start at BarContentX (BodyBarLeft). The rows are pick
        // rows (MakeNamedPickRow) that start where a region bar's content starts (BodyListLeft); level BodyRowLevel is a row
        // without a group (its box under the region boxes), a child row is one level more (its box under the region's name).
        private const float BodyBarLeft = BarContentX;
        private const float BodyListLeft = BodyBarLeft + BarContentX;
        private const int BodyRowLevel = 1;

        private VisualElement MakeBodyGroupHeader(string foldKey, string title, string note, int on, int total, Action<bool> setAll)
        {
            bool folded = cleanFolded.Contains(foldKey);
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.marginTop = 2;
            bar.style.height = TreeRowHeight - 2;
            ToggleTweakUi.StyleSectionBar(bar, ToggleTweakStyle.Grey);
            bar.style.paddingTop = 0;
            bar.style.paddingBottom = 0;
            bar.style.marginLeft = BodyBarLeft;
            bar.Add(MakeFoldGlyph(folded));
            // Pick list (STYLE.md): fold, box, name.
            Toggle tick = ToggleTweakUi.MakePickBox(false);
            tick.tooltip = "Check or uncheck the whole " + title.ToLowerInvariant() + ".";
            ToggleTweakUi.SetGroupBox(tick, on, total);
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                tick.SetEnabled(false);
            ToggleTweakUi.OnGroupBox(tick, setAll);
            bar.Add(tick);
            Label name = ToggleTweakUi.MakeLabel(title);
            name.style.flexGrow = 1;
            bar.Add(name);
            bar.Add(ToggleTweakUi.MakeLabel(note, ToggleTweakStyle.Grey, marginRight: 6));
            bar.RegisterCallback<ClickEvent>(evt =>
            {
                var target = evt.target as VisualElement;
                if (target != null && (target == tick || tick.Contains(target)))
                    return;
                if (!cleanFolded.Remove(foldKey))
                    cleanFolded.Add(foldKey);
                FillCollidersBody();
            });
            return bar;
        }

        private void MakeBodyColliders()
        {
            if (avatarRoot == null || bodyFit == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            EndBodyEditIfOpen();
            RunScan(false); // The plan must match the avatar as it is now.
            if (scan == null)
                return;
            Dictionary<Transform, HumanBodyBones> human = BodyFit.HumanBones(avatarRoot);
            BodyColliderPlan plan = BodyColliderPlanner.Build(scan, bodyFit, bodyTicked, SafetyChecks.For(scan), human, BodyFit.ChainRoots(avatarRoot, human), projectData, bodyCells);
            List<OldBodyCollider> chosen = BodyColliderPlanner.Chosen(plan, bodyFlipped);
            List<FitPart> make = BodyColliderPlanner.PartsToMake(plan, chosen);
            if (make.Count == 0 || BodyColliderPlanner.PartsToChange(plan, chosen).Count == 0)
            {
                FillCollidersBody();
                return;
            }
            int[] before = StatsOf(scan);
            int[] baseLine = CleanFinder.Preview(scan, null), changed = BodyColliderPlanner.Preview(scan, plan, chosen);
            var predicted = new int[4];
            for (int i = 0; i < 4; i++)
                predicted[i] = before[i] - (baseLine[i] - changed[i]);
            int kept = plan.old.Count - chosen.Count;
            int forAddons = chosen.FindAll(o => o.addonUsers > 0).Count;
            string rankLines = RankChangeLines(new[] { scan.rankComponents, scan.rankTransforms, scan.rankColliders, scan.rankChecks }, predicted);
            var names = new List<string>();
            int added = 0, dropped = 0;
            // The PhysBones whose list grows: one list can get several new colliders (audit C6: "55 lists" on 40 PhysBones).
            var grown = new HashSet<PhysBoneInfo>();
            foreach (FitPart fp in make)
            {
                names.Add(fp.part == BodyPart.Floor && plan.floor != null ? fp.name + " (already there, used again)" : fp.name);
                // A list gets a new one unless it already lists a replaced collider of that part (that one is re-pointed).
                foreach (PhysBoneInfo u in BodyColliderPlanner.Users(plan, chosen, fp.part))
                    if (!chosen.Exists(o => o.fit.part == fp.part && o.col.users.Contains(u)))
                    {
                        added++;
                        grown.Add(u);
                    }
            }
            foreach (OldBodyCollider o in chosen)
                foreach (PhysBoneInfo u in o.col.users)
                    if (plan.editable.Contains(u.component) && !BodyColliderPlanner.IsOn(plan, chosen, u, BodyFit.RegionOf(o.fit.part)))
                        dropped++;
            if (!EditorUtility.DisplayDialog(DialogTitle,
                    "Make " + CleanFinder.Count(make.Count, "body collider", "body colliders") + " (" + string.Join(", ", names.ToArray()) + ")" +
                    " and replace " + CleanFinder.Count(chosen.Count, "old collider", "old colliders") + "?" +
                    (added > 0 ? "\n" + CleanFinder.Count(added, "new collider entry", "new collider entries") + " in the lists of " +
                                 CleanFinder.Count(grown.Count, "PhysBone", "PhysBones") + " (chains table)." : "") +
                    (dropped > 0 ? "\n" + CleanFinder.Count(dropped, "list entry", "list entries") + " of old colliders removed (unchecked in the chains table)." : "") +
                    (kept > 0 ? "\n" + CleanFinder.Count(kept, "old collider stays", "old colliders stay") + " (kept or blocked)." : "") +
                    (forAddons > 0 ? "\n" + CleanFinder.Count(forAddons, "replaced collider also stays", "replaced colliders also stay") +
                                     " for add-on PhysBones." : "") +
                    "\n\nStats: " + string.Join(" / ", Array.ConvertAll(before, x => x.ToString())) +
                    " -> " + string.Join(" / ", Array.ConvertAll(predicted, x => x.ToString())) +
                    rankLines +
                    "\n\nCtrl+Z undoes it." + PrefabNote(), "Make", "Cancel"))
                return;

            string summary = "Make body colliders: " + CleanFinder.Count(make.Count, "collider", "colliders") + " made, " +
                             CleanFinder.Count(chosen.Count, "old one", "old ones") + " replaced";
            Cleaner.Result r = BodyColliderMaker.Apply(avatarRoot, plan, chosen, projectData, summary);
            if (r.error != null)
            {
                collidersMessage = "Make body colliders failed and was undone: " + r.error;
                ActionLog.Add("Make body colliders", "Failed: " + r.error, ActionLevel.Error);
                EditorUtility.DisplayDialog(DialogTitle, "Make body colliders failed and nothing was changed.\n\n" + r.error, "OK");
                RunScan(false);
                return;
            }
            bodyFlipped.Clear();
            bodyCells.Clear();
            RunScan(false);
            string change = StatsChange(before, scan != null ? StatsOf(scan) : predicted);
            NoteStatsInLastReport(change);
            ActionLog.Add("Make body colliders", summary + "; " + change, ActionLevel.Ok);
            collidersMessage = summary + ". " + change + ".";
            FillCollidersBody();
        }

        // Make dialog: one line per stat whose SDK rank changes ("Collision check rank: Poor -> Very Poor (worse)"), in the
        // stat order of StatsOf; "" when none changes. now: the ranks of the scan; predicted: the four stats after Make.
        // Every rank, not only the colliders': new colliders add checks, and that drop was not named (audit C2, Brie: 307 -> 1024).
        internal static string RankChangeLines(VRC.SDKBase.Validation.Performance.PerformanceRating[] now, int[] predicted)
        {
            string[] names = { "PhysBone", "Transform", "Collider", "Collision check" };
            string text = "";
            for (int i = 0; i < 4; i++)
            {
                string before = AvatarScanner.RankName(now[i]);
                var after = AvatarScanner.RankFor(i, predicted[i]);
                if (before.Length == 0 || after == now[i])
                    continue;
                string afterName = AvatarScanner.RankName(after);
                text += "\n" + names[i] + " rank: " + before + " -> " + (afterName.Length > 0 ? afterName : "?") +
                        (afterName.Length > 0 && after > now[i] ? " (worse)" : "");
            }
            return text;
        }

        private BodyColliderPlan BuildAllBodyPlan(Dictionary<Transform, HumanBodyBones> human)
        {
            var all = new HashSet<BodyPart>();
            foreach (FitPart fp in bodyFit.parts)
                if (fp.ok)
                    all.Add(fp.part);
            return BodyColliderPlanner.Build(scan, bodyFit, all, SafetyChecks.For(scan), human, BodyFit.ChainRoots(avatarRoot, human), projectData, bodyCells);
        }

        // Reachable parts: the parts some PhysBone would use (a replaced old collider it lists, or a part its kind of chain wants and can
        // reach) are checked, the others unchecked.
        private void AutoBodyParts()
        {
            if (avatarRoot == null || scan == null || bodyFit == null || bodyFit.error != null)
                return;
            BodyColliderPlan all = BuildAllBodyPlan(BodyFit.HumanBones(avatarRoot));
            bodyTicked.Clear();
            foreach (FitPart fp in BodyColliderPlanner.PartsToMake(all, BodyColliderPlanner.Chosen(all, bodyFlipped)))
                bodyTicked.Add(fp.part);
            FillCollidersBody();
        }

        // "used by Skirt_Root, Tail +2" (the full list in the tooltip), or "no PhysBone uses it".
        // A pair row lists the users of both sides once.
        private string BodyUsersText(List<FitPart> fps, out string tooltip)
        {
            tooltip = "";
            if (bodyAllPlan == null || !fps.Exists(fp => fp.ok))
                return null;
            var users = new List<PhysBoneInfo>();
            foreach (FitPart fp in fps)
                foreach (PhysBoneInfo u in BodyUsers(fp))
                    if (!users.Contains(u))
                        users.Add(u);
            if (users.Count == 0)
                return "no PhysBone uses it";
            List<string> names = users.ConvertAll(u => u.DisplayName);
            tooltip = "Used by: " + string.Join(", ", names.ToArray());
            return "used by " + string.Join(", ", names.GetRange(0, Math.Min(2, names.Count)).ToArray()) +
                   (names.Count > 2 ? " +" + (names.Count - 2) : "");
        }

        // The PhysBones that would use this part (with every part ticked; the floor: the chains checked in the table); none
        // for a part not measured.
        private List<PhysBoneInfo> BodyUsers(FitPart fp)
        {
            if (bodyAllPlan == null || !fp.ok)
                return new List<PhysBoneInfo>();
            return BodyColliderPlanner.Users(bodyAllPlan, BodyColliderPlanner.Chosen(bodyAllPlan, bodyFlipped), fp.part);
        }

        private void MeasureBody()
        {
            RunBodyFit();
            FillCollidersBody();
        }

        // Measures (no UI rebuild). The first measure of an avatar ticks the default parts; later ones keep the user's ticks.
        private void RunBodyFit()
        {
            if (avatarRoot == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            var chosen = new List<SkinnedMeshRenderer>();
            foreach (SkinnedMeshRenderer smr in bodyMeshes)
                if (smr != null && smr.transform.IsChildOf(avatarRoot.transform))
                    chosen.Add(smr);
            bool first = bodyFit == null || bodyFitAvatar != avatarRoot;
            bodyFit = BodyFit.Measure(avatarRoot, chosen, 1f, bodySame, bodyNoShrink, BodyEdits());
            bodyFitAvatar = avatarRoot;
            bodyFitScan = scan;
            if (first)
            {
                bodyTicked.Clear();
                foreach (FitPart fp in bodyFit.parts)
                    if (fp.defaultOn)
                        bodyTicked.Add(fp.part);
            }
        }

        // "Body_base, Body (head)": the measured meshes; a mesh other than the body mesh lists the parts it gave.
        private string BodyMeshText()
        {
            if (bodyFit == null || bodyFit.error != null || bodyFit.used.Count == 0)
                return bodyMeshes.Count == 0 ? "not measured"
                    : string.Join(", ", bodyMeshes.FindAll(m => m != null).ConvertAll(m => m.name + TwinSuffix(m)).ToArray());
            var parts = new List<string>();
            foreach (SkinnedMeshRenderer smr in bodyFit.used)
            {
                if (smr == bodyFit.mesh)
                {
                    parts.Insert(0, smr.name + TwinSuffix(smr));
                    continue;
                }
                var names = new List<string>();
                foreach (FitPart fp in bodyFit.parts)
                    if (fp.ok && fp.meshName == smr.name)
                        names.Add(fp.name.ToLowerInvariant());
                parts.Add(smr.name + TwinSuffix(smr) + " (" + string.Join(", ", names.ToArray()) + ")");
            }
            return string.Join(", ", parts.ToArray());
        }

        // " (2)", " (3)" for the 2nd, 3rd mesh with the same path, numbered like the Body mesh menu; "" for the first.
        private string TwinSuffix(SkinnedMeshRenderer smr)
        {
            if (smr == null || avatarRoot == null)
                return "";
            string path = Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(smr.transform, avatarRoot.transform);
            int count = 0;
            foreach (SkinnedMeshRenderer m in BodyFit.Meshes(avatarRoot))
            {
                if (Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(m.transform, avatarRoot.transform) == path)
                    count++;
                if (m == smr)
                    return count > 1 ? " (" + count + ")" : "";
            }
            return "";
        }

        // Auto, then every skinned mesh with a check: the chosen ones (in auto: the ones measured). A click switches to a
        // chosen list that starts from what is checked now.
        private void ShowBodyMeshMenu()
        {
            if (avatarRoot == null)
                return;
            var chosen = new List<SkinnedMeshRenderer>(bodyMeshes);
            bool auto = chosen.Count == 0;
            if (auto && bodyFit != null)
                chosen.AddRange(bodyFit.used);
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Auto (by name and body parts)"), auto, () =>
            {
                bodyMeshes.Clear();
                MeasureBody();
            });
            menu.AddSeparator("");
            var seen = new Dictionary<string, int>();   // same-named siblings get "(2)", "(3)" so the menu tells them apart
            foreach (SkinnedMeshRenderer smr in BodyFit.Meshes(avatarRoot))
            {
                string path = Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(smr.transform, avatarRoot.transform);
                seen.TryGetValue(path, out int count);
                seen[path] = ++count;
                bool on = chosen.Contains(smr);
                string label = path.Replace('/', '∕') + (count > 1 ? " (" + count + ")" : "")
                    + (smr.gameObject.activeInHierarchy && smr.enabled ? "" : "  (hidden)");
                SkinnedMeshRenderer item = smr;
                menu.AddItem(new GUIContent(label), on, () =>
                {
                    var next = new List<SkinnedMeshRenderer>(chosen);
                    if (on) next.Remove(item);
                    else next.Add(item);
                    bodyMeshes = next;
                    MeasureBody();
                });
            }
            menu.ShowAsContext();
        }

        // One part, or a left / right pair on one row ("Upper arm L/R": one tick for both, the users of both).
        private VisualElement MakeBodyPartRow(List<FitPart> fps, int level)
        {
            var wrap = new VisualElement();
            wrap.Add(MakeBodyPartLine(fps, level));
            if (fps.Exists(x => bodyEditParts.Contains(x.part)))
                wrap.Add(MakeBodyEditPanel(fps, level));
            return wrap;
        }

        private string BodyNote(FitPart fp)
        {
            if (!fp.ok)
                return fp.note ?? "";
            var parts = new List<string>();
            if (fp.vertices > 0)
                parts.Add(CleanFinder.Count(fp.vertices, "vertex", "vertices"));
            if (fp.twistMerged > 0)
                parts.Add("twist bones merged: " + fp.twistMerged);
            if (fp.meshName != null && bodyFit.mesh != null && fp.meshName != bodyFit.mesh.name)
                parts.Add("from " + fp.meshName);
            if (fp.note != null)
                parts.Add(fp.note);
            if (fp.warning != null)
                parts.Add(fp.warning);
            return string.Join(", ", parts.ToArray());
        }

        // Scene view (with the helper's drawing): the ticked fitted shapes in green.
        private void DrawBodyPreview()
        {
            if (!bodyShowScene || bodyFit == null || bodyFitAvatar != avatarRoot || cleanFolded.Contains(BodyFoldKey))
                return;
            foreach (FitPart fp in bodyFit.parts)
            {
                bool editing = bodyEditParts.Contains(fp.part);
                if (!fp.ok || fp.bone == null || (!bodyTicked.Contains(fp.part) && !editing))
                    continue;
                // The part being edited by hand: bright yellow, the others green.
                Handles.color = editing ? CtStyle.EditYellow : CtStyle.HandleOk;
                if (fp.shape == VRCPhysBoneColliderBase.ShapeType.Plane)
                {
                    Handles.DrawWireDisc(fp.bone.position, fp.bone.up, 0.3f);
                    Handles.Label(fp.bone.position, "  " + fp.name);
                    continue;
                }
                // Drawn from the bone as it is now (the avatar may have moved since Measure).
                Vector3 a, b;
                float r;
                BodyFit.Segment(fp, out a, out b, out r);
                ColliderHelper.DrawCapsule(a, b, r);
                Handles.Label((a + b) * 0.5f, "  " + fp.name);
            }
            // Old colliders: replaced red, kept / blocked grey.
            if (bodyPlan == null)
                return;
            List<OldBodyCollider> chosen = BodyColliderPlanner.Chosen(bodyPlan, bodyFlipped);
            foreach (OldBodyCollider o in bodyPlan.old)
            {
                VRCPhysBoneColliderBase c = o.col.component;
                Transform bone = c != null ? c.GetRootTransform() : null;
                if (bone == null)
                    continue;
                Vector3 a, b;
                float r;
                CleanFinder.Segment(c, bone, out a, out b, out r);
                Handles.color = chosen.Contains(o) ? CtStyle.HandleDrop : CtStyle.HandleIdle;
                ColliderHelper.DrawCapsule(a, b, r);
            }
        }
    }
}

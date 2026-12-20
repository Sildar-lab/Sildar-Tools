using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDKBase.Validation.Performance;

namespace Sildar.ComponentTweak.Editor
{
    // Avatar tab (Scan + Organize): the stat bar (the four PhysBone numbers of the VRChat Avatar Stats), the notes below it,
    // the body map and the list. The list is in ComponentTweakWindowTree.cs, the Organize buttons in ...Organize.cs.
    public partial class ComponentTweakWindow
    {
        // The last scan. Never saved: it is built again when the window opens.
        [NonSerialized] private ScanResult scan;
        // The scroll area of the Avatar tab. Its content is rebuilt on a rescan, so the scroll position stays.
        [NonSerialized] private ScrollView scanScroll;
        // The stat bar sits above the scroll area, so it stays in view when the body map is open (like the Clean tab).
        [NonSerialized] private VisualElement scanStatHost;
        // The notes and the body map, inside the scroll area above the tree.
        [NonSerialized] private VisualElement scanBodyHost;

        private VisualElement BuildScanTab()
        {
            // No title row. Collapse / Expand All are left of the Search field (BuildTreeArea). Organize and Back to bones are in the
            // bottom bar under the list (AddOrganizeActionButtons); Groups... stays on the Organize line.
            var area = MakeTabArea();

            scanStatHost = new VisualElement();
            scanStatHost.style.flexShrink = 0;
            area.Add(scanStatHost);

            // ONE scroll area under the pinned stat bar: the notes and the body map (rebuilt on a rescan, in scanBodyHost)
            // and the tree (kept), so there is one scrollbar for the whole tab.
            scanScroll = new ScrollView(ScrollViewMode.Vertical);
            scanScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scanScroll.style.flexGrow = 1;
            scanScroll.style.flexShrink = 1;
            area.Add(scanScroll);
            scanBodyHost = new VisualElement();
            scanScroll.Add(scanBodyHost);
            scanScroll.Add(BuildTreeArea());
            // Built before the first fill: the list's summary enables / disables these buttons.
            VisualElement bottom = MakeBottomBar();
            AddOrganizeActionButtons(bottom);
            area.Add(bottom);

            if (!ScanIfNeeded())
                FillScanBody();
            return area;
        }

        // Scans when there is no result yet, when the avatar changed, or when changes came while another tab was open.
        // True when it scanned (the scan redraws every open tab); false: the caller fills its tab from the last scan.
        private bool ScanIfNeeded()
        {
            if (avatarRoot == null || EditorApplication.isPlayingOrWillChangePlaymode
                || (scan != null && scan.avatar == avatarRoot && !scanDirty))
                return false;
            RunScan(false);
            return true;
        }

        // The Rescan button in the window header: a refresh icon (scanning is automatic; this one forces it and logs it).
        private Button MakeRescanButton()
        {
            Button button = ToggleTweakUi.MakeSmallButton("Rescan", "Scan and measure the avatar again (after a pose or blendshape change, for example).",
                () => RunScan(true));
            ToggleTweakUi.SetLucideButtonIcon(button, "refresh-cw", "d_Refresh");
            return button;
        }

        // Scans the open avatar and shows the result. manual: the Rescan button (this one is written to the Settings log).
        private void RunScan(bool manual)
        {
            // Never scan in Play mode: the SDK scan rebuilds runtime PhysBone data.
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                scanPaused = true;
                scanDirty = true;
                FillScanBody();
                UpdateActionBar();
                return;
            }
            scanPaused = false;
            scanDirty = false;
            scan = avatarRoot != null ? AvatarScanner.Scan(avatarRoot) : null;
            AddonEdits.Apply(scan, projectData);
            FillScanBody();
            RefreshClean();
            RefreshColliders();
            RefreshCopy();
            UpdateActionBar();

            if (manual && scan != null)
                ActionLog.Add("Scan",
                    string.Format("{0} PB, {1} tr, {2} col, {3} checks", scan.sdkComponents, scan.sdkTransforms, scan.sdkColliders, scan.sdkChecks),
                    (scan.sdkOk && scan.ParityOk) ? ActionLevel.Ok : ActionLevel.Warning);
        }

        // Rebuilds what the Avatar tab shows from the last scan. Does not touch the other tabs.
        private void FillScanBody()
        {
            // The body map first: the list below follows the same scan and the map's part filter.
            bodyMap = scan != null && avatarRoot != null ? BodyZones.Build(scan, projectData, bodyMapHiddenExtras) : null;
            // A filter on parts that are gone (another avatar, extras switched off) is dropped.
            if (bodyMap != null)
                partFilter.RemoveAll(p => !PartExists(p));
            RefreshTree();
            if (scanScroll == null || scanBodyHost == null)
                return;
            VisualElement body = scanBodyHost;
            body.Clear();
            if (scanStatHost != null)
                scanStatHost.Clear();

            if (avatarRoot == null || scan == null)
            {
                if (avatarRoot != null && EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    body.Add(ToggleTweakUi.MakeLabel("Paused in Play mode. The scan runs when you leave Play mode.", ToggleTweakStyle.NoteText,
                        wrap: true, marginTop: 4));
                    return;
                }
                body.Add(MakeNoAvatarBox("No avatar chosen yet. Click Change... in the bar above."));
                return;
            }

            if (scanPaused)
            {
                body.Add(ToggleTweakUi.MakeLabel("Paused in Play mode. The numbers below are from before.", ToggleTweakStyle.NoteText,
                    wrap: true, marginTop: 4));
            }

            (scanStatHost ?? body).Add(MakeStatBar());


            if (!scan.sdkOk)
            {
                string why = string.IsNullOrEmpty(scan.sdkError) ? "" : " (" + scan.sdkError + ")";
                body.Add(ToggleTweakUi.MakeLabel("SDK stats unavailable: showing CT's own estimate" + why, ToggleTweakStyle.Grey, wrap: true, marginTop: 2));
            }
            else if (!scan.ParityOk)
            {
                // Grey, not a warning: the numbers shown are the SDK's, CT's own count is only a fallback (audit C3: a nested
                // fork under Multi-Child Ignore, 311 vs 307; the SDK rule there is not known yet).
                Label parity = ToggleTweakUi.MakeLabel("CT's own count differs from the SDK (" + ParityDifference(scan) +
                    "). The numbers above are the SDK's.", ToggleTweakStyle.Grey, wrap: true, marginTop: 2);
                parity.tooltip = "Nothing to fix on the avatar. The \"after\" numbers of Clean and Make come from CT's own count, so they can be off by about this much.";
                body.Add(parity);
            }

            if (scan.aaoTrace)
            {
                Label aao = ToggleTweakUi.MakeLabel("AAO Trace and Optimize is on.", ToggleTweakStyle.Grey, wrap: true, marginTop: 2);
                aao.tooltip = "Avatar Optimizer can lower these numbers at upload.";
                body.Add(aao);
            }
            AddOwnMaWarning(body);

            // Doubled add-on colliders and empty collider slots are not repeated here: the list shows them (the "Double"
            // badge and the add-on note, the checks tooltip) and Clean lists the empty slots (CT 9).
            foreach (string warning in scan.warnings)
                body.Add(ToggleTweakUi.MakeLabel(warning, ToggleTweakStyle.NoteText, wrap: true, marginTop: 2));

            // The body map: right above the tree's search bar.
            body.Add(BuildBodyMapSection());
        }

        // Modular Avatar components on the avatar's own objects (they make its PhysBones read only): one line.
        private void AddOwnMaWarning(VisualElement body)
        {
            var own = new List<string>();
            foreach (string o in scan.ownMaObjects)
            {
                int slash = o.IndexOf('/');
                int ma = o.LastIndexOf(" (MA ", StringComparison.Ordinal);
                string top = slash >= 0 ? o.Substring(0, slash) : ma >= 0 ? o.Substring(0, ma) : o;
                if (!AddonEdits.IsEdited(projectData, top))
                    own.Add(o);
            }
            if (own.Count > 0)
            {
                Label line = ToggleTweakUi.MakeLabel("Modular Avatar on the avatar's own objects makes their PhysBones read only: "
                    + string.Join(", ", own.ToArray()), ToggleTweakStyle.NoteText, wrap: true, marginTop: 2);
                line.tooltip = "CT treats everything under a Modular Avatar component as an add-on. Turn on Edit in its section to change it.";
                body.Add(line);
            }
        }

        // The four stat boxes of a scan: the numbers now, or "now -> after" (green) for each number in 'after' that differs
        // (Clean and Colliders tabs: the result of the checked rows). 'extraTip' is added to every box's tooltip.
        private VisualElement MakeStatBar(int[] after = null, string extraTip = null)
        {
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.flexWrap = Wrap.Wrap;
            bar.style.marginTop = 4;
            int[] now = StatsOf(scan);
            string[] labels = { "PhysBones", "Affected transforms", "Colliders", "Collision checks" };
            string[] tips =
            {
                "PhysBone components, disabled ones too.",
                "Bones moved by PhysBones (a bone in two PhysBones counts twice).",
                "Colliders used by a PhysBone (or Global).\n" + scan.colliders.Count + " collider components, " + scan.UnusedColliderCount + " unused.",
                "Each moved bone tested against each collider of its PhysBone."
            };
            PerformanceRating[] ranks = { scan.rankComponents, scan.rankTransforms, scan.rankColliders, scan.rankChecks };
            for (int i = 0; i < 4; i++)
            {
                VisualElement box = MakeStatBox(labels[i], now[i], ranks[i], i, tips[i], after != null ? after[i] : now[i]);
                if (extraTip != null)
                    box.tooltip += "\n" + extraTip;
                bar.Add(box);
            }
            // Four boxes in a row when they fit, else 2 x 2 (3 + 1 left one box stretched over the whole width).
            bar.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                float basis = evt.newRect.width >= 4 * 125f ? 22f : 45f;
                foreach (VisualElement box in bar.Children())
                    box.style.flexBasis = Length.Percent(basis);
            });
            return bar;
        }

        // One box of the stat bar: label, then the number (coloured by rank) with the rank in small grey text beside it.
        // With 'after' different from 'value': "value -> after" in green and "rank -> rank after".
        private VisualElement MakeStatBox(string label, int value, PerformanceRating rank, int index, string tip, int after)
        {
            var box = new VisualElement();
            ToggleTweakStyle.StyleBox(box);
            box.style.flexGrow = 1;
            box.style.flexBasis = 120;
            box.style.minWidth = 110;
            box.style.marginRight = 4;
            box.style.marginBottom = 4;
            box.style.paddingLeft = 8;
            box.style.paddingRight = 8;
            box.style.paddingTop = 4;
            box.style.paddingBottom = 4;

            string rankText = AvatarScanner.RankName(rank);
            string tooltip = tip;
            if (scan != null && scan.nextLimit[index] >= 0 && !string.IsNullOrEmpty(scan.nextRank[index]))
                tooltip += "\nVRChat's limit for " + scan.nextRank[index] + ": " + scan.nextLimit[index] + ".";
            box.tooltip = tooltip;

            // PhysBones and Colliders get their type icon before the label.
            Label caption = ToggleTweakUi.MakeLabel(label, ToggleTweakStyle.LightGrey, fontSize: 10);
            if (index == 0 || index == 2)
            {
                var head = new VisualElement();
                head.style.flexDirection = FlexDirection.Row;
                head.style.alignItems = Align.Center;
                head.Add(CtIcons.Make(index == 2, 12f));
                head.Add(caption);
                box.Add(head);
            }
            else
                box.Add(caption);
            if (after == value)
            {
                box.Add(MakeStatValueRow(ToggleTweakUi.MakeLabel(value.ToString(), RankColor(rank), FontStyle.Bold, fontSize: 20),
                    ToggleTweakUi.MakeLabel(rankText, ToggleTweakStyle.Grey, fontSize: 10)));
                return box;
            }
            Label afterNumber = ToggleTweakUi.MakeLabel(value + " -> " + after, after < value ? ToggleTweakStyle.OkText : (Color?)null, FontStyle.Bold, fontSize: 20);
            box.tooltip += "\nAfter: " + after + ".";
            PerformanceRating rankAfter = AvatarScanner.RankFor(index, after);
            string rankLine = rank == rankAfter || rankAfter == PerformanceRating.None ? rankText : rankText + " -> " + AvatarScanner.RankName(rankAfter);
            box.Add(MakeStatValueRow(afterNumber,
                ToggleTweakUi.MakeLabel(rankLine, rankAfter != rank ? RankColor(rankAfter) : ToggleTweakStyle.Grey, fontSize: 10)));
            return box;
        }

        // The number and its rank on ONE line (the tile was three lines tall); wraps in a very narrow tile.
        private static VisualElement MakeStatValueRow(Label number, Label rank)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.alignItems = Align.FlexEnd;
            rank.style.marginLeft = 6;
            rank.style.marginBottom = 3;
            row.Add(number);
            row.Add(rank);
            return row;
        }

        // Rank colours are information only: Excellent/Good green, Medium yellow, Poor orange, Very Poor red.
        private static Color RankColor(PerformanceRating rank)
        {
            switch (rank)
            {
                case PerformanceRating.Excellent:
                case PerformanceRating.Good: return ToggleTweakStyle.OkText;
                case PerformanceRating.Medium: return ToggleTweakStyle.NoteText;
                case PerformanceRating.Poor: return ToggleTweakStyle.WarningText;   // always text on the window
                case PerformanceRating.VeryPoor: return ToggleTweakStyle.Red;
                default: return ToggleTweakStyle.LightGrey;
            }
        }

        // "transforms 341 vs 343" for every number that is different (CT estimate vs SDK).
        private static string ParityDifference(ScanResult s)
        {
            var parts = new List<string>();
            if (s.estComponents != s.sdkComponents) parts.Add("PhysBones " + s.estComponents + " vs " + s.sdkComponents);
            if (s.estTransforms != s.sdkTransforms) parts.Add("transforms " + s.estTransforms + " vs " + s.sdkTransforms);
            if (s.estColliders != s.sdkColliders) parts.Add("colliders " + s.estColliders + " vs " + s.sdkColliders);
            if (s.estChecks != s.sdkChecks) parts.Add("checks " + s.estChecks + " vs " + s.sdkChecks);
            return string.Join(", ", parts.ToArray());
        }
    }
}

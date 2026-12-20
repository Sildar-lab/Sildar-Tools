using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Clean tab (M3): the Clean rules as ticked rows (Ask rules first, then the Safe ones), a before/after stat preview,
    // and one Clean button (one Undo step). With add-on findings the list has two parts (dcain, 2026-11-16): "Main Body"
    // (the avatar's own rows and its colliders) with its rules, then "Add-ons" with one group per add-on and its rules.
    // The collider rules (unreachable / redundant colliders) are in the Colliders tab ("Balance": Apply all suggestions,
    // By PhysBone, By collider), and Allow Grab / Pose in the Avatar tab's Set menu.
    public partial class ComponentTweakWindow
    {
        [SerializeField] private List<string> cleanFolded = new List<string>();
        // Folds of the Safe rules (folded by default: they are checked already) that the user opened.
        [SerializeField] private List<string> cleanSafeOpen = new List<string>();

        // Origin groups inside a rule (key "<rule>|<origin>"): the ones the user folded (open by default), and the ones whose
        // "stays" rows (blocked, orange) the user opened (folded by default).
        [SerializeField] private List<string> cleanGroupFolded = new List<string>();
        [SerializeField] private List<string> cleanStaysOpen = new List<string>();

        [NonSerialized] private ScrollView cleanScroll;
        // The stat bar sits above the scroll list, so it stays in view while the rows scroll.
        [NonSerialized] private VisualElement cleanStatHost;
        [NonSerialized] private Button cleanButton;
        [NonSerialized] private CleanScan cleanScan;
        // The scan cleanScan was built from: ticks, folds and helper clicks reuse it; a new scan builds it again.
        [NonSerialized] private ScanResult cleanScanFor;
        // Safe rows the user unticked (by key); every other Safe row that is not blocked is ticked.
        [NonSerialized] private readonly HashSet<string> cleanUnticked = new HashSet<string>();
        // Ask rows the user ticked (by key); Ask rows start unticked.
        [NonSerialized] private readonly HashSet<string> cleanTickedAsk = new HashSet<string>();
        [NonSerialized] private string cleanMessage;
        [NonSerialized] private bool cleanMessageIsError;

        private VisualElement BuildCleanTab()
        {
            // No title row. Collapse / Expand All and Check all safe are on the line above the rules
            // (FillCleanBody); the Clean button is in the bottom bar under the list.
            var area = MakeTabArea();

            cleanButton = ToggleTweakUi.MakeSmallButton("Clean", "Apply the checked rows. One Ctrl+Z undoes it.", ApplyClean);
            ToggleTweakStyle.StyleColorBold(cleanButton, ToggleTweakStyle.Red, Color.white);
            cleanButton.SetEnabled(false);

            cleanStatHost = new VisualElement();
            cleanStatHost.style.flexShrink = 0;
            area.Add(cleanStatHost);

            cleanScroll = new ScrollView(ScrollViewMode.Vertical);
            cleanScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            cleanScroll.style.flexGrow = 1;
            cleanScroll.style.flexShrink = 1;
            cleanScroll.style.marginTop = 0;
            area.Add(cleanScroll);
            VisualElement bottom = MakeBottomBar();
            bottom.Add(cleanButton);
            area.Add(bottom);

            // The tab is not in the window yet, so a scan here can't refresh it (RefreshClean): fill it ourselves.
            ScanIfNeeded();
            FillCleanBody();
            return area;
        }

        // Collapse / Expand All. Ask rules keep the keys of the FOLDED ones (cleanFolded), Safe rules those of the OPEN ones
        // (cleanSafeOpen), so 'fold' adds Ask keys and clears the Safe ones, 'open' does the opposite.
        private void FoldAllRules(bool fold)
        {
            // Only the rule keys: cleanFolded also holds the Colliders tab's section folds.
            for (int r = 0; r < CleanFinder.RuleTitles.Length; r++)
            {
                string rk = ((CleanRule)r).ToString();
                cleanFolded.RemoveAll(k => k == rk || k.StartsWith(rk + "|", StringComparison.Ordinal));
            }
            cleanSafeOpen.Clear();
            // Expand All also opens the Main Body / Add-ons parts and every add-on group.
            if (!fold)
            {
                cleanFolded.Remove(CleanMainKey);
                cleanFolded.Remove(CleanAddonsKey);
                cleanGroupFolded.RemoveAll(k => k.StartsWith("Addon|", StringComparison.Ordinal));
            }
            if (cleanScan != null)
                foreach (CleanFinding f in cleanScan.findings)
                {
                    string key = CleanRuleKey(f.rule, IsMainBody(f.origin) || !HasAddonFindings() ? null : f.origin);
                    List<string> list = f.ask ? cleanFolded : cleanSafeOpen;
                    if (fold == f.ask && !list.Contains(key))
                        list.Add(key);
                }
            FillCleanBody();
        }

        // Rules Clean does not show: unreachable / redundant colliders (the Colliders tab finds and removes them).
        private static bool IsHiddenRule(CleanRule rule)
        {
            return rule == CleanRule.UnreachableCollider || rule == CleanRule.RedundantCollider;
        }

        // After a scan: redraw the Clean tab if it is open.
        private void RefreshClean()
        {
            if (cleanScroll != null && cleanScroll.panel != null)
                FillCleanBody();
        }

        private bool IsCleanTicked(CleanFinding f)
        {
            if (f.blocked != null)
                return false;
            return f.ask ? cleanTickedAsk.Contains(f.key) : !cleanUnticked.Contains(f.key);
        }

        private List<CleanFinding> TickedFindings()
        {
            var list = new List<CleanFinding>();
            if (cleanScan != null)
                foreach (CleanFinding f in cleanScan.findings)
                    if (IsCleanTicked(f))
                        list.Add(f);
            return list;
        }

        private void FillCleanBody()
        {
            if (cleanScroll == null)
                return;
            Vector2 offset = cleanScroll.scrollOffset;
            VisualElement body = cleanScroll.contentContainer;
            body.Clear();
            if (cleanStatHost != null)
                cleanStatHost.Clear();
            if (cleanButton != null)
                cleanButton.SetEnabled(false);

            if (avatarRoot == null || scan == null)
            {
                cleanScan = null;
                if (avatarRoot != null && EditorApplication.isPlayingOrWillChangePlaymode)
                    body.Add(new HelpBox("Paused in Play mode.", HelpBoxMessageType.Info));
                else
                    body.Add(MakeNoAvatarBox("No avatar chosen yet. Click Change... in the bar above."));
                return;
            }

            FillCleanHeader(body);

            if (cleanScan.findings.Count == 0)
            {
                body.Add(ToggleTweakUi.MakeLabel("Nothing to clean.", ToggleTweakStyle.OkText, FontStyle.Bold, marginTop: 8));
                cleanScroll.schedule.Execute(() => cleanScroll.scrollOffset = offset);
                return;
            }

            FillCleanRuleList(body);
            cleanScroll.schedule.Execute(() => cleanScroll.scrollOffset = offset);
        }

        // The top of the Clean list: (re)builds cleanScan, the Clean button's count, the message, the collider and
        // animation notes, and the After stat bar.
        private void FillCleanHeader(VisualElement body)
        {
            if (cleanScan == null || cleanScanFor != scan)
            {
                cleanScan = CleanFinder.Build(scan);
                cleanScanFor = scan;
                // The collider rules live in the Colliders tab, grab / pose in the Avatar tab's Set menu.
                cleanScan.findings.RemoveAll(f => IsHiddenRule(f.rule));
            }
            List<CleanFinding> ticked = TickedFindings();
            if (cleanButton != null)
            {
                cleanButton.text = "Clean (" + ticked.Count + ")";
                cleanButton.SetEnabled(ticked.Count > 0 && !EditorApplication.isPlayingOrWillChangePlaymode);
            }

            if (!string.IsNullOrEmpty(cleanMessage))
            {
                Label message = ToggleTweakUi.MakeLabel(cleanMessage, cleanMessageIsError ? ToggleTweakStyle.Red : ToggleTweakStyle.OkText,
                    FontStyle.Bold, wrap: true);
                message.style.marginBottom = 2;
                body.Add(message);
            }

            int removedColliders = 0;
            foreach (CleanFinding f in ticked)
            {
                if (f.rule == CleanRule.UnusedCollider || f.rule == CleanRule.DuplicateCollider)
                    removedColliders++;
                else if (f.alsoColliders != null)
                    removedColliders += f.alsoColliders.Count;
            }
            // Only when it changes: the collider components the ticked rows remove (the boxes count used colliders only).
            if (removedColliders > 0)
                body.Add(ToggleTweakUi.MakeLabel("Collider components " + scan.colliders.Count + " -> " + (scan.colliders.Count - removedColliders),
                    ToggleTweakStyle.Grey, marginTop: 2));
            if (cleanScan.animationError != null)
                body.Add(ToggleTweakUi.MakeLabel("Could not read the avatar's animations: " + cleanScan.animationError +
                    ". Rows that depend on them are kept (blocked).", ToggleTweakStyle.NoteText, wrap: true, marginTop: 2));

            if (cleanStatHost != null)
                cleanStatHost.Add(MakeStatBar(PredictClean(ticked), "After: the result of the checked rows."));
        }

        // The rule list under the header: the fold / Check all safe row, the rules (Ask first, then Safe; split into
        // Main Body and one group per add-on when there are add-on rows) and the grey "Nothing found" line.
        private void FillCleanRuleList(VisualElement body)
        {
            // The row-picking buttons sit right above the rules they act on (ADR 2026-11-20-ct-main-action-below-list).
            var checkRow = new VisualElement();
            checkRow.style.flexDirection = FlexDirection.Row;
            checkRow.style.alignItems = Align.Center;
            checkRow.style.marginTop = 2;
            checkRow.Add(MakeFoldIconButton("d_scrollup", "Collapse All", () => FoldAllRules(true), 0f));
            checkRow.Add(MakeFoldIconButton("d_scrolldown", "Expand All", () => FoldAllRules(false), -1f));
            // "Check all safe" stays next to the group boxes (STYLE.md "Pick lists" exception): it ticks the green rows of every
            // rule at once, which no group box does. No "Uncheck all": the part and group boxes uncheck.
            checkRow.Add(ToggleTweakUi.MakeSmallButton("Check all safe",
                "Check every green row. Yellow rows are checked one by one (the group boxes skip them too).", () =>
            {
                cleanUnticked.Clear();
                FillCleanBody();
            }, 12f));
            body.Add(checkRow);

            // Rule order: the Ask rules first (open, they need a look), then the Safe rules (folded: already checked).
            var askRules = new List<int>();
            var safeRules = new List<int>();
            var nothing = new List<string>();
            for (int r = 0; r < CleanFinder.RuleTitles.Length; r++)
            {
                var rule = (CleanRule)r;
                if (IsHiddenRule(rule))
                    continue;
                CleanFinding first = cleanScan.findings.Find(f => f.rule == rule);
                if (first == null)
                    nothing.Add(CleanFinder.RuleTitles[r]);
                else if (first.ask)
                    askRules.Add(r);
                else
                    safeRules.Add(r);
            }

            var rules = new List<int>(askRules);
            rules.AddRange(safeRules);
            if (!HasAddonFindings())
            {
                foreach (int r in rules)
                    AddCleanRule(body, r, cleanScan.findings, null, 0);
            }
            else
            {
                // Main Body: the avatar's own rows (its colliders too), rule by rule.
                List<CleanFinding> main = cleanScan.findings.FindAll(f => IsMainBody(f.origin));
                if (main.Count > 0 && AddCleanTopHeader(body, CleanMainKey, "Main Body", main,
                        "The avatar's own PhysBones, objects and colliders.", ToggleTweakStyle.Grey))
                    foreach (int r in rules)
                        AddCleanRule(body, r, main, null, 1);
                // Add-ons: one group per add-on (A-Z), its rules inside.
                List<CleanFinding> addons = cleanScan.findings.FindAll(f => !IsMainBody(f.origin));
                if (AddCleanTopHeader(body, CleanAddonsKey, "Add-ons", addons,
                        "Parts of the add-ons (outfits, props) under the avatar, one group each.", ToggleTweakStyle.Blue))
                {
                    var names = new List<string>();
                    foreach (CleanFinding f in addons)
                        if (!names.Contains(f.origin))
                            names.Add(f.origin);
                    names.Sort(StringComparer.OrdinalIgnoreCase);
                    foreach (string addon in names)
                    {
                        List<CleanFinding> mine = addons.FindAll(f => f.origin == addon);
                        string groupKey = "Addon|" + addon;
                        VisualElement bar = MakeCleanGroupHeader(groupKey, addon, mine);
                        bar.style.marginLeft = CleanDepthX(1);
                        body.Add(bar);
                        if (cleanGroupFolded.Contains(groupKey))
                            continue;
                        foreach (int r in rules)
                            AddCleanRule(body, r, mine, addon, 2);
                    }
                }
            }

            // Rules that found nothing: one grey line, so the list shows only what needs a decision.
            if (nothing.Count > 0)
            {
                Label none = ToggleTweakUi.MakeLabel("Nothing found: " + string.Join(", ", nothing.ToArray()) + ".", ToggleTweakStyle.Grey,
                    wrap: true, marginTop: 8);
                none.tooltip = "These rules found nothing on this avatar.";
                body.Add(none);
            }
        }

        // One rule: its header (Ask = yellow, Safe = green) and, when open, its rows. Safe rules are folded by default and
        // their header says how many rows are checked and what they save; Ask rules are open by default.
        // from: the findings of this part of the list (all, Main Body or one add-on); addon: null, or the add-on whose rule this
        // is (its own fold key); depth: 0 (the whole list), 1 (in Main Body), 2 (in one add-on's group). Nothing found in
        // 'from': no header.
        private void AddCleanRule(VisualElement body, int r, List<CleanFinding> from, string addon, int depth)
        {
            var rule = (CleanRule)r;
            List<CleanFinding> rows = from.FindAll(f => f.rule == rule);
            if (rows.Count == 0)
                return;
            bool safe = !rows[0].ask;
            string key = CleanRuleKey(rule, addon);
            List<string> folds = safe ? cleanSafeOpen : cleanFolded;
            // Safe rules keep the keys of the OPEN ones, so the fold glyph is the opposite of 'contains'.
            bool folded = safe ? !cleanSafeOpen.Contains(key) : cleanFolded.Contains(key);

            string note;
            if (safe)
            {
                var checkedRows = rows.FindAll(IsCleanTicked);
                int checks = 0;
                foreach (CleanFinding f in checkedRows)
                    checks += f.saves[3];
                note = checkedRows.Count + " checked" + (checks > 0 ? "  ·  -" + CleanFinder.Count(checks, "collision check", "collision checks") : "");
            }
            else
                note = "Ask";
            VisualElement header = MakeSectionHeader(folds, key, CleanFinder.RuleTitles[r] + " (" + rows.Count + ")",
                CleanFinder.RuleHelp[r], safe ? ToggleTweakStyle.Green : ToggleTweakStyle.Yellow, note, FillCleanBody);
            if (safe)
                SetFoldGlyph(header.Q<Button>(), folded);
            header.style.marginLeft = CleanDepthX(depth);
            body.Add(header);
            if (folded)
                return;
            // What the rule does is in the header tooltip. The rows sit in a container that starts where the rule bar's
            // content starts; their level puts each box under the bar's title (Main Body: the avatar's own rows and its
            // colliders together, no group header, dcain: the colliders belong to the body).
            var container = new VisualElement();
            container.style.marginLeft = CleanDepthX(depth);
            container.style.paddingLeft = BarContentX;
            body.Add(container);
            AddCleanRows(container, addon != null ? key : rule.ToString(), rows);
        }

        // Pick list (STYLE.md): each nesting step (a part, an add-on's group) moves a bar one pick level right, so its fold
        // arrow sits under the box of the bar above it. From the shared pick step, no hand-made margin.
        private static float CleanDepthX(int depth)
        {
            return ToggleTweakUi.PickBoxX(depth, false);
        }

        private const string CleanMainKey = "CleanTop\nMain", CleanAddonsKey = "CleanTop\nAddons";

        // Main Body = the avatar's own rows and its colliders; every other origin is an add-on.
        private static bool IsMainBody(string origin)
        {
            return origin == CleanFinder.OriginAvatar || origin == CleanFinder.OriginColliders;
        }

        private bool HasAddonFindings()
        {
            return cleanScan != null && cleanScan.findings.Exists(f => !IsMainBody(f.origin));
        }

        // A rule's fold key: the rule (the whole list or Main Body), or "<rule>|<add-on>" inside an add-on's group.
        private static string CleanRuleKey(CleanRule rule, string addon)
        {
            return addon == null ? rule.ToString() : rule + "|" + addon;
        }

        // "Main Body" / "Add-ons": a foldable bar (open by default) with how many rows are checked. True = open.
        private bool AddCleanTopHeader(VisualElement body, string key, string title, List<CleanFinding> rows, string tip, Color color)
        {
            var pickable = BoxRows(rows);
            int ticked = pickable.FindAll(IsCleanTicked).Count;
            body.Add(MakeSectionHeader(cleanFolded, key, title + " (" + rows.Count + ")", tip, color,
                ticked + " of " + pickable.Count + " checked", FillCleanBody, MakeCleanPartBox(rows, "part")));
            return !cleanFolded.Contains(key);
        }

        // Free rows, then the blocked ones folded behind "n stay" (key: their fold in cleanStaysOpen).
        private void AddCleanRows(VisualElement container, string key, List<CleanFinding> group)
        {
            var free = group.FindAll(f => f.blocked == null);
            var stays = group.FindAll(f => f.blocked != null);
            foreach (CleanFinding f in free)
                container.Add(MakeCleanRow(f, CleanRowLevel));
            if (stays.Count == 0)
                return;
            bool open = cleanStaysOpen.Contains(key);
            var line = new VisualElement();
            line.style.flexDirection = FlexDirection.Row;
            line.style.alignItems = Align.Center;
            line.style.paddingLeft = ToggleTweakUi.PickBoxX(CleanRowLevel, false); // the arrow in the column of the boxes above
            line.style.minHeight = TreeRowHeight - 4;
            line.tooltip = "Rows Clean can't change here (something uses them). Click to show or hide.";
            Button glyph = MakeFoldGlyph(!open);
            line.Add(glyph);
            line.Add(ToggleTweakUi.MakeLabel(stays.Count + " stay", ToggleTweakStyle.WarningText));
            line.RegisterCallback<ClickEvent>(evt =>
            {
                if (!cleanStaysOpen.Remove(key))
                    cleanStaysOpen.Add(key);
                FillCleanBody();
            });
            container.Add(line);
            if (open)
                foreach (CleanFinding f in stays)
                    container.Add(MakeCleanRow(f, CleanRowLevel + 1));
        }

        // The rows a group box and its counts act on: Safe rows that are not blocked. Ask (yellow) rows need a question
        // first, so they are checked one by one and never by a group box (Decision 4, STYLE pick lists).
        private static List<CleanFinding> BoxRows(List<CleanFinding> rows)
        {
            return rows.FindAll(f => f.blocked == null && !f.ask);
        }

        // A group box over the Safe rows (BoxRows) of a part, an add-on group or a rule: [x] all checked, [ ] none,
        // [-] some; a click on [ ] / [-] checks all, on [x] unchecks all (via cleanUnticked; Ask rows stay as they are).
        // It is never saved on its own: it only shows its rows. Greyed when nothing can be checked by it.
        private Toggle MakeCleanPartBox(List<CleanFinding> rows, string what)
        {
            var pickable = BoxRows(rows);
            int ticked = pickable.FindAll(IsCleanTicked).Count;
            Toggle tick = ToggleTweakUi.MakePickBox(false);
            ToggleTweakUi.SetGroupBox(tick, ticked, pickable.Count);
            tick.tooltip = pickable.Count > 0 ? "Check or uncheck every green row of this " + what + "."
                : rows.Exists(f => f.blocked == null && f.ask) ? "Yellow rows are checked one by one." : "Nothing here can be checked.";
            ToggleTweakUi.OnGroupBox(tick, on =>
            {
                foreach (CleanFinding f in pickable)
                {
                    if (on) cleanUnticked.Remove(f.key);
                    else cleanUnticked.Add(f.key);
                }
                FillCleanBody();
            });
            return tick;
        }

        // Group bar (one add-on in the Add-ons part): fold arrow, group tick (mixed when some rows are ticked), name, count,
        // "n of m checked".
        private VisualElement MakeCleanGroupHeader(string key, string origin, List<CleanFinding> group)
        {
            var pickable = BoxRows(group);
            int ticked = pickable.FindAll(IsCleanTicked).Count;
            bool folded = cleanGroupFolded.Contains(key);

            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.marginTop = 3;
            bar.style.height = TreeRowHeight - 4;
            ToggleTweakUi.StyleSectionBar(bar, origin == CleanFinder.OriginAvatar || origin == CleanFinder.OriginColliders
                ? ToggleTweakStyle.Grey : ToggleTweakStyle.Blue);
            bar.style.paddingTop = 0;
            bar.style.paddingBottom = 0;
            bar.tooltip = origin == CleanFinder.OriginAvatar ? "The avatar's own PhysBones and objects."
                : origin == CleanFinder.OriginColliders ? "The avatar's own colliders."
                : "Parts of the add-on '" + origin + "'.";
            Button glyph = MakeFoldGlyph(folded);
            bar.Add(glyph);

            Toggle tick = MakeCleanPartBox(group, "group");

            bar.Add(tick); // Pick list (STYLE.md): fold, box, name.
            Label name = ToggleTweakUi.MakeLabel(origin + " (" + group.Count + ")", null, FontStyle.Bold);
            name.style.flexGrow = 1;
            bar.Add(name);
            Label count = ToggleTweakUi.MakeLabel(ticked + " of " + pickable.Count + " checked", TickCountColor(ticked, pickable.Count), marginRight: 6);
            count.tooltip = "Green rows of this group that are checked, out of the ones that can be (yellow rows are checked one by one).";
            bar.Add(count);
            // A click anywhere on the bar but the tick folds it.
            bar.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.target is Toggle || (evt.target is VisualElement ve && ve.GetFirstAncestorOfType<Toggle>() != null))
                    return;
                if (!cleanGroupFolded.Remove(key))
                    cleanGroupFolded.Add(key);
                FillCleanBody();
            });
            return bar;
        }

        // The SDK numbers now, changed by what the scan's own rules say the ticked rows remove.
        private int[] PredictClean(List<CleanFinding> ticked)
        {
            int[] now = StatsOf(scan);
            int[] baseLine = CleanFinder.Preview(scan, null);
            int[] changed = CleanFinder.Preview(scan, ticked);
            var result = new int[4];
            for (int i = 0; i < 4; i++)
                result[i] = now[i] - (baseLine[i] - changed[i]);
            return result;
        }

        // Pick list (STYLE.md): in its container (which starts at the rule bar's content) a row is level 1, so its box sits
        // under the title of the rule above it (past the bar's fold arrow slot); the "n stay" rows are one pick level deeper.
        internal const int CleanRowLevel = 1;

        // One row: box, dot, name, Param slot, what Clean does. level: CleanRowLevel, or one more under "n stay".
        // The type icon of a Clean row's name: a PhysBone = the bone, a collider = the sphere, an empty folder = the folder icon;
        // a row that names both (an entry of a list) keeps an empty slot.
        private static string CleanIconKind(CleanFinding f)
        {
            if (f.folder != null) return "folder";
            if (f.pb != null && f.collider == null) return "bone";
            if (f.collider != null && f.pb == null) return "collider";
            return "";
        }

        private VisualElement MakeCleanRow(CleanFinding f, int level)
        {
            bool blocked = f.blocked != null;
            Label name = ToggleTweakUi.MakeLabel(f.name, blocked ? ToggleTweakStyle.WarningText : (Color?)null);
            name.style.width = 150;
            name.style.minWidth = 60;
            name.style.flexShrink = 1;
            name.style.overflow = Overflow.Hidden;
            name.style.textOverflow = TextOverflow.Ellipsis;
            name.tooltip = f.path + (blocked ? "\nBlocked: " + f.blocked : "");
            name.RegisterCallback<ClickEvent>(evt => ShowObject(f.pingTarget));
            // Dot: green = Safe, yellow = Ask (check it first), orange = blocked.
            ToggleTweakUi.PickRow pick = MakeNamedPickRow(level, IsCleanTicked(f), ToggleTweakUi.MakeStatusDot(
                blocked ? ToggleTweakStyle.Orange : f.ask ? ToggleTweakStyle.Yellow : ToggleTweakStyle.Green,
                blocked ? "Blocked: " + f.blocked : (f.ask ? "Ask: " : "Safe: ") + "Clean will " + f.action + "."), name, CleanIconKind(f));
            VisualElement row = pick.Root;
            Toggle tick = pick.Box;
            tick.SetEnabled(!blocked);
            tick.tooltip = blocked ? "Blocked: " + f.blocked
                : f.ask ? "Review it first, then check it." : "Checked rows are cleaned.";
            tick.RegisterValueChangedCallback(evt =>
            {
                if (f.ask)
                {
                    if (evt.newValue) cleanTickedAsk.Add(f.key);
                    else cleanTickedAsk.Remove(f.key);
                }
                else
                {
                    if (evt.newValue) cleanUnticked.Remove(f.key);
                    else cleanUnticked.Add(f.key);
                }
                FillCleanBody();
            });


            // Same "Param" badge as the PhysBones tab (the tooltip lists the 5 parameters and where each is read).
            // A fixed slot on every row, so the action texts stay in one column.
            var paramSlot = new VisualElement();
            paramSlot.style.width = 48;
            paramSlot.style.minWidth = 48;
            paramSlot.style.flexShrink = 0;
            paramSlot.style.flexDirection = FlexDirection.Row;
            paramSlot.style.marginLeft = 4;
            if (f.pb != null && !string.IsNullOrEmpty((f.pb.parameter ?? "").Trim()))
            {
                Label param = ToggleTweakUi.MakeBadge("Param", scan != null ? SafetyChecks.For(scan).ParameterTip(f.pb.parameter) : "PhysBone Parameter set.", ToggleTweakStyle.Blue);
                param.style.flexShrink = 0;
                param.style.width = 44;
                param.style.minWidth = 44;
                paramSlot.Add(param);
            }
            row.Add(paramSlot);

            // A blocked row shows only "stays"; the reason is in the tooltip (less visible text).
            Label action = ToggleTweakUi.MakeLabel(blocked ? "stays" : f.action, ToggleTweakStyle.Grey);
            action.style.flexGrow = 1;
            action.style.flexShrink = 1;
            action.style.minWidth = 120;
            action.style.marginLeft = 6;
            // Long texts wrap onto a second line instead of being cut off in a narrow window.
            action.style.whiteSpace = WhiteSpace.Normal;
            action.tooltip = blocked ? f.blocked : f.action + (f.detail != null ? "\n" + f.detail : "");
            row.Add(action);

            // A blocked row saves nothing (it can't be ticked), so its savings cell stays empty.
            // SavesText puts "collision checks" on its own line after other savings, so the cell stays narrow and the
            // action keeps its room (an auto wrap here overlaps: the row height is measured before the wrap).
            Label saves = ToggleTweakUi.MakeLabel(blocked ? "" : SavesText(f), ToggleTweakStyle.LightGrey);
            saves.style.flexShrink = 0;
            saves.style.marginLeft = 6;
            saves.style.marginRight = 4;
            saves.style.unityTextAlign = TextAnchor.MiddleRight;
            row.Add(saves);
            return row;
        }

        // Row savings: "-1 PB, -2 tr, -1 col" and "-2 collision checks" on a second line when both are there.
        internal static string SavesText(CleanFinding f)
        {
            var parts = new List<string>();
            if (f.saves[0] != 0) parts.Add("-" + f.saves[0] + " PB");
            if (f.saves[1] != 0) parts.Add("-" + f.saves[1] + " tr");
            if (f.saves[2] != 0) parts.Add("-" + f.saves[2] + " col");
            string checks = f.saves[3] != 0 ? "-" + CleanFinder.Count(f.saves[3], "collision check", "collision checks") : null;
            if (parts.Count > 0)
                return string.Join(", ", parts.ToArray()) + (checks != null ? ",\n" + checks : "");
            if (checks != null)
                return checks;
            if (f.rule == CleanRule.UnusedCollider || f.rule == CleanRule.DuplicateCollider)
                return "-1 component";
            if (f.rule == CleanRule.EmptyFolder)
                return "-1 object";
            if (f.rule == CleanRule.IsAnimated)
                return "less CPU";
            return "tidier";
        }

        private void ApplyClean()
        {
            if (avatarRoot == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            RunScan(false); // The rows must match the avatar as it is now.
            List<CleanFinding> ticked = TickedFindings();
            if (ticked.Count == 0)
                return;

            var perRule = new int[CleanFinder.RuleTitles.Length];
            foreach (CleanFinding f in ticked)
                perRule[(int)f.rule]++;
            var parts = new List<string>();
            for (int r = 0; r < perRule.Length; r++)
                if (perRule[r] > 0)
                    parts.Add(CleanFinder.RuleCount(r, perRule[r]));
            string summary = string.Join(", ", parts.ToArray());

            int[] predicted = PredictClean(ticked);
            int[] before = StatsOf(scan);
            if (!EditorUtility.DisplayDialog(DialogTitle,
                "Clean " + CleanFinder.Count(ticked.Count, "row", "rows") + "?\n" + summary +
                "\n\nStats: " + string.Join(" / ", Array.ConvertAll(before, x => x.ToString())) +
                " -> " + string.Join(" / ", Array.ConvertAll(predicted, x => x.ToString())) +
                "\n\nCtrl+Z undoes it." + PrefabNote(), "Clean", "Cancel"))
                return;

            Cleaner.Result r2 = Cleaner.Apply(avatarRoot, ticked, projectData, summary);
            if (r2.error != null)
            {
                cleanMessage = "Clean failed and was undone: " + r2.error;
                cleanMessageIsError = true;
                ActionLog.Add("Clean", "Failed: " + r2.error, ActionLevel.Error);
                EditorUtility.DisplayDialog(DialogTitle, "Clean failed and nothing was changed.\n\n" + r2.error, "OK");
                RunScan(false);
                return;
            }

            RunScan(false);
            int[] actual = scan != null ? StatsOf(scan) : predicted;
            string change = StatsChange(before, actual);
            bool asPredicted = actual[0] == predicted[0] && actual[1] == predicted[1] && actual[2] == predicted[2] && actual[3] == predicted[3];
            NoteStatsInLastReport(change);
            if (asPredicted)
            {
                cleanMessage = null; // The stat boxes show it; the result is in the Settings log.
                cleanMessageIsError = false;
                ActionLog.Add("Clean", summary + "; " + change, ActionLevel.Ok);
            }
            else
            {
                cleanMessage = "Clean: " + summary + ". " + change + ", but the preview said " +
                    string.Join(" / ", Array.ConvertAll(predicted, x => x.ToString())) + ". Check the avatar, or press Ctrl+Z.";
                cleanMessageIsError = true;
                ActionLog.Add("Clean", summary + "; " + change + " (preview differed)", ActionLevel.Warning);
            }
            FillCleanBody();
        }

        // "Stats 30 / 341 / 5 / 490 -> 29 / 336 / 5 / 490" (or "Stats unchanged (...)").
        internal static string StatsChange(int[] before, int[] after)
        {
            string a = string.Join(" / ", Array.ConvertAll(before, x => x.ToString()));
            string b = string.Join(" / ", Array.ConvertAll(after, x => x.ToString()));
            return a == b ? "Stats unchanged (" + a + ")" : "Stats " + a + " -> " + b;
        }

        // Adds the real before/after stats to the newest Change history entry (written inside the Clean Undo step,
        // so Ctrl+Z still removes the whole entry).
        private void NoteStatsInLastReport(string change)
        {
            if (projectData == null || projectData.cleanReports == null || projectData.cleanReports.Count == 0)
                return;
            // Recorded right after the Apply (same editor event), so it joins the Apply's Undo group.
            Undo.RecordObject(projectData, "Component Tweak: Clean");
            projectData.cleanReports[0].summary += "  (" + change + ")";
            EditorUtility.SetDirty(projectData);
        }
    }
}

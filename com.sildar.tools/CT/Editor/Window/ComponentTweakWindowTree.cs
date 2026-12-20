using System;
using System.Collections.Generic;
using System.Linq;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Avatar tab: the list of PhysBones and colliders, grouped like Organize (one section per group, the add-ons, then the
    // colliders), with the search field, the Show and Check menus and the Organize summary. It is one flat, virtualized
    // ListView (only the visible rows exist), so it stays fast on big avatars; the section headers are rows of the same list.
    public partial class ComponentTweakWindow
    {
        private const float TreeRowHeight = 22f;
        private const string CollidersFoldKey = "\n colliders";

        // What one row of the list is.
        private const int KindHeader = 0;
        private const int KindSubHeader = 1;
        // The Colliders section gets body-part sub-headers from this many colliders on.
        private const int ColliderBucketMin = 8;
        private const int KindPbRow = 2;
        private const int KindColRow = 3;

        // Search text and the Show filters. Window fields only, not data.
        [SerializeField] private string scanSearch = "";
        [SerializeField] private bool onlyTT, onlyOff, onlyUnused, onlyShared;
        // Folded sections (group names, "\n addon <name>", CollidersFoldKey) and the open group editor.
        [SerializeField] private List<string> organizeFolded = new List<string>();
        // Open sub-groups (group + "\n" + sub-group key); folded by default.
        [SerializeField] private List<string> organizeSubOpen = new List<string>();
        [SerializeField] private bool organizeEditGroups;
        // Left / right twins on one row (Show menu), and the pairs the user opened into two rows (pair keys).
        [SerializeField] private bool pairRows = true;
        [SerializeField] private List<string> pairOpen = new List<string>();
        // Every PhysBone / collider name of the last scan (the letter-series check of SidePairs).
        private readonly HashSet<string> allPbNames = new HashSet<string>();
        private readonly HashSet<string> allColNames = new HashSet<string>();
        // Every sub-group key of the last list build (for Expand All), and the avatar's humanoid bones for the last scan.
        private readonly List<string> allSubKeys = new List<string>();
        [NonSerialized] private ScanResult humanoidFor;
        [NonSerialized] private HashSet<Transform> humanoidBones;

        // The whole list area under the stat bar, and its list.
        [NonSerialized] private VisualElement treeHost;
        [NonSerialized] private ListView treeList;
        [NonSerialized] private VisualElement treeSummary;
        [NonSerialized] private VisualElement organizeGroupBox;

        // The rows of the list now (headers and, for open sections, the rows).
        private readonly List<TreeItem> treeItems = new List<TreeItem>();

        // The scan lists sorted by cost. They are sorted again only when there is a new scan.
        [NonSerialized] private ScanResult sortedFor;
        private readonly List<PhysBoneInfo> sortedPhysBones = new List<PhysBoneInfo>();
        private readonly List<ColliderInfo> sortedColliders = new List<ColliderInfo>();
        // What the search and filters show now (used by "Check > All shown").
        private readonly List<PhysBoneInfo> shownPhysBones = new List<PhysBoneInfo>();
        private readonly List<ColliderInfo> shownColliders = new List<ColliderInfo>();

        // What Organize would do with every row (built again after each scan and each group change).
        [NonSerialized] private OrganizePlan organizePlan;
        private readonly Dictionary<Component, OrganizeEntry> entryOf = new Dictionary<Component, OrganizeEntry>();

        private class TreeItem
        {
            public int kind;
            public string headerText, note, foldKey;
            public string noteTooltip;             // header: hover text of the note when it is longer than the note
            public Color color;
            public bool colliders;                 // header: a section of colliders (icon, ticking type)
            public bool folded;                    // sub-header: shown folded
            public bool defaultOpen;               // sub-header: open unless in organizeFolded (collider buckets)
            public int indent;                     // 1 = inside a sub-group (sub-header and its rows)
            public List<Component> members;         // header: the shown rows of the section (for its tick box)
            public PhysBoneInfo pb;
            public ColliderInfo col;
            public OrganizeEntry entry;
            // A left / right pair on one row: pb / col / entry = left, pb2 / col2 / entry2 = right. pairKey is set on
            // the pair row and on both rows of an opened pair (the L/R chip).
            public PhysBoneInfo pb2;
            public ColliderInfo col2;
            public OrganizeEntry entry2;
            public string pairKey;
            // Header of an add-on section: the add-on's name (its "Edit this add-on" switch). Null for other rows.
            public string addonKey;
        }

        // Builds the search bar, the menus, the summary, the group editor, the status lines and the list.
        private VisualElement BuildTreeArea()
        {
            treeHost = new VisualElement();
            // Inside the Avatar tab's one scroll area: it takes the height of its rows (no own scrollbar).
            treeHost.style.flexGrow = 0;
            treeHost.style.flexShrink = 0;
            treeHost.style.marginTop = 4;

            var toolbar = new VisualElement();
            toolbar.style.flexDirection = FlexDirection.Row;
            toolbar.style.alignItems = Align.Center;
            toolbar.style.flexShrink = 0;
            toolbar.style.flexWrap = Wrap.Wrap;
            toolbar.style.paddingTop = 1;
            toolbar.style.paddingBottom = 2;

            // Collapse / Expand All on the left, then the search field and the menus.
            toolbar.Add(MakeFoldIconButton("d_scrollup", "Collapse All", CollapseAllTree, 0f));
            toolbar.Add(MakeFoldIconButton("d_scrolldown", "Expand All", ExpandAllTree, -1f));
            var search = new TextField { value = scanSearch ?? "", label = "Search" };
            search.labelElement.style.minWidth = 50;
            search.labelElement.style.width = 50;
            search.style.flexGrow = 1;
            search.style.flexShrink = 1;
            search.style.marginLeft = 6;
            ToggleTweakUi.RelaxMinWidth(search);
            // Set after RelaxMinWidth, which also sets the minimum width of the field itself to 0.
            search.style.minWidth = 120;
            search.RegisterValueChangedCallback(evt =>
            {
                scanSearch = evt.newValue ?? "";
                RebuildTreeItems();
            });
            toolbar.Add(search);

            Button show = null;
            show = ToggleTweakUi.MakeSmallButton(ShowButtonText(), "Which rows the list shows.", () => ShowFilterMenu(show.worldBound), 4f);
            toolbar.Add(show);
            Button check = null;
            check = ToggleTweakUi.MakeSmallButton("Check ▾",
                "Check rows to edit them together (PhysBones or colliders).",
                () => ShowCheckMenu(check.worldBound), 4f);
            toolbar.Add(check);
            Button set = null;
            set = ToggleTweakUi.MakeSmallButton("Set ▾",
                "Turn grab, pose or reset on or off for the checked PhysBones.",
                () => ShowSetMenu(set.worldBound), 4f);
            toolbar.Add(set);
            treeHost.Add(toolbar);

            // The Organize line: the summary, Groups... right after it (Organize / Back to bones: the bottom bar).
            // The summary does not grow, so the button sits next to the text it belongs to (TT ADR 2026-11-23-tt-buttons-next-to-their-content).
            var organizeLine = new VisualElement();
            organizeLine.style.flexDirection = FlexDirection.Row;
            organizeLine.style.alignItems = Align.Center;
            organizeLine.style.flexWrap = Wrap.Wrap;
            organizeLine.style.flexShrink = 0;
            organizeLine.style.marginBottom = 2;
            treeSummary = new VisualElement();
            treeSummary.style.flexGrow = 0;
            treeSummary.style.flexShrink = 1;
            treeSummary.style.minWidth = 120;
            organizeLine.Add(treeSummary);
            // Groups... is on this line.
            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.flexShrink = 0;
            AddOrganizeButtons(buttons);
            organizeLine.Add(buttons);
            treeHost.Add(organizeLine);

            // The group editor (Groups... button): built here once per tab build, so a rescan never drops typed text.
            organizeGroupBox = organizeEditGroups && projectData != null ? BuildGroupEditor() : null;
            if (organizeGroupBox != null)
                treeHost.Add(organizeGroupBox);

            treeStatus = new VisualElement();
            treeStatus.style.flexShrink = 0;
            treeHost.Add(treeStatus);

            treeList = new ListView();
            treeList.itemsSource = treeItems;
            treeList.makeItem = MakeTreeRow;
            treeList.bindItem = BindTreeRow;
            treeList.fixedItemHeight = TreeRowHeight;
            treeList.virtualizationMethod = CollectionVirtualizationMethod.FixedHeight;
            treeList.selectionType = SelectionType.None;
            treeList.showAlternatingRowBackgrounds = AlternatingRowBackground.None;
            treeList.showBorder = false;
            treeList.style.flexGrow = 0;
            treeList.style.flexShrink = 0;
            ScrollView inner = treeList.Q<ScrollView>();
            if (inner != null)
                inner.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            // The list uses the full width: no margin or padding, only the scrollbar takes room.
            treeList.style.marginLeft = 0;
            treeList.style.marginRight = 0;
            treeList.style.paddingLeft = 0;
            treeList.style.paddingRight = 0;
            treeList.style.alignSelf = Align.Stretch;
            treeHost.Add(treeList);

            return treeHost;
        }

        // 'Hide add-ons': hides the rows of add-on parts (MA, VRCFury Armature Link). Shown as "Add-ons" in the Show menu.
        [SerializeField] private bool hideAddons;

        private string ShowButtonText()
        {
            // Every filter that hides rows counts, hidden add-ons too.
            int n = (hideAddons ? 1 : 0) + (onlyTT ? 1 : 0) + (onlyOff ? 1 : 0) + (onlyUnused ? 1 : 0) + (onlyShared ? 1 : 0);
            return n > 0 ? "Show (" + n + ") ▾" : "Show ▾";
        }

        private void ShowFilterMenu(Rect button)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Add-ons (MA, VRCFury)"), !hideAddons, () => { hideAddons = !hideAddons; RebuildContent(); });
            menu.AddItem(new GUIContent("Left and right on one row"), pairRows, () => { pairRows = !pairRows; RebuildTreeItems(); });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Only in a TT toggle"), onlyTT, () => { onlyTT = !onlyTT; RebuildContent(); });
            menu.AddItem(new GUIContent("Only off (disabled or inactive)"), onlyOff, () => { onlyOff = !onlyOff; RebuildContent(); });
            menu.AddItem(new GUIContent("Only unused colliders"), onlyUnused, () => { onlyUnused = !onlyUnused; RebuildContent(); });
            menu.AddItem(new GUIContent("Only shared colliders"), onlyShared, () => { onlyShared = !onlyShared; RebuildContent(); });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Show all"), false, () =>
            {
                hideAddons = false;
                onlyTT = onlyOff = onlyUnused = onlyShared = false;
                RebuildContent();
            });
            menu.DropDown(button);
        }

        private void ShowCheckMenu(Rect button)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("All shown"), false, SelectShown);
            menu.AddItem(new GUIContent("None"), false, SelectNone);
            menu.AddItem(new GUIContent("Same settings as checked"), false, SelectSameSettings);
            menu.DropDown(button);
        }

        // The fold arrow of a section header: Toggle Tweak's fold button (boxed foldout icon), so both tools look alike.
        // The whole header bar handles the click, so the button itself ignores the mouse (no double toggle).
        internal static void SetFoldGlyph(Button button, bool folded)
        {
            ToggleTweakUi.SetFoldState(button, folded);
        }

        private static Button MakeFoldGlyph(bool folded)
        {
            Button button = ToggleTweakUi.MakeFoldButton(folded, null);
            button.pickingMode = PickingMode.Ignore;
            button.style.height = ToggleTweakUi.PickBoxWidth;
            button.style.marginRight = ToggleTweakUi.PickBoxGap;
            return button;
        }

        // A foldable section title bar (Clean rules, Colliders tab): fold arrow, bold title, grey note on the right, a
        // coloured line on the left. A click folds or opens it (the key is kept in 'folds') and calls redraw.
        // partBox: an optional group box after the fold arrow (fold, box, name); a click on it does not fold the bar.
        private static VisualElement MakeSectionHeader(List<string> folds, string foldKey, string title, string help, Color color,
            string note, Action redraw, Toggle partBox = null)
        {
            bool folded = folds.Contains(foldKey);
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.marginTop = 6;
            bar.style.height = TreeRowHeight - 2;
            ToggleTweakUi.StyleSectionBar(bar, color);
            bar.style.paddingTop = 0;
            bar.style.paddingBottom = 0;
            bar.tooltip = help;
            bar.Add(MakeFoldGlyph(folded));
            if (partBox != null)
                bar.Add(partBox); // Pick list (STYLE.md): fold, box, name.
            Label name = ToggleTweakUi.MakeLabel(title, null, FontStyle.Bold);
            name.style.flexGrow = 1;
            bar.Add(name);
            if (!string.IsNullOrEmpty(note))
                bar.Add(ToggleTweakUi.MakeLabel(note, ToggleTweakStyle.Grey, marginRight: 6));
            bar.RegisterCallback<ClickEvent>(evt =>
            {
                // A button on the bar (Apply all suggestions) does its own job and does not fold the section.
                var target = evt.target as VisualElement;
                if (target != null && (target is Button || target.GetFirstAncestorOfType<Button>() != null))
                    return;
                if (target != null && (target is Toggle || target.GetFirstAncestorOfType<Toggle>() != null))
                    return;
                if (!folds.Remove(foldKey))
                    folds.Add(foldKey);
                redraw();
            });
            return bar;
        }

        private void CollapseAllTree()
        {
            foreach (TreeItem item in treeItems)
                if (item.kind == KindHeader && !organizeFolded.Contains(item.foldKey))
                    organizeFolded.Add(item.foldKey);
            organizeSubOpen.Clear();
            RebuildTreeItems();
        }

        // A small fixed-width icon button for Collapse All / Expand All (Core has the one copy, shared with Toggle Tweak).
        private static Button MakeFoldIconButton(string iconName, string fallbackText, Action onClick, float marginLeft)
            => ToggleTweakUi.MakeFoldIconButton(iconName, fallbackText, onClick, marginLeft);

        // Sorts the scan lists by cost: PhysBones by transforms x colliders, colliders by the checks they add.
        private void SortScanLists()
        {
            if (sortedFor == scan)
                return;
            sortedFor = scan;

            sortedPhysBones.Clear();
            sortedColliders.Clear();
            if (scan == null)
                return;

            sortedPhysBones.AddRange(scan.physBones);
            sortedPhysBones.Sort((a, b) =>
            {
                int r = b.Cost.CompareTo(a.Cost);
                if (r != 0) return r;
                r = b.transforms.CompareTo(a.transforms);
                if (r != 0) return r;
                r = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                if (r != 0) return r;
                return string.Compare(a.objectPath, b.objectPath, StringComparison.Ordinal);
            });

            sortedColliders.AddRange(scan.colliders);
            sortedColliders.Sort((a, b) =>
            {
                int r = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                if (r != 0) return r;
                return string.Compare(a.objectPath, b.objectPath, StringComparison.Ordinal);
            });
        }

        private static bool NameMatches(string displayName, Component component, string text)
        {
            if (text.Length == 0)
                return true;
            if (displayName != null && displayName.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return component != null && component.name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool FiltersOn { get { return onlyTT || onlyOff || onlyUnused || onlyShared; } }

        private bool Passes(PhysBoneInfo pb, string text)
        {
            if (hideAddons && (pb.isAddon || pb.addonEdit) || onlyUnused || onlyShared)
                return false;
            if (onlyTT && pb.ttUsers.Count == 0 || onlyOff && pb.enabled && pb.activeInHierarchy)
                return false;
            return NameMatches(pb.DisplayName, pb.component, text) && PartFilterPasses(pb);
        }

        private bool Passes(ColliderInfo c, string text)
        {
            if (hideAddons && (c.isAddon || c.addonEdit) || onlyOff)
                return false;
            if (onlyTT && c.ttUsers.Count == 0 || onlyUnused && !c.Unused || onlyShared && !c.Shared)
                return false;
            return NameMatches(c.DisplayName, c.component, text) && PartFilterPasses(c);
        }

        // Builds the rows again from the last scan and plan, the search text, the filters and the fold state.
        // The same list object is kept, so the scroll position stays.
        private void RebuildTreeItems()
        {
            if (treeList == null)
                return;

            treeItems.Clear();
            shownPhysBones.Clear();
            shownColliders.Clear();

            bool have = scan != null && avatarRoot != null && organizePlan != null;
            treeHost.style.display = have ? DisplayStyle.Flex : DisplayStyle.None;

            if (have)
            {
                SortScanLists();
                rowPickData = projectData;
                string text = (scanSearch ?? "").Trim();
                bool narrowed = text.Length > 0 || FiltersOn || PartFilterOn;

                foreach (PhysBoneInfo pb in sortedPhysBones)
                    if (Passes(pb, text))
                        shownPhysBones.Add(pb);
                foreach (ColliderInfo c in sortedColliders)
                    if (Passes(c, text))
                        shownColliders.Add(c);
                allPbNames.Clear();
                allColNames.Clear();
                foreach (PhysBoneInfo pb in sortedPhysBones)
                    allPbNames.Add(pb.DisplayName);
                foreach (ColliderInfo c in sortedColliders)
                    allColNames.Add(c.DisplayName);

                // PhysBones by group, in group order; inside a group the sub-groups by cost, then the other rows by cost.
                // Sub-groups come from every chain of the group (not only the shown ones), so they stay the same.
                allSubKeys.Clear();
                if (humanoidFor != scan)
                {
                    humanoidFor = scan;
                    humanoidBones = BodyZones.HumanoidBones(scan.avatar);
                }
                List<string> groupNames = KeywordGroups.AllGroupNames(projectData);
                foreach (string group in groupNames)
                {
                    var rows = shownPhysBones.Where(pb => EntryOf(pb).addon == null && EntryOf(pb).group == group).ToList();
                    if (rows.Count == 0 && (narrowed || group == KeywordGroups.Unsorted))
                        continue;
                    var all = sortedPhysBones.Where(pb => EntryOf(pb).addon == null && EntryOf(pb).group == group).ToList();
                    List<SubGroups.SubGroup> subs = SubGroups.Build(all, humanoidBones, avatarRoot.transform);
                    foreach (SubGroups.SubGroup sub in subs)
                        allSubKeys.Add(group + "\n" + sub.key);
                    AddSection(group, group + " (" + rows.Count + ")", "goes to " + OrganizePlanner.PhysBoneRootName + " / " + group,
                        ToggleTweakStyle.Blue, false, rows.Cast<object>(), subs, narrowed);
                }

                // Add-ons: one read-only section per prefab (its PhysBones and colliders), with the body area it is for.
                var addonNames = new List<string>();
                foreach (PhysBoneInfo pb in shownPhysBones)
                    if (EntryOf(pb).addon != null && !addonNames.Contains(EntryOf(pb).addon))
                        addonNames.Add(EntryOf(pb).addon);
                foreach (ColliderInfo c in shownColliders)
                    if (EntryOf(c).addon != null && !addonNames.Contains(EntryOf(c).addon))
                        addonNames.Add(EntryOf(c).addon);
                addonNames.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string addon in addonNames)
                {
                    var pbs = shownPhysBones.Where(pb => EntryOf(pb).addon == addon).ToList();
                    var cols = shownColliders.Where(c => EntryOf(c).addon == addon).ToList();
                    int headerAt = treeItems.Count;
                    string noteTip;
                    AddSection("\n addon " + addon, "Add-on / " + addon + " (" + pbs.Count + " PB, " + cols.Count + " col)",
                        AddonNote(addon, pbs, out noteTip), ToggleTweakStyle.Grey, false, pbs.Cast<object>().Concat(cols.Cast<object>()));
                    treeItems[headerAt].addonKey = addon;
                    treeItems[headerAt].noteTooltip = noteTip;
                }

                // Colliders: one list under the collider container (add-on colliders are in their add-on section).
                var colliders = shownColliders.Where(c => EntryOf(c).addon == null).ToList();
                if (colliders.Count > 0 || !narrowed)
                {
                    int unused = colliders.Count(c => c.Unused);
                    // 8+ colliders on a humanoid: sub-headers by body part (default open). The map is built first (FillScanBody).
                    Func<object, string> bucketOf = null;
                    if (colliders.Count >= ColliderBucketMin && bodyMap != null && bodyMap.humanoid)
                    {
                        var bucket = new Dictionary<ColliderInfo, string>();
                        foreach (ColliderInfo c in colliders)
                            bucket[c] = BodyZones.BucketOf(bodyMap, c);
                        bucketOf = r => bucket[(ColliderInfo)r];
                    }
                    AddSection(CollidersFoldKey, "Colliders (" + colliders.Count + (unused > 0 ? ", " + unused + " unused" : "") + ")",
                        "goes to " + OrganizePlanner.ColliderRootName, ToggleTweakStyle.Green, true, colliders.Cast<object>(),
                        null, narrowed, bucketOf);
                }
            }

            UpdateBadgeCellWidth();
            // The list is as tall as its rows, so the tab's scroll area scrolls it (one scrollbar).
            treeList.style.height = Mathf.Max(1, treeItems.Count) * TreeRowHeight + 2f;
            treeList.RefreshItems();
            ShowEmptyReason(have && treeItems.Count == 0);
        }

        // An empty list says why: the search, the body map filter, the Show menu (hidden add-ons are a common cause).
        [NonSerialized] private bool emptyMessageShown;

        private void ShowEmptyReason(bool empty)
        {
            if (!empty)
            {
                if (emptyMessageShown)
                {
                    emptyMessageShown = false;
                    ShowTreeMessage(null);
                }
                return;
            }
            var why = new List<string>();
            if ((scanSearch ?? "").Trim().Length > 0)
                why.Add("the search");
            if (PartFilterOn)
                why.Add("the body map filter");
            if (FiltersOn)
                why.Add("the Show menu");
            if (hideAddons && scan != null && (scan.physBones.Any(p => p.isAddon || p.addonEdit) || scan.colliders.Any(c => c.isAddon || c.addonEdit)))
                why.Add("hidden add-ons (Show > Add-ons)");
            emptyMessageShown = true;
            ShowTreeMessage("Nothing to show" + (why.Count > 0 ? " with " + string.Join(", ", why.ToArray()) : "") + ".");
        }

        // One section: its header row, then (when open) its sub-groups (a sub-header, then its rows when open) and the other
        // rows. A narrowed list (search, filters) opens every sub-group and hides empty ones, so no hit is hidden.
        private void AddSection(string foldKey, string title, string note, Color color, bool colliders, IEnumerable<object> rows,
            List<SubGroups.SubGroup> subs = null, bool narrowed = false, Func<object, string> bucketOf = null)
        {
            var list = rows.ToList();
            var header = new TreeItem
            {
                kind = KindHeader, foldKey = foldKey, headerText = title, note = note, color = color,
                colliders = colliders || list.Count > 0 && list.All(r => r is ColliderInfo),
                members = new List<Component>()
            };
            treeItems.Add(header);
            bool open = !organizeFolded.Contains(foldKey);
            foreach (object r in list)
            {
                var pb = r as PhysBoneInfo;
                var c = r as ColliderInfo;
                Component comp = pb != null ? (Component)pb.component : c != null ? c.component : null;
                // The header's tick box ticks one type only: the PhysBones of a mixed add-on section.
                if (comp != null && (pb != null) != header.colliders)
                    header.members.Add(comp);
            }
            if (!open)
                return;

            var inSub = new HashSet<PhysBoneInfo>();
            if (subs != null)
                foreach (SubGroups.SubGroup sub in subs)
                {
                    var shown = list.OfType<PhysBoneInfo>().Where(pb => sub.members.Contains(pb)).ToList();
                    inSub.UnionWith(sub.members);
                    if (shown.Count == 0)
                        continue;
                    string key = foldKey + "\n" + sub.key;
                    bool subOpen = narrowed || organizeSubOpen.Contains(key);
                    treeItems.Add(new TreeItem
                    {
                        kind = KindSubHeader, foldKey = key, headerText = sub.name + " (" + shown.Count + ")", color = ToggleTweakStyle.Grey,
                        note = CountText.Of(shown.Sum(pb => pb.transforms), "transform") + "  ·  " + CountText.Of(shown.Sum(pb => pb.checks), "check"),
                        folded = !subOpen, indent = 1,
                        members = shown.Where(pb => pb.component != null).Select(pb => (Component)pb.component).ToList()
                    });
                    if (subOpen)
                        AddRows(shown.Cast<object>().ToList(), 1);
                }
            if (bucketOf != null)
            {
                // Body-part buckets (colliders): open by default, so a folded one is in organizeFolded. Pairs stay inside a bucket.
                foreach (string bucket in BodyZones.Buckets)
                {
                    var shown = list.Where(r => bucketOf(r) == bucket).ToList();
                    if (shown.Count == 0)
                        continue;
                    string key = foldKey + "\n col " + bucket;
                    bool bucketOpen = narrowed || !organizeFolded.Contains(key);
                    var cols = shown.OfType<ColliderInfo>().ToList();
                    int unusedHere = cols.Count(c => c.Unused);
                    treeItems.Add(new TreeItem
                    {
                        kind = KindSubHeader, foldKey = key, headerText = bucket + " (" + shown.Count + ")", color = ToggleTweakStyle.Grey,
                        note = CountText.Of(cols.Sum(c => c.checksAdded), "check") + (unusedHere > 0 ? "  ·  " + unusedHere + " unused" : ""),
                        folded = !bucketOpen, defaultOpen = true, indent = 1, colliders = true,
                        members = cols.Where(c => c.component != null).Select(c => (Component)c.component).ToList()
                    });
                    if (bucketOpen)
                        AddRows(shown, 1);
                }
                return;
            }
            AddRows(list.Where(r => !(r is PhysBoneInfo) || !inSub.Contains((PhysBoneInfo)r)).ToList(), 0);
        }

        // The data rows of one scope (a section or a sub-group), in order. Left / right twins become one row at the place
        // of the first of the two (or two rows next to each other when the user opened the pair). Pairs never mix types.
        private void AddRows(List<object> rows, int indent)
        {
            var pairOf = new Dictionary<object, object[]>();
            if (pairRows)
            {
                FindPairs(rows.OfType<PhysBoneInfo>().ToList(), pb => pb.DisplayName, pb => pb.chainRoot != null ? pb.chainRoot
                    : pb.component != null ? pb.component.transform : null, allPbNames, pairOf);
                FindPairs(rows.OfType<ColliderInfo>().ToList(), c => c.DisplayName, c => c.rootTransform != null ? c.rootTransform
                    : c.component != null ? c.component.transform : null, allColNames, pairOf);
            }
            var done = new HashSet<object>();
            foreach (object r in rows)
            {
                if (done.Contains(r))
                    continue;
                object[] pair;
                if (!pairOf.TryGetValue(r, out pair))
                {
                    treeItems.Add(RowItem(r, indent, null));
                    continue;
                }
                done.Add(pair[0]);
                done.Add(pair[1]);
                string key = PairKey(pair[0]) + "\n" + PairKey(pair[1]);
                if (pairOpen.Contains(key))
                {
                    treeItems.Add(RowItem(pair[0], indent, key));
                    treeItems.Add(RowItem(pair[1], indent, key));
                    continue;
                }
                TreeItem item = RowItem(pair[0], indent, key);
                var pb2 = pair[1] as PhysBoneInfo;
                if (pb2 != null)
                {
                    item.pb2 = pb2;
                    item.entry2 = EntryOf(pb2);
                }
                else
                {
                    item.col2 = (ColliderInfo)pair[1];
                    item.entry2 = EntryOf(item.col2);
                }
                treeItems.Add(item);
            }
        }

        private TreeItem RowItem(object r, int indent, string pairKey)
        {
            var pb = r as PhysBoneInfo;
            var c = r as ColliderInfo;
            return pb != null
                ? new TreeItem { kind = KindPbRow, pb = pb, entry = EntryOf(pb), indent = indent, pairKey = pairKey }
                : new TreeItem { kind = KindColRow, col = c, entry = EntryOf(c), indent = indent, pairKey = pairKey };
        }

        private static string PairKey(object r)
        {
            var pb = r as PhysBoneInfo;
            return pb != null ? BodyZones.KeyOf(pb) : BodyZones.KeyOf((ColliderInfo)r);
        }

        // SidePairs on one type: pairOf[item] = { left, right } for both items of every pair.
        private void FindPairs<T>(List<T> items, Func<T, string> name, Func<T, Transform> root, HashSet<string> allNames,
            Dictionary<object, object[]> pairOf)
        {
            if (items.Count < 2)
                return;
            Transform avatar = avatarRoot != null ? avatarRoot.transform : null;
            var names = items.Select(name).ToList();
            var xs = items.Select(i =>
            {
                Transform t = root(i);
                return t == null ? 0f : avatar != null ? avatar.InverseTransformPoint(t.position).x : t.position.x;
            }).ToList();
            foreach (SidePairs.Pair p in SidePairs.Find(names, xs, allNames))
            {
                var pair = new object[] { items[p.left], items[p.right] };
                pairOf[pair[0]] = pair;
                pairOf[pair[1]] = pair;
            }
        }

        // Expand All: every section and every sub-group open.
        private void ExpandAllTree()
        {
            organizeFolded.Clear();
            RebuildTreeItems();
            organizeSubOpen.Clear();
            organizeSubOpen.AddRange(allSubKeys);
            RebuildTreeItems();
        }

        private OrganizeEntry EntryOf(PhysBoneInfo pb)
        {
            OrganizeEntry e;
            return pb.component != null && entryOf.TryGetValue(pb.component, out e) ? e : new OrganizeEntry { pb = pb, group = KeywordGroups.Unsorted, state = MoveState.Blocked, reason = "The component is missing." };
        }

        private OrganizeEntry EntryOf(ColliderInfo c)
        {
            OrganizeEntry e;
            return c.component != null && entryOf.TryGetValue(c.component, out e) ? e : new OrganizeEntry { col = c, state = MoveState.Blocked, reason = "The component is missing." };
        }

        // The body area an add-on is for: the keyword group of the prefab name, else the most common group of its PhysBones.
        // The note of an add-on section, short so it fits next to the title and the Edit switch: body area, new bones of its
        // Merge Armature, doubled colliders, "edited" when the switch is on. The tooltip says the same in full.
        private string AddonNote(string addon, List<PhysBoneInfo> pbs, out string tooltip)
        {
            var parts = new List<string>();
            var full = new List<string>();
            string area = AddonArea(addon, pbs);
            if (area != null)
            {
                parts.Add(area);
                full.Add("For: " + area + ".");
            }
            AddonSummary sum;
            if (scan != null && scan.addons.TryGetValue(addon, out sum))
            {
                if (sum.mergeTarget != null)
                {
                    parts.Add("+" + sum.newBones + (sum.newBones == 1 ? " bone" : " bones"));
                    full.Add("Merge Armature into " + sum.mergeTarget + ": " + CountText.Of(sum.newBones, "new bone") + ", " +
                        sum.mergedBones + " merged into the avatar's bones.");
                }
                if (sum.doubled.Count > 0)
                {
                    parts.Add(sum.doubled.Count + " doubled");
                    full.Add(CountText.Of(sum.doubled.Count, "collider") + " on clone bones " + (sum.doubled.Count == 1 ? "doubles an avatar collider" : "double avatar colliders") + " after the merge.");
                }
            }
            bool edited = AddonEdits.IsEdited(projectData, addon);
            if (edited)
                parts.Add("edited");
            full.Add(edited ? "Edited: Clean, Set and Add Body Colliders can change it." : "Read only: turn on Edit to change it.");
            tooltip = string.Join("\n", full.ToArray());
            return string.Join("  ·  ", parts.ToArray());
        }

        // The "Edit" switch of an add-on section: saved in the data asset (one Undo step), then a rescan unlocks or locks it.
        private void SetAddonEdit(string addon, bool on)
        {
            if (projectData == null || string.IsNullOrEmpty(addon))
                return;
            AddonEdits.Set(projectData, addon, on);
            string result = addon + (on ? ": edited (Clean, Set and Add Body Colliders can change it)" : ": read only again");
            ActionLog.Add("Edit add-on", result, ActionLevel.Ok);
            // The message line above the list (it stays until the next Organize, Undo or Redo).
            organizeMessage = "Add-on " + result + ".";
            organizeMessageIsError = false;
            RunScan(false);
        }

        private string AddonArea(string addon, List<PhysBoneInfo> pbs)
        {
            string byName = KeywordGroups.GroupOf(addon, projectData);
            if (byName != KeywordGroups.Unsorted)
                return byName;
            return pbs.Select(pb => KeywordGroups.GroupOf(pb.DisplayName, projectData))
                .Where(g => g != KeywordGroups.Unsorted)
                .GroupBy(g => g).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        }

        // Called after every scan (from FillScanBody) and after every group change: builds the Organize plan again, drops
        // ticks of components that are gone, and redraws the summary and the list. It never changes Unity's selection.
        private void RefreshTree()
        {
            organizePlan = scan != null && avatarRoot != null ? OrganizePlanner.Build(scan, projectData) : null;
            entryOf.Clear();
            if (organizePlan != null)
                foreach (OrganizeEntry e in organizePlan.physBones.Concat(organizePlan.colliders))
                    if (e.Component != null)
                        entryOf[e.Component] = e;
            FillOrganizeSummary();
            if (treeList == null)
                return;
            int pruned = PruneTicks();
            if (pruned > 0 && ticked.Count > 0)
                treeMessage = CountText.Of(pruned, "checked item") + (pruned == 1 ? " is" : " are") + " gone and " + (pruned == 1 ? "was" : "were") + " unchecked.";
            RebuildTreeItems();
            UpdateTreeStatus();
        }
    }
}

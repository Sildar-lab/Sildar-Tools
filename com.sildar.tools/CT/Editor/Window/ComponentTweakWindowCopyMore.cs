using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Copy tab, the extra groups: Other components (the list comes from the source), Add-on prefabs
    // (one tick per prefab found on the source) and Transforms (Position / Rotation / Scale). The work is done by
    // ComponentCopier; this file is the state, the three groups and the options handed to the copier.
    public partial class ComponentTweakWindow
    {
        // Saved with the window. The default is "on" for the overrides, so the saved flag is the opposite.
        // The Add-ons part has no flag of its own: it is on when at least one add-on is ticked (group box).
        [SerializeField] private bool copyNoOverrides;
        [SerializeField] private List<string> copyAddonSkip = new List<string>();
        [SerializeField] private bool copyPos, copyRot, copyScl;
        [SerializeField] private List<string> copyXformSkip = new List<string>();   // paths of objects unticked in the Transforms list
        [SerializeField] private bool copyXformOpen;

        [NonSerialized] private List<CopyType> copyOthers;
        [NonSerialized] private GameObject copyOthersFor;
        [NonSerialized] private List<CopyTransformEntry> copyXformCands;
        [NonSerialized] private List<string> copyXformUnclear = new List<string>();   // paths left out: two objects share a name
        [NonSerialized] private GameObject copyXformSource, copyXformAvatar;
        [NonSerialized] private int copyXformFlags;
        [NonSerialized] private HashSet<string> copyXformGroupsOpen = new HashSet<string>();
        // Counts per type outside the add-ons (SourceCount) and the safety checks of the source, made once per source.
        [NonSerialized] private Dictionary<string, int> copyCounts;
        [NonSerialized] private GameObject copyCountsFor;
        [NonSerialized] private string copyCountsSkipKey;   // copyAddonSkip when the counts were made
        [NonSerialized] private bool copyAddonsActive;      // AnyAddonTicked() when the counts were made
        [NonSerialized] private SafetyChecks copySrcSafety;
        // SourceAddons(), made once per source.
        [NonSerialized] private List<KeyValuePair<string, string>> copyAddonList;
        [NonSerialized] private GameObject copyAddonListFor;

        // The script types on the source outside the catalog (Other components). Built once per source, again after a scan or a copy.
        private List<CopyType> OtherCopyTypes()
        {
            if (copySource == null)
                return new List<CopyType>();
            if (copyOthers == null || copyOthersFor != copySource)
            {
                copyOthers = CopyTypes.BuildOthers(copySource);
                copyOthersFor = copySource;
            }
            return copyOthers;
        }

        // The objects the Transforms list shows: on both avatars, and the chosen values differ. Cached; a scan or a change of the
        // source, the target or the three ticks makes it again.
        private List<CopyTransformEntry> XformCandidates()
        {
            int flags = (copyPos ? 1 : 0) | (copyRot ? 2 : 0) | (copyScl ? 4 : 0);
            if (copySource == null || CopyTarget == null || flags == 0)
                return new List<CopyTransformEntry>();
            // An object deleted on either avatar since the list was made: make it again (it threw MissingReferenceException; audit CP-2).
            bool stale = copyXformCands != null && copyXformCands.Exists(c => c.source == null || c.target == null);
            if (stale || copyXformCands == null || copyXformSource != copySource || copyXformAvatar != CopyTarget || copyXformFlags != flags)
            {
                SafetyChecks targetSafety = scan != null && scan.avatar == CopyTarget ? SafetyChecks.For(scan) : SafetyChecks.For(CopyTarget);
                copyXformUnclear = new List<string>();
                copyXformCands = CopyTransforms.Candidates(copySource, CopyTarget, copyPos, copyRot, copyScl, SourceSafety(), targetSafety,
                    copyXformUnclear);
                copyXformSource = copySource;
                copyXformAvatar = CopyTarget;
                copyXformFlags = flags;
            }
            return copyXformCands;
        }

        // True when at least one listed object is ticked and can change (Copy then has something to do even with no type ticked).
        private bool AnyXformTicked()
        {
            if (!(copyPos || copyRot || copyScl))
                return false;
            foreach (CopyTransformEntry c in XformCandidates())
                if (c.blocker == null && !copyXformSkip.Contains(c.path))
                    return true;
            return false;
        }

        // The add-ons on the source: the unpacked ones (AddonUnpacked.Find, direct children of the root) first, then the outermost
        // prefab instances below the source root: path and name.
        // Made once per source (it walks the whole source); ClearCopyCaches drops it.
        private List<KeyValuePair<string, string>> SourceAddons()
        {
            if (copyAddonList == null || copyAddonListFor != copySource)
            {
                copyAddonList = FindSourceAddons();
                copyAddonListFor = copySource;
            }
            return copyAddonList;
        }

        private List<KeyValuePair<string, string>> FindSourceAddons()
        {
            var list = new List<KeyValuePair<string, string>>();
            if (copySource == null)
                return list;
            Transform root = copySource.transform;
            var roots = new HashSet<Transform>();
            foreach (Transform u in AddonUnpacked.Find(root))
            {
                roots.Add(u);
                list.Add(new KeyValuePair<string, string>(u.name, u.name));
            }
            foreach (Transform t in copySource.GetComponentsInChildren<Transform>(true))
            {
                if (!AddonPrefabs.IsAddonRoot(t, root))
                    continue;
                bool inside = false;
                for (Transform p = t.parent; p != null && p != root; p = p.parent)
                    if (roots.Contains(p))
                        inside = true;
                if (inside)
                    continue;
                roots.Add(t);
                list.Add(new KeyValuePair<string, string>(AddonPrefabs.PathOf(t, root), t.name));
            }
            return list;
        }

        // Where an add-on row says it lands on this avatar: new (under its parent or the root), or skipped because the name is taken.
        private string AddonLanding(string path)
        {
            if (CopyTarget == null || copySource == null)
                return "";
            string target = CopyTarget.name;
            Transform source = copySource.transform.Find(path);
            if (source == null)
                return "";
            // Same rule as AddonPrefabs.Decide: the parent is found by path, else the avatar root; a same-named child there = skipped.
            int cut = path.LastIndexOf('/');
            Transform parent = cut < 0 ? CopyTarget.transform : CopyTarget.transform.Find(path.Substring(0, cut));
            bool atRoot = parent == null;
            if (atRoot)
                parent = CopyTarget.transform;
            if (parent.Find(source.name) != null)
                return "skipped, already on " + target;
            if (cut < 0)
                return "new under " + target;
            return atRoot ? "new under " + target + " (no " + path.Substring(0, cut) + " there)"
                : "new in " + target + "/" + path.Substring(0, cut);
        }

        private bool IsUnpackedAddon(string path)
        {
            Transform t = copySource == null ? null : copySource.transform.Find(path);
            return t != null && AddonUnpacked.IsRoot(t, copySource.transform);
        }

        // True when at least one add-on is ticked (the Add-ons group box is [x] or [-]); none ticked = nothing to copy there.
        private bool AnyAddonTicked()
        {
            foreach (KeyValuePair<string, string> a in SourceAddons())
                if (!copyAddonSkip.Contains(a.Key))
                    return true;
            return false;
        }

        // Add-ons, overrides and transforms go on the options too (BuildCopyOptions sets the Options bar's three).
        private void AddCopyMoreOptions(CopyOptions o)
        {
            o.addonPrefabs = SourceAddons().Count > 0;   // on while the source has add-ons: the skip list leaves the unticked ones out
            o.addonOverrides = !copyNoOverrides;
            foreach (string path in copyAddonSkip)
                o.addonSkip.Add(path);
            o.copyPosition = copyPos;
            o.copyRotation = copyRot;
            o.copyScale = copyScl;
            foreach (string path in copyXformSkip)
                o.transformSkip.Add(path);
            AddBlendOptions(o);
        }

        // ------------------------------------------------------------------- groups

        // The avatar of this window has no VRC Avatar Descriptor: say so, and offer an empty one (the other way is to tick
        // "VRC Avatar Descriptor" under Other components and copy it from the source).
        private void AddNoDescriptorNote(VisualElement body)
        {
            if (CopyTarget == null || CopyTarget.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>() != null)
                return;
            var box = new HelpBox(CopyTarget.name + " has no VRC Avatar Descriptor. Copy one (check it under Other components) or add an empty one.", HelpBoxMessageType.Info);
            box.style.flexShrink = 0;
            var add = ToggleTweakUi.MakeSmallButton("Add empty Descriptor",
                "Add a VRC Avatar Descriptor with the SDK's default values to " + CopyTarget.name + ". Ctrl+Z undoes it.", () =>
                {
                    AddEmptyDescriptor(CopyTarget);
                    RefreshAfterCopyEdit();
                    FillCopyBody();
                });
            add.style.alignSelf = Align.FlexStart;
            box.Add(add);
            body.Add(box);
        }

        // After the type lists: Other components, then the Options bar of all types (also with no source), Add-ons, Transforms, Blendshapes.
        private void AddCopyMoreGroups(VisualElement body, List<CopyType> shown)
        {
            if (copySource != null)
                AddCopyGroup(body, CopyTypes.GroupOther, OtherCopyTypes());
            VisualElement options = MakeCopyOptionsBar();
            options.style.marginTop = 6;
            body.Add(options);
            if (copySource == null)
                return;
            AddAddonGroup(body);
            AddTransformGroup(body);
            AddBlendGroup(body);
        }

        private static VisualElement MakeSectionTitle(string text, string tooltip)
        {
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.marginTop = 6;
            Label title = ToggleTweakUi.MakeLabel(text, null, FontStyle.Bold);
            title.tooltip = tooltip;
            bar.Add(title);
            ToggleTweakUi.StyleSectionBar(bar, ToggleTweakStyle.BoxBorder);
            return bar;
        }

        // Colors of a group header: the left bar is Green when something in the group will be copied, grey when nothing is ticked.
        // "n of m checked" is light grey for none, normal for all, NoteText for some. (Red stays for "Remove old" only.)
        private static Color GroupBarColor(int ticked) { return ticked > 0 ? ToggleTweakStyle.Green : ToggleTweakStyle.BoxBorder; }

        private static Color? TickCountColor(int ticked, int total)
        {
            if (ticked <= 0)
                return ToggleTweakStyle.LightGrey;
            return ticked >= total ? (Color?)null : ToggleTweakStyle.NoteText;
        }

        // A row with the name on the left and a short note or number on the right edge, so the notes line up in one column.
        private static VisualElement MakeSplitRow(VisualElement left, VisualElement right)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.justifyContent = Justify.SpaceBetween;
            left.style.flexShrink = 1;
            // A long name is cut with "..." instead of running under the right text (the row tooltip has the full path).
            left.style.minWidth = 0;
            left.style.overflow = Overflow.Hidden;
            left.Query<Label>().ForEach(l =>
            {
                l.style.minWidth = 0;
                ToggleTweakUi.Ellipsis(l, true);
            });
            row.Add(left);
            if (right != null)
            {
                right.style.flexShrink = 0;
                right.style.marginLeft = 10;
                row.Add(right);
            }
            return row;
        }

        private void AddAddonGroup(VisualElement body)
        {
            List<KeyValuePair<string, string>> addons = SourceAddons();
            if (addons.Count == 0)
                return;
            var copyable = new List<string>();   // one path per add-on Copy can make (a same-named twin is skipped)
            foreach (KeyValuePair<string, string> a in addons)
                if (!copyable.Contains(a.Key))
                    copyable.Add(a.Key);
            int ticked = copyable.FindAll(p => !copyAddonSkip.Contains(p)).Count;

            // The group box only shows its children: [x] all add-ons copied, [ ] none, [-] some. A click on [ ] or [-] ticks
            // all of them, on [x] it unticks all (STYLE.md "Pick lists"). Nothing is saved for the box itself.
            ToggleTweakUi.PickRow masterRow = MakePickCheck(0, true, "Add-ons",
                "Add-ons on the source avatar: prefabs (GogoLoco, a prop...) are made again on this avatar from the same prefab; " +
                "unpacked ones (SPS, Penetration Contact System: a VRCFury or Modular Avatar object with no prefab) are copied as a whole subtree. " +
                "One with the same name already there is skipped, never replaced.", FontStyle.Bold);
            ToggleTweakUi.SetGroupBox(masterRow.Box, ticked, copyable.Count);
            ToggleTweakUi.OnGroupBox(masterRow.Box, on =>
            {
                foreach (string p in copyable)
                {
                    copyAddonSkip.Remove(p);
                    if (!on)
                        copyAddonSkip.Add(p);
                }
                FillCopyBody();
            });
            Label fromTo = null;
            if (CopyTarget != null)
            {
                fromTo = ToggleTweakUi.MakeLabel(copySource.name + " -> " + CopyTarget.name, ToggleTweakStyle.LightGrey);
                fromTo.tooltip = "Add-ons are read from the first avatar and made on the second.";
                fromTo.style.whiteSpace = WhiteSpace.NoWrap;
                fromTo.style.overflow = Overflow.Hidden;
                fromTo.style.textOverflow = TextOverflow.Ellipsis;
            }
            VisualElement bar = MakeSplitRow(masterRow.Root, fromTo);   // does not fold: its arrow slot stays empty
            bar.style.marginTop = 6;
            if (fromTo != null)
                fromTo.style.flexShrink = 1;   // a long name is cut with "..." (the tooltip names both avatars)
            ToggleTweakUi.StyleSectionBar(bar, ToggleTweakStyle.BoxBorder);
            body.Add(bar);

            var list = new VisualElement();
            list.style.marginLeft = CopyBarInset;
            var shownPaths = new HashSet<string>();   // a second add-on with the same path is skipped by Copy (AddonPrefabs.Plan)
            foreach (KeyValuePair<string, string> a in addons)
            {
                string path = a.Key;
                bool twin = !shownPaths.Add(path);
                bool unpacked = IsUnpackedAddon(path);
                ToggleTweakUi.PickRow tickRow = MakePickCheck(1, true, path + (unpacked ? " (unpacked)" : ""),
                    twin ? "Not copied: an add-on with the same name under the same parent comes first. Rename one on the source to copy both."
                    : "Copy the " + (unpacked ? "unpacked add-on '" : "add-on '") + a.Value + "' (at " + path + " on the source). Uncheck to leave it out.",
                    nameWidth: CopyAddonNameWidth);
                // A twin is never copied and shares the first one's skip key (its path): a greyed, empty box, so it can not untick the first.
                tickRow.Box.SetValueWithoutNotify(!twin && !copyAddonSkip.Contains(path));
                tickRow.Box.SetEnabled(!twin);
                if (!twin)
                    tickRow.Box.RegisterValueChangedCallback(evt =>
                {
                    copyAddonSkip.Remove(path);
                    if (!evt.newValue)
                        copyAddonSkip.Add(path);
                    FillCopyBody();
                });
                VisualElement tick = tickRow.Root;
                string landing = twin ? "skipped, same name on the source" : AddonLanding(path);
                Label where = landing.Length == 0 ? null
                    : ToggleTweakUi.MakeLabel(landing, landing.StartsWith("skipped") ? ToggleTweakStyle.WarningText : ToggleTweakStyle.LightGrey);
                list.Add(MakeSplitRow(tick, where));
            }
            VisualElement overrides = MakeCheck("Copy property overrides", !copyNoOverrides,
                "Also copy the values changed on each add-on prefab (what makes it different from the prefab asset). " +
                "Off: the add-on comes as the prefab is, at the same place. Unpacked add-ons have no prefab and are not affected.", on => copyNoOverrides = !on, out Toggle _);
            overrides.SetEnabled(ticked > 0);   // nothing to override while no add-on is ticked
            list.Add(MakeOptionsBar(overrides));
            body.Add(list);
        }

        // The "Options" sub-bar under a pick list: a grey "Options" label, then the settings (text before box). Never a pick row.
        private static VisualElement MakeOptionsBar(VisualElement first)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginLeft = CopyBarInset;
            row.style.marginTop = 2;
            Label l = ToggleTweakUi.MakeLabel("Options", ToggleTweakStyle.Grey);
            l.style.marginRight = 8;
            row.Add(l);
            if (first != null)
                row.Add(first);
            return row;
        }

        private void AddTransformGroup(VisualElement body)
        {
            body.Add(MakeSectionTitle("Transforms",
                "Set the local position, rotation or scale of the objects that exist on both avatars (same path) and differ, from the source. " +
                "Pick the objects in the list. The avatar root only for its scale (Adjust scale is then not used). Not add-ons, not objects an animation or constraint moves."));
            Label outfitNote = ToggleTweakUi.MakeLabel("To an outfit on this avatar: Shapes > Transform > Transfer...", ToggleTweakStyle.NoteText, null, true);
            outfitNote.name = "CopyTransformsOutfitNote";
            outfitNote.style.marginLeft = CopyBarInset;
            body.Add(outfitNote);
            var row = MakeOptionsBar(null);
            row.Add(MakeCheck("Position", copyPos, "Copy the local position of the objects you pick below.", on => { copyPos = on; FillCopyBody(); }, out Toggle _));
            VisualElement rot = MakeCheck("Rotation", copyRot, "Copy the local rotation of the objects you pick below.", on => { copyRot = on; FillCopyBody(); }, out Toggle _);
            rot.style.marginLeft = 12;
            row.Add(rot);
            VisualElement scl = MakeCheck("Scale", copyScl, "Copy the local scale of the objects you pick below.", on => { copyScl = on; FillCopyBody(); }, out Toggle _);
            scl.style.marginLeft = 12;
            row.Add(scl);
            body.Add(row);
            if (!(copyPos || copyRot || copyScl))
                return;

            List<CopyTransformEntry> cands = XformCandidates();
            if (cands.Count == 0)
            {
                Label none = ToggleTweakUi.MakeLabel("No object differs.", ToggleTweakStyle.LightGrey);
                none.style.marginLeft = CopyBarInset;
                body.Add(none);
                AddUnclearNote(body);
                return;
            }
            int ticked = cands.FindAll(c => c.blocker == null && !copyXformSkip.Contains(c.path)).Count;

            var head = new VisualElement();
            head.style.flexDirection = FlexDirection.Row;
            head.style.alignItems = Align.Center;
            head.Add(ToggleTweakUi.MakeFoldButton(!copyXformOpen, () =>
            {
                copyXformOpen = !copyXformOpen;
                FillCopyBody();
            }));
            head.Add(ToggleTweakUi.MakeLabel("Objects that differ", null, FontStyle.Bold));
            Label count = ToggleTweakUi.MakeLabel(ticked + " of " + cands.Count + " checked", TickCountColor(ticked, cands.Count));
            count.tooltip = "Only the checked objects change. Objects an animation or constraint moves cannot be checked.";
            VisualElement header = MakeSplitRow(head, count);
            header.style.marginLeft = CopyBarInset;   // lines up with the Options bar above
            header.style.marginTop = 4;
            body.Add(header);
            AddUnclearNote(body);
            if (!copyXformOpen)
                return;

            // One foldout per body region: a tick for the whole region, "n of m checked" at the right, the objects inside.
            // All regions sit one pick level under the header, the rows one more level under their region (STYLE.md "Pick lists").
            var groups = new VisualElement();
            groups.style.marginLeft = XformListLeft;
            groups.Add(MakeXformColumnHeader());
            foreach (string group in CopyTransforms.Groups)
            {
                List<CopyTransformEntry> inGroup = cands.FindAll(c => c.group == group);
                if (inGroup.Count == 0)
                    continue;
                groups.Add(MakeXformGroup(group, inGroup));
            }
            body.Add(groups);
        }

        private VisualElement MakeXformGroup(string group, List<CopyTransformEntry> inGroup)
        {
            const int maxRows = 300;
            List<CopyTransformEntry> pickable = inGroup.FindAll(c => c.blocker == null);
            int ticked = pickable.FindAll(c => !copyXformSkip.Contains(c.path)).Count;
            bool open = copyXformGroupsOpen.Contains(group);

            var box = new VisualElement();

            ToggleTweakUi.PickRow groupRow = MakePickCheck(0, true, group,
                "Check or uncheck every " + group.ToLower() + " object below (the blocked ones cannot be checked).", FontStyle.Bold);
            groupRow.Fold.Add(ToggleTweakUi.MakeFoldButton(!open, () =>
            {
                if (!copyXformGroupsOpen.Remove(group))
                    copyXformGroupsOpen.Add(group);
                FillCopyBody();
            }));
            ToggleTweakUi.SetGroupBox(groupRow.Box, ticked, pickable.Count);   // disabled when every object is blocked
            ToggleTweakUi.OnGroupBox(groupRow.Box, on =>
            {
                foreach (CopyTransformEntry c in pickable)
                {
                    copyXformSkip.Remove(c.path);
                    if (!on)
                        copyXformSkip.Add(c.path);
                }
                FillCopyBody();
            });
            VisualElement left = groupRow.Root;
            int blockedCount = inGroup.Count - pickable.Count;
            Label count = ToggleTweakUi.MakeLabel(ticked + " of " + pickable.Count + " checked" + (blockedCount > 0 ? ", " + blockedCount + " blocked" : ""),
                TickCountColor(ticked, pickable.Count));
            count.tooltip = "Objects of this region that differ and can change, how many are checked, and how many are blocked by an animation or constraint.";
            VisualElement groupBar = MakeSplitRow(left, count);
            ToggleTweakUi.StyleSectionBar(groupBar, GroupBarColor(ticked));
            groupBar.style.marginTop = 4;
            box.Add(groupBar);
            if (!open)
                return box;

            // A table: name column (fixed width, cut with "..."), then badge, From, arrow, To in fixed columns, so every value
            // sits next to its name and lines up with the column header, whatever the window width.
            var rows = new VisualElement();
            rows.style.marginLeft = CopyBarInset;
            rows.style.marginTop = 2;
            rows.style.marginBottom = 4;
            for (int i = 0; i < inGroup.Count && i < maxRows; i++)
            {
                CopyTransformEntry c = inGroup[i];
                bool blocked = c.blocker != null;
                string describe = DescribeXform(c);
                ToggleTweakUi.PickRow tickRow = MakePickCheck(1, true, c.target.name, describe);
                tickRow.Box.SetValueWithoutNotify(!blocked && !copyXformSkip.Contains(c.path));
                tickRow.Box.SetEnabled(!blocked);
                tickRow.Box.RegisterValueChangedCallback(evt =>
                {
                    copyXformSkip.Remove(c.path);
                    if (!evt.newValue)
                        copyXformSkip.Add(c.path);
                    FillCopyBody();
                });
                VisualElement tick = tickRow.Root;
                SizeXformNameColumn(tick, ToggleTweakUi.PickBoxX(1, true));
                bool unticked = !blocked && copyXformSkip.Contains(c.path);

                // One object = one block (striped every other one): the first value on the name line, the next values under
                // it in the same columns. A blocked object shows the reason in Orange on the name line and its values greyed below.
                var block = new VisualElement();
                block.style.paddingTop = 1;
                block.style.paddingBottom = 1;
                block.tooltip = describe;
                if (i % 2 == 1)
                    block.style.backgroundColor = ToggleTweakStyle.BoxTint;
                ToggleTweakStyle.Round(block, 2);
                if (unticked)
                    block.style.opacity = 0.55f;

                List<VisualElement> lines = MakeXformLines(c, blocked);
                var first = new VisualElement();
                first.style.flexDirection = FlexDirection.Row;
                first.style.alignItems = Align.Center;
                first.Add(tick);
                if (blocked)
                {
                    Label reason = ToggleTweakUi.MakeLabel("blocked: " + c.blocker, ToggleTweakStyle.WarningText);
                    reason.style.marginLeft = ToggleTweakUi.BadgeWidth + 3;
                    reason.style.flexShrink = 1;
                    reason.style.whiteSpace = WhiteSpace.Normal;
                    first.Add(reason);
                }
                else if (lines.Count > 0)
                {
                    first.Add(lines[0]);
                    lines.RemoveAt(0);
                }
                block.Add(first);
                foreach (VisualElement line in lines)
                {
                    var more = new VisualElement();
                    more.style.flexDirection = FlexDirection.Row;
                    more.style.alignItems = Align.Center;
                    var gap = new VisualElement();
                    SizeXformNameColumn(gap, ToggleTweakUi.PickBoxX(1, true));
                    more.Add(gap);
                    more.Add(line);
                    block.Add(more);
                }
                rows.Add(block);
            }
            if (inGroup.Count > maxRows)
                rows.Add(ToggleTweakUi.MakeLabel("+" + (inGroup.Count - maxRows) + " more (the region box reaches them too)", ToggleTweakStyle.LightGrey));
            box.Add(rows);
            return box;
        }

        // One column header for the whole list (above the first region), indented like the rows so the columns line up.
        // nameHead / tip: the Blendshapes list uses the same table with "Shape" and its own tooltip.
        private static VisualElement MakeXformColumnHeader(string nameHead = "Object", string tip = "These are local values (relative to the parent object).")
        {
            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.marginLeft = CopyBarInset + ToggleTweakUi.PickBoxX(1, true);   // over the rows' boxes
            header.style.marginTop = 4;
            Label objectHead = ToggleTweakUi.MakeLabel(nameHead, XformHeaderColor);
            SizeXformNameColumn(objectHead);
            header.Add(objectHead);
            // "From" starts at the P / R / S badge (it spans badge + value), "To" over the To values, after the arrow column.
            header.Add(MakeXformCell("From (now)", XformHeaderColor, tip, ToggleTweakUi.BadgeWidth + 3 + XformValueWidth));
            header.Add(MakeXformCell("", XformHeaderColor, tip, XformArrowWidth));
            header.Add(MakeXformCell("To (after copy)", XformHeaderColor, tip, XformValueWidth));
            header.style.paddingBottom = 2;
            header.style.borderBottomWidth = 1;
            header.style.borderBottomColor = ToggleTweakStyle.BoxBorder;
            return header;
        }

        // Where the region bars (and the unclear note) start: one pick level right of the "Objects that differ" header.
        private const float XformListLeft = CopyBarInset + ToggleTweakUi.PickStep;
        private const float XformNameWidth = 170f;

        // The name column of the table: fixed width, may shrink in a narrow window (the name is cut with "...").
        private static void SizeXformNameColumn(VisualElement e, float lead = 0f)
        {
            e.style.width = XformNameWidth + lead;   // lead: the indent and fold slot of a pick row, in front of the box
            e.style.minWidth = 70;
            e.style.flexShrink = 1;
            e.style.flexGrow = 0;
            e.style.overflow = Overflow.Hidden;
        }

        // Objects left out because two objects with the same name sit side by side (shown with or without a list).
        private void AddUnclearNote(VisualElement body)
        {
            if (copyXformUnclear.Count == 0)
                return;
            Label unclear = ToggleTweakUi.MakeLabel(copyXformUnclear.Count + " more not listed: two objects with the same name sit side by side, so the path is not clear.",
                ToggleTweakStyle.LightGrey, FontStyle.Normal, wrap: true);
            unclear.style.marginLeft = XformListLeft;
            unclear.tooltip = "For example: " + string.Join(", ", copyXformUnclear.GetRange(0, Math.Min(5, copyXformUnclear.Count)).ToArray());
            body.Add(unclear);
        }

        private static Color XformHeaderColor => ToggleTweakStyle.LightGrey; // a property: follows the Editor theme
        private const float XformValueWidth = 140f;
        private const float XformArrowWidth = 22f;

        // One line per value of the row that differs (position, rotation, scale) and is switched on: kind badge, From, To.
        private List<VisualElement> MakeXformLines(CopyTransformEntry c, bool greyed)
        {
            var lines = new List<VisualElement>();
            Transform t = c.target, s = c.source;
            if (t == null || s == null)
                return lines;
            if (c.diff.Contains("position"))
                lines.Add(MakeXformValueLine(MakeKindBadge("P", "Position (local)", ToggleTweakStyle.Blue, greyed),
                    XformValue(t.localPosition, "F3", CopyTransforms.AxisDiff(t.localPosition, s.localPosition, false), greyed),
                    XformValue(s.localPosition, "F3", CopyTransforms.AxisDiff(t.localPosition, s.localPosition, false), greyed), ToggleTweakStyle.LightGrey, null));
            if (c.diff.Contains("rotation"))
            {
                Vector3 a = t.localEulerAngles, b = s.localEulerAngles;
                bool[] d = CopyTransforms.AxisDiff(a, b, true);
                if (!d[0] && !d[1] && !d[2])
                    d = new[] { true, true, true };   // the quaternions differ but no axis shows it: mark the whole value
                lines.Add(MakeXformValueLine(MakeKindBadge("R", "Rotation (local euler angles of the same rotation on both sides)", ToggleTweakUi.FloatBadgeColor, greyed),
                    XformValue(a, "F1", d, greyed), XformValue(b, "F1", d, greyed), ToggleTweakStyle.LightGrey, null));
            }
            if (c.diff.Contains("scale"))
                lines.Add(MakeXformValueLine(MakeKindBadge("S", "Scale (local)", ToggleTweakStyle.Yellow, greyed),
                    XformValue(t.localScale, "F3", CopyTransforms.AxisDiff(t.localScale, s.localScale, false), greyed),
                    XformValue(s.localScale, "F3", CopyTransforms.AxisDiff(t.localScale, s.localScale, false), greyed), ToggleTweakStyle.LightGrey, null));
            return lines;
        }

        private static VisualElement MakeKindBadge(string letter, string tooltip, Color color, bool greyed)
        {
            Label badge = ToggleTweakUi.MakeBadge(letter, tooltip, greyed ? CtStyle.GreyedBadge : color);
            return badge;
        }

        // badge (or null), then From, an arrow and To in fixed columns so the lines of different rows line up with the header
        // (the header passes arrow: false, the arrow column stays empty but keeps its width).
        private static VisualElement MakeXformValueLine(VisualElement badge, string from, string to, Color color, string tooltip, bool arrow = true)
        {
            var line = new VisualElement();
            line.style.flexDirection = FlexDirection.Row;
            line.style.alignItems = Align.Center;
            line.style.flexShrink = 0;
            if (badge != null)
            {
                badge.style.marginRight = 3;
                line.Add(badge);
            }
            else
            {
                var gap = new VisualElement();
                gap.style.width = ToggleTweakUi.BadgeWidth + 3;
                line.Add(gap);
            }
            line.Add(MakeXformCell(from, color, tooltip, XformValueWidth));
            Label arrowCell = MakeXformCell(arrow ? "→" : "", ToggleTweakStyle.LightGrey, tooltip, XformArrowWidth);
            arrowCell.style.unityTextAlign = TextAnchor.MiddleCenter;
            line.Add(arrowCell);
            line.Add(MakeXformCell(to, color, tooltip, XformValueWidth));
            return line;
        }

        private static Label MakeXformCell(string text, Color color, string tooltip, float width)
        {
            Label l = ToggleTweakUi.MakeLabel(text, color);
            l.style.width = width;
            l.style.flexShrink = 0;
            l.enableRichText = true;
            if (tooltip != null)
                l.tooltip = tooltip;
            return l;
        }

        // "x, y, z" with the changed axes in Yellow and the others light grey (all dark grey on a blocked row).
        private static string XformValue(Vector3 v, string format, bool[] changed, bool greyed)
        {
            var parts = new string[3];
            for (int i = 0; i < 3; i++)
            {
                string color = "#" + ColorUtility.ToHtmlStringRGB(greyed ? CtStyle.GreyedValue : changed[i] ? ToggleTweakStyle.NoteText : ToggleTweakStyle.LightGrey);
                parts[i] = "<color=" + color + ">" + v[i].ToString(format) + "</color>";
            }
            return string.Join(", ", parts);
        }

        // The tooltip of a list row: the path and, for each value that differs, the target now and the source value it would get.
        private string DescribeXform(CopyTransformEntry c)
        {
            string text = c.path.Length > 0 ? c.path : c.target.name + " (avatar root: scale only)";
            if (c.diff.Contains("position"))
                text += "\nposition " + c.target.localPosition.ToString("F3") + " -> " + c.source.localPosition.ToString("F3");
            if (c.diff.Contains("rotation"))
                text += "\nrotation " + c.target.localEulerAngles.ToString("F1") + " -> " + c.source.localEulerAngles.ToString("F1");
            if (c.diff.Contains("scale"))
                text += "\nscale " + c.target.localScale.ToString("F3") + " -> " + c.source.localScale.ToString("F3");
            if (c.blocker != null)
                text += "\nBlocked: " + c.blocker;
            return text;
        }
    }
}

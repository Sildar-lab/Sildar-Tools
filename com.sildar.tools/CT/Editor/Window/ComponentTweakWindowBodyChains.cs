using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Colliders tab, Add Body Colliders: the chains pick list (P3, plans/ct-chains-pick-list.md, deleted): region row, group bars and
    // chain rows that pick which PhysBones get the new body colliders. Moved unchanged from ComponentTweakWindowBodyColliders.cs.
    public partial class ComponentTweakWindow
    {
        private const float ChainChecksWidth = 56f;

        // P3 chains pick list (plans/ct-chains-pick-list.md, deleted): a region row (Head / Torso / Boobs / Butt / Arms / Legs / Floor,
        // one active, each with "on / can" of its chains), then a pick list of the PhysBones of the active region by keyword
        // group (groups start folded): box checked = "gets the region's new body colliders", then the change in checks.
        // Shown: editable chains with the region on or one they can check; add-ons that list an old collider on a checked
        // part of the region (greyed box, never changed). Every region keeps its choice (bodyCells); the list shows one.
        private void AddBodyChains(VisualElement body, List<OldBodyCollider> replaced)
        {
            string[] regions = BodyColliderPlanner.ChainRegions;
            Dictionary<PhysBoneInfo, int> change = BodyColliderPlanner.ChainChecks(scan, bodyPlan, replaced);
            var rows = new Dictionary<string, List<PhysBoneInfo>>(); // region -> its shown chains
            foreach (string rg in regions)
                rows[rg] = new List<PhysBoneInfo>();
            int others = 0, shown = 0;
            foreach (PhysBoneInfo p in scan.physBones)
            {
                if (p.component == null)
                    continue;
                bool edit = bodyPlan.editable.Contains(p.component);
                bool any = false;
                foreach (string rg in regions)
                {
                    bool show = edit ? BodyColliderPlanner.CanSet(bodyPlan, replaced, p, rg) || BodyColliderPlanner.IsOn(bodyPlan, replaced, p, rg)
                                     : AddonUsesRegion(p, rg);
                    if (!show)
                        continue;
                    rows[rg].Add(p);
                    any = true;
                }
                if (any)
                    shown++;
                else if (edit)
                    others++;
            }

            body.Add(ToggleTweakUi.MakeLabel(shown == 0 ? "Chains: no PhysBone reaches a checked part."
                : "Chains (" + shown + "): which PhysBones get the new colliders", ToggleTweakStyle.LightGrey, FontStyle.Bold, marginTop: 4));
            if (shown == 0)
                return;
            // The chosen region, or the first one with a chain while the chosen one has none (the choice is kept).
            string region = bodyChainRegion != null && rows.ContainsKey(bodyChainRegion) && rows[bodyChainRegion].Count > 0
                ? bodyChainRegion : Array.Find(regions, rg => rows[rg].Count > 0);
            body.Add(MakeChainRegionRow(rows, region, replaced));

            var groups = new Dictionary<string, List<PhysBoneInfo>>();
            foreach (PhysBoneInfo p in rows[region])
            {
                string g = KeywordGroups.GroupOf(p, projectData);
                List<PhysBoneInfo> list;
                if (!groups.TryGetValue(g, out list))
                    groups[g] = list = new List<PhysBoneInfo>();
                list.Add(p);
            }
            var order = KeywordGroups.AllGroupNames(projectData);
            var names = new List<string>(groups.Keys);
            names.Sort((a, b) =>
            {
                int ia = order.IndexOf(a), ib = order.IndexOf(b);
                return (ia < 0 ? int.MaxValue : ia).CompareTo(ib < 0 ? int.MaxValue : ib);
            });
            foreach (string g in names)
            {
                List<PhysBoneInfo> chains = groups[g];
                string key = BodyChainsOpenKey + g;
                bool open = cleanFolded.Contains(key);
                body.Add(MakeChainGroupBar(g, chains, region, replaced, change, key, open));
                if (open)
                    foreach (PhysBoneInfo p in chains)
                        body.Add(MakeChainRow(p, region, replaced, change));
            }
            if (others > 0)
                body.Add(ToggleTweakUi.MakeLabel(CleanFinder.Count(others, "other PhysBone reaches", "other PhysBones reach") + " no checked part.",
                    ToggleTweakStyle.Grey, wrap: true, marginTop: 2));
        }

        // The tooltip of the Make / Update N / Up to date button: one text per state; the greyed ones say why.
        internal static string MakeButtonTip(int toChange, int checkedParts, bool listsOnly, bool playing)
        {
            if (playing)
                return "Not in Play mode. Leave Play mode first.";
            if (toChange > 0)
                return listsOnly
                    ? "Change the PhysBone lists to use the colliders that are already there. Ctrl+Z undoes it."
                    : "Make the new colliders and use them instead of the checked old ones. Ctrl+Z undoes it.";
            return checkedParts > 0 ? "Up to date: every checked part already has the collider Make would give it."
                : "Nothing to make: check a part first.";
        }

        // The region row of the chains list: one button per region, "Head 3/5" = 3 of the 5 chains that can use it get it.
        // The active one is pressed (blue); a click shows that region's chains. A region with no chain is greyed and says why.
        private VisualElement MakeChainRegionRow(Dictionary<string, List<PhysBoneInfo>> rows, string active, List<OldBodyCollider> replaced)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.alignItems = Align.Center;
            row.style.marginLeft = BodyBarLeft;
            row.style.marginTop = 2;
            row.style.marginBottom = 2;
            foreach (string rg in BodyColliderPlanner.ChainRegions)
            {
                string region = rg, low = rg.ToLowerInvariant();
                int on, total;
                BodyColliderPlanner.RegionCount(bodyPlan, replaced, rows[rg], rg, out on, out total);
                bool any = rows[rg].Count > 0;
                string tip = !any ? (rg == "Floor" ? FloorCellBlocked : "No PhysBone reaches a checked " + low + " part.")
                    : total == 0 ? "Only add-ons use the " + low + " parts (their lists are never changed). Click: show them."
                    : on + " of " + total + " PhysBones get the new " + low + " colliders. Click: show them below.";
                Button b = ToggleTweakUi.MakeSmallButton(rg + " " + on + "/" + total, tip, () =>
                {
                    bodyChainRegion = region;
                    FillCollidersBody();
                }, marginLeft: rg == BodyColliderPlanner.ChainRegions[0] ? 0f : 2f);
                b.SetEnabled(any);
                if (rg == active)
                    ToggleTweakStyle.StyleColorBold(b, ToggleTweakStyle.AdvancedButtonOpenBg, Color.white);
                row.Add(b);
            }
            return row;
        }

        // An add-on lists an old collider on a checked part of the region (shown, never changed).
        private bool AddonUsesRegion(PhysBoneInfo p, string region)
        {
            return bodyPlan.old.Exists(o => BodyFit.RegionOf(o.fit.part) == region && o.col.users.Contains(p));
        }

        private const string FloorCellBlocked = "Check the Floor part above first. A PhysBone that already has a floor collider keeps it.";

        private static string ChecksChange(int d) { return d > 0 ? "+" + d : d.ToString(); }

        private Label ChainChecksLabel(int d, string tooltip)
        {
            Label l = ToggleTweakUi.MakeLabel(ChecksChange(d), d > 0 ? ToggleTweakStyle.LightGrey : ToggleTweakStyle.Grey);
            l.style.width = ChainChecksWidth;
            l.style.flexShrink = 0;
            l.style.unityTextAlign = TextAnchor.MiddleRight;
            l.style.paddingRight = 6;
            l.tooltip = tooltip;
            return l;
        }

        // A keyword group's bar (pick list, STYLE.md): fold arrow, group box for the active region ([x] / [ ] / [-] over the
        // group's settable chains; add-ons never count), name and count, the group's change in checks. A click outside the
        // box opens or folds it.
        private VisualElement MakeChainGroupBar(string group, List<PhysBoneInfo> chains, string region, List<OldBodyCollider> replaced,
            Dictionary<PhysBoneInfo, int> change, string openKey, bool open)
        {
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.marginTop = 2;
            bar.style.height = TreeRowHeight - 2;
            ToggleTweakUi.StyleSectionBar(bar, ToggleTweakStyle.Grey);
            bar.style.paddingTop = 0;
            bar.style.paddingBottom = 0;
            bar.style.paddingRight = 0;
            bar.style.marginLeft = BodyBarLeft;
            bar.Add(MakeFoldGlyph(!open));
            int on, total;
            BodyColliderPlanner.RegionCount(bodyPlan, replaced, chains, region, out on, out total);
            Toggle box = ToggleTweakUi.MakePickBox(false);
            box.tooltip = total > 0 ? "Check or uncheck " + region.ToLowerInvariant() + " for every " + group + " PhysBone that can use it."
                : "Nothing to check: add-on lists are never changed.";
            ToggleTweakUi.SetGroupBox(box, on, total);
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                box.SetEnabled(false);
            ToggleTweakUi.OnGroupBox(box, all =>
            {
                BodyColliderPlanner.SetGroup(bodyPlan, replaced, chains, region, all);
                FillCollidersBody();
            });
            bar.Add(box);
            Label name = ToggleTweakUi.MakeLabel(group + " (" + chains.Count + ")");
            name.style.flexGrow = 1;
            name.style.flexShrink = 1;
            name.style.overflow = Overflow.Hidden;
            bar.Add(name);
            int d = 0;
            foreach (PhysBoneInfo p in chains)
            {
                int a;
                if (change.TryGetValue(p, out a))
                    d += a;
            }
            bar.Add(ChainChecksLabel(d, "Change in collision checks of the group after Make."));
            bar.RegisterCallback<ClickEvent>(evt =>
            {
                var target = evt.target as VisualElement;
                if (target != null && (target == box || box.Contains(target)))
                    return;
                if (!cleanFolded.Remove(openKey))
                    cleanFolded.Add(openKey);
                FillCollidersBody();
            });
            return bar;
        }

        // One chain of the active region (pick row): box, dot, name (click selects), change in checks. Add-ons have a greyed
        // box (checked when they list an old collider of the region) and never change.
        private VisualElement MakeChainRow(PhysBoneInfo p, string region, List<OldBodyCollider> replaced, Dictionary<PhysBoneInfo, int> change)
        {
            bool edit = bodyPlan.editable.Contains(p.component);
            string low = region.ToLowerInvariant();
            bool floor = region == "Floor";
            bool on = edit ? BodyColliderPlanner.IsOn(bodyPlan, replaced, p, region) : AddonUsesRegion(p, region);
            bool can = edit && BodyColliderPlanner.CanSet(bodyPlan, replaced, p, region);
            Label name = ToggleTweakUi.MakeLabel(p.DisplayName, edit ? (Color?)null : ToggleTweakStyle.Grey);
            ToggleTweakUi.PickRow pick = MakeNamedPickRow(BodyRowLevel + 1, on, ToggleTweakUi.MakeStatusDot(edit ? ToggleTweakStyle.Green : ToggleTweakStyle.Grey,
                edit ? "Its list can change." : "Add-on (" + (p.addonLabel ?? "add-on") + "): its list is never changed."), name, "bone");
            VisualElement line = pick.Root;
            line.style.marginLeft = BodyListLeft;
            name.style.flexGrow = 1;
            name.style.flexShrink = 1;
            name.style.minWidth = 0;
            name.style.overflow = Overflow.Hidden;
            name.tooltip = p.objectPath + " (click to select)";
            VRCPhysBoneBase pb = p.component;
            name.RegisterCallback<ClickEvent>(evt => ShowObject(pb));
            Toggle box = pick.Box;
            box.tooltip = !edit ? "Add-on: its list is never changed."
                : !can ? (floor ? FloorCellBlocked : "No checked " + low + " part in reach.")
                : floor ? (on ? "Gets the floor collider. Uncheck: not added." : "Check: gets the floor collider (a plane at the avatar's feet).")
                : on ? "Gets the new " + low + " colliders. Uncheck: none, and its replaced old ones leave its list."
                : "Check: gets the checked " + low + " parts it can reach (its own side).";
            box.SetEnabled(can && !EditorApplication.isPlayingOrWillChangePlaymode);
            box.RegisterValueChangedCallback(evt =>
            {
                BodyColliderPlanner.SetCell(bodyPlan, replaced, p, region, evt.newValue);
                FillCollidersBody();
            });
            int d;
            change.TryGetValue(p, out d);
            line.Add(ChainChecksLabel(d, "Collision checks: " + p.checks + " now -> " + (p.checks + d) + " after Make."));
            return line;
        }
    }
}

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Avatar tab: one row of the list. The ListView reuses a few row elements, so a row is built once (MakeTreeRow) and
    // filled again for every item that scrolls into view (BindTreeRow).
    // Row: tick | Organize dot | name (click = show in Hierarchy and Inspector) | numbers | badges | group popup.
    // Section header: fold arrow | group box | icon | title | Edit (add-ons) | where Organize puts it.
    public partial class ComponentTweakWindow
    {
        // The parts of one row element.
        private sealed class TreeRowRefs
        {
            public TreeItem item;
            public VisualElement headerBox, dataBox, badgeBox;
            public Button chevron;
            public Toggle headerTick, headerEdit;
            public Label title, note;
            public VisualElement boneIcon, colliderIcon;
            public Toggle tick;
            public ToggleTweakUi.PickRow pick;
            public VisualElement dot;
            public Label name, cTr, cChecks, fixedGroup;
            public PopupField<string> group;
            public Label[] badges;
        }

        private const int BadgeSlots = 5;
        // Slot 3: "Double" (an add-on collider that doubles an avatar collider after the MA merge).
        private const int DoubleSlot = 3;
        private const float DoubleWidth = 46f;
        private const float ParamWidth = 44f;
        // The L/R chip (pair rows and opened pairs) is the last badge slot.
        private const int PairChipSlot = 4;
        private const float PairChipWidth = 28f;
        // Pick list indents of the PhysBones tree: a row starts where a bar's content starts (BarContentX, border 4 +
        // padding 4) and is a MakePickRow row (ToggleTweakUi.PickStep per level): level 1 = the bar's box, level 2 puts its
        // box under the bar's icon, each indent adds one level.
        private const float TreePickStep = ToggleTweakUi.PickStep;
        private const int TreeRowLevel = 2;
        private const float GroupColumnWidth = 110f;
        // Badge cell: as wide as the widest badge set of the rows now in the list (recomputed on every list refresh).
        // Every badge has a 3 px right margin; the cell never gets narrower than room for 2 badges.
        private const float BadgeGap = 3f;
        private const float BadgeMinWidth = 2 * (20f + BadgeGap);
        [System.NonSerialized] private float badgeCellWidth = BadgeMinWidth;

        private VisualElement MakeTreeRow()
        {
            var refs = new TreeRowRefs();

            var row = new VisualElement();
            row.style.height = TreeRowHeight;
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.userData = refs;

            BuildTreeHeaderPart(row, refs);
            BuildTreeDataPart(row, refs);
            return row;
        }

        // Header part: the section bar with the fold arrow and a tick box for the whole section.
        private void BuildTreeHeaderPart(VisualElement row, TreeRowRefs refs)
        {
            refs.headerBox = new VisualElement();
            refs.headerBox.style.flexDirection = FlexDirection.Row;
            refs.headerBox.style.alignItems = Align.Center;
            refs.headerBox.style.flexGrow = 1;
            refs.headerBox.style.height = TreeRowHeight - 2;
            ToggleTweakUi.StyleSectionBar(refs.headerBox, ToggleTweakStyle.Blue);
            refs.headerBox.style.paddingTop = 0;
            refs.headerBox.style.paddingBottom = 0;
            refs.chevron = MakeFoldGlyph(true);
            refs.headerTick = ToggleTweakUi.MakePickBox(false);
            refs.headerTick.tooltip = "Check every row of this section (uncheck when all are checked).";
            // A click on [ ] or [-] sends true (all on), on [x] false (ToggleTweakUi.OnGroupBox).
            ToggleTweakUi.OnGroupBox(refs.headerTick, on =>
            {
                if (refs.item != null && refs.item.members != null)
                    TickSection(refs.item, on);
            });
            refs.title = ToggleTweakUi.MakeLabel("", null, FontStyle.Bold);
            // The title does not grow: the tick-all box and the Edit switch sit right after it; the note takes the rest.
            refs.title.style.flexGrow = 0;
            // Long titles shorten with "..." so the boxes stay in view.
            refs.title.style.flexShrink = 1;
            refs.title.style.minWidth = 0;
            refs.title.style.overflow = Overflow.Hidden;
            refs.title.style.textOverflow = TextOverflow.Ellipsis;
            refs.note = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.Grey, marginLeft: 6, marginRight: 6);
            refs.note.style.flexGrow = 1;
            refs.note.style.flexShrink = 1;
            refs.note.style.unityTextAlign = TextAnchor.MiddleRight; // the note stays at the right edge, as before
            refs.note.style.minWidth = 0;
            refs.note.style.overflow = Overflow.Hidden;
            refs.note.style.textOverflow = TextOverflow.Ellipsis;
            refs.boneIcon = CtIcons.MakeBone();
            refs.colliderIcon = CtIcons.MakeCollider();
            refs.boneIcon.style.marginRight = 4;
            refs.colliderIcon.style.marginRight = 4;
            refs.headerBox.Add(refs.chevron);
            refs.headerBox.Add(refs.headerTick); // Pick list (STYLE.md): fold, box, icon, name
            refs.headerBox.Add(refs.boneIcon);
            refs.headerBox.Add(refs.colliderIcon);
            refs.headerBox.Add(refs.title);
            // Add-on sections: "Edit this add-on" (saved per avatar in the data asset, by the add-on's name).
            refs.headerEdit = ToggleTweakUi.MakeLabeledCheck("Edit", false);
            refs.headerEdit.style.flexShrink = 0;
            refs.headerEdit.style.marginLeft = 4;
            refs.headerEdit.style.marginRight = 2;
            refs.headerEdit.tooltip = "Edit this add-on: Clean, Set and Add Body Colliders may change its PhysBones and colliders (prefab overrides only).\n"
                + "Off (default): read only. Saved by add-on name: renaming the object turns it off.";
            refs.headerEdit.RegisterValueChangedCallback(evt =>
            {
                if (refs.item != null && refs.item.addonKey != null)
                    SetAddonEdit(refs.item.addonKey, evt.newValue);
            });
            refs.headerBox.Add(refs.headerEdit);
            refs.headerBox.Add(refs.note);
            refs.headerBox.RegisterCallback<ClickEvent>(evt =>
            {
                // A click on the tick box only ticks; one on the Edit switch only switches.
                var target = evt.target as VisualElement;
                if (refs.item == null || target != null && (target == refs.headerTick || refs.headerTick.Contains(target)
                                                            || target == refs.headerEdit || refs.headerEdit.Contains(target)))
                    return;
                if (refs.item.kind == KindSubHeader && refs.item.defaultOpen)
                {
                    if (!organizeFolded.Remove(refs.item.foldKey))
                        organizeFolded.Add(refs.item.foldKey);
                }
                else if (refs.item.kind == KindSubHeader)
                {
                    if (!organizeSubOpen.Remove(refs.item.foldKey))
                        organizeSubOpen.Add(refs.item.foldKey);
                }
                else if (!organizeFolded.Remove(refs.item.foldKey))
                    organizeFolded.Add(refs.item.foldKey);
                RebuildTreeItems();
            });
            row.Add(refs.headerBox);
        }

        // Data part: a pick row (checkbox, dot, name; MakeNamedPickRow), then numbers, badges, group.
        // The name is a link: a click pings the object in the Hierarchy.
        private void BuildTreeDataPart(VisualElement row, TreeRowRefs refs)
        {
            refs.dot = ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Grey, "");   // The Organize state: green = Move moves it, blue = done, orange = blocked (the tooltip says why).
            refs.name = ToggleTweakUi.MakeLabel("", null, null, false, 1f, 40f);
            refs.name.style.flexGrow = 1;
            refs.name.style.overflow = Overflow.Hidden;
            refs.name.style.textOverflow = TextOverflow.Ellipsis;
            refs.name.RegisterCallback<ClickEvent>(evt =>
            {
                ShowObject(ComponentOfItem(refs.item));
            });
            refs.pick = MakeNamedPickRow(TreeRowLevel, false, refs.dot, refs.name);
            refs.dataBox = refs.pick.Root;
            refs.dataBox.style.marginLeft = BarContentX;
            refs.dataBox.style.flexGrow = 1;
            refs.dataBox.style.flexShrink = 1;
            refs.dataBox.style.minWidth = 0;
            // Right click: set the body part (of the checked rows, or of this row).
            refs.dataBox.RegisterCallback<ContextClickEvent>(evt =>
            {
                ShowSetPartMenu(ComponentsOfItem(refs.item));
                evt.StopPropagation();
            });

            refs.tick = refs.pick.Box;
            refs.tick.tooltip = "Check to edit with the other checked rows.";
            refs.tick.RegisterValueChangedCallback(evt =>
            {
                if (refs.item != null)
                    SetTick(refs.item, evt.newValue);
            });

            // Pick list (STYLE.md): box, dot, name come from the pick row above.
            refs.cTr = MakeColumn(50f, null);
            refs.cChecks = MakeColumn(78f, null);
            refs.dataBox.Add(refs.cTr);
            refs.dataBox.Add(refs.cChecks);

            var badgeBox = new VisualElement();
            badgeBox.style.flexDirection = FlexDirection.Row;
            badgeBox.style.alignItems = Align.Center;
            badgeBox.style.flexShrink = 0;
            badgeBox.style.marginLeft = 4;
            // The cell width is set when a row is bound (UpdateBadgeCellWidth); the same for every row, so badges start at the same x.
            badgeBox.style.width = badgeCellWidth;
            badgeBox.style.minWidth = badgeCellWidth;
            badgeBox.style.justifyContent = Justify.FlexStart;
            refs.badgeBox = badgeBox;
            refs.badges = new Label[BadgeSlots];
            for (int i = 0; i < BadgeSlots; i++)
            {
                refs.badges[i] = ToggleTweakUi.MakeBadge("", "", ToggleTweakStyle.Grey);
                refs.badges[i].style.display = DisplayStyle.None;
                badgeBox.Add(refs.badges[i]);
            }
            // The L/R chip opens a pair into two rows, or puts them back on one row.
            Label chip = refs.badges[PairChipSlot];
            chip.pickingMode = PickingMode.Position;
            chip.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (refs.item == null || refs.item.pairKey == null)
                    return;
                if (!pairOpen.Remove(refs.item.pairKey))
                    pairOpen.Add(refs.item.pairKey);
                RebuildTreeItems();
            });
            refs.dataBox.Add(badgeBox);

            // Group: a popup for PhysBones Organize can sort, a grey text for add-ons; empty for colliders (one folder).
            refs.group = new PopupField<string>(new List<string> { KeywordGroups.Unsorted }, 0);
            refs.group.style.width = GroupColumnWidth;
            refs.group.style.minWidth = GroupColumnWidth;
            refs.group.style.flexShrink = 0;
            refs.group.style.marginLeft = 2;
            refs.group.RegisterValueChangedCallback(evt =>
            {
                PhysBoneInfo pb = refs.item != null ? refs.item.pb : null;
                if (pb == null || evt.newValue == evt.previousValue)
                    return;
                // A pair row writes the pick of both sides (one Undo step).
                var pbs = new List<PhysBoneInfo> { pb };
                if (refs.item.pb2 != null)
                    pbs.Add(refs.item.pb2);
                SetPicks(pbs, evt.newValue);
            });
            refs.dataBox.Add(refs.group);
            refs.fixedGroup = MakeColumn(GroupColumnWidth, ToggleTweakStyle.Grey);
            refs.fixedGroup.style.marginLeft = 2;
            refs.dataBox.Add(refs.fixedGroup);

            row.Add(refs.dataBox);
        }

        // The widest badge set among the rows in the list now (visible badges, their widths and gaps).
        // The conditions and widths are the same as in BindPhysBoneRow and BindColliderRow.
        private void UpdateBadgeCellWidth()
        {
            float widest = BadgeMinWidth;
            foreach (TreeItem item in treeItems)
            {
                float w = 0f;
                if (item.kind == KindPbRow && item.pb != null)
                {
                    if (PbOff(item.pb, item.pb2)) w += 30f + BadgeGap;
                    if (PbTT(item.pb, item.pb2)) w += 20f + BadgeGap;
                    if (PbAddon(item.pb, item.pb2)) w += 46f + BadgeGap;
                    if (PbParam(item.pb, item.pb2)) w += ParamWidth + BadgeGap;
                }
                else if (item.kind == KindColRow && item.col != null)
                {
                    if (ColUnused(item.col, item.col2)) w += 46f + BadgeGap;
                    if (ColTT(item.col, item.col2)) w += 20f + BadgeGap;
                    if (ColAddon(item.col, item.col2)) w += 46f + BadgeGap;
                    if (ColDouble(item.col, item.col2)) w += DoubleWidth + BadgeGap;
                }
                if (item.pairKey != null) w += PairChipWidth + BadgeGap;
                if (w > widest) widest = w;
            }
            badgeCellWidth = widest;
        }

        // Add-on badge: an MA / VRCFury add-on part (read only or edited), or a component Avatar Optimizer merges ("AAO ..." label).
        private static bool IsAddonRow(string addonLabel, bool isAddon, bool addonEdit)
        {
            return addonLabel != null || isAddon || addonEdit;
        }

        // The Add-on badge's tooltip: read only, or edited ("Edit this add-on" is on for its add-on).
        private static string AddonTip(string label, bool edited, string label2, bool edited2)
        {
            if (edited || edited2)
                return "Part of an add-on you edit: Clean, Set and Add Body Colliders can change it (on this scene's copy). Organize never moves it."
                       + (label != null || label2 != null ? " " + (label ?? label2) + "." : "");
            return (label ?? label2 ?? "add-on") + ", read only";
        }

        // A fixed-width number column, right aligned.
        private static Label MakeColumn(float width, Color? color)
        {
            Label label = ToggleTweakUi.MakeLabel("", color);
            label.style.width = width;
            label.style.minWidth = width;
            label.style.flexShrink = 0;
            label.style.unityTextAlign = TextAnchor.MiddleRight;
            label.style.overflow = Overflow.Hidden;
            return label;
        }

        // Badge conditions of a row; a pair row shows a badge when either side has it. b may be null (one-component row).
        private static bool PbOff(PhysBoneInfo a, PhysBoneInfo b) { return !a.enabled || !a.activeInHierarchy || b != null && (!b.enabled || !b.activeInHierarchy); }
        private static bool PbTT(PhysBoneInfo a, PhysBoneInfo b) { return a.ttUsers.Count > 0 || b != null && b.ttUsers.Count > 0; }
        private static bool PbAddon(PhysBoneInfo a, PhysBoneInfo b) { return IsAddonRow(a.addonLabel, a.isAddon, a.addonEdit) || b != null && IsAddonRow(b.addonLabel, b.isAddon, b.addonEdit); }
        private static bool PbParam(PhysBoneInfo a, PhysBoneInfo b) { return HasParam(a) || b != null && HasParam(b); }
        private static bool HasParam(PhysBoneInfo p) { return p.component != null && !string.IsNullOrEmpty((p.component.parameter ?? "").Trim()); }

        // Tooltip of the "Param" badge, or null when no PhysBone of the row has a Parameter. The tooltip needs the animator readers
        // of the scan (SafetyChecks, made once per scan); a pair row lists both sides.
        private string ParamTip(PhysBoneInfo a, PhysBoneInfo b)
        {
            if (!PbParam(a, b) || scan == null)
                return PbParam(a, b) ? "PhysBone Parameter set." : null;
            SafetyChecks safety = SafetyChecks.For(scan);
            var parts = new List<string>();
            if (HasParam(a)) parts.Add((b != null ? "Left: " : "") + safety.ParameterTip(a.component.parameter));
            if (b != null && HasParam(b)) parts.Add("Right: " + safety.ParameterTip(b.component.parameter));
            return string.Join("\n", parts.ToArray());
        }

        private static bool ColUnused(ColliderInfo a, ColliderInfo b) { return a.Unused || b != null && b.Unused; }
        private static bool ColTT(ColliderInfo a, ColliderInfo b) { return a.ttUsers.Count > 0 || b != null && b.ttUsers.Count > 0; }
        private static bool ColDouble(ColliderInfo a, ColliderInfo b) { return a.doubles != null || b != null && b.doubles != null; }
        private static bool ColAddon(ColliderInfo a, ColliderInfo b) { return IsAddonRow(a.addonLabel, a.isAddon, a.addonEdit) || b != null && IsAddonRow(b.addonLabel, b.isAddon, b.addonEdit); }

        // Every component of a row: one, or both sides of a pair row.
        private static List<Component> ComponentsOfItem(TreeItem item)
        {
            var list = new List<Component>();
            Component first = ComponentOfItem(item);
            if (first != null)
                list.Add(first);
            if (item != null && item.kind == KindPbRow && item.pb2 != null && item.pb2.component != null)
                list.Add(item.pb2.component);
            if (item != null && item.kind == KindColRow && item.col2 != null && item.col2.component != null)
                list.Add(item.col2.component);
            return list;
        }

        // The first (left) component of a row.
        private static Component ComponentOfItem(TreeItem item)
        {
            if (item == null)
                return null;
            if (item.kind == KindPbRow && item.pb != null)
                return item.pb.component;
            if (item.kind == KindColRow && item.col != null)
                return item.col.component;
            return null;
        }

        private void BindTreeRow(VisualElement row, int index)
        {
            var refs = (TreeRowRefs)row.userData;
            if (index < 0 || index >= treeItems.Count)
            {
                refs.item = null;
                return;
            }

            TreeItem item = treeItems[index];
            refs.item = item;

            bool sub = item.kind == KindSubHeader;
            bool header = item.kind == KindHeader || sub;
            refs.headerBox.style.display = header ? DisplayStyle.Flex : DisplayStyle.None;
            refs.dataBox.style.display = header ? DisplayStyle.None : DisplayStyle.Flex;
            // Pick list (STYLE.md): a sub-header's box and a row's box sit under the icon and name of the bar above them.
            refs.headerBox.style.marginLeft = sub ? TreePickStep : 0f;
            ToggleTweakUi.SetPickLevel(refs.pick, TreeRowLevel + item.indent);

            if (header)
            {
                SetFoldGlyph(refs.chevron, sub ? item.folded : organizeFolded.Contains(item.foldKey));
                refs.title.style.unityFontStyleAndWeight = sub ? FontStyle.Normal : FontStyle.Bold;
                refs.title.text = item.headerText;
                refs.note.text = item.note ?? "";
                refs.note.tooltip = item.noteTooltip ?? item.note;
                // Add-on notes are short: keep them whole and let the title shorten instead.
                refs.note.style.flexShrink = item.addonKey != null ? 0 : 1;
                refs.title.tooltip = item.headerText;
                refs.boneIcon.style.display = item.colliders ? DisplayStyle.None : DisplayStyle.Flex;
                refs.colliderIcon.style.display = item.colliders ? DisplayStyle.Flex : DisplayStyle.None;
                refs.headerBox.style.borderLeftColor = item.color;
                refs.headerTick.style.visibility = item.members.Count > 0 ? Visibility.Visible : Visibility.Hidden;
                int membersOn = item.members.Count(c => c != null && ticked.Contains(c));
                // Some rows checked: mixed; a click then checks all of them (its value is false, so the click sends true).
                ToggleTweakUi.SetGroupBox(refs.headerTick, membersOn, item.members.Count);
                bool editable = item.addonKey != null && projectData != null;
                refs.headerEdit.style.display = editable ? DisplayStyle.Flex : DisplayStyle.None;
                if (editable)
                    refs.headerEdit.SetValueWithoutNotify(AddonEdits.IsEdited(projectData, item.addonKey));
                return;
            }

            refs.badgeBox.style.width = badgeCellWidth;
            refs.badgeBox.style.minWidth = badgeCellWidth;

            // A pair row: checked when both sides are, mixed when only one is.
            List<Component> components = ComponentsOfItem(item);
            int on = components.Count(c => ticked.Contains(c));
            refs.tick.SetValueWithoutNotify(components.Count > 0 && on == components.Count);
            // After the value: setting a value can clear the mixed look.
            refs.tick.showMixedValue = on > 0 && on < components.Count;
            BindDot(refs, WorseEntry(item.entry, item.entry2));

            if (item.kind == KindPbRow)
                BindPhysBoneRow(refs, item.pb, item.entry, item.pb2);
            else
                BindColliderRow(refs, item.col, item.col2);

            bool opened = item.pairKey != null && item.pb2 == null && item.col2 == null;
            SetBadge(refs.badges[PairChipSlot], item.pairKey != null, "L/R",
                opened ? "Left and right are split. Click to put them on one row." : "Left and right on one row. Click to split them.",
                opened ? ToggleTweakStyle.ChipBg : ToggleTweakStyle.Blue, PairChipWidth, opened ? ChipText : (Color?)null);
        }

        // The worse Organize state of a pair: blocked, then 'Move moves it', then organized.
        private static OrganizeEntry WorseEntry(OrganizeEntry a, OrganizeEntry b)
        {
            if (a == null || b == null)
                return a ?? b;
            return DotRank(b) > DotRank(a) ? b : a;
        }

        private static int DotRank(OrganizeEntry e)
        {
            return e.state == MoveState.Ready || e.regroup ? 1 : e.state == MoveState.Organized ? 0 : 2;
        }

        // "1 user" / "N users": the collider row's column and its pair tooltip lines.
        private static string Users(int count)
        {
            return count + (count == 1 ? " user" : " users");
        }

        // "1 check" / "N checks": the Checks column and the pair tooltip lines of PhysBone and collider rows.
        private static string Checks(int count)
        {
            return count + (count == 1 ? " check" : " checks");
        }

        // The tooltip line of one side of a pair row.
        private static string SideLine(string side, string name, string path, string numbers)
        {
            return side + ": " + name + "  (" + numbers + ")\n  " + path;
        }

        private static void BindDot(TreeRowRefs refs, OrganizeEntry e)
        {
            if (e == null)
            {
                refs.dot.style.backgroundColor = ToggleTweakStyle.Grey;
                refs.dot.tooltip = "";
                return;
            }
            refs.dot.style.backgroundColor = e.state == MoveState.Ready || e.regroup ? ToggleTweakStyle.Green
                : e.state == MoveState.Organized ? ToggleTweakStyle.Blue : ToggleTweakStyle.Orange;
            refs.dot.tooltip = e.state == MoveState.Ready ? "Organize moves it to '" + e.targetName + "'."
                : e.regroup ? e.reason
                : e.state == MoveState.Organized ? "Organized: " + e.reason : "Organize leaves it: " + e.reason;
        }

        // The data asset of the open window, for the bold 'picked body part' names (the row binders are static).
        private static ComponentTweakProjectData rowPickData;

        // Bold name and a tooltip line when the user picked this row's body part.
        private static void ShowPick(TreeRowRefs refs, string key, string key2 = null)
        {
            string part = BodyZones.PickFor(rowPickData, key) ?? (key2 != null ? BodyZones.PickFor(rowPickData, key2) : null);
            refs.name.style.unityFontStyleAndWeight = part != null ? FontStyle.Bold : FontStyle.Normal;
            if (part != null)
                refs.name.tooltip += "\nBody part (your pick): " + part;
        }

        private void BindPhysBoneRow(TreeRowRefs refs, PhysBoneInfo pb, OrganizeEntry e, PhysBoneInfo pb2)
        {
            if (pb2 == null)
            {
                refs.name.text = pb.DisplayName;
                var tip = new List<string> { pb.bonePath };
                if (pb.objectPath != pb.bonePath)
                    tip.Add("Component on: " + pb.objectPath);
                tip.Add("Radius " + pb.radius.ToString("0.###", CultureInfo.InvariantCulture));
                tip.Add("Allow Grab: " + pb.allowGrab + ", Allow Pose: " + pb.allowPose + ", Is Animated: " + (pb.isAnimated ? "on" : "off"));
                refs.name.tooltip = string.Join("\n", tip.ToArray());
                ShowPick(refs, BodyZones.KeyOf(pb));

                refs.cTr.text = pb.transforms + " tr";
                refs.cTr.tooltip = "Affected transforms";
                refs.cChecks.text = Checks(pb.checks);
                refs.cChecks.tooltip = pb.transforms + " transforms x " + pb.colliders + (pb.colliders == 1 ? " collider" : " colliders") +
                    (pb.nullColliderSlots > 0 ? "\n+" + pb.nullColliderSlots + " empty slots in the collider list (not counted; Clean removes them)." : "");
            }
            else
            {
                // Left / right on one row: both names, the sums, each side in the tooltip.
                refs.name.text = BodyFit.PairName(pb.DisplayName, pb2.DisplayName);
                refs.name.tooltip = SideLine("Left", pb.DisplayName, pb.bonePath, pb.transforms + " tr, " + Checks(pb.checks)) + "\n" +
                    SideLine("Right", pb2.DisplayName, pb2.bonePath, pb2.transforms + " tr, " + Checks(pb2.checks));
                ShowPick(refs, BodyZones.KeyOf(pb), BodyZones.KeyOf(pb2));

                refs.cTr.text = (pb.transforms + pb2.transforms) + " tr";
                refs.cTr.tooltip = "Affected transforms (left " + pb.transforms + " + right " + pb2.transforms + ")";
                refs.cChecks.text = Checks(pb.checks + pb2.checks);
                refs.cChecks.tooltip = "Left " + pb.checks + " + right " + pb2.checks + " checks";
            }

            Label[] b = refs.badges;
            var ttUsers = pb2 == null ? pb.ttUsers : pb.ttUsers.Union(pb2.ttUsers).ToList();
            SetBadge(b[0], PbOff(pb, pb2), "Off", pb2 != null ? "Off (disabled or inactive) on one side or both. VRChat still counts it."
                    : !pb.enabled ? "The component is disabled. VRChat still counts it." : "The object is inactive. VRChat still counts it.",
                ToggleTweakStyle.ChipBg, 30f, ChipText);
            SetBadge(b[1], PbTT(pb, pb2), "TT", "Used by TT toggle: " + JoinNames(ttUsers), ToggleTweakStyle.Orange, 20f);
            SetBadge(b[2], PbAddon(pb, pb2), "Add-on", AddonTip(pb.addonLabel, pb.addonEdit, pb2 != null ? pb2.addonLabel : null, pb2 != null && pb2.addonEdit),
                ToggleTweakStyle.Grey, 46f);
            // Slot 3 is the collider rows' "Double"; PhysBone rows use it for "Param" (PhysBone Parameter, with the 5 parameters in the tooltip).
            string paramTip = ParamTip(pb, pb2);
            SetBadge(b[DoubleSlot], paramTip != null, "Param", paramTip, ToggleTweakStyle.Blue, ParamWidth);

            // Group: add-on PhysBones stay in their prefab (no group choice).
            bool addon = e != null && e.addon != null;
            refs.group.style.display = addon ? DisplayStyle.None : DisplayStyle.Flex;
            refs.fixedGroup.style.display = addon ? DisplayStyle.Flex : DisplayStyle.None;
            if (addon)
            {
                refs.fixedGroup.text = "add-on";
                refs.fixedGroup.tooltip = "Part of the add-on '" + e.addon + "'. Organize never moves it.";
                return;
            }
            List<string> groupNames = KeywordGroups.AllGroupNames(projectData);
            string group = e != null && groupNames.Contains(e.group) ? e.group : KeywordGroups.Unsorted;
            refs.group.choices = groupNames;
            refs.group.SetValueWithoutNotify(group);
            bool picked = e != null && e.picked;
            refs.group.tooltip = picked ? "Your pick (keywords say: " + KeywordGroups.GroupOf(pb.DisplayName, projectData) + ")."
                : "Organize group, picked by the keywords in the bone name.";
            VisualElement input = refs.group.Q(className: PopupField<string>.inputUssClassName);
            if (input != null)
                input.style.unityFontStyleAndWeight = picked ? FontStyle.Bold : FontStyle.Normal;
        }

        private static void BindColliderRow(TreeRowRefs refs, ColliderInfo c, ColliderInfo c2)
        {
            if (c2 == null)
            {
                refs.name.text = c.DisplayName;
                refs.name.tooltip = c.objectPath + "\n" + c.shape + ", radius " + c.radius.ToString("0.###", CultureInfo.InvariantCulture)
                    + ", height " + c.height.ToString("0.###", CultureInfo.InvariantCulture) + ", Inside Bounds " + (c.insideBounds ? "on" : "off");
                ShowPick(refs, BodyZones.KeyOf(c));

                refs.cTr.text = Users(c.users.Count);
                refs.cTr.tooltip = c.users.Count > 0
                    ? "Used by: " + JoinPhysBoneNames(c.users)
                    : (c.isGlobal ? "No PhysBone lists it, but Global Collision is on." : "No PhysBone uses this collider.");
                refs.cChecks.text = Checks(c.checksAdded);
                refs.cChecks.tooltip = "Collision checks this collider adds.";
            }
            else
            {
                // Left / right on one row: the PhysBones that use either side, the checks of both.
                refs.name.text = BodyFit.PairName(c.DisplayName, c2.DisplayName);
                refs.name.tooltip = SideLine("Left", c.DisplayName, c.objectPath, Users(c.users.Count) + ", " + Checks(c.checksAdded)) + "\n" +
                    SideLine("Right", c2.DisplayName, c2.objectPath, Users(c2.users.Count) + ", " + Checks(c2.checksAdded));
                ShowPick(refs, BodyZones.KeyOf(c), BodyZones.KeyOf(c2));

                List<PhysBoneInfo> users = c.users.Union(c2.users).ToList();
                refs.cTr.text = Users(users.Count);
                refs.cTr.tooltip = users.Count > 0 ? "Used by (either side): " + JoinPhysBoneNames(users) : "No PhysBone uses these colliders.";
                refs.cChecks.text = Checks(c.checksAdded + c2.checksAdded);
                refs.cChecks.tooltip = "Collision checks these colliders add (left " + c.checksAdded + " + right " + c2.checksAdded + ").";
            }

            Label[] b = refs.badges;
            var ttUsers = c2 == null ? c.ttUsers : c.ttUsers.Union(c2.ttUsers).ToList();
            SetBadge(b[0], ColUnused(c, c2), "Unused", c2 != null ? "No PhysBone uses one side or both." : "No PhysBone uses this collider.",
                ToggleTweakStyle.Yellow, 46f, ToggleTweakStyle.DarkText);
            SetBadge(b[1], ColTT(c, c2), "TT", "Used by TT toggle: " + JoinNames(ttUsers), ToggleTweakStyle.Orange, 20f);
            SetBadge(b[2], ColAddon(c, c2), "Add-on", AddonTip(c.addonLabel, c.addonEdit, c2 != null ? c2.addonLabel : null, c2 != null && c2.addonEdit),
                ToggleTweakStyle.Grey, 46f);
            ColliderInfo doubled = c.doubles != null ? c : c2 != null && c2.doubles != null ? c2 : null;
            SetBadge(b[DoubleSlot], doubled != null, "Double", doubled == null ? "" :
                "On a clone bone of the add-on: after the Modular Avatar merge, its bone also has the avatar's collider '"
                + doubled.doubles.DisplayName + "' (" + doubled.doubles.objectPath + "). Two colliders on one bone cost more checks.",
                ToggleTweakStyle.Orange, DoubleWidth);

            refs.group.style.display = DisplayStyle.None;
            refs.fixedGroup.style.display = DisplayStyle.Flex;
            refs.fixedGroup.text = "";
            refs.fixedGroup.tooltip = null;
        }

        // Text on a ToggleTweakStyle.ChipBg chip: white on the dark chip, dark on the light chip.
        private static Color ChipText => EditorGUIUtility.isProSkin ? Color.white : ToggleTweakStyle.DarkText;

        // Shows or hides one badge slot and sets its text, tooltip, colour and width.
        private static void SetBadge(Label badge, bool show, string text, string tooltip, Color background, float width, Color? textColor = null)
        {
            badge.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
                return;
            badge.text = text;
            badge.tooltip = tooltip;
            badge.style.backgroundColor = background;
            badge.style.width = width;
            badge.style.minWidth = width;
            badge.style.color = textColor ?? Color.white;
        }

        // A short list of names for a tooltip (the first six, then "...").
        private static string JoinNames(List<string> names)
        {
            const int max = 6;
            var parts = new List<string>();
            for (int i = 0; i < names.Count && i < max; i++)
                parts.Add(names[i]);
            return string.Join(", ", parts.ToArray()) + (names.Count > max ? ", ..." : "");
        }

        private static string JoinPhysBoneNames(List<PhysBoneInfo> users)
        {
            var names = new List<string>();
            foreach (PhysBoneInfo u in users)
                names.Add(u.DisplayName);
            return JoinNames(names);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The Animation tab, shown as the "Clips" view of the Tree Menu tab (no tab button of its own): the avatar menu as a tree (Root menu, menus, toggles and presets) with the clips of each toggle.
    // It reads the data and changes nothing itself: only Selection, ping, opening windows. A clip dropped on a toggle goes through the Add clip dialog (ToggleTweakWindowAddClip.cs).
    public partial class ToggleTweakWindow
    {
        // Menus that are folded in the Animation tree, and toggles whose clip rows are shown. Memory only.
        // Menus start unfolded (empty set) and toggles start closed (empty set).
        private readonly HashSet<string> animFoldedMenus = new HashSet<string>();
        private readonly HashSet<string> animOpenToggles = new HashSet<string>();

        // True while listArea holds the Animation tree (RebuildList then draws it, not the Menus list).
        private bool animListActive;

        private class AnimClipRow
        {
            public string label;
            public AnimationClip clip;
            public ToggleConfiguration card;   // the card and target a dropped clip goes to (target null: no drop)
            public ClipTarget target;
        }

        private class AnimClipInfo
        {
            public int curves;
            public float length;
            public string timeText;
            public string fileName;
        }

        // Per rebuild caches.
        private readonly Dictionary<AnimationClip, AnimClipInfo> animClipInfo = new Dictionary<AnimationClip, AnimClipInfo>();
        private Dictionary<string, int> animGroupClips = new Dictionary<string, int>();
        private int animRootClips;

        private VisualElement BuildAnimationTab()
        {
            VisualElement area = MakeTabArea(out _);

            // Collapse All / Expand All sit left of the Search field.
            area.Add(WithFoldButtons(WithClipsSwitch(BuildAnimationFilterBar(), true),
                () =>
                {
                    foreach (KeyValuePair<ToggleGroup, int> entry in GetGroupsInDisplayOrder())
                        animFoldedMenus.Add(entry.Key.Id);
                    animOpenToggles.Clear();
                    RebuildAnimationList();
                },
                () =>
                {
                    animFoldedMenus.Clear();
                    foreach (ToggleConfiguration toggle in projectData.toggles)
                        if (toggle != null)
                            animOpenToggles.Add(toggle.Id);
                    foreach (PresetConfiguration preset in projectData.presets)
                        if (preset != null)
                            animOpenToggles.Add(preset.Id);
                    RebuildAnimationList();
                }));

            listArea = new ScrollView(ScrollViewMode.Vertical);
            listArea.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            ToggleTweakUi.Flex(listArea, 1, 1);
            area.Add(listArea);

            animListActive = true;
            RebuildAnimationList();
            return area;
        }

        private void RebuildAnimationList()
        {
            if (listArea == null || projectData == null)
                return;

            Vector2 savedScroll = listArea.scrollOffset;
            listArea.Clear();

            animClipInfo.Clear();
            PrepareAnimCaches();

            bool filterOn = AnimFilterActive;
            HashSet<string> visibleGroups = null;
            int totalItems = 0;
            int shownItems = 0;
            if (filterOn)
                visibleGroups = ComputeVisibleGroups(animSearchText, AnimItemMatches, null, out totalItems, out shownItems);
            UpdateAnimCountLabel(filterOn, shownItems, totalItems);

            List<object> rootItems = AnimVisibleItems("");

            var root = new VisualElement();
            var rootBar = new VisualElement();
            StyleMainMenuBar(rootBar);
            var rootTitle = new Label(RootMenuTitle());
            StyleMainMenuTitle(rootTitle);
            rootTitle.tooltip = rootTitle.text;
            rootBar.Add(rootTitle);
            rootBar.Add(MakeRowSpacer());
            Label rootCount = MakeAnimCountLabel(animRootClips);
            StyleMainMenuCount(rootCount);
            rootBar.Add(rootCount);
            root.Add(rootBar);

            var rootChildren = new VisualElement();
            rootChildren.style.marginLeft = TreeIndent;
            root.Add(rootChildren);

            FillMenuTree(rootChildren, visibleGroups,
                (ToggleGroup group, int depth, out VisualElement children) => BuildAnimGroupNode(group, depth, filterOn, out children));

            // The root toggles and presets come after the menus, like in the Menus tab.
            foreach (object item in rootItems)
                rootChildren.Add(BuildAnimItem(item, filterOn));

            listArea.Add(root);
            UpdateApplyAllDot(); // like the Tree Menu tab: Apply All here must update "n not applied" in the action bar

            if (savedScroll.y > 0f)
                RestoreListScroll(listArea, savedScroll);
        }

        // The number of clips of every menu (with its sub-menus) and of the root menu.
        private void PrepareAnimCaches()
        {
            animGroupClips = new Dictionary<string, int>();
            animRootClips = 0;
            foreach (ToggleConfiguration toggle in projectData.toggles)
            {
                if (toggle == null)
                    continue;
                int count = GameObjectToggleBuilder.ClipsOf(toggle).Count;
                animRootClips += count;
                if (count == 0)
                    continue;
                var seen = new HashSet<string>();
                string current = toggle.groupId;
                while (!string.IsNullOrEmpty(current) && seen.Add(current))
                {
                    int old;
                    animGroupClips.TryGetValue(current, out old);
                    animGroupClips[current] = old + count;
                    ToggleGroup parent = GameObjectToggleBuilder.FindGroup(projectData, current);
                    if (parent == null)
                        break;
                    current = parent.parentGroupId;
                }
            }
            PrepareAnimStatus();
        }

        private static string AnimClipsText(int count)
        {
            return count + (count == 1 ? " clip" : " clips");
        }

        private static Label MakeAnimCountLabel(int count)
        {
            var label = new Label(AnimClipsText(count));
            label.style.fontSize = 10;
            label.style.color = ToggleTweakStyle.Grey;
            label.style.flexShrink = 0;
            label.style.marginLeft = 4;
            label.style.marginRight = 2;
            label.tooltip = "All clips of this menu and its sub-menus.";
            return label;
        }

        private VisualElement BuildAnimGroupNode(ToggleGroup group, int depth, bool filterOn, out VisualElement children)
        {
            ToggleGroup captured = group;
            bool folded = !filterOn && animFoldedMenus.Contains(captured.Id);

            var node = new VisualElement();
            node.style.paddingTop = 1;
            node.style.paddingBottom = 1;

            VisualElement header = MakeTreeGroupHeader(depth);

            // No folder icon here: the fold arrow already marks a menu, and the row stays short on the left.
            header.Add(MakeFoldButton(folded, () =>
            {
                if (!animFoldedMenus.Remove(captured.Id))
                    animFoldedMenus.Add(captured.Id);
                RebuildAnimationList();
            }));

            string groupName = string.IsNullOrEmpty(captured.groupName) ? "(no name)" : captured.groupName;
            Label name = MakeTreeName(groupName, true, groupName, () => { });
            header.Add(name);

            int count;
            animGroupClips.TryGetValue(captured.Id, out count);
            header.Add(MakeRowSpacer());
            header.Add(MakeAnimCountLabel(count));
            AddAnimGroupDot(header, captured);
            node.Add(header);

            children = new VisualElement();
            children.style.marginLeft = TreeIndent;
            children.style.display = folded ? DisplayStyle.None : DisplayStyle.Flex;
            node.Add(children);

            if (!folded)
                foreach (object item in AnimVisibleItems(captured.Id))
                    children.Add(BuildAnimItem(item, filterOn));
            return node;
        }

        // A toggle or preset row, with its clip rows below it (shown when the row is open).
        private VisualElement BuildAnimItem(object item, bool filterOn)
        {
            var toggle = item as ToggleConfiguration;
            var preset = item as PresetConfiguration;
            string id = toggle != null ? toggle.Id : preset.Id;
            string groupId = toggle != null ? toggle.groupId : preset.groupId;
            bool open = filterOn || animOpenToggles.Contains(id);

            var wrap = new VisualElement();
            wrap.style.marginTop = 1;

            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            ToggleTweakUi.Pad(row, 1, 3, 1, 3);
            row.style.overflow = Overflow.Hidden;
            row.style.backgroundColor = ToggleTweakStyle.BoxTint;
            ToggleTweakStyle.Round(row, 3);

            VisualElement foldButton = MakeFoldButton(!open, () =>
            {
                if (!animOpenToggles.Remove(id))
                    animOpenToggles.Add(id);
                RebuildAnimationList();
            });
            if (preset != null)
                foldButton.style.visibility = Visibility.Hidden; // a preset has no clip rows to open
            row.Add(foldButton);

            string displayName;
            if (toggle != null)
            {
                row.Add(MakeAnimBadge(toggle));
                displayName = toggle.toggleName;
            }
            else
            {
                row.Add(MakeAnimStaticBadge("P", "P = Preset\nOne menu Button that sets several toggles at once.", PresetBadgeColor));
                displayName = preset.presetName;
            }
            if (string.IsNullOrEmpty(displayName))
                displayName = "(no name)";
            row.Add(MakeTreeName(displayName, false, displayName, () => { }));

            // A toggle: the clip count, Add clip, Go to toggle and the dot sit at the right edge. A preset: its info text
            // follows the name (it is long and shrinks), then the spacer.
            if (toggle != null)
                row.Add(MakeRowSpacer());
            Label count;
            if (toggle != null)
            {
                count = new Label(AnimClipsText(GameObjectToggleBuilder.ClipsOf(toggle).Count));
                count.style.flexShrink = 0;
            }
            else
            {
                // A preset has no clip: its info text sits next to the button (it ends with "..." when it is long).
                string presetInfo = "No clip. Sets: " + AnimPresetTargets(preset);
                count = new Label(presetInfo);
                count.tooltip = presetInfo;
                count.style.flexShrink = 1;
                count.style.minWidth = 0;
                ToggleTweakUi.Ellipsis(count, true);
            }
            count.style.fontSize = 10;
            count.style.color = ToggleTweakStyle.Grey;
            count.style.marginLeft = 4;
            row.Add(count);
            if (toggle == null)
                row.Add(MakeRowSpacer());

            if (toggle != null)
            {
                ToggleConfiguration dropCard = toggle;
                row.Add(MakeAnimButton("Add clip...", "Read an existing animation clip into this toggle's rows.", () => OpenAddClipDialog(dropCard, null, null)));
                RegisterAnimClipDrop(row, dropCard, null);
            }
            row.Add(MakeAnimButton(toggle != null ? "Go to toggle" : "Go to preset",
                toggle != null ? "Show this toggle in the Menus tab." : "Show this preset in the Menus tab.", () => JumpFromTree(id, groupId)));
            AddAnimItemDot(row, item);
            wrap.Add(row);

            var clipsBox = new VisualElement();
            clipsBox.style.marginLeft = 14;
            clipsBox.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            wrap.Add(clipsBox);

            if (open)
            {
                if (toggle != null)
                {
                    foreach (AnimClipRow clipRow in AnimClipRowsOf(toggle))
                        clipsBox.Add(BuildAnimClipRow(clipRow));
                }
            }
            return wrap;
        }

        private string AnimPresetTargets(PresetConfiguration preset)
        {
            var names = new List<string>();
            if (preset.rows != null)
            {
                foreach (PresetRow presetRow in preset.rows)
                {
                    if (presetRow == null)
                        continue;
                    ToggleConfiguration target = projectData.toggles.FirstOrDefault(t => t != null && t.Id == presetRow.targetToggleId);
                    if (target != null)
                        names.Add(string.IsNullOrEmpty(target.toggleName) ? "(no name)" : target.toggleName);
                }
            }
            return names.Count == 0 ? "(nothing)" : string.Join(", ", names.ToArray());
        }

        // The clips of a toggle with their labels. A toggle that was never applied has no clips yet: no rows.
        private List<AnimClipRow> AnimClipRowsOf(ToggleConfiguration toggle)
        {
            var rows = new List<AnimClipRow>();
            ToggleParameterKind kind = GameObjectToggleBuilder.GetKind(projectData, toggle);
            if (kind == ToggleParameterKind.ChoiceCard || kind == ToggleParameterKind.Puppet)
            {
                if (toggle.choiceOptions != null)
                {
                    foreach (ChoiceOption option in toggle.choiceOptions)
                    {
                        if (option == null)
                            continue;
                        string optionName = GameObjectToggleBuilder.IsPuppet(toggle) ? GameObjectToggleBuilder.PuppetPositionLabel(option) : (string.IsNullOrEmpty(option.optionName) ? "(no name)" : option.optionName);
                        rows.Add(new AnimClipRow { label = option.value + ": " + optionName, clip = option.clip, card = toggle, target = ClipTarget.Option(option.value) });
                    }
                }
            }
            else if (kind == ToggleParameterKind.Slider)
            {
                rows.Add(new AnimClipRow { label = "At 1 (On)", clip = toggle.onClip, card = toggle, target = ClipTarget.On() });
                rows.Add(new AnimClipRow { label = "At 0 (Off)", clip = toggle.offClip, card = toggle, target = ClipTarget.Off() });
                if (toggle.radialSteps != null)
                    for (int i = 0; i < toggle.radialSteps.Count; i++)
                        if (toggle.radialSteps[i] != null)
                            rows.Add(new AnimClipRow { label = "Step at " + toggle.radialSteps[i].threshold.ToString("0.##"), clip = toggle.radialSteps[i].clip, card = toggle, target = ClipTarget.Step(i) });
            }
            else
            {
                rows.Add(new AnimClipRow { label = "On", clip = toggle.onClip, card = toggle, target = ClipTarget.On() });
                rows.Add(new AnimClipRow { label = "Off", clip = toggle.offClip, card = toggle, target = ClipTarget.Off() });
            }

            if (!toggle.applied && rows.All(r => r.clip == null))
                rows.Clear();
            return rows;
        }

        // A clip is missing when the reference is empty or the asset file is gone.
        private static bool AnimClipMissing(AnimationClip clip)
        {
            return clip == null || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(clip));
        }

        private bool AnimToggleMissingClip(ToggleConfiguration toggle)
        {
            foreach (AnimClipRow row in AnimClipRowsOf(toggle))
                if (AnimClipMissing(row.clip))
                    return true;
            return false;
        }

        // The length of a clip as "seconds:frames", like the Animation window shows it (for example 0:00 or 1:30 at 60 fps).
        private static string AnimTimeText(AnimationClip clip)
        {
            float rate = clip.frameRate > 0f ? clip.frameRate : 60f;
            int wholeRate = Mathf.Max(1, Mathf.RoundToInt(rate));
            int totalFrames = Mathf.RoundToInt(clip.length * rate);
            return (totalFrames / wholeRate) + ":" + (totalFrames % wholeRate).ToString("00");
        }

        private AnimClipInfo AnimInfoOf(AnimationClip clip)
        {
            AnimClipInfo info;
            if (animClipInfo.TryGetValue(clip, out info))
                return info;
            info = new AnimClipInfo();
            info.curves = AnimationUtility.GetCurveBindings(clip).Length + AnimationUtility.GetObjectReferenceCurveBindings(clip).Length;
            info.length = clip.length;
            info.timeText = AnimTimeText(clip);
            info.fileName = Path.GetFileName(AssetDatabase.GetAssetPath(clip));
            animClipInfo[clip] = info;
            return info;
        }

        // One clip: label, file name, size line and the Show button.
        private VisualElement BuildAnimClipRow(AnimClipRow clipRow)
        {
            AnimationClip clip = clipRow.clip;
            bool missing = AnimClipMissing(clip);

            var box = new VisualElement();
            box.style.marginTop = 1;
            ToggleTweakUi.Pad(box, 1, 3, 1, 3);
            box.style.overflow = Overflow.Hidden;
            box.style.backgroundColor = ToggleTweakStyle.Tint;
            ToggleTweakStyle.Round(box, 3);

            var line = new VisualElement();
            ToggleTweakUi.Row(line);

            var label = new Label(clipRow.label);
            label.tooltip = clipRow.label;
            label.style.width = 80;
            label.style.minWidth = 40;
            label.style.flexShrink = 1;
            ToggleTweakUi.Ellipsis(label, true);
            line.Add(label);

            string fileName = missing ? "(missing)" : AnimInfoOf(clip).fileName;
            var file = new Label(fileName);
            file.tooltip = missing ? "The clip is missing." : AssetDatabase.GetAssetPath(clip);
            // The file name does not grow; a spacer after it pushes the size line, Open / Show and the dot to the right edge.
            ToggleTweakUi.Flex(file, 0, 1);
            file.style.minWidth = 0;
            ToggleTweakUi.Ellipsis(file, true);
            file.style.color = missing ? ToggleTweakStyle.Orange : ToggleTweakStyle.LightGrey;
            line.Add(file);
            line.Add(MakeRowSpacer());

            // Curves and length (seconds:frames) sit next to the Open button.
            if (!missing)
            {
                AnimClipInfo info = AnimInfoOf(clip);
                var size = new Label(info.curves + (info.curves == 1 ? " curve, " : " curves, ") + info.timeText);
                size.tooltip = "Curves in the clip and its length (seconds:frames) at " +
                               clip.frameRate.ToString("0.##") + " fps.";
                size.style.fontSize = 10;
                size.style.color = ToggleTweakStyle.Grey;
                size.style.flexShrink = 0;
                size.style.marginLeft = 4;
                size.style.marginRight = 2;
                line.Add(size);
            }

            Button open = MakeAnimButton("Open", "Open the clip in Unity's Animation window on the avatar: scrub the time line to see it.\n" +
                "Toggle Tweak puts a temporary controller on the avatar's Animator while it is open (never saved; removed on a tab change, save or Play mode).", () => OpenClipInAnimationWindow(clip));
            open.SetEnabled(!missing);
            line.Add(open);

            Button show = MakeAnimButton("Show", "Show the clip in the Project window.", () =>
            {
                EditorUtility.FocusProjectWindow();
                AssetShow.Show(clip);
            });
            show.SetEnabled(!missing);
            line.Add(show);
            // The status dot (when there is one) stays at the right edge so the dots line up (ADR 2026-11-23).
            VisualElement dotEnd = ToggleTweakUi.MakeRowEnd();
            AddAnimClipDot(dotEnd, clipRow);
            if (dotEnd.childCount > 0)
                line.Add(dotEnd);
            box.Add(line);
            if (clipRow.target != null)
                RegisterAnimClipDrop(box, clipRow.card, clipRow.target);

            return box;
        }

        // The kind badge (B, F, I) without the drag grip: the Animation tab has no drag.
        private VisualElement MakeAnimBadge(ToggleConfiguration toggle)
        {
            ToggleParameterKind kind = GameObjectToggleBuilder.GetKind(projectData, toggle);
            switch (kind)
            {
                case ToggleParameterKind.Slider:
                    return MakeAnimStaticBadge("F", "F = Float (radial)\nA Radial from 0 to 1 (Radial Puppet control).", FloatBadgeColor);
                case ToggleParameterKind.Puppet:
                    return MakeAnimStaticBadge("F", "F = Float (puppet)\nA 2-axis or 4-axis puppet control.", FloatBadgeColor);
                case ToggleParameterKind.ChoiceCard:
                    return MakeAnimStaticBadge("I", "I = Int (Choice card)\nSeveral options of one Int parameter. One option is On at a time.", IntBadgeColor);
                default:
                    return MakeAnimStaticBadge("B", "B = Bool (toggle)\nOn or off.", BoolBadgeColor);
            }
        }

        private static VisualElement MakeAnimStaticBadge(string text, string tooltip, Color color)
        {
            var badge = new Label(text);
            badge.tooltip = tooltip;
            ToggleTweakUi.Size(badge, BadgeWidth, 16f);
            badge.style.minWidth = BadgeWidth;
            badge.style.flexShrink = 0;
            badge.style.marginLeft = 2;
            badge.style.marginRight = 3;
            badge.style.unityTextAlign = TextAnchor.MiddleCenter;
            badge.style.unityFontStyleAndWeight = FontStyle.Bold;
            badge.style.color = Color.white;
            badge.style.backgroundColor = color;
            ToggleTweakStyle.Round(badge, 3);
            return badge;
        }
    }
}

using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Copy tab: copies physics and constraint components from another avatar in the scene
    // onto the avatar of this window. The work is done by ComponentCopier (Plan = look, Apply = one Undo step); this file is
    // the source avatar field, the type list, the Options bar of all types, the Copy button and the result.
    public partial class ComponentTweakWindow
    {
        // Saved with the window: the source avatar, which types are ticked, and the three options of the Options bar (one set for
        // every component type; all off at first).
        [SerializeField] private GameObject copySource;
        [SerializeField] private bool copyTicksInit;
        [SerializeField] private List<string> copyTicked = new List<string>();
        [SerializeField] private bool copyMakeObjects, copyRemoveOld, copyAdjustScale;

        [NonSerialized] private Dictionary<string, string> copyLast;
        [NonSerialized] private List<string> copyReport;
        [NonSerialized] private string copyMessage;
        [NonSerialized] private bool copyMessageError;
        [NonSerialized] private ScrollView copyScroll;
        [NonSerialized] private Button copyButton;
        // Made once and reused, so Unity's object picker is not cut off by a redraw (like the Settings fields).
        [NonSerialized] private ObjectField copySourceField;

        // The avatar Copy writes to ("Avatar" row). Kept by this window only: never avatarRoot and never the data asset, so the
        // Copy tab works with no data asset and a drop here does not re-link the Settings avatar.
        [SerializeField] private GameObject workAvatar;
        [NonSerialized] private ObjectField workAvatarField;
        [NonSerialized] private Label workAvatarNote;

        private GameObject CopyTarget
        {
            get { return workAvatar; }
        }

        private VisualElement BuildCopyTab()
        {
            var area = MakeTabArea();
            EnsureCopyTicks();
            EnsureWorkAvatar();
            ClearCopyCaches();   // the list and the counts are built again whenever the tab is shown, so an edit made meanwhile is seen

            area.Add(MakeWorkAvatarRow());

            var sourceRow = new VisualElement();
            sourceRow.style.flexDirection = FlexDirection.Row;
            sourceRow.style.alignItems = Align.Center;
            sourceRow.style.flexShrink = 0;
            sourceRow.style.marginBottom = 2;
            sourceRow.Add(ToggleTweakUi.MakeLabel("Copy from", null, FontStyle.Bold));

            if (copySourceField == null)
            {
                copySourceField = new ObjectField { objectType = typeof(GameObject), allowSceneObjects = true };
                copySourceField.tooltip = "The avatar to copy the components from. Nothing on it is changed.";
                copySourceField.RegisterValueChangedCallback(evt =>
                {
                    SetCopySource(evt.newValue as GameObject, true);
                });
            }
            copySourceField.SetValueWithoutNotify(copySource);
            copySourceField.style.flexGrow = 1;
            copySourceField.style.flexShrink = 1;
            copySourceField.style.marginLeft = 6;
            sourceRow.Add(copySourceField);
            sourceRow.Add(ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Select from Scene",
                "Use the avatar of the object selected in the Hierarchy as the source.", SelectCopySourceFromScene, 4), "crosshair", "Select from Scene"));
            area.Add(sourceRow);

            // The Copy button is in the bottom bar under the list (FillCopyBody fills the list).

            copyButton = ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Copy", "Copy the checked components from the source avatar. Ctrl+Z undoes it.", RunCopy), "copy", "Copy");
            ToggleTweakUi.StyleApplyButton(copyButton);

            copyScroll = new ScrollView(ScrollViewMode.Vertical);
            copyScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            copyScroll.style.flexGrow = 1;
            copyScroll.style.flexShrink = 1;
            area.Add(copyScroll);
            VisualElement bottom = MakeBottomBar();
            bottom.Add(copyButton);
            area.Add(bottom);

            FillCopyBody();
            return area;
        }

        // ------------------------------------------------------------------- Avatar row (work avatar)

        // An empty Avatar field starts from the avatar of the Hierarchy selection (not the source), else the Settings avatar.
        private void EnsureWorkAvatar()
        {
            if (workAvatar != null)
                return;
            GameObject picked = ResolveCopySource(Selection.activeGameObject);
            bool isAvatar = picked != null && picked.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>() != null;   // a prop or light in the scene is not one
            workAvatar = isAvatar && picked != copySource ? picked : avatarRoot;
        }

        private VisualElement MakeWorkAvatarRow()
        {
            var box = new VisualElement();
            box.style.flexShrink = 0;
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 2;
            row.Add(ToggleTweakUi.MakeLabel("Avatar", null, FontStyle.Bold));

            if (workAvatarField == null)
            {
                workAvatarField = new ObjectField { objectType = typeof(GameObject), allowSceneObjects = true };
                workAvatarField.tooltip = "The avatar this tab works on (Copy: the one copied onto). Not the Settings avatar: Copy and Shapes keep their own.";
                workAvatarField.RegisterValueChangedCallback(evt => SetWorkAvatar(evt.newValue as GameObject, true));
            }
            workAvatarField.SetValueWithoutNotify(workAvatar);
            workAvatarField.style.flexGrow = 1;
            workAvatarField.style.flexShrink = 1;
            workAvatarField.style.marginLeft = 6;
            row.Add(workAvatarField);
            row.Add(ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Select from Scene",
                "Use the avatar of the object selected in the Hierarchy.", SelectWorkAvatarFromScene, 4), "crosshair", "Select from Scene"));
            box.Add(row);

            workAvatarNote = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.Grey, null, true);
            workAvatarNote.style.marginBottom = 2;
            box.Add(workAvatarNote);
            UpdateWorkAvatarNote();
            return box;
        }

        // The grey line under the Avatar row: shown only when the Settings avatar is another one (the other tabs use that).
        private void UpdateWorkAvatarNote()
        {
            if (workAvatarNote == null)
                return;
            bool differs = avatarRoot != null && workAvatar != avatarRoot;
            workAvatarNote.text = differs ? "Settings uses " + avatarRoot.name + " (other tabs)." : "";
            workAvatarNote.style.display = differs ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void SelectWorkAvatarFromScene()
        {
            GameObject picked = Selection.activeGameObject;
            if (picked == null)
            {
                copyMessage = "Select an object of the avatar in the Hierarchy first.";
                copyMessageError = true;
                FillCopyBody();
                return;
            }
            SetWorkAvatar(picked, false);
        }

        // The Avatar field and its "Select from Scene" button end here. Never touches avatarRoot or projectData. A file is refused
        // and the avatar stays as it was; an emptied field clears it.
        internal void SetWorkAvatar(GameObject picked, bool allowNone)
        {
            GameObject resolved = ResolveCopySource(picked);
            if (resolved == null && !(allowNone && picked == null))
            {
                copyMessage = "That is a prefab file, not an avatar in the scene. Choose the avatar in the Hierarchy.";
                copyMessageError = true;
                copyReport = null;
                FillCopyBody();
                return;
            }
            workAvatar = resolved;
            copyMessage = null;
            copyReport = null;
            copyLast = null;
            ClearCopyCaches();
            FillCopyBody();
            RefreshShapes();
        }

        // After a copy (or an added Descriptor): the Settings avatar's scan is read again only when the edit was on that avatar;
        // otherwise only the Copy tab is redrawn.
        private void RefreshAfterCopyEdit()
        {
            ClearCopyCaches();
            if (CopyTarget == avatarRoot && projectData != null)
                RunScan(false);
            else
                RefreshCopy();
        }

        // After a scan (the avatar changed) or a change on the source: redraw the Copy tab if it is open.
        private void RefreshCopy()
        {
            ClearCopyCaches();
            if (copyScroll != null && copyScroll.panel != null)
                FillCopyBody();
        }

        // Everything read from the source (and the target) is read again on the next use.
        private void ClearCopyCaches()
        {
            copyOthers = null; copyCounts = null; copySrcSafety = null;
            copyXformCands = null; copyAddonList = null; copyBlendCands = null;
        }

        // ------------------------------------------------------------------- state

        private void EnsureCopyTicks()
        {
            if (copyTicksInit)
                return;
            copyTicksInit = true;
            copyTicked.Clear();
            foreach (CopyType t in CopyTypes.All)
                copyTicked.Add(t.key);
        }

        // The types the list shows: physics + the constraints the source has.
        private List<CopyType> ShownCopyTypes()
        {
            var list = new List<CopyType>();
            foreach (CopyType t in CopyTypes.All)
                if (t.group == CopyTypes.GroupPhysics || SourceCount(t) > 0)
                    list.Add(t);
            return list;
        }

        // How many of the type the source has OUTSIDE its add-ons: the ones inside an add-on come with it, so they are not counted twice.
        private int SourceCount(CopyType t)
        {
            if (copySource == null)
                return 0;
            string skipKey = string.Join("|", copyAddonSkip);
            if (copyCounts == null || copyCountsFor != copySource || copyCountsSkipKey != skipKey)
            {
                copyCounts = new Dictionary<string, int>();
                copyCountsFor = copySource;
                copyCountsSkipKey = skipKey;
                copyAddonsActive = SourceAddons().Count > 0;
            }
            int n;
            if (copyCounts.TryGetValue(t.key, out n))
                return n;
            n = 0;
            Transform root = copySource.transform;
            SafetyChecks safety = SourceSafety();
            foreach (Component c in copySource.GetComponentsInChildren(t.type, true))
                if (c != null && (!t.exactType || c.GetType() == t.type) && !InsideSourceAddon(c.transform, root, safety))
                    n++;
            copyCounts[t.key] = n;
            return n;
        }

        private SafetyChecks SourceSafety()
        {
            if (copySrcSafety == null)
                copySrcSafety = SafetyChecks.For(copySource);
            return copySrcSafety;
        }

        // True when the object is, or sits below, an add-on of the source: a prefab instance root, a Modular Avatar / VRCFury add-on
        // or (while the add-on step is on) an unpacked add-on. The same add-ons the engine leaves out of the by-path copy.
        private bool InsideSourceAddon(Transform t, Transform root, SafetyChecks safety)
        {
            for (Transform p = t; p != null && p != root; p = p.parent)
                if (AddonPrefabs.IsAddonRoot(p, root) || safety.AddonAbove(p, root) != null
                    || (copyAddonsActive && AddonUnpacked.IsRoot(p, root)))
                    return true;
            return false;
        }

        // What Copy will do: the shown types that are ticked.
        private List<CopyType> ActiveCopyTypes()
        {
            var list = new List<CopyType>();
            foreach (CopyType t in ShownCopyTypes())
                if (copyTicked.Contains(t.key))
                    list.Add(t);
            foreach (CopyType t in OtherCopyTypes())
                if (copyTicked.Contains(t.key))
                    list.Add(t);
            return list;
        }

        // The Options bar's three boxes apply to every ticked type (Adjust scale only changes types with size fields).
        private CopyOptions BuildCopyOptions()
        {
            var o = new CopyOptions { copyGameObjects = copyMakeObjects, removeOld = copyRemoveOld, adjustScale = copyAdjustScale };
            AddCopyMoreOptions(o);
            return o;
        }

        private void SelectCopySourceFromScene()
        {
            GameObject picked = Selection.activeGameObject;
            if (picked == null)
            {
                copyMessage = "Select an object of the source avatar in the Hierarchy first.";
                copyMessageError = true;
                FillCopyBody();
                return;
            }
            SetCopySource(picked, false);
        }

        // The avatar a picked object stands for: the object with the VRC Avatar Descriptor above it (or itself), else the top
        // object in the scene. Null for a file (a prefab in the Project window or an object inside one): Copy reads scene avatars only.
        internal static GameObject ResolveCopySource(GameObject picked)
        {
            if (picked == null || EditorUtility.IsPersistent(picked))
                return null;
            var descriptor = picked.GetComponentInParent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>(true);
            return descriptor != null ? descriptor.gameObject : picked.transform.root.gameObject;
        }

        // The "Copy from" field and the "Select from Scene" button both end here. A file is refused and the source stays as it was;
        // an emptied field (allowNone) clears the source.
        private void SetCopySource(GameObject picked, bool allowNone)
        {
            GameObject resolved = ResolveCopySource(picked);
            if (resolved == null && !(allowNone && picked == null))
            {
                copyMessage = "That is a prefab file, not an avatar in the scene. Choose the avatar in the Hierarchy.";
                copyMessageError = true;
                copyReport = null;
                FillCopyBody();
                return;
            }
            // The skip lists hold paths of the old source: a new source starts with every add-on, transform and blendshape ticked.
            if (resolved != copySource)
            {
                copyAddonSkip.Clear();
                copyXformSkip.Clear();
                copyBlendSkip.Clear();
            }
            copySource = resolved;
            copyMessage = null;
            copyLast = null;
            ClearCopyCaches();
            FillCopyBody();
        }

        // Why Copy can't run now, or null.
        private string CopyBlockedReason()
        {
            if (CopyTarget == null)
                return "No avatar chosen yet. Pick the Avatar above.";
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "Not in Play mode.";
            if (copySource == null)
                return "Choose the avatar to copy from.";
            if (copySource == CopyTarget)
                return "The source is the avatar of this window. Choose another avatar.";
            if (copySource.transform.IsChildOf(CopyTarget.transform) || CopyTarget.transform.IsChildOf(copySource.transform))
                return "One avatar is inside the other. Choose a separate avatar.";
            if (ActiveCopyTypes().Count == 0 && !AnyAddonTicked() && !AnyXformTicked() && !AnyBlendTicked())
                return "Check at least one type, add-on, transform object or blendshape.";
            return null;
        }

        private void UpdateCopyButton()
        {
            if (copyButton == null)
                return;
            string reason = CopyBlockedReason();
            copyButton.SetEnabled(reason == null);
            copyButton.tooltip = reason ?? "Copy the checked components from " + copySource.name + " onto " + CopyTarget.name +
                                 ", to the object with the same path. Ctrl+Z undoes it.";
        }

        // ------------------------------------------------------------------- list

        private void FillCopyBody()
        {
            if (copyScroll == null)
                return;
            Vector2 offset = copyScroll.scrollOffset;
            VisualElement body = copyScroll.contentContainer;
            body.Clear();
            if (copySourceField != null)
                copySourceField.SetValueWithoutNotify(copySource);
            if (workAvatarField != null)
                workAvatarField.SetValueWithoutNotify(workAvatar);
            UpdateWorkAvatarNote();
            UpdateCopyButton();

            if (CopyTarget == null)
            {
                body.Add(MakeEmptyState("No avatar chosen yet. Pick the Avatar above."));
                return;
            }

            string reason = CopyBlockedReason();
            if (copySource == null || copySource == CopyTarget || (reason != null && reason.StartsWith("One avatar")))
                body.Add(MakeEmptyState(reason));

            AddNoDescriptorNote(body);

            if (!string.IsNullOrEmpty(copyMessage))
            {
                Label message = ToggleTweakUi.MakeLabel(copyMessage, copyMessageError ? ToggleTweakStyle.Red : ToggleTweakStyle.OkText,
                    FontStyle.Bold, wrap: true);
                message.style.marginBottom = 2;
                body.Add(message);
                if (copyReport != null && copyReport.Count > 0)
                {
                    var fold = new Foldout { text = "Report (" + copyReport.Count + " lines)", value = false };
                    foreach (string text in copyReport)
                    {
                        var line = new Label(text);
                        line.style.whiteSpace = WhiteSpace.Normal;
                        line.style.color = ToggleTweakStyle.LightGrey;
                        fold.Add(line);
                    }
                    body.Add(fold);
                }
            }

            // The list's own controls: Collapse / Expand All (first, like Clean and Tree)
            // (ADR 2026-11-20-ct-main-action-below-list).
            var listBar = new VisualElement();
            listBar.style.flexDirection = FlexDirection.Row;
            listBar.style.alignItems = Align.Center;
            listBar.style.marginTop = 2;
            listBar.Add(MakeFoldIconButton("d_scrollup", "Collapse All", () => FoldAllCopy(true), 0f));
            listBar.Add(MakeFoldIconButton("d_scrolldown", "Expand All", () => FoldAllCopy(false), -1f));
            body.Add(listBar);

            List<CopyType> shown = ShownCopyTypes();
            AddCopyGroup(body, CopyTypes.GroupPhysics, shown);
            AddCopyGroup(body, CopyTypes.GroupConstraints, shown);
            AddCopyMoreGroups(body, shown);
            copyScroll.schedule.Execute(() => copyScroll.scrollOffset = offset);
        }

        // Collapse / Expand All: the Transforms list and its regions, the Blendshapes list and its meshes (window state only, no Undo).
        // The type rows, the Add-ons list and the type groups do not fold.
        private void FoldAllCopy(bool fold)
        {
            copyXformGroupsOpen.Clear();
            copyXformOpen = !fold;
            if (!fold)
                copyXformGroupsOpen.UnionWith(CopyTransforms.Groups);
            copyBlendMeshesOpen.Clear();
            copyBlendOpen = !fold;
            if (!fold)
                copyBlendMeshesOpen.UnionWith(BlendMeshPaths(BlendCandidates()));
            FillCopyBody();
        }

        private void AddCopyGroup(VisualElement body, string group, List<CopyType> shown)
        {
            var types = shown.FindAll(t => t.group == group);
            if (types.Count == 0)
                return;

            // The group tick never ticks a type that asks first (the VRC Avatar Descriptor): it is ticked by hand.
            var tickable = types.FindAll(t => !t.needsConfirm);
            int ticked = tickable.FindAll(t => copyTicked.Contains(t.key)).Count;
            int tickedAny = types.FindAll(t => copyTicked.Contains(t.key)).Count;   // also the ones that ask first
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.marginTop = 6;
            string groupLabel = group == CopyTypes.GroupOther ? "Other components" : group;
            // Group box: [x] every type that can be ticked, [-] some (also when only a type that asks first is ticked: it is
            // copied, so the group must not look empty). The group does not fold: its arrow slot stays empty.
            ToggleTweakUi.PickRow groupRow = MakePickCheck(0, true, groupLabel,
                "Check or uncheck every " + groupLabel.ToLower() + " type below" + (tickable.Count < types.Count ? " (not the ones that ask first)." : "."), FontStyle.Bold);
            ToggleTweakUi.SetGroupBox(groupRow.Box, ticked, tickable.Count);
            groupRow.Box.showMixedValue = tickedAny > 0 && !groupRow.Box.value;
            ToggleTweakUi.OnGroupBox(groupRow.Box, on =>
            {
                // Ticking leaves out the types that ask first; unticking clears every type of the group.
                foreach (CopyType t in on ? tickable : types)
                {
                    copyTicked.Remove(t.key);
                    if (on)
                        copyTicked.Add(t.key);
                }
                FillCopyBody();
            });
            bar.Add(groupRow.Root);
            ToggleTweakUi.StyleSectionBar(bar, tickedAny > 0 ? ToggleTweakStyle.Green : ToggleTweakStyle.BoxBorder);   // Green: something here will be copied
            body.Add(bar);

            foreach (CopyType t in types)
                body.Add(MakeCopyTypeRow(t));
        }

        // The short tag of a type row that asks before it copies (the VRC Avatar Descriptor); null for every other type.
        internal static string AsksFirstTag(CopyType t)
        {
            return t != null && t.needsConfirm ? "asks first" : null;
        }

        private VisualElement MakeCopyTypeRow(CopyType t)
        {
            var box = new VisualElement();
            box.style.marginLeft = CopyBarInset;

            int count = SourceCount(t);
            // No fold: the options are one Options bar for every type (under the type lists). The arrow slot stays empty.
            ToggleTweakUi.PickRow typeRow = MakePickCheck(1, true, t.label,
                "Copy the " + t.label + " of the source avatar. " + (copySource == null ? "" : count + " on the source.") +
                (t.needsConfirm ? " Replaces the settings this avatar has; you are asked first." : ""),
                FontStyle.Normal, CtIcons.CopyIconSize, CopyTypeNameWidth);
            VisualElement icon = CtIcons.ForCopyType(t);
            if (icon != null)
                typeRow.Dot.Add(icon);
            typeRow.Box.SetValueWithoutNotify(copyTicked.Contains(t.key));
            typeRow.Box.RegisterValueChangedCallback(evt =>
            {
                copyTicked.Remove(t.key);
                if (evt.newValue)
                    copyTicked.Add(t.key);
                FillCopyBody();
            });
            VisualElement left = typeRow.Root;

            // The numbers sit at the right edge: what the last Copy did, then the count on the source.
            var right = new VisualElement();
            right.style.flexDirection = FlexDirection.Row;
            right.style.alignItems = Align.Center;
            string asksFirst = AsksFirstTag(t);
            if (asksFirst != null)
            {
                // Why the group box leaves this row alone: it is ticked by hand and asks before it replaces anything.
                Label tag = ToggleTweakUi.MakeLabel(asksFirst, ToggleTweakStyle.WarningText);
                tag.style.fontSize = 10;
                tag.style.marginRight = 10;
                tag.tooltip = "Replaces the settings this avatar has; you are asked first. The group box does not check it.";
                right.Add(tag);
            }
            if (copyLast != null && copyLast.ContainsKey(t.key))
            {
                Label last = ToggleTweakUi.MakeLabel(copyLast[t.key], ToggleTweakStyle.LightGrey);
                last.style.marginRight = 10;
                right.Add(last);
            }
            if (copySource != null)
            {
                Label n = ToggleTweakUi.MakeLabel(count.ToString(), ToggleTweakStyle.LightGrey);
                n.tooltip = count + " on the source avatar, not counting the ones inside its add-ons (they come with the add-on)";
                n.style.minWidth = 28;
                n.style.unityTextAlign = TextAnchor.MiddleRight;
                right.Add(n);
            }
            box.Add(MakeSplitRow(left, right));
            return box;
        }

        // The Options bar under the type lists: Copy GameObjects, Remove old, Adjust scale, one box each for every ticked type
        // (shown with or without a source). Window state only, no Undo.
        private VisualElement MakeCopyOptionsBar()
        {
            VisualElement bar = MakeOptionsBar(MakeCheck("Copy GameObjects", copyMakeObjects,
                "Make the objects that are missing on this avatar (same names and positions), so the components have a place.",
                on => copyMakeObjects = on, out Toggle _));
            bar.style.flexWrap = Wrap.Wrap;
            VisualElement old = MakeCheck("Remove old", copyRemoveOld,
                "On the objects that get a copy: remove the components of the checked types that this avatar has there and the source does not. " +
                "Add-ons, toggled and animated ones stay. The Copy dialog lists what goes.", on => copyRemoveOld = on, out Toggle _);
            old.style.marginLeft = 12;
            bar.Add(old);
            VisualElement scale = MakeAdjustScaleOption();
            scale.style.marginLeft = 12;
            bar.Add(scale);
            return bar;
        }

        // "Adjust scale": sizes times (this avatar's size / source avatar's size). Disabled when that ratio is 1 (nothing to adjust).
        private VisualElement MakeAdjustScaleOption()
        {
            float ratio = ComponentCopier.ScaleRatio(copySource, CopyTarget);
            bool usable = copySource != null && ComponentCopier.HasScaleRatio(ratio);
            const string sizes = "the sizes of PhysBones, colliders and contacts (radius, height, end point, position)";
            string tip = copySource == null
                ? "Pick a source avatar first. Multiplies " + sizes + " by this avatar's size divided by the source's."
                : !usable
                    ? "Both avatars have the same size, nothing to adjust."
                    : "Target is " + ratio.ToString("0.##") + "x the source. Multiplies " + sizes + " by " + ratio.ToString("0.###") + ".";
            VisualElement row = MakeCheck("Adjust scale", usable && copyAdjustScale, tip, on => copyAdjustScale = on, out Toggle _);
            row.SetEnabled(usable);
            return row;
        }

        // Name column widths of the Copy lists: the boxes of one list line up at the column's right end (long names end in "...";
        // the row's tooltip names them in full).
        internal const float CopyTypeNameWidth = 190f;
        internal const float CopyAddonNameWidth = 260f;
        // Pick list (STYLE.md): a child row (level 1) sits inside the group bar's left edge: border 4 + padding 3. Its box is
        // then under the group's name (group box + gap = one PickStep after the group's box).
        private const float CopyBarInset = BarInset;

        // A pick row of the Copy lists: [fold slot] box [dot] name (label click ticks the box), tooltip on the whole row.
        // The caller wires Box (and adds a fold button to Fold, an icon to Dot). nameWidth above 0: box..name is that wide
        // (the indent and fold slot come on top), so what follows lines up.
        private static ToggleTweakUi.PickRow MakePickCheck(int level, bool foldColumn, string text, string tooltip,
            FontStyle style = FontStyle.Normal, float dotWidth = 0f, float nameWidth = 0f)
        {
            ToggleTweakUi.PickRow row = ToggleTweakUi.MakePickRow(level, foldColumn, dotWidth);
            row.Root.style.flexShrink = 1;
            row.Root.tooltip = tooltip;
            row.Name.text = text;
            row.Name.style.unityFontStyleAndWeight = style;
            ToggleTweakUi.Ellipsis(row.Name, true);
            row.Name.RegisterCallback<ClickEvent>(evt =>
            {
                if (row.Box.enabledSelf)
                    row.Box.value = !row.Box.value;
            });
            if (nameWidth > 0f)
            {
                row.Root.style.width = nameWidth + ToggleTweakUi.PickBoxX(level, foldColumn);
                row.Root.style.minWidth = 70;
                row.Root.style.flexGrow = 0;
                row.Root.style.overflow = Overflow.Hidden;
            }
            return row;
        }

        // A checkbox with its text on the LEFT (STYLE.md: "Text [x]"): [icon] name [box], for settings. (Pick list rows: MakePickCheck.)
        // nameWidth: a fixed-width name column, so what follows lines up.
        private static VisualElement MakeCheck(string text, bool value, string tooltip, Action<bool> onChange, out Toggle box,
            FontStyle style = FontStyle.Normal, VisualElement icon = null, float nameWidth = 0f)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.flexShrink = 1;
            row.tooltip = tooltip;
            var toggle = new Toggle { value = value };
            toggle.style.marginLeft = 4;
            toggle.style.marginRight = 2;
            toggle.style.flexShrink = 0;
            toggle.RegisterValueChangedCallback(evt => onChange(evt.newValue));
            Label label = ToggleTweakUi.MakeLabel(text, null, style);
            label.style.flexShrink = 1;
            label.style.flexGrow = 1;
            label.style.minWidth = 0;
            ToggleTweakUi.Ellipsis(label, true);
            label.RegisterCallback<ClickEvent>(evt =>
            {
                toggle.value = !toggle.value;
            });
            if (icon != null)
            {
                icon.style.marginRight = 3;
                row.Add(icon);
            }
            row.Add(label);
            row.Add(toggle);
            box = toggle;
            if (nameWidth > 0f)
            {
                row.style.width = nameWidth;
                row.style.minWidth = 70;
                row.style.flexGrow = 0;
                row.style.overflow = Overflow.Hidden;
            }
            return row;
        }

        // ------------------------------------------------------------------- copy

        private void RunCopy()
        {
            // Read the source again: the types and add-ons handed to the plan come from the counts, and the source may have
            // changed since the list was drawn (R2 CT5).
            ClearCopyCaches();
            if (CopyBlockedReason() != null)
            {
                FillCopyBody();
                return;
            }
            List<CopyType> types = ActiveCopyTypes();
            CopyPlan plan = ComponentCopier.Plan(copySource, CopyTarget, types, BuildCopyOptions());
            if (plan.error != null)
            {
                SetCopyMessage(plan.error, true);
                return;
            }

            int add = 0, overwrite = 0, remove = 0, addons = 0, moves = 0, shapes = plan.blendShapes.Count;
            foreach (CopyEntry e in plan.entries)
                if (e.CanApply)
                {
                    if (e.existing != null)
                        overwrite++;
                    else
                        add++;
                }
            foreach (CopyRemoval r in plan.removals)
                if (r.blocker == null)
                    remove++;
            foreach (AddonPrefab a in plan.addons)
                if (!a.skipped)
                    addons++;
            foreach (CopyTransformEntry t in plan.transforms)
                if (t.blocker == null)
                    moves++;
            if (add + overwrite + remove + addons + moves + shapes == 0)
            {
                SetCopyMessage("Nothing to copy: " + plan.entries.Count + " components, " + plan.addons.Count +
                               " add-ons, " + plan.transforms.Count + " transforms and " + plan.blendShapes.Count + " blendshapes found, none can go to " + CopyTarget.name + ".", true);
                copyReport = new List<string>();
                foreach (AddonPrefab a in plan.addons)
                    copyReport.Add("Add-on: " + a.path + ": skipped on " + CopyTarget.name + " (" + a.reason + ")");
                foreach (CopyEntry e in plan.entries)
                    copyReport.Add(e.type.label + ": " + (e.path.Length > 0 ? e.path : CopyTarget.name) + ": skipped (" + e.reason + ")");
                FillCopyBody();
                return;
            }
            // Overwriting, removing and moving objects change what the avatar has now: ask first (adding does not).
            string descriptorWarning = CopyDescriptor.Warning(plan);
            if (overwrite + remove + moves + shapes > 0 && !EditorUtility.DisplayDialog(DialogTitle,
                    (descriptorWarning != null ? descriptorWarning + "\n\n" : "") +
                    "Copy " + copySource.name + " -> " + CopyTarget.name + ":\n" + add + " added, " + overwrite + " overwritten, " + remove +
                    " removed" + (addons > 0 ? ", " + addons + " add-ons" : "") + (moves > 0 ? ", " + moves + " transforms" : "") +
                    (shapes > 0 ? ", " + shapes + " blendshapes" : "") + ".\n\nCtrl+Z undoes it." + PrefabNoteFor(CopyTarget), "Copy", "Cancel"))
            {
                FillCopyBody();   // the list from the fresh data
                return;
            }

            CopyResult result = ComponentCopier.Apply(plan);
            if (result.error != null)
            {
                SetCopyMessage("Copy failed and was undone: " + result.error, true);
                ActionLog.Add("Copy components", "Failed: " + result.error, ActionLevel.Error);
                return;
            }

            copyLast = new Dictionary<string, string>();
            foreach (CopyType t in types)
            {
                int ok = 0, skipped = 0;
                foreach (CopyEntry e in plan.entries)
                    if (e.type == t)
                    {
                        if (e.CanApply)
                            ok++;
                        else
                            skipped++;
                    }
                if (ok + skipped > 0)
                    copyLast[t.key] = ok + " copied" + (skipped > 0 ? ", " + skipped + " skipped" : "");
            }
            string summary = result.added + " added, " + result.overwritten + " overwritten, " + result.removed + " removed, " +
                             (result.addons > 0 ? result.addons + " add-ons, " : "") + (result.transforms > 0 ? result.transforms + " transforms, " : "") +
                             (result.blendShapes > 0 ? result.blendShapes + " blendshapes, " : "") +
                             result.skipped + " skipped, " + result.referencesFixed + " links fixed";
            copyReport = result.lines;
            ActionLog.Add("Copy components", "from " + copySource.name + " to " + CopyTarget.name + ": " + summary,
                result.skipped > 0 ? ActionLevel.Warning : ActionLevel.Ok);
            RefreshAfterCopyEdit();
            SetCopyMessage("Copied from " + copySource.name + " to " + CopyTarget.name + ": " + summary + ". Ctrl+Z undoes it.", false);
        }

        private void SetCopyMessage(string text, bool error)
        {
            copyMessage = text;
            copyMessageError = error;
            FillCopyBody();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The Toggle Tweak window (menu Tools/Sildar/Toggle Tweak, Open): life cycle, CreateGUI, header, avatar section,
    // footer, the Menus tab list of menus and cards (RebuildList), status and validation (UpdateValidation).
    // Every ToggleTweakWindow*.cs file is a part of this partial class (one tab or feature each).
    public partial class ToggleTweakWindow : EditorWindow
    {
        // Tool version shown in the header. Change it here only.
        internal const string ToolVersion = "0.5.1";

        // Serialized so the window keeps its state when scripts reload.
        [SerializeField] private ToggleTweakProjectData projectData;
        [SerializeField] private GameObject avatarRoot;
        [SerializeField] private string searchText = "";
        [SerializeField] private bool validationFolded = true;

        private VisualElement content;
        private ScrollView listArea;
        private VisualElement validationArea;
        // Holds the root menu bar. It sits above the search row and is rebuilt with the list.
        private VisualElement mainBarHost;
        private Label statusLabel;
        private ObjectField avatarField;
        private ObjectField dataField;
        private Toggle dbtToggle;

        private const float OnWidth = 24f;
        private const float DeleteWidth = ToggleTweakUi.DeleteWidth;
        private const float TypeWidth = 90f;
        private const float ModeWidth = 120f;
        private const float ValueWidth = 46f;
        // Smallest width of the object field of a GameObject / BlendShape row.
        private const float TargetMinWidth = 70f;
        private const float PickWidth = 26f;
        private const float ActionIndent = ToggleTweakUi.ActionIndent;
        // Left indent of the list rows (target / action rows) in a toggle, radial, Choice card and preset box.
        private const float CardRowIndent = ActionIndent + 4f;
        private const float IconWidth = 110f; // an icon name such as "Clothes_Icon" must stay readable (P9: 70 cut it)

        private const string ShowWhenOn = "Show when on";
        private const string HideWhenOn = "Hide when on";

        [MenuItem("Tools/Sildar/Toggle Tweak")]
        public static void Open()
        {
            ToggleTweakWindow window = GetWindow<ToggleTweakWindow>();
            window.titleContent = new GUIContent("Toggle Tweak");
            window.minSize = new Vector2(600, 380);
            window.Show();
        }

        // Opens the window on this avatar; an open Component Tweak window follows, as after a pick by hand.
        internal static void OpenFor(GameObject avatar)
        {
            Open();
            AvatarPick.Pick(null, avatar);
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;
            EditorApplication.update -= TickLiveNumbers;
            EditorApplication.update += TickLiveNumbers;
            ResolveAvatarFromProject();
            JoinAvatarPick();
        }

        // Only when the window really closes (not on a script reload): the Import Menu and Clean up windows go with it.
        private void OnDestroy()
        {
            if (importWindow != null)
                importWindow.Close();
            if (trashWindow != null)
                trashWindow.Close();
        }

        private void OnDisable()
        {
            LeaveAvatarPick();
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            EditorApplication.update -= TickLiveNumbers;
            TogglePreview.Stop();
            AnimationWindowBridge.Close();
            ReleaseDragAutoScroll();
            // The Import Menu and Clean up windows close in OnDestroy: OnDisable also runs on a script reload, and they stay open then.
            if (projectData != null)
            {
                EditorUtility.SetDirty(projectData);
                // Only the project data. Other changed files are not saved when the window closes or scripts compile.
                AssetDatabase.SaveAssetIfDirty(projectData);
            }
        }

        private void OnUndoRedo()
        {
            if (content == null)
                return;

            // The Parameters tab has no list area: its rows read the Expression Parameters asset, which Undo changed.
            if (ParametersTabOpen())
            {
                RebuildParametersTab();
                UpdateStatus();
                return;
            }

            // The FX Layers tab reads the controller states, which Undo changed (the cache is dropped by its own Undo hook).
            if (FxLayersTabOpen())
            {
                RebuildContent();
                return;
            }

            // The Check tab has no list: its findings and Fit budget list were made from the old data.
            if (checkMode)
            {
                RebuildContent();
                return;
            }

            RebuildList();
            UpdateStatus();
            // The status dot and the DBT list read the data again.
            if (dbtSyncDot != null)
                UpdateDbtSyncState();
        }

        // After Apply all, Sync DBT or Update: draw the open tab again. RebuildList does nothing on a tab without the list
        // area (Parameters, FX Layers, Check, Settings), so those tabs and the action bar status stayed old until a tab switch.
        private void RefreshOpenTab()
        {
            if (content == null)
                return;
            if (listArea != null)
                RebuildList();
            else if (ParametersTabOpen())
            {
                RebuildParametersTab();
                UpdateStatus();
            }
            else
            {
                // The FX Layers rows are cached by the controller's dirty count, which a saved Apply does not always move.
                FxLayerCache.Invalidate();
                RebuildContent();
            }
            UpdateApplyAllDot();
            if (dbtSyncDot != null)
                UpdateDbtSyncState();
        }

        // Data can change from outside the window (code, another window, a reimport of the data asset).
        // The DBT list, the dot and the Tree Menu chips read the data asset again when the window gets focus
        // or the project changes; the status dots too when the avatar's FX, parameters or menu changed.
        private void OnFocus()
        {
            if (ReconnectAvatar())
                return;
            RefreshFromData(true);
        }

        // The scene was opened again (a test run reloads it): the avatar reference is gone, but the data still knows the
        // avatar. Compares the ids of the scene's avatars (resolving the id directly sometimes fails right after a reload).
        // True when the avatar was found again.
        private bool ReconnectAvatar()
        {
            if (avatarRoot != null || projectData == null || content == null)
                return false;
            GameObject found = AvatarReference.FromId(projectData.avatarGlobalId);
            if (found == null)
                return false;
            ShowAvatar(found); // not a pick by hand: the other window keeps its avatar
            return true;
        }

        private void OnProjectChange()
        {
            ToggleAssetManager.RepairRoot(projectData);
            RefreshFromData(false);
        }

        // A renamed, moved or deleted target object on the avatar changes the "needs attention" state. The check runs
        // once, a short moment after the last Hierarchy change (dragging objects around does not run it every frame).
        private const long HierarchyCheckDelayMs = 400;
        private IVisualElementScheduledItem hierarchyCheck;

        private void OnHierarchyChanged()
        {
            // The avatar may have been renamed in the Hierarchy: the bar shows its new name (the data is found by id, not name).
            UpdateActionBarAvatar();
            if (content == null || projectData == null || rootVisualElement == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (ReconnectAvatar())
                return;
            if (hierarchyCheck == null)
                hierarchyCheck = rootVisualElement.schedule.Execute(() =>
                {
                    if (content == null || projectData == null || EditorApplication.isPlayingOrWillChangePlaymode)
                        return;
                    // A rebuild would replace the puppet pad under the pointer and lose the drag: wait for the release.
                    if (puppetPadDragging)
                    {
                        hierarchyCheck.ExecuteLater(HierarchyCheckDelayMs);
                        return;
                    }
                    RebuildList();
                }).StartingIn(HierarchyCheckDelayMs);
            else
                hierarchyCheck.ExecuteLater(HierarchyCheckDelayMs);
        }

        private bool dataRefreshScheduled;

        private void RefreshFromData(bool includeTree)
        {
            if (content == null || projectData == null || dataRefreshScheduled)
                return;
            dataRefreshScheduled = true;
            rootVisualElement.schedule.Execute(() =>
            {
                dataRefreshScheduled = false;
                if (content == null || projectData == null)
                    return;
                if (dbtSyncDot != null)
                    UpdateDbtSyncState();
                if (includeTree && treeListActive)
                    RebuildTreeList();
                // A hand edit of the FX, parameters or menu outside TT: the status dots are drawn again.
                RefreshIfAvatarChanged();
            }).ExecuteLater(50);
        }

        private void ResolveAvatarFromProject()
        {
            if (avatarRoot == null && projectData != null)
                avatarRoot = AvatarReference.FromId(projectData.avatarGlobalId);
        }

        // ------------------------------------------------------------------- UI

        public void CreateGUI()
        {
            ResolveAvatarFromProject();

            StopDragAutoScroll();
            rootVisualElement.Clear();
            actionBar = null;
            SetUpDragAutoScroll();
            ToggleTweakUi.Pad(rootVisualElement, 4);   // same 4 px as TE: more room for the cards

            BuildHeader();
            BuildAvatarSection();

            content = new VisualElement();
            ToggleTweakUi.Flex(content, 1, 1);
            content.style.minHeight = 0;
            rootVisualElement.Add(content);

            BuildFooter();
            OpenSettingIfNeeded();
            RebuildContent();
            UpdateStatus();
            StartAvatarStampCheck();
            TrackPointerForListRebuild();
        }

        private void BuildHeader()
        {
            VisualElement header = ToolWindowChrome.MakeHeader("Toggle Tweak", ToolVersion);
            ReportLink.Attach(header, "Toggle Tweak", ToolVersion);
            ToolUpdateButton.Attach(header, "Toggle Tweak", typeof(ToggleTweakWindow).Assembly);
            rootVisualElement.Add(header);
        }

        private void BuildAvatarSection()
        {
            // The status line is shown at the top of the Settings tab (BuildSettingTab adds it there).
            statusLabel = new Label();
            statusLabel.style.marginTop = 4;
            statusLabel.style.marginBottom = 2;
            statusLabel.style.whiteSpace = WhiteSpace.Normal;
        }

        // The help box at the bottom can be closed. The choice is remembered (EditorPrefs).
        private const string HelpClosedKey = "ToggleTweak.HelpBoxClosed";

        private void BuildFooter()
        {
            var holder = new VisualElement();
            holder.style.flexShrink = 0;
            rootVisualElement.Add(holder);
            footerHolder = holder;
            RefreshFooter(holder);
        }

        private void RefreshFooter(VisualElement holder)
        {
            holder.Clear();

            if (EditorPrefs.GetBool(HelpClosedKey, false))
            {
                var show = new Button(() =>
                {
                    EditorPrefs.SetBool(HelpClosedKey, false);
                    RefreshFooter(holder);
                });
                show.text = "? Show help";
                show.style.marginTop = 4;
                show.style.alignSelf = Align.FlexStart;
                holder.Add(show);
                return;
            }

            // The text follows the open tab (TabHelp).
            HelpBox footer = ToolWindowChrome.MakeClosableHelpBox(TabHelp(),
                null, () =>
                {
                    EditorPrefs.SetBool(HelpClosedKey, true);
                    RefreshFooter(holder);
                });

            holder.Add(footer);
        }

        // The toolbar and search field are built once per project change. Only the list
        // below them is rebuilt while typing, so the search field keeps keyboard focus.
        private void RebuildContent()
        {
            if (content == null)
                return;

            UpdateMigrateButtons();
            SyncTrashWindow();

            // The Toggles list is built again: keep its scroll position (the view must not jump).
            bool hadList = listArea != null && !treeListActive && !animListActive;
            Vector2 savedScroll = hadList ? listArea.scrollOffset : Vector2.zero;

            content.Clear();
            listArea = null;
            treeListActive = false;
            animListActive = false;
            validationArea = null;
            ClearSettingFields();

            if (projectData == null)
            {
                content.Add(BuildTabs());
                content.Add(GetActionBar());
                UpdateApplyAllDot();
                if (ParametersTabOpen())
                {
                    content.Add(BuildParametersTab());
                    return;
                }
                if (FxLayersTabOpen())
                {
                    content.Add(BuildFxLayersTab());
                    return;
                }
                content.Add(MakeEmptyState(
                    "To begin, choose the avatar below, then click New or pick a Toggle Tweak file."));
                content.Add(BuildSettingTab());
                return;
            }

            if (projectData.EnsureIds())
                EditorUtility.SetDirty(projectData);
            // Editor upgrades (a backup copy first): version 2 merges Choice rows into one row per property.
            // Not while following another window (that writes no file): the next redraw here, e.g. a tab click, upgrades.
            if (!following && GameObjectToggleBuilder.UpgradeData(projectData))
                ActionLog.Add("Data upgrade", "Data upgraded to version " + projectData.dataVersion +
                    " (Choice rows: one row per property with a value per option; backup in Trash).", ActionLevel.Ok);

            content.Add(BuildTabs());
            content.Add(GetActionBar());
            UpdateApplyAllDot();
            if (settingMode)
            {
                content.Add(BuildSettingTab());
                return;
            }

            if (checkMode)
            {
                content.Add(BuildCheckTab());
                return;
            }

            if (ParametersTabOpen())
            {
                content.Add(BuildParametersTab());
                return;
            }

            if (FxLayersTabOpen())
            {
                content.Add(BuildFxLayersTab());
                return;
            }

            if (extraTab == "tree" || extraTab == "animation")
            {
                content.Add(extraTab == "tree" ? BuildTreeMenuTab() : BuildAnimationTab());
                return;
            }

            // The same search and filter bar as the Tree and Animation tabs (Collapse All / Expand All at its left);
            // the count label sits under the bar. No title row: the tab bar shows the name.
            var filterOptions = MenuFilterOptions;
            Label countLabel;
            mainBarHost = new VisualElement();
            mainBarHost.style.flexShrink = 0;
            content.Add(mainBarHost);
            content.Add(WithIconBatchButton(WithFoldButtons(BuildSearchFilterBar(searchText, filterOptions, statusFilter,
                "Show only toggles and presets of this kind or status.\nNot applied: waiting for Apply.\nNeeds attention: invalid actions, missing target or missing layer.\nHas rules: the toggle is in a rule.\nHas warnings: the toggle is in a rule with warnings.",
                text =>
                {
                    searchText = text;
                    RebuildListForFilter(true);
                },
                index =>
                {
                    statusFilter = index;
                    RebuildListForFilter(false);
                },
                out countLabel),
                () => SetAllCollapsed(true), () => SetAllCollapsed(false))));
            menuCountLabel = countLabel;

            listArea = new ScrollView(ScrollViewMode.Vertical);
            listArea.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            ToggleTweakUi.Flex(listArea, 1, 1);
            content.Add(listArea);

            validationArea = new VisualElement();
            validationArea.style.flexShrink = 0;
            content.Add(validationArea);

            RebuildList();
            if (hadList && savedScroll.y > 0f)
                RestoreListScroll(listArea, savedScroll);
        }

        private void RebuildList()
        {
            // Only the search text or the status filter changed: the data is the same, so the last check results
            // are still right and the (slow) project check is skipped. Read and cleared first, on every path.
            bool filterOnly = rebuildForFilterOnly && haveValidation;
            rebuildForFilterOnly = false;

            if (listArea == null || projectData == null)
                return;

            // A redraw ends the drag auto-scroll (the list is built again).
            StopDragAutoScroll();

            // The Tree Menu tab uses the same list area: it draws the tree again after any data change.
            if (treeListActive)
            {
                RebuildTreeList();
                return;
            }

            // The Animation tab uses the same list area and is drawn again the same way.
            if (animListActive)
            {
                RebuildAnimationList();
                return;
            }

            listArea.Clear();
            rowElements.Clear();
            PrepareMenuFilter();
            UpdateMenuCount();
            // A preset with 'Turn off Menu(s)' needs Apply again when its menus now hold other toggles.
            // (Before the validation, so the validation sees it.)
            if (GameObjectToggleBuilder.MarkOutdatedPresets(projectData))
                EditorUtility.SetDirty(projectData);
            if (!filterOnly)
            {
                ValidateProject();
                haveValidation = true;
            }

            // The avatar's main menu: a slim bar with its name and slots, like in the Tree Menu tab. The root toggles and presets are listed after the menus.
            mainBarHost.Clear();
            mainBarHost.Add(BuildMainMenuHeader());

            // Groups are shown under their parent group, with a colored line for each level.
            // The menus and items are drawn in the shared order: items after a sub-menu come in a box of their own below it.
            var shownGroups = new HashSet<ToggleGroup>();
            WalkMenus((group, depth, leading) =>
            {
                VisualElement groupRow = BuildGroupRow(group, depth, leading);
                if (groupRow == null)
                    return;
                shownGroups.Add(group);
                listArea.Add(groupRow);
            }, (group, depth, run) =>
            {
                if (!shownGroups.Contains(group) || IsCollapsedView(group))
                    return;
                VisualElement runRow = BuildGroupRunRow(group, depth, run);
                if (runRow != null)
                    listArea.Add(runRow);
            }, run =>
            {
                VisualElement rootBox = BuildRootBox(run);
                if (rootBox != null)
                    listArea.Add(rootBox);
            });
            EnsureDropLine();

            UpdateApplyAllDot();
            if (!filterOnly)
                UpdateValidation(true);
        }

        // Set by the search field and the status filter just before RebuildList (see filterOnly there).
        private bool rebuildForFilterOnly;
        // ValidateProject ran at least once, so its results can be reused.
        [System.NonSerialized] private bool haveValidation;
        // The search waits a moment after the last key, so typing a word rebuilds the list once.
        private const long SearchDelayMs = 150;
        private IVisualElementScheduledItem searchRebuild;

        private void RebuildListForFilter(bool delayed)
        {
            if (!delayed || rootVisualElement == null)
            {
                rebuildForFilterOnly = true;
                RebuildList();
                return;
            }
            if (searchRebuild == null)
                searchRebuild = rootVisualElement.schedule.Execute(() =>
                {
                    rebuildForFilterOnly = true;
                    RebuildList();
                }).StartingIn(SearchDelayMs);
            else
                searchRebuild.ExecuteLater(SearchDelayMs);
        }

        // One menu (group) with its header, buttons, toggles and presets. Returns null when it is hidden.
private VisualElement BuildGroupRow(ToggleGroup group, int depth, List<object> leadingItems)
        {
            ToggleGroup capturedGroup = group;

            // Hidden when a parent group is collapsed.
            if (IsHiddenByCollapsedParent(group))
                return null;

            // With a search or a status filter, groups without matching toggles are hidden.
            if (IsSearching() && !GroupHasVisibleToggles(group, new HashSet<ToggleGroup>()))
                return null;
            bool groupCollapsed = IsCollapsedView(group);

            var groupRow = new VisualElement();
            groupRow.style.flexDirection = FlexDirection.Row;
            groupRow.style.paddingTop = GroupGap / 2f;
            groupRow.style.paddingBottom = GroupGap / 2f;
            for (int level = 0; level < depth; level++)
                groupRow.Add(MakeGuide());

            // Menus tab: no line around the box. The blue line is only on the menu bar (see BuildGroupBar).
            var groupBox = new Box();
            StyleMenuGroupBox(groupBox);
            MakeDropTarget(groupBox, capturedGroup.Id);
            groupRow.Add(groupBox);
            MakeGroupGapTarget(groupRow, capturedGroup, depth);

            // The menu bar, then the menu file field (not when the menu is folded).
            groupBox.Add(BuildGroupBar(capturedGroup, depth));

            if (!groupCollapsed)
            foreach (object item in VisibleItems(leadingItems))
            {
                // The toggles and presets of a menu are indented a little, with no line.
                VisualElement itemBox = BuildMenuItem(item);
                itemBox.style.marginLeft = MenuChildIndent;
                itemBox.style.marginRight = MenuChildIndent;
                groupBox.Add(itemBox);
            }

            return groupRow;
        }

        private bool MatchesSearch(ToggleConfiguration toggle)
        {
            if (!string.IsNullOrEmpty(searchText) &&
                (toggle.toggleName ?? "").IndexOf(searchText, StringComparison.OrdinalIgnoreCase) < 0)
                return false;

            return MatchesStatusFilter(toggle);
        }

        private void UpdateStatus()
        {
            RefreshAvatarFiles();
            UpdateDbtButton();
            if (statusLabel == null)
                return;

            // The line only shows a problem: when the descriptor is found, the Setup card has no extra line.
            bool ok = avatarRoot != null && AvatarDescriptorUtility.HasDescriptor(avatarRoot);
            if (avatarRoot == null)
                statusLabel.text = "No avatar assigned. Select an avatar and click Detect avatar.";
            else
                statusLabel.text = ok ? "Avatar descriptor detected." : "No VRC Avatar Descriptor on this object. Select the avatar root.";
            statusLabel.style.display = ok ? DisplayStyle.None : DisplayStyle.Flex;
            statusLabel.tooltip = "";
        }

        // The 10 costliest synced parameters, and a note when VRCFury is on the avatar (it compresses parameters at build,
        // only when its build succeeds). Redesign plan Stage 1b.
        private string BudgetDetails(VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters parameters)
        {
            var costly = (parameters.parameters ?? new VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters.Parameter[0])
                .Where(p => p != null && !string.IsNullOrEmpty(p.name) && p.networkSynced)
                .Select(p => new KeyValuePair<string, int>(p.name, p.GetBitWidthByType()))
                .OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                .Take(10).ToList();
            string text = costly.Count > 0
                ? "Costliest synced parameters:\n" + string.Join("\n", costly.Select(p => "  " + p.Key + "  " + p.Value + " bits").ToArray())
                : "";
            if (HasVrcFury())
                text += (text.Length > 0 ? "\n\n" : "") +
                        "VRCFury is on this avatar: it compresses parameters at build when they are over the limit, " +
                        "but only when its build succeeds (check the Console in Play mode).";
            return text;
        }

        private bool HasVrcFury()
        {
            return avatarRoot != null && avatarRoot.GetComponentsInChildren<MonoBehaviour>(true)
                .Any(m => m != null && m.GetType().FullName == "VF.Model.VRCFury");
        }

        // alreadyValidated: RebuildList ran ValidateProject a moment ago (it is not run a second time).
        private void UpdateValidation(bool alreadyValidated = false)
        {
            if (validationArea == null)
                return;

            validationArea.Clear();
            UpdateStatus();
            if (!alreadyValidated)
                ValidateProject();
            List<IssueEntry> issues = issueEntries.ToList();

            if (issues.Count == 0)
            {
                AddDbtOutOfDateLine();
                return;
            }

            var rowsBox = new VisualElement();
            rowsBox.style.display = validationFolded ? DisplayStyle.None : DisplayStyle.Flex;
            var header = new HelpBox("", HelpBoxMessageType.Warning);
            header.style.flexGrow = 1;
            Action<bool> showHeader = folded => header.text = "Validation: " + CountText(issues.Count, "issue", "issues") + (folded ? " found. Click to show." : " found. Click an issue to go to it.");
            showHeader(validationFolded);
            Button foldButton = null;
            Action toggleFold = () =>
            {
                validationFolded = !validationFolded;
                SetFoldState(foldButton, validationFolded);
                showHeader(validationFolded);
                rowsBox.style.display = validationFolded ? DisplayStyle.None : DisplayStyle.Flex;
            };
            foldButton = MakeFoldButton(validationFolded, toggleFold);
            header.RegisterCallback<ClickEvent>(evt => toggleFold());
            var headerRow = new VisualElement();
            headerRow.style.flexDirection = FlexDirection.Row;
            headerRow.style.alignItems = Align.Stretch;
            headerRow.Add(foldButton);
            headerRow.Add(header);
            validationArea.Add(headerRow);
            validationArea.Add(rowsBox);

            const int shown = 8;
            foreach (IssueEntry entry in issues.Take(shown))
            {
                IssueEntry captured = entry;
                bool clickable = entry.toggle != null || entry.group != null;

                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.FlexStart;
                row.style.marginLeft = 8;

                var line = new Label("- " + entry.text);
                ToggleTweakUi.Flex(line, 1, 1);
                line.style.minWidth = 0;
                line.style.whiteSpace = WhiteSpace.Normal;
                if (clickable)
                {
                    line.style.color = ToggleTweakStyle.LinkText;
                    line.tooltip = "Click to show it in the list.";
                    line.RegisterCallback<ClickEvent>(evt => ShowIssue(captured));
                }
                row.Add(line);

                if (entry.brokenAction != null)
                {
                    Button find = null;
                    find = MakeSmallButton("Find object", null,
                        () => ShowTargetFixMenu(captured, find));
                    ToggleTweakUi.SetButtonIcon(find, "Search Icon");
                    row.Add(find);
                }
                else if (entry.animatedIssue != null && entry.animatedIssue.CanFix)
                {
                    string markTooltip = captured.animatedIssue.fix == AnimatedFix.UseRenamedName
                        ? "Changes the property name of this action to the name it has after locking. Asks for confirmation first."
                        : captured.animatedIssue.NeedsUnlock
                            ? "Unlocks the locked materials, sets the mark, and locks them again (Poiyomi's own lock). Asks first; can fix all such rows at once."
                            : "Sets the mark in the material, like a right-click in the Poiyomi inspector. Asks for confirmation first.";
                    row.Add(MakeSmallButton(captured.animatedIssue.FixLabel, markTooltip, () => ConfirmAnimatedFix(captured)));
                }
                else if (entry.animatedIssue != null && entry.animatedIssue.action != null)
                {
                    row.Add(MakeSmallButton("Show material", "Unlock the material in the " + captured.animatedIssue.adapterName +
                                                             " inspector, mark the property, lock it again.",
                        () => SelectIssueMaterial(captured.animatedIssue)));
                }
                else if (entry.menuIssue != null && entry.menuIssue.fix != MenuParameterFix.None)
                {
                    row.Add(MakeSmallButton(captured.menuIssue.FixLabel, null,
                        () => ConfirmMenuFix(captured.menuIssue)));
                }

                rowsBox.Add(row);
            }

            if (issues.Count > shown)
            {
                var more = new Label("- ... and " + (issues.Count - shown) + " more");
                more.style.marginLeft = 8;
                rowsBox.Add(more);
            }

            AddDbtOutOfDateLine();
        }

        // -------------------------------------------------------------- actions

        private void MarkDirty()
        {
            projectData.EnsureIds();
            EditorUtility.SetDirty(projectData);
        }
    }
}

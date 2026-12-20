#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The window shell: header, tab bar, action bar, tab content and help box, built with UI Toolkit (STYLE.md).
    // Tabs in display order: Extract, Cleaner, Sync, Mask | Log (TabNames in TextureExtractorWindow.cs).
    // The material list sits in the Add section above the work tabs (TextureExtractorWindowSource.cs); every tab is open;
    // work tabs show an empty-state line until materials are added.
    public partial class TextureExtractorWindow
    {
        private const string Version = "0.1.2";

        // Same order and length as TabNames (a test checks it).
        private static readonly string[] TabIcons = { "d_Search Icon", "d_TreeEditor.Trash", "d_Refresh", "d_Texture2D Icon", "d_UnityEditor.ConsoleWindow" };
        private static readonly string[] TabTooltips =
        {
            "Copy or move the textures of the materials into a folder next to each material.",
            "Find texture slots that the shader does not use or whose texture is missing, and clear them.",
            "Copy the values of Poiyomi sections (Color & Normals, Shading, Outlines) from one material to others.",
            "RGBA Maker (Pack and Split channels), Mask from Mesh (a mask from the UV layout) and Adjust Texture (levels of a mask).",
            "Recent actions of this Unity session."
        };
        private static readonly string[] TabHelp =
        {
            "Pick Copy or Move, check the textures, then press Copy Selected Textures or Move Selected Textures.",
            "Press Scan, then Remove unused / Clear missing to clear the texture slots the shader does not use or whose texture is gone. Scan also lists copies of one file; Merge all points them to a single file.",
            "Pick the source and the targets, check what to copy (nothing is checked at the start), look at the preview, then press Apply at the bottom. Locked (optimized) Poiyomi materials are skipped.",
            "RGBA Maker: Pack builds one texture from channels of up to four textures, Split saves the channels of one texture. Mask from Mesh draws a mask from the mesh's UV layout, Adjust Texture changes a mask. New files only; nothing is overwritten.",
            "The last actions of this Unity session. Newest first."
        };
        private const int ExtractTab = 0;
        private const int CleanerTab = 1;
        private const int SyncTab = 2;
        // MaskTab = 3 (TextureExtractorWindowMask.cs)
        private const int LogTab = 4;

        // The tab number the oldest sessions saved in SessionData.tab (before the tabs were put in display order).
        // Their Materials tab (5) is gone: it opens Extract.
        private static readonly int[] OldTabToNew = { ExtractTab, CleanerTab, CleanerTab, SyncTab, LogTab, ExtractTab, MaskTab };

        // The tab to open from kept session data, mapped once: tabIndex2 (today's numbering) as is; else tabIndex (the
        // numbering with the Materials tab first: Materials opens Extract, the others move one down); else the oldest tab.
        internal static int TabFromSession(int tabIndex2, int tabIndex, int oldTab)
        {
            int tab;
            if (tabIndex2 >= 0) tab = tabIndex2;
            else if (tabIndex >= 0) tab = tabIndex == 0 ? ExtractTab : tabIndex - 1;
            else tab = oldTab >= 0 && oldTab < OldTabToNew.Length ? OldTabToNew[oldTab] : ExtractTab;
            return Mathf.Clamp(tab, 0, TabNames.Length - 1);
        }

        // Kept for the editor session, so a closed help box stays closed after a compile or reopen (audit SH-5).
        private bool _helpClosed
        {
            get { return SessionState.GetBool("TextureExtractor.HelpClosed", false); }
            set { SessionState.SetBool("TextureExtractor.HelpClosed", value); }
        }
        private VisualElement _tabBar;
        private Label _barState;
        private VisualElement _barSlot;

        private void CreateGUI()
        {
            BuildShell();
        }

        internal void BuildShell()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.name = "te-root";
            ToggleTweakUi.Pad(root, 4);

            VisualElement header = TeUi.MakeHeader(Title, "v" + Version);
            header.name = "te-header";
            ReportLink.Attach(header, Title, Version);
            ToolUpdateButton.Attach(header, Title, typeof(TextureExtractorWindow).Assembly);
            // Mask and Log do not read the material list, so they have no Rescan; Cleaner's Scan reads the materials itself,
            // so it has none either (one button for one job). The header is rebuilt on every tab switch.
            if (_tab != MaskTab && _tab != LogTab && _tab != CleanerTab)
            {
                Button rescan = ToggleTweakUi.MakeSmallButton("Rescan", "Read all materials again (after changing textures or shaders).", RescanButton);
                TeUi.SetLucideButtonIcon(rescan, "refresh-cw", "d_Refresh");
                header.Add(rescan);
            }
            root.Add(header);

            _tabBar = ToolWindowChrome.MakeTabBar();
            _tabBar.name = "te-tabbar";
            _tabBar.style.marginTop = 4;
            BuildTabBar();
            root.Add(_tabBar);

            // The Add section (with the material list) is the header of every tab except Mask and Log: right under the tab bar, above the state bar.
            _addedHost = null; _materialField = null; _folderField = null; _avatarField = null; _listCount = null; _listFold = null; _listClear = null;
            if (_tab != LogTab && _tab != MaskTab) root.Add(MakeAddSection());

            VisualElement actionBar = TeUi.MakeActionBar(out _barState);
            actionBar.name = "te-actionbar";
            // The message of the last action sits next to the state; every tab shares it.
            _messageLabel = ToggleTweakUi.MakeLabel("", null, null, false, 1f, 0f, null, 8f);
            ToggleTweakUi.Ellipsis(_messageLabel, true);
            actionBar.Insert(1, _messageLabel);
            root.Add(actionBar);

            _extractHost = null; _cardsScroll = null; _applyButton = null;
            _syncRows = null;
            _issueRebuild = null; _dupHost = null; _dupMergeAll = null; _issueBody = null; _scanButton = null; _fixButton = null;
            _missingBody = null; _clearMissingButton = null;

            VisualElement top;
            VisualElement area = ToolWindowChrome.MakeTabArea(out top);
            area.name = "te-tabarea";
            top.name = "te-tabtop";
            // The main action of the tab sits in this bar under the list (_barSlot), right-aligned.
            _barSlot = TeUi.MakeBottomBar();
            _barSlot.name = "te-bottombar";

            if (_tab == LogTab)
            {
                area.Add(MakeLog(top));
            }
            else if (_tab == ExtractTab)
            {
                area.Add(MakeExtractTab(top));
            }
            else if (_tab == SyncTab)
            {
                area.Add(MakeSyncTab(top));
            }
            else if (_tab == MaskTab)
            {
                area.Add(MakeMaskTab(top));
            }
            else
            {
                area.Add(MakeCleanerTab(top)); // Cleaner
            }
            if (_tab != MaskTab) ClearMaskThumbs(); // the Mask tab's thumbs left with it (MakeMaskTab clears them on its own build)
            if (top.childCount > 0) area.Insert(0, top);
            if (_barSlot.childCount > 0 || (_tab != LogTab && _tab != MaskTab)) area.Add(_barSlot); // Mask: buttons sit in each card
            root.Add(area);
            UpdateBar();

            if (!_helpClosed)
            {
                HelpBox help = TeUi.MakeClosableHelpBox(TabHelp[_tab], "Hide this help.", "d_winbtn_win_close", () => { _helpClosed = true; BuildShell(); });
                help.name = "te-help";
                root.Add(help);
            }
        }

        // The tabs in display order; Log sits at the right end. Every tab is open.
        private void BuildTabBar()
        {
            _tabBar.Clear();
            for (int i = 0; i < TabNames.Length; i++)
            {
                int index = i;
                if (i == LogTab) _tabBar.Add(ToolWindowChrome.MakeTabSpacer());
                _tabBar.Add(TeUi.MakeTab(TabNames[i], TabIcons[i], i == _tab, TabTooltips[i], () => SelectTab(index)));
            }
        }

        // The bottom bar: what the tab works on (the state) and, on the right, its main action (ADR 2026-11-21).
        private void UpdateBar()
        {
            if (_barState == null) return;
            if (_tab == LogTab)
            {
                int actions = ActionLog.Read().Count;
                _barState.text = actions + (actions == 1 ? " action" : " actions");
            }
            else if (_tab == ExtractTab && _materials.Count > 0)
            {
                int selected = GetTotalSelectedCount();
                _barState.text = selected + (selected == 1 ? " selected texture" : " selected textures");
            }
            else if (_tab == CleanerTab && _materials.Count > 0)
            {
                _barState.text = CleanerState(_cleaner.Scanned, _cleaner.Total(), _missing.Total(), _dups != null ? _dups.Groups.Count : -1);
            }
            else if (_tab == SyncTab)
            {
                _barState.text = ""; // Sync: no state line ("source -> n targets" was removed); the bar only shows a message
            }
            else
            {
                _barState.text = ""; // the count of materials is on the Add section's list row
            }
            if (_messageLabel != null)
            {
                _messageLabel.text = _message ?? "";
                _messageLabel.tooltip = _message ?? "";
                _messageLabel.style.color = _messageColor;
                _messageLabel.style.display = string.IsNullOrEmpty(_message) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            // Nothing to say (no state, no message): the bar is hidden instead of an empty strip.
            if (_barState.parent != null)
                _barState.parent.style.display = string.IsNullOrEmpty(_barState.text) && string.IsNullOrEmpty(_message) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // The Cleaner bar state after Scan: "2 unused, 1 missing, 3 identical". identical < 0 = no identical result (the
        // identical part of Scan was cancelled, or the list changed since): that part is left out.
        internal static string CleanerState(bool scanned, int unused, int missing, int identical)
        {
            if (!scanned) return "Not scanned";
            return unused + " unused, " + missing + " missing" + (identical >= 0 ? ", " + identical + " identical" : "");
        }

        // The bar message after a Cleaner Scan: only what the tab does not say. The counts are in the state (CleanerState)
        // and the skipped-materials note is the box under "Unused references" (audit E6: it was said twice), so the
        // message is the cancelled identical scan or nothing.
        internal static string CleanerScanMessage(bool identicalDone)
        {
            return identicalDone ? "" : "Identical textures cancelled.";
        }

        // A section whose title bar also holds buttons (the bar becomes a row, the title takes the free space).
        private static void AddSectionButtons(VisualElement section, params Button[] buttons)
        {
            VisualElement bar = section[0];
            ToggleTweakUi.Row(bar);
            // The title does not grow: the section's buttons follow it (TT ADR 2026-11-23-tt-buttons-next-to-their-content).
            // A count that must stay at the right edge sets its own left margin to auto.
            ToggleTweakUi.Flex(bar[0], 0, 1);
            if (buttons.Length > 0) buttons[0].style.marginLeft = 8;
            foreach (Button b in buttons) bar.Add(b);
        }

        internal void SelectTab(int index)
        {
            if (index == _tab) return;
            if (_tab == MaskTab) StopMaskPaint(); // the Scene view brush must not keep painting while its toggle is out of sight
            _tab = index;
            _message = "";
            SavePrefs();
            BuildShell();
        }

        // Log tab: the recent actions, newest first.
        private VisualElement MakeLog(VisualElement top)
        {
            top.Add(ToggleTweakUi.MakeSmallButton("Clear log", "Remove all entries from this list.", () => { ActionLog.Clear(); BuildShell(); }, 4f));
            var list = new ScrollView();
            list.name = "te-log";
            list.style.flexGrow = 1;
            var entries = ActionLog.Read();
            if (entries.Count == 0)
            {
                list.Add(ToggleTweakUi.MakeLabel("No actions yet.", TeStyle.Grey, null, true, null, null, null, null, null, 4f));
                return list;
            }
            foreach (ActionLogEntry entry in entries)
            {
                Color color = entry.level == ActionLevel.Ok ? ToggleTweakStyle.Green : entry.level == ActionLevel.Warning ? ToggleTweakStyle.Orange : ToggleTweakStyle.Red;
                var row = new VisualElement();
                ToggleTweakUi.Row(row);
                row.style.marginTop = 2;
                row.Add(ToggleTweakUi.MakeDotSlot(ToggleTweakUi.MakeStatusDot(color, entry.level.ToString())));
                row.Add(ToggleTweakUi.MakeLabel(entry.time, ToggleTweakStyle.LightGrey, null, false, 0f));
                // The action name has one width (cut with "..."), so the result text starts at the same x on every row (P9).
                Label actionLabel = ToggleTweakUi.MakeLabel(entry.action, null, FontStyle.Bold, false, 0f, null, null, 6f);
                actionLabel.style.width = 190;
                actionLabel.style.minWidth = 190;
                actionLabel.tooltip = entry.action;
                ToggleTweakUi.Ellipsis(actionLabel, true);
                row.Add(actionLabel);
                var result = ToggleTweakUi.MakeLabel(entry.result, ToggleTweakStyle.LightGrey, null, true, 1f, 0f, null, 6f);
                result.tooltip = entry.result;
                ToggleTweakUi.Flex(result, 1, 1);
                row.Add(result);
                list.Add(row);
            }
            return list;
        }
    }
}
#endif

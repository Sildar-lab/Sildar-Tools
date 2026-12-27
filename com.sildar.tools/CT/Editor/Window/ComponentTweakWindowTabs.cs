using System;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // The tab bar (the same look as the Toggle Tweak tab bar), tab switching, and the action log of the Settings tab.
    public partial class ComponentTweakWindow
    {
        private VisualElement BuildTabs()
        {
            VisualElement bar = ToolWindowChrome.MakeTabBar();
            bar.Add(MakeTab("Find", "d_Search Icon", ""));
            bar.Add(MakeTab("Clean", "d_TreeEditor.Trash", "clean"));
            bar.Add(MakeTab("Colliders", "d_SphereCollider Icon", "colliders"));
            bar.Add(MakeTab("Copy", "d_Prefab Icon", "copy"));
            bar.Add(MakeTab("Shapes", "d_SkinnedMeshRenderer Icon", "shapes"));

            bar.Add(ToolWindowChrome.MakeTabSpacer());
            bar.Add(MakeTab("Settings", "d_Settings", "settings"));
            return bar;
        }

        // Without a data asset (first run) only Settings, Copy and Shapes can be opened (those two have their own Avatar row). The key is the tab's key ("" = Find).
        internal static bool TabEnabled(string tab, bool hasData)
        {
            return hasData || tab == "settings" || tab == "copy" || tab == "shapes";
        }

        private VisualElement MakeTab(string text, string iconName, string tab)
        {
            bool enabled = TabEnabled(tab, projectData != null);
            return ToolWindowChrome.MakeTab(text, iconName, currentTab == tab, () => SwitchTab(tab), enabled,
                "Create or pick Component Tweak data in Settings first.");
        }

        // Shows another tab. The Scene view preview of Balance (By PhysBone) stops when the tab changes (dcain, Nov 9).
        private void SwitchTab(string tab)
        {
            tab = TabKey(tab);
            if (tab != currentTab)
                EndBodyEditIfOpen();
            if (tab != currentTab && helperShowScene)
            {
                helperShowScene = false;
                SceneView.RepaintAll();
            }
            currentTab = tab;
            RebuildContent();
        }

        // Old tab keys of earlier versions (kept in the window's saved state): Organize is in the Avatar tab, the Console in Settings.
        private static string TabKey(string tab)
        {
            return tab == "console" ? "settings" : tab == "organize" || tab == null ? "" : tab;
        }

        // Settings tab, under the Setup section: the recent actions of this Unity session (newest first) and the Change history.
        // The Settings sections "Recent actions" and "Change history" start folded; the keys of the open ones (this window session).
        [NonSerialized] private readonly System.Collections.Generic.HashSet<string> settingsOpen = new System.Collections.Generic.HashSet<string>();

        // A Settings section with a fold arrow in its bar (a click on the bar folds it, like Bounds). open: show the content.
        private VisualElement MakeFoldSection(string title, string tooltip, string key, out bool open)
        {
            VisualElement box = ToggleTweakUi.MakeSettingsSection(title, tooltip);
            open = settingsOpen.Contains(key);
            VisualElement bar = box.childCount > 0 ? box[0] : null;
            if (bar == null)
                return box;
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.Insert(0, MakeFoldGlyph(!open));
            bar.RegisterCallback<ClickEvent>(evt =>
            {
                if (!settingsOpen.Remove(key))
                    settingsOpen.Add(key);
                RebuildContent();
            });
            return box;
        }

        private void FillLog(VisualElement list)
        {
            bool recentOpen;
            VisualElement recent = MakeFoldSection("Recent actions", null, "SettingsRecent", out recentOpen);
            var entries = ActionLog.Read();
            if (recentOpen)
            {
                if (entries.Count == 0)
                    recent.Add(new Label("No actions yet in this Unity session."));

                foreach (ActionLogEntry entry in entries)
                {
                    var line = new Label(entry.time + "   " + entry.action + "   " + entry.result);
                    line.style.whiteSpace = WhiteSpace.Normal;
                    line.style.color = entry.level == ActionLevel.Error ? ToggleTweakStyle.Red
                        : entry.level == ActionLevel.Warning ? ToggleTweakStyle.NoteText
                        : ToggleTweakStyle.LightGrey;
                    recent.Add(line);
                }
            }
            list.Add(recent);

            // Change history: saved in the data asset, so it survives restarts (newest first).
            if (projectData != null && projectData.cleanReports != null && projectData.cleanReports.Count > 0)
            {
                bool historyOpen;
                VisualElement history = MakeFoldSection("Change history", "What Clean, Balance and Make changed, saved in the Component Tweak data.", "SettingsHistory", out historyOpen);
                foreach (CleanReport report in projectData.cleanReports)
                {
                    if (!historyOpen)
                        break;
                    if (report == null)
                        continue;
                    var fold = new Foldout { text = report.date + "   " + report.summary, value = false };
                    foreach (string text in report.lines)
                    {
                        var line = new Label(text);
                        line.style.whiteSpace = WhiteSpace.Normal;
                        line.style.color = ToggleTweakStyle.LightGrey;
                        fold.Add(line);
                    }
                    history.Add(fold);
                }
                list.Add(history);
            }
        }
    }
}

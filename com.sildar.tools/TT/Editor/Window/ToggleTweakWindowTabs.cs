using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The tabs bar of the window: Menus, Tree Menu and Animation on the left, Check and Settings on the right.
    // (The file name is old: the Menu Preview tab was removed.)
    public partial class ToggleTweakWindow
    {
        // The one open tab (names in TabState below). The old three fields (checkMode, settingMode, extraTab) are views of it, with setters,
        // so the code that assigns them works unchanged. A layout saved before this field opens on Menus.
        [SerializeField] private string activeTab = TabState.Menus;

        private bool checkMode
        {
            get { return activeTab == TabState.Check; }
            set { activeTab = TabState.SetFlag(activeTab, TabState.Check, value); }
        }

        private bool settingMode
        {
            get { return activeTab == TabState.Setting; }
            set { activeTab = TabState.SetFlag(activeTab, TabState.Setting, value); }
        }

        // The extra tab that is open: "" = none, "tree" = Tree Menu, "animation" = Animation, "parameters", "fx" = FX Layers.
        private string extraTab
        {
            get { return TabState.ExtraOf(activeTab); }
            set { activeTab = TabState.SetExtra(activeTab, value); }
        }

        private VisualElement BuildTabs()
        {
            // No Avatar Data (first run): Settings is the only tab you can open, shown as the selected one.
            bool noData = projectData == null;
            bool parametersOpen = ParametersTabOpen();
            VisualElement bar = ToolWindowChrome.MakeTabBar();
            // Menus is also what the body shows when the Parameters / FX Layers tab can not open (avatar gone, Avatar Data still loaded).
            bool treeOpen = extraTab == "tree" || extraTab == "animation";
            bar.Add(MakeTab("Menus", "d_UnityEditor.HierarchyWindow", !noData && !checkMode && !settingMode && !treeOpen && !parametersOpen && !FxLayersTabOpen(), "", !noData));
            // Tree Menu also holds the clips view (its "Clips" switch opens "animation"; there is no Animation tab of its own).
            bar.Add(MakeTab("Tree Menu", "d_TreeEditor.Branch", !noData && (extraTab == "tree" || extraTab == "animation"), "tree", !noData));
            // Opens read-only without Avatar Data as soon as an avatar with expression parameters is detected.
            bar.Add(MakeTab("Parameters", "d_UnityEditor.InspectorWindow", parametersOpen, "parameters", ParametersTabAvailable(),
                "Detect or pick an avatar with expression parameters first."));
            bar.Add(MakeTab("FX Layers", "d_AnimatorController Icon", FxLayersTabOpen(), "fx", FxLayersTabAvailable(),
                "Detect or pick an avatar with a descriptor first."));

            bar.Add(ToolWindowChrome.MakeTabSpacer());
            bar.Add(MakeTab("Check", "d_UnityEditor.ConsoleWindow", !noData && checkMode, "check", !noData));
            bar.Add(MakeTab("Settings", "d_Settings", (noData && !parametersOpen && !FxLayersTabOpen()) || settingMode, "setting", true));
            return bar;
        }

        // The Parameters tab needs an avatar whose descriptor has expression parameters; Avatar Data is not needed.
        private bool ParametersTabAvailable()
        {
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor d = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            return d != null && d.expressionParameters != null;
        }

        // The Parameters tab is the one on screen (never together with Check or Settings).
        private bool ParametersTabOpen()
        {
            return extraTab == "parameters" && !checkMode && !settingMode && ParametersTabAvailable();
        }

        // The FX Layers tab (read only) needs an avatar with a descriptor; Avatar Data is not needed.
        private bool FxLayersTabAvailable()
        {
            return AvatarDescriptorUtility.GetDescriptor(avatarRoot) != null;
        }

        private bool FxLayersTabOpen()
        {
            return extraTab == "fx" && !checkMode && !settingMode && FxLayersTabAvailable();
        }

        // One tab at a time: "" = Menus (the toggles), "tree" = Tree Menu, "animation" = Animation, "check" = Check, "setting" = Settings.
        private void SelectTab(string tab)
        {
            // A running Scene preview stops when the tab changes (dcain, Nov 9).
            string next = TabState.Normalize(tab);
            if (next != activeTab)
            {
                TogglePreview.Stop();
                AnimationWindowBridge.Close(); // the temporary preview controller leaves the avatar with the tab
            }
            activeTab = next;
            if (footerHolder != null)
                RefreshFooter(footerHolder);
        }

        private VisualElement MakeTab(string text, string iconName, bool active, string tab, bool enabled, string disabledTip = null)
        {
            string tip = enabled ? TabTip(tab) : disabledTip ?? "Create or pick Avatar Data in Settings first.";
            return ToolWindowChrome.MakeTab(text, iconName, active, tip, () =>
            {
                SelectTab(tab);
                RebuildContent();
            }, enabled);
        }
    }

    // The window's one open tab as a string, and how the old flag / extra-tab setters map onto it. Pure, so tests need no window.
    internal static class TabState
    {
        public const string Menus = "";
        public const string Check = "check";
        public const string Setting = "setting";
        public static readonly string[] Extras = { "tree", "animation", "parameters", "fx" };

        public static bool IsExtra(string tab)
        {
            return System.Array.IndexOf(Extras, tab) >= 0;
        }

        // Unknown or null names (an old or broken layout) open Menus.
        public static string Normalize(string tab)
        {
            return tab == Check || tab == Setting || IsExtra(tab) ? tab : Menus;
        }

        public static string ExtraOf(string active)
        {
            return IsExtra(active) ? active : "";
        }

        // checkMode / settingMode = true opens that tab; = false closes it (to Menus) only when it is the open one.
        public static string SetFlag(string active, string flag, bool on)
        {
            active = Normalize(active);
            if (on)
                return flag;
            return active == flag ? Menus : active;
        }

        // extraTab = "tree" etc. opens that tab; = "" (or an unknown name) closes an open extra tab and leaves Check / Settings.
        public static string SetExtra(string active, string extra)
        {
            active = Normalize(active);
            if (IsExtra(extra))
                return extra;
            return IsExtra(active) ? Menus : active;
        }
    }
}

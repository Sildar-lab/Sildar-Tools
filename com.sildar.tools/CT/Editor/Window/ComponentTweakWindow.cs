using System;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // The Component Tweak window (menu Tools/Sildar/Component Tweak, Open) for PhysBones and colliders: life cycle,
    // CreateGUI, header, tab content (RebuildContent) and footer. Every ComponentTweakWindow*.cs file is a part of it.
    public partial class ComponentTweakWindow : EditorWindow, IAvatarWindow
    {
        // Tool version shown in the header. Change it here only.
        internal const string ToolVersion = "0.5.1";

        // Title of every Component Tweak dialog (STYLE.md "Texts": title = tool name). DialogTitleTests keeps it so.
        internal const string DialogTitle = "Component Tweak";

        // Serialized so the window keeps its state when scripts reload.
        [SerializeField] private ComponentTweakProjectData projectData;
        [SerializeField] private GameObject avatarRoot;
        // One tab at a time: "" = Avatar, "clean", "colliders", "copy", "settings" (old keys: "organize" opens Avatar, "console" Settings).
        [SerializeField] private string currentTab = "";

        private VisualElement content;

        [MenuItem("Tools/Sildar/Component Tweak")]
        public static void Open()
        {
            ComponentTweakWindow window = GetWindow<ComponentTweakWindow>();
            window.titleContent = new GUIContent("Component Tweak");
            window.minSize = new Vector2(600, 380);
            window.Show();
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
            HookScanEvents();
            AvatarPick.Changed += FollowAvatar;
            ResolveAvatarFromProject();
        }

        private void OnDisable()
        {
            EndBodyEditIfOpen();
            AvatarPick.Changed -= FollowAvatar;
            Undo.undoRedoPerformed -= OnUndoRedo;
            UnhookScanEvents();
            SaveData();
        }

        GameObject IAvatarWindow.ShownAvatar { get { return avatarRoot; } }

        // Another window picked an avatar or changed the Setup section (AvatarPick): this one only looks. It shows the avatar's own data
        // or none, never gives data to an avatar (that stays for a pick by hand) and writes no file. The Copy tab keeps its avatars.
        private void FollowAvatar(object sender, GameObject avatar)
        {
            if (ReferenceEquals(sender, this))
                return;
            if (avatar != null && (avatar != avatarRoot || projectData == null))
            {
                System.Collections.Generic.List<ComponentTweakProjectData> own = ToggleAssetManager.FindDataFor<ComponentTweakProjectData>(avatar);
                ComponentTweakProjectData next = projectData != null && own.Contains(projectData) ? projectData
                    : own.Count > 0 ? own[0] : null;
                if (avatar != avatarRoot || next != projectData)
                {
                    EndBodyEditIfOpen(); // a hand placement is saved into the data it was made in, as on a tab switch
                    avatarRoot = avatar;
                    projectData = next;
                    RebuildContent();
                }
            }
            setupBox?.Refresh();
        }

        // Writes the project data to disk now, so an editor crash does not lose a choice. Only this one asset: other changed
        // files are not saved here (nor when the window closes or scripts compile).
        private void SaveData()
        {
            if (projectData == null)
                return;
            EditorUtility.SetDirty(projectData);
            AssetDatabase.SaveAssetIfDirty(projectData);
        }

        // Time of the last Undo/Redo: the avatar change it makes (OnObjectChangesForScan) clears the old result lines, an
        // unrelated Undo (a scene move) keeps them. Not the avatar changes of CT's own buttons: they set their line after.
        [NonSerialized] private double undoStamp = -10;

        private void OnUndoRedo()
        {
            if (content == null)
                return;
            undoStamp = EditorApplication.timeSinceStartup;
            // Body colliders: measure again (a hand edit in the data may have changed).
            bodyFitScan = null;
            // The avatar of the data asset can change with Undo.
            if (projectData != null)
                avatarRoot = AvatarReference.FromId(projectData.avatarGlobalId) ?? avatarRoot;
            // The Shapes list shows Undo by itself (bound sliders, a 300 ms poll): a rebuild would jump its scroll back to the top.
            if (!(currentTab == "shapes" && shapesScroll != null && shapesScroll.panel != null))
            {
                // A rebuild makes a new ScrollView at the top: put the open tab's scroll back.
                ScrollView sv = CurrentTabScroll();
                Vector2 offset = sv != null ? sv.scrollOffset : Vector2.zero;
                RebuildContent();
                sv = CurrentTabScroll();
                if (sv != null && offset != Vector2.zero)
                    sv.schedule.Execute(() => sv.scrollOffset = offset);
            }
            ScheduleRescan();
        }

        // The scroll view of the open tab, or null (Settings has none, or the tab is not built).
        private ScrollView CurrentTabScroll()
        {
            ScrollView sv = null;
            switch (currentTab)
            {
                case "clean": sv = cleanScroll; break;
                case "colliders": sv = collidersScroll; break;
                case "copy": sv = copyScroll; break;
                case "shapes": sv = shapesScroll; break;
                case "settings": break;
                default: sv = scanScroll; break;
            }
            return sv != null && sv.panel != null ? sv : null;
        }

        // The last result lines (Organize, Clean, Colliders, Copy report) are out of date once an Undo/Redo changed the avatar.
        private void ClearResultLines()
        {
            organizeMessage = null;
            cleanMessage = null;
            collidersMessage = null;
            copyMessage = null;
            copyReport = null;
            copyLast = null;
        }

        // Changes are seen while the window is in the background too, so focus alone does not rescan.
        private void OnFocus()
        {
            if (scanDirty)
                ScheduleRescan();
        }

        // Package tests only (CtTestWindow.Create): no first-open pick, so the open scene's avatar never leaks into a test
        // window. The static one covers OnEnable inside CreateInstance, the window's own one every CreateGUI after it.
        internal static bool newWindowSkipsFirstOpenPick;
        internal bool skipFirstOpenPick;

        private void ResolveAvatarFromProject()
        {
            if (avatarRoot == null && projectData != null)
                avatarRoot = AvatarReference.FromId(projectData.avatarGlobalId);
            // First open with no avatar and no data: the avatar of the open Toggle Tweak window, else the one avatar that has Toggle Tweak
            // data, silently (audit C7).
            if (avatarRoot == null && projectData == null && !EditorApplication.isPlayingOrWillChangePlaymode
                && !skipFirstOpenPick && !newWindowSkipsFirstOpenPick)
            {
                avatarRoot = AvatarPick.Shown(this) ?? PickAvatarWithToggleTweakData(ActiveSceneAvatars());
                if (avatarRoot != null)
                {
                    System.Collections.Generic.List<ComponentTweakProjectData> own = ToggleAssetManager.FindDataFor<ComponentTweakProjectData>(avatarRoot);
                    if (own.Count > 0)
                        projectData = own[0];
                }
            }
        }

        // ------------------------------------------------------------------- UI

        public void CreateGUI()
        {
            ResolveAvatarFromProject();

            rootVisualElement.Clear();
            ToggleTweakUi.Pad(rootVisualElement, 4);   // same 4 px as TE: more room for the cards

            BuildHeader();

            content = new VisualElement();
            content.style.flexGrow = 1;
            content.style.flexShrink = 1;
            content.style.minHeight = 0;
            rootVisualElement.Add(content);

            BuildFooter();
            RebuildContent();
        }

        private void BuildHeader()
        {
            VisualElement header = ToolWindowChrome.MakeHeader("Component Tweak", ToolVersion);
            header.style.marginBottom = 4;
            ReportLink.Attach(header, "Component Tweak", ToolVersion);
            ToolUpdateButton.Attach(header, "Component Tweak", typeof(ComponentTweakWindow).Assembly);

            // A small '?' that brings the closed help box back (no extra row at the bottom).
            headerHelpButton = new Button(() =>
            {
                EditorPrefs.SetBool(HelpClosedKey, false);
                if (footerHolder != null)
                    RefreshFooter(footerHolder);
            });
            headerHelpButton.text = "Show help";
            ToggleTweakUi.SetButtonIcon(headerHelpButton, "_Help");
            headerHelpButton.style.display = EditorPrefs.GetBool(HelpClosedKey, false) ? DisplayStyle.Flex : DisplayStyle.None;
            header.Add(headerHelpButton);
            // One Rescan for every tab (scanning is automatic; this forces it).
            header.Add(MakeRescanButton());

            rootVisualElement.Add(header);
        }

        // The Settings tab's Avatar and Data Asset fields: made once, reused by every redraw (a new field cut off Unity's
        // object picker still open on the old one, and the pick was lost; dcain 2026-11-10).
        private SetupBox setupBox;

        // Builds the tab bar and the content of the open tab again.
        internal void RebuildContent()
        {
            if (content == null)
                return;

            content.Clear();

            // No data asset (first run): only Settings, Copy and Shapes open; any other tab shows as Settings.
            string key = TabKey(currentTab);
            currentTab = TabEnabled(key, projectData != null) ? key : "settings";
            content.Add(BuildTabs());
            // Copy and Shapes have their own Avatar row instead of the action bar (it shows the Settings avatar).
            if (currentTab != "copy" && currentTab != "shapes")
                content.Add(GetActionBar());
            UpdateActionBar();
            switch (currentTab)
            {
                case "clean":
                    content.Add(BuildCleanTab());
                    break;
                case "colliders":
                    content.Add(BuildCollidersTab());
                    break;
                case "copy":
                    content.Add(BuildCopyTab());
                    break;
                case "shapes":
                    content.Add(BuildShapesTab());
                    break;
                case "settings":
                    content.Add(BuildSettingsTab());
                    break;
                default:
                    content.Add(BuildScanTab());
                    break;
            }
            if (footerHolder != null)
                RefreshFooter(footerHolder);
        }

        // The page of a tab: it fills the window. No title row: the tab bar already shows the name (ADR 2026-11-20-ct-main-action-below-list).
        private static VisualElement MakeTabArea()
        {
            var area = new VisualElement();
            area.style.flexGrow = 1;
            area.style.flexShrink = 1;
            return area;
        }

        // The bar under a tab's list: pinned at the bottom of the tab (never scrolls away), the tab's main button(s) on the right.
        private static VisualElement MakeBottomBar()
        {
            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            bar.style.flexShrink = 0;
            bar.style.justifyContent = Justify.FlexEnd;
            bar.style.marginTop = 4;
            return bar;
        }

        // The help box at the bottom can be closed. The choice is remembered (EditorPrefs).
        private const string HelpClosedKey = "ComponentTweak.HelpBoxClosed";

        // The footer holder, so the help text follows the open tab.
        private VisualElement footerHolder;
        // The header's '?' button, shown while the help box is closed.
        [NonSerialized] private Button headerHelpButton;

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

            bool closed = EditorPrefs.GetBool(HelpClosedKey, false);
            if (headerHelpButton != null)
                headerHelpButton.style.display = closed ? DisplayStyle.Flex : DisplayStyle.None;
            if (closed)
                return;

            // Copy and Shapes work with no data asset (their own Avatar row), so they show their own help.
            bool needsData = projectData == null && currentTab != "copy" && currentTab != "shapes";
            HelpBox footer = ToolWindowChrome.MakeClosableHelpBox(needsData
                ? "To begin, choose the avatar and create (or pick) its Component Tweak data in Settings. Ctrl+Z undoes every change; add-ons stay unchanged unless you turn on their Edit box."
                : TabHelp(),
                "d_winbtn_win_close", () =>
                {
                    EditorPrefs.SetBool(HelpClosedKey, true);
                    RefreshFooter(holder);
                });

            holder.Add(footer);
        }
    }
}

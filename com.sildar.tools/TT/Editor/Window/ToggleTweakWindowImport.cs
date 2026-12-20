using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using static Sildar.ToggleTweak.Editor.ImportRowParts;

namespace Sildar.ToggleTweak.Editor
{
    // The "Import Menu" window. You drop a menu or sub-menu that was made before. The window shows
    // what exists on the avatar for each control and what is missing. "Import" only adds
    // toggles and groups to Toggle Tweak. It does not change the avatar.
    // Layout (redesign, dcain 2026-11-10): one tab per source (Menu, VRCFury / MA), search + filter, one line per item
    // with fold arrows on menus, details on click, and one summary line.
    public partial class ToggleTweakWindow
    {
        // The Import Menu window (a utility window opened from the Settings tab).
        private ImportMenuWindow importWindow;
        [SerializeField] private VRCExpressionsMenu importMenu;
        // The avatar the Menu field was filled for (AvatarReference id). Another avatar never scans or imports that menu:
        // the field is emptied when the avatar changes or the window opens for another avatar.
        [SerializeField] private string importMenuAvatarId = "";
        // The old main menu that Duplicate replaced: Import Menu reads it as the main menu, not as a sub-menu.
        [SerializeField] private VRCExpressionsMenu importAsRootMenu;
        [SerializeField] private bool importDuplicate = true;

        private ImportScan importScan;
        // The avatar and data the scan was made for: Import refuses a scan of another avatar (audit POP-1).
        [System.NonSerialized] private GameObject importScanAvatar;
        [System.NonSerialized] private ToggleTweakProjectData importScanData;
        // The VRCFury / Modular Avatar section at the end of the list (unfolded, so it is seen).
        [System.NonSerialized] private bool importExternalFolded;
        [System.NonSerialized] private string importSearch = "";
        [System.NonSerialized] private int importShow;
        private static readonly List<string> ImportShowNames = new List<string> { "All", "New", "Warnings", "No actions", "Not imported" };
        // Fold state of the menu rows (default: folded below the first level) and the rows with open details.
        private readonly Dictionary<ImportItem, bool> importFold = new Dictionary<ImportItem, bool>();
        private readonly HashSet<ImportItem> importDetails = new HashSet<ImportItem>();
        // VRCFury / MA toggles: read again every time the window content is built (the avatar can change), picked by component.
        // Nothing is picked when the window opens (the import removes their components).
        private List<ExternalCard> importExternalCards = new List<ExternalCard>();
        private readonly HashSet<Component> importExternalPicked = new HashSet<Component>();

        // The Menu field and the part of the window under it. A new scan only rebuilds the content, so the Menu field
        // (and its object picker, which may still be open) is never destroyed while the picker sends its result.
        private ObjectField importField;
        private VisualElement importContent;
        // The rows of the Menu tab: search, filter and fold rebuild only this part (the search field keeps the focus).
        private ScrollView importList;
        private Vector2 importScrollKeep;

        // Fills the Menu field and remembers the avatar it is for.
        private void SetImportMenu(VRCExpressionsMenu menu)
        {
            importMenu = menu;
            importMenuAvatarId = menu != null ? AvatarReference.ToId(avatarRoot) : "";
        }

        // True when the Menu field holds a menu that was picked for another avatar (or before this was remembered).
        internal static bool ImportMenuIsForOtherAvatar(bool hasMenu, string pickedForId, string avatarId)
        {
            return hasMenu && !string.IsNullOrEmpty(avatarId) && pickedForId != avatarId;
        }

        // Empties the Menu field when it was filled for another avatar: its scan would read the wrong menu, and Import
        // would add the other avatar's controls to this avatar's data.
        private void DropImportMenuOfOtherAvatar()
        {
            if (!ImportMenuIsForOtherAvatar(importMenu != null, importMenuAvatarId, AvatarReference.ToId(avatarRoot)))
                return;
            importMenu = null;
            importAsRootMenu = null;
            importMenuAvatarId = "";
            importScan = null;
            if (importField != null)
                importField.SetValueWithoutNotify(null);
        }

        private void ScanImportMenu()
        {
            importScan = null;
            importFold.Clear();
            importDetails.Clear();
            if (importMenu == null || projectData == null || avatarRoot == null ||
                AvatarDescriptorUtility.GetDescriptor(avatarRoot) == null)
                return;

            importScan = MenuImportScanner.Scan(projectData, avatarRoot, importMenu, importMenu != null && importMenu == importAsRootMenu);
            importScanAvatar = avatarRoot;
            importScanData = projectData;
        }

        // The avatar or the Avatar Data changed while the Import Menu window is open: the old scan and the picked
        // VRCFury / MA toggles belong to the other avatar, so they are dropped and the window is built again (audit POP-1).
        private void ImportTargetChanged()
        {
            if (importScanAvatar == avatarRoot && importScanData == projectData)
                return;
            DropImportMenuOfOtherAvatar();
            importScanAvatar = avatarRoot;
            importScanData = projectData;
            importScan = null;
            importExternalPicked.Clear();
            if (importWindow == null)
                return;
            ImportMenuWindow window = importWindow;
            EditorApplication.delayCall += () =>
            {
                if (window != null)
                    window.Rebuild();
            };
        }

        // The content of the Import Menu window is built again after the current event (and after an optional step, like a new scan).
        // delayCall is used because the scheduler of the window does not run while the object picker window has the focus.
        private void ScheduleImportRebuild(System.Action before)
        {
            if (importWindow == null)
                return;
            EditorApplication.delayCall += () =>
            {
                if (before != null)
                    before();
                RefreshImportContent();
            };
        }

        private void RefreshImportContent()
        {
            ImportMenuWindow window = importWindow;
            if (window == null)
                return;

            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null || importContent == null)
            {
                window.Rebuild();
                return;
            }

            if (importField != null)
                importField.SetValueWithoutNotify(importMenu);
            if (importList != null)
                importScrollKeep = importList.scrollOffset;
            importContent.Clear();
            FillImportContent(importContent, descriptor);
            window.Repaint();
        }

        private void RescanImportLater()
        {
            ScheduleImportRebuild(ScanImportMenu);
        }

        internal void OpenImportWindow()
        {
            if (importWindow != null)
            {
                importWindow.Focus();
                return;
            }
            importWindow = ImportMenuWindow.Open(this);
        }

        // Opens the Import Menu window with this menu, read as the main menu (used after Duplicate on the Menu).
        internal void OpenImportWindow(VRCExpressionsMenu menu)
        {
            SetImportMenu(menu);
            importAsRootMenu = menu;
            importScan = null;
            if (importWindow != null)
            {
                RescanImportLater();
                importWindow.Focus();
                return;
            }
            importWindow = ImportMenuWindow.Open(this);
        }

        // After a drop the Toggle Tweak window can come to the front. Bring the Import Menu window back to the front.
        private void FocusImportWindowLater()
        {
            EditorApplication.delayCall += () =>
            {
                if (importWindow != null)
                    importWindow.Focus();
            };
        }

        internal void ImportWindowClosed(ImportMenuWindow window)
        {
            if (importWindow == window)
                importWindow = null;
        }

        // After a script reload the open Import Menu window links itself again (its OnDisable cut the link).
        // False when another Import Menu window is already linked: that window then closes.
        internal bool ImportWindowReloaded(ImportMenuWindow window)
        {
            if (importWindow != null && importWindow != window)
                return false;
            importWindow = window;
            return true;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;
using StringComparison = System.StringComparison;

namespace Sildar.ToggleTweak.Editor
{
    // Menu logic: creating the menu files of empty menus and the extra page and control assets.
    internal static partial class GameObjectToggleBuilder
    {
        // ------------------------------------------------------------ empty menus

        // Menus that have no menu file yet, or whose sub-menu control is in no menu. Apply menu and Apply all
        // create them too, also when they have no toggles. In the order of the Toggles tab. Read only.
        internal static List<ToggleGroup> GetMenusToCreate(
            ToggleTweakProjectData project, GameObject avatar, IEnumerable<ToggleGroup> groups)
        {
            var result = new List<ToggleGroup>();
            if (project == null || groups == null)
                return result;

            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor =
                avatar != null ? AvatarDescriptorUtility.GetDescriptor(avatar) : null;
            VRCExpressionsMenu rootMenu = descriptor != null ? descriptor.expressionsMenu : null;
            var wanted = new HashSet<ToggleGroup>(groups.Where(g => g != null));
            foreach (ToggleGroup g in project.groups)
                if (g != null && wanted.Contains(g) && !MenuControlUpToDate(project, rootMenu, g))
                    result.Add(g);
            return result;
        }

        // True when the menu has a file and its sub-menu control is in its parent menu with the menu's name and icon.
        // A renamed, re-iconed or moved menu is not up to date, also when no toggle or preset is in it (audit MENU-3).
        private static bool MenuControlUpToDate(ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, ToggleGroup g)
        {
            if (g.subMenu == null)
                return false;
            ControlLocation loc = FindSubMenuControlLocation(project, rootMenu, g.subMenu);
            return loc != null && loc.owner == FindGroup(project, g.parentGroupId) &&
                   loc.control.name == g.groupName && loc.control.icon == g.icon;
        }

        // What stops CreateMenus (key = problem, value = menu name). Same checks as for a toggle. Nothing is changed.
        internal static List<KeyValuePair<string, string>> GetMenuProblems(
            ToggleTweakProjectData project, GameObject avatar, List<ToggleGroup> menus)
        {
            var problems = new List<KeyValuePair<string, string>>();
            if (menus == null || menus.Count == 0)
                return problems;

            string first = menus[0].groupName;
            if (project == null) { problems.Add(new KeyValuePair<string, string>("No Toggle Tweak data.", first)); return problems; }
            if (avatar == null) { problems.Add(new KeyValuePair<string, string>("Select the avatar in the Settings tab first.", first)); return problems; }
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (descriptor == null) { problems.Add(new KeyValuePair<string, string>("Add a VRC Avatar Descriptor to the avatar.", first)); return problems; }
            if (string.IsNullOrEmpty(project.assetRoot) || !AssetDatabase.IsValidFolder(project.assetRoot))
            {
                problems.Add(new KeyValuePair<string, string>("Asset folder '" + project.assetRoot + "' not found. Choose a valid folder.", first));
                return problems;
            }
            VRCExpressionsMenu rootMenu = descriptor.expressionsMenu;
            if (rootMenu == null)
            {
                foreach (ToggleGroup g in menus)
                    problems.Add(new KeyValuePair<string, string>(ApplyProblems.NoExpressionsMenu, g.groupName));
                return problems;
            }

            // The same slot check as PlanMenuChanges: every menu that gets a new sub-menu control.
            var sim = new MenuSim(project, rootMenu);
            var placed = new HashSet<string>();
            foreach (ToggleGroup g in menus)
            {
                string chainError;
                List<ToggleGroup> chain = GetGroupChain(project, g, out chainError);
                if (chain == null)
                {
                    problems.Add(new KeyValuePair<string, string>(chainError, g.groupName));
                    continue;
                }
                if (chain.Any(item => string.IsNullOrWhiteSpace(item.groupName)))
                {
                    problems.Add(new KeyValuePair<string, string>("The menu needs a name.", g.groupName));
                    continue;
                }

                for (int i = 0; i < chain.Count; i++)
                {
                    ToggleGroup item = chain[i];
                    ToggleGroup parent = i == 0 ? null : chain[i - 1];
                    // A control in another menu is moved by CreateMenus: it needs a slot in the parent, like a new one.
                    ControlLocation found = item.subMenu != null ? FindSubMenuControlLocation(project, rootMenu, item.subMenu) : null;
                    bool linked = found != null && found.owner == parent;
                    if (linked || placed.Contains(item.Id ?? ""))
                        continue;

                    string error = sim.Add(parent);
                    if (error != null)
                    {
                        problems.Add(new KeyValuePair<string, string>(error, g.groupName));
                        break;
                    }
                    placed.Add(item.Id ?? "");
                }
            }
            return problems;
        }

        // Creates the menu files of these menus (and of their parent menus) and links each one in its parent menu.
        // Sub-menu controls that are already in a menu are not moved (toggle apply does that). One Undo step.
        internal static bool CreateMenus(
            ToggleTweakProjectData project, GameObject avatar, List<ToggleGroup> menus, out string message)
        {
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor =
                avatar != null ? AvatarDescriptorUtility.GetDescriptor(avatar) : null;
            VRCExpressionsMenu rootMenu = descriptor != null ? descriptor.expressionsMenu : null;
            if (project == null || rootMenu == null || menus == null)
            {
                message = ApplyProblems.NoExpressionsMenu;
                return false;
            }

            TogglePreview.Stop(); // a running Scene preview is reset before the avatar is changed
            // In a batch (Apply all / Apply menu) everything goes into the caller's one Undo group.
            bool ownUndoGroup = saveBatchDepth == 0;
            int undoGroup = UndoGroup.Begin("Toggle Tweak: Create Menus", ownUndoGroup);

            try
            {
                // Undo needs every asset that can change: all menus (also the extra pages).
                var undoObjects = new List<Object> { project, rootMenu };
                foreach (VRCExpressionsMenu page in AllMenuAssets(project, rootMenu))
                    if (!undoObjects.Contains(page))
                        undoObjects.Add(page);
                Undo.RegisterCompleteObjectUndo(undoObjects.ToArray(), "Toggle Tweak: Create Menus");

                var done = new HashSet<string>();
                var created = new List<string>();
                foreach (ToggleGroup g in menus)
                {
                    string chainError;
                    List<ToggleGroup> chain = GetGroupChain(project, g, out chainError);
                    if (chain == null)
                        continue;

                    // From the top menu down, so a parent menu exists before its child is linked in it.
                    for (int i = 0; i < chain.Count; i++)
                    {
                        ToggleGroup item = chain[i];
                        ToggleGroup parent = i == 0 ? null : chain[i - 1];
                        if (!done.Add(item.Id ?? ""))
                            continue;

                        bool changed = false;
                        if (item.subMenu == null)
                        {
                            item.subMenu = CreateSubMenuAsset(project, item);
                            changed = true;
                        }
                        SyncSubMenuFileName(project, item);

                        ControlLocation loc = FindSubMenuControlLocation(project, rootMenu, item.subMenu);
                        SyncMoreIcons(item, loc != null ? loc.control : null); // before the button gets its new icon
                        if (loc == null)
                        {
                            VRCExpressionsMenu.Control control = NewSubMenuControl(item);
                            control.icon = item.icon;
                            AddToChain(project, rootMenu, parent, control);
                            changed = true;
                        }
                        else
                        {
                            // Renamed, new icon or moved since the last Apply (audit MENU-3): the same control object follows.
                            if (loc.control.name != item.groupName || loc.control.icon != item.icon)
                            {
                                loc.control.name = item.groupName;
                                loc.control.icon = item.icon;
                                EditorUtility.SetDirty(loc.page);
                                changed = true;
                            }
                            if (loc.owner != parent)
                            {
                                loc.page.controls.Remove(loc.control);
                                EditorUtility.SetDirty(loc.page);
                                AddToChain(project, rootMenu, parent, loc.control);
                                changed = true;
                            }
                        }

                        if (changed)
                            created.Add(item.groupName);
                    }
                }

                foreach (VRCExpressionsMenu page in AllMenuAssets(project, rootMenu))
                    EditorUtility.SetDirty(page);
                EditorUtility.SetDirty(project);
                SaveAssetsUnlessBatch();

                // The new menu files are recorded too.
                foreach (VRCExpressionsMenu page in AllMenuAssets(project, rootMenu))
                    if (!undoObjects.Contains(page))
                        undoObjects.Add(page);
                RecordFinalState(undoObjects.ToArray());

                message = created.Count > 0 ? "Created menus: " + string.Join(", ", created.ToArray()) + "." : "No menu was created.";
                return true;
            }
            catch (System.Exception exception)
            {
                message = UndoGroup.Failed("Creating the menus", exception);
                return false;
            }
            finally
            {
                if (ownUndoGroup)
                    Undo.CollapseUndoOperations(undoGroup);
            }
        }

        // Creates an extra page asset in the Menus folder.
        private static VRCExpressionsMenu CreatePageAsset(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, ToggleGroup owner, int pageNumber)
        {
            string folder = ToggleAssetManager.EnsureFolder(project.assetRoot.TrimEnd('/') + "/Menus");
            string baseName = owner == null
                ? Sanitize(rootMenu.name) + "_Page" + pageNumber
                : Sanitize(owner.groupName) + "_Page" + pageNumber;
            // A file that any menu or card already uses (also a live page of this owner) is never taken: " 2", " 3" ...
            for (int number = 1; ; number++)
            {
                string path = folder + "/" + (number == 1 ? baseName : baseName + " " + number) + ".asset";
                VRCExpressionsMenu existing = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(path);
                if (existing == null || !MenuFileInUse(project, existing))
                    return CreateOrOverwriteMenuAsset(path);
            }
        }

        // The "More" buttons on a menu's extra pages carry the menu's icon. Written when empty or still equal to the menu
        // button's icon from before this write: any other icon was set by hand and stays. Call before the button changes.
        private static void SyncMoreIcons(ToggleGroup group, VRCExpressionsMenu.Control button)
        {
            if (group.overflowPages == null || group.overflowPages.Count == 0)
                return;
            Texture2D before = button != null ? button.icon : null;
            foreach (VRCExpressionsMenu page in new[] { group.subMenu }.Concat(group.overflowPages))
            {
                if (page == null || page.controls == null)
                    continue;
                foreach (VRCExpressionsMenu.Control more in page.controls)
                {
                    if (more == null || more.type != VRCExpressionsMenu.Control.ControlType.SubMenu ||
                        !group.overflowPages.Contains(more.subMenu) || more.icon == group.icon ||
                        (more.icon != null && more.icon != before))
                        continue;
                    more.icon = group.icon;
                    EditorUtility.SetDirty(page);
                }
            }
        }

        private static VRCExpressionsMenu.Control NewMoreControl(VRCExpressionsMenu page, Texture2D icon)
        {
            return new VRCExpressionsMenu.Control
            {
                name = MoreControlName,
                icon = icon,
                type = VRCExpressionsMenu.Control.ControlType.SubMenu,
                subMenu = page,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = "" },
                subParameters = new VRCExpressionsMenu.Control.Parameter[0]
            };
        }

        private static VRCExpressionsMenu.Control NewSubMenuControl(ToggleGroup group)
        {
            return new VRCExpressionsMenu.Control
            {
                name = group.groupName,
                type = VRCExpressionsMenu.Control.ControlType.SubMenu,
                subMenu = group.subMenu,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = "" },
                subParameters = new VRCExpressionsMenu.Control.Parameter[0]
            };
        }

        // ------------------------------------------------------ menu assets

        private static VRCExpressionsMenu.Control FindMenuControl(
            VRCExpressionsMenu menu, string parameterName, ToggleParameterKind kind = ToggleParameterKind.Toggle)
        {
            return menu.controls.FirstOrDefault(control => ControlMatches(control, parameterName, kind));
        }

        private static VRCExpressionsMenu.Control FindSubMenuControl(VRCExpressionsMenu menu, VRCExpressionsMenu subMenu)
        {
            if (menu == null || subMenu == null)
                return null;

            return menu.controls.FirstOrDefault(control =>
                control != null &&
                control.type == VRCExpressionsMenu.Control.ControlType.SubMenu &&
                control.subMenu == subMenu);
        }

        private static VRCExpressionsMenu CreateSubMenuAsset(ToggleTweakProjectData project, ToggleGroup group)
        {
            string folder = ToggleAssetManager.EnsureFolder(project.assetRoot.TrimEnd('/') + "/Menus");
            string baseName = SubMenuFileBase(project, group);
            // A file that another menu already uses is never taken: the name gets " 2", " 3" ...
            for (int number = 1; ; number++)
            {
                string name = number == 1 ? baseName : baseName + " " + number;
                string path = folder + "/" + name + ".asset";
                VRCExpressionsMenu existing = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(path);
                if (existing == null || !MenuFileInUse(project, existing, null, group))
                    return CreateOrOverwriteMenuAsset(path);
            }
        }

        // The file name (without extension) of the menu file of a group. It is the name of the menu. The "-->" sub-menu
        // of a full menu is named after its parent ("Top More"), because "-->" is not a good file name and
        // several menus can have it.
        private static string SubMenuFileBase(ToggleTweakProjectData project, ToggleGroup group)
        {
            if (IsOverflowGroup(group))
            {
                ToggleGroup parent = FindGroup(project, group.parentGroupId);
                if (parent != null && !string.IsNullOrEmpty(parent.groupName))
                    return Sanitize(parent.groupName + " More");
            }
            return Sanitize(group.groupName);
        }

        // The menu file has the name of its menu. When the menu is renamed, the file gets the new name too (same asset,
        // same GUID: every link keeps working). Only files in the Menus folder of the project data are renamed, never
        // a menu file the user made, and a file that already exists with that name is never replaced.
        // Never inside an asset batch: Unity saves the menu to its old path at the end of the batch, so a second file with the
        // old name appeared and the renamed one missed the changes (Squishy-cat 37). BatchApply calls SyncMenuFileNames first.
        private static void SyncSubMenuFileName(ToggleTweakProjectData project, ToggleGroup group)
        {
            if (group == null || group.subMenu == null || ToggleAssetManager.InAssetBatch)
                return;
            string path = AssetDatabase.GetAssetPath(group.subMenu);
            string menusFolder = project.assetRoot.TrimEnd('/') + "/Menus/";
            if (string.IsNullOrEmpty(path) || !path.StartsWith(menusFolder, StringComparison.Ordinal))
                return;
            string wanted = SubMenuFileBase(project, group);
            string current = System.IO.Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(wanted) || current == wanted ||
                System.Text.RegularExpressions.Regex.IsMatch(current, "^" + System.Text.RegularExpressions.Regex.Escape(wanted) + " \\d+$"))
                return;
            string folder = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            string newName = FreeMenuFileName(folder, wanted, path);
            string error = AssetDatabase.RenameAsset(path, newName);
            if (!string.IsNullOrEmpty(error))
                Debug.LogWarning("Toggle Tweak: the menu file '" + current + "' could not be renamed: " + error);
        }

        // Before a batch: the menu files of these menus (ids) and of their parent menus get the names of their menus.
        internal static void SyncMenuFileNames(ToggleTweakProjectData project, IEnumerable<string> groupIds)
        {
            var done = new HashSet<ToggleGroup>();
            foreach (string id in groupIds)
            {
                string chainError;
                List<ToggleGroup> chain = GetGroupChain(project, FindGroup(project, id), out chainError);
                if (chain == null)
                    continue;
                foreach (ToggleGroup group in chain)
                    if (done.Add(group))
                        SyncSubMenuFileName(project, group);
            }
        }

        // The first free file name: "wanted", else "wanted 2", "wanted 3" ... The file being renamed (ownPath) is not a clash with itself
        // (a rename that only changes the letter case). A file just created in the same batch has no GUID yet, so the disk is checked too
        // (else RenameAsset fails: "Destination path name does already exist").
        internal static string FreeMenuFileName(string folder, string wanted, string ownPath)
        {
            string newName = wanted;
            for (int number = 2; ; number++)
            {
                string candidate = folder + "/" + newName + ".asset";
                if (string.Equals(candidate, ownPath, StringComparison.OrdinalIgnoreCase) || !MenuFileNameTaken(candidate))
                    return newName;
                newName = wanted + " " + number;
            }
        }

        // True when a file is at the path: known to the AssetDatabase or only on disk (not imported yet). OnlyExistingAssets: without
        // it a file that was renamed or deleted a moment ago still counts, and a menu renamed back got " 2".
        internal static bool MenuFileNameTaken(string assetPath)
        {
            return !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(assetPath, AssetPathToGUIDOptions.OnlyExistingAssets)) || System.IO.File.Exists(assetPath);
        }

        // Creates a menu asset at the exact path. If a file is already there, it is overwritten:
        // the same asset (same GUID) is kept and its controls are cleared.
        private static VRCExpressionsMenu CreateOrOverwriteMenuAsset(string path)
        {
            VRCExpressionsMenu menu = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(path);
            if (menu != null)
            {
                menu.controls = new List<VRCExpressionsMenu.Control>();
                EditorUtility.SetDirty(menu);
                return menu;
            }

            menu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            menu.controls = new List<VRCExpressionsMenu.Control>();
            AssetDatabase.CreateAsset(menu, path);
            return menu;
        }
    }
}

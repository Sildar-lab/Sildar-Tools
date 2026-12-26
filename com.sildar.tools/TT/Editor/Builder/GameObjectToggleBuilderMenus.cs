using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Menu logic: group chains (nested sub-menus), menu pages and where controls are.
    // A "menu owner" is the root menu (null) or one group. Each owner has a chain of pages:
    // page 1 is the menu asset itself, the next pages are the extra pages.
    internal static partial class GameObjectToggleBuilder
    {
        // A group may be inside other groups, up to this many levels.
        public const int MaxGroupDepth = 4;

        private const string MoreControlName = "More";

        // ------------------------------------------------------------ group chain

        public static ToggleGroup FindGroup(ToggleTweakProjectData project, string groupId)
        {
            if (project == null || string.IsNullOrEmpty(groupId))
                return null;

            return project.groups.FirstOrDefault(g => g != null && g.Id == groupId);
        }

        // Returns the groups from the top group (the one inside the root menu) down to the given
        // group. Returns null and a message if the parents form a cycle or the nesting is too deep.
        // A parent ID that does not exist is treated as "root menu".
        public static List<ToggleGroup> GetGroupChain(
            ToggleTweakProjectData project, ToggleGroup group, out string error)
        {
            error = null;
            var chain = new List<ToggleGroup>();
            var seen = new HashSet<string>();

            ToggleGroup current = group;
            while (current != null)
            {
                if (!seen.Add(current.Id ?? ""))
                {
                    error = "The menu '" + group.groupName + "' is inside itself (its parents form a loop). " +
                            "Change the Parent of one menu in the loop.";
                    return null;
                }

                chain.Insert(0, current);
                current = FindGroup(project, current.parentGroupId);
            }

            if (chain.Count > MaxGroupDepth)
            {
                error = "The menu '" + group.groupName + "' is nested " + chain.Count + " levels deep. The limit is " +
                        MaxGroupDepth + " levels. Move it closer to the root menu.";
                return null;
            }

            return chain;
        }

        // True if "candidate" can be the parent of "group" without creating a cycle.
        public static bool CanBeParent(ToggleTweakProjectData project, ToggleGroup group, ToggleGroup candidate)
        {
            if (candidate == null || group == null || candidate == group)
                return false;

            var seen = new HashSet<string>();
            ToggleGroup current = candidate;
            while (current != null)
            {
                if (current == group)
                    return false;
                if (!seen.Add(current.Id ?? ""))
                    return false; // the candidate itself is already in a cycle
                current = FindGroup(project, current.parentGroupId);
            }

            return true;
        }

        // ------------------------------------------------------------ pages

        // All menu owners: the root menu (null) first, then every group.
        private static List<ToggleGroup> AllOwners(ToggleTweakProjectData project)
        {
            var owners = new List<ToggleGroup> { null };
            owners.AddRange(project.groups.Where(g => g != null));
            return owners;
        }

        // The pages of a menu owner in order. A group without a sub-menu asset has no pages yet.
        private static List<VRCExpressionsMenu> GetPages(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, ToggleGroup owner)
        {
            var pages = new List<VRCExpressionsMenu>();
            List<VRCExpressionsMenu> extra;

            if (owner == null)
            {
                if (rootMenu != null) pages.Add(rootMenu);
                extra = project.rootOverflowPages;
            }
            else
            {
                if (owner.subMenu == null) return pages;
                pages.Add(owner.subMenu);
                extra = owner.overflowPages;
            }

            if (extra != null)
                foreach (VRCExpressionsMenu page in extra)
                    if (page != null && !pages.Contains(page))
                        pages.Add(page);

            return pages;
        }

        private static List<VRCExpressionsMenu> AllMenuAssets(ToggleTweakProjectData project, VRCExpressionsMenu rootMenu)
        {
            var all = new List<VRCExpressionsMenu>();
            foreach (ToggleGroup owner in AllOwners(project))
                foreach (VRCExpressionsMenu page in GetPages(project, rootMenu, owner))
                    if (!all.Contains(page))
                        all.Add(page);
            return all;
        }

        private static string OwnerLabel(VRCExpressionsMenu rootMenu, ToggleGroup owner)
        {
            return owner == null
                ? "'" + (rootMenu != null ? rootMenu.name : "root menu") + "'"
                : "sub-menu '" + owner.groupName + "'";
        }

        // ------------------------------------------------------------ finding controls

        private class ControlLocation
        {
            public ToggleGroup owner;   // null = root menu
            public int pageIndex;
            public VRCExpressionsMenu page;
            public VRCExpressionsMenu.Control control;
        }

        private static ControlLocation FindToggleControlLocation(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, string parameterName,
            ToggleParameterKind kind = ToggleParameterKind.Toggle)
        {
            if (string.IsNullOrEmpty(parameterName))
                return null;

            foreach (ToggleGroup owner in AllOwners(project))
            {
                List<VRCExpressionsMenu> pages = GetPages(project, rootMenu, owner);
                for (int i = 0; i < pages.Count; i++)
                {
                    VRCExpressionsMenu.Control control = FindMenuControl(pages[i], parameterName, kind);
                    if (control != null)
                        return new ControlLocation { owner = owner, pageIndex = i, page = pages[i], control = control };
                }
            }

            return null;
        }

        private static ControlLocation FindSubMenuControlLocation(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, VRCExpressionsMenu subMenu)
        {
            if (subMenu == null)
                return null;

            foreach (ToggleGroup owner in AllOwners(project))
            {
                List<VRCExpressionsMenu> pages = GetPages(project, rootMenu, owner);
                for (int i = 0; i < pages.Count; i++)
                {
                    VRCExpressionsMenu.Control control = FindSubMenuControl(pages[i], subMenu);
                    if (control != null)
                        return new ControlLocation { owner = owner, pageIndex = i, page = pages[i], control = control };
                }
            }

            return null;
        }

        // ------------------------------------------------------------ simulation

        // A page as numbers only: how many controls it has and how many of them may be moved.
        private class SimPage
        {
            public VRCExpressionsMenu asset;   // null = a page that does not exist yet
            public int count;
            public int movable;
        }

        // Runs menu changes on numbers, before anything is changed, so the plan can show
        // errors without touching any asset. The real code in EnsureMenuPlacement does the same
        // steps in the same order.
        private class MenuSim
        {
            private readonly ToggleTweakProjectData project;
            private readonly VRCExpressionsMenu rootMenu;
            private readonly Dictionary<string, List<SimPage>> chains = new Dictionary<string, List<SimPage>>();

            public readonly HashSet<VRCExpressionsMenu> touched = new HashSet<VRCExpressionsMenu>();
            public readonly List<string> newPages = new List<string>();

            public MenuSim(ToggleTweakProjectData project, VRCExpressionsMenu rootMenu)
            {
                this.project = project;
                this.rootMenu = rootMenu;
            }

            private List<SimPage> Chain(ToggleGroup owner)
            {
                string key = owner == null ? "" : owner.Id;
                List<SimPage> chain;
                if (chains.TryGetValue(key, out chain))
                    return chain;

                chain = new List<SimPage>();
                foreach (VRCExpressionsMenu page in GetPages(project, rootMenu, owner))
                {
                    chain.Add(new SimPage
                    {
                        asset = page,
                        count = page.controls.Count,
                        movable = page.controls.Count(ctrl => IsOwnedControl(project, ctrl))
                    });
                }

                chains[key] = chain;
                return chain;
            }

            public void Remove(ToggleGroup owner, int pageIndex)
            {
                SimPage page = Chain(owner)[pageIndex];
                page.count--;
                page.movable--;
                if (page.asset != null) touched.Add(page.asset);
            }

            // Adds one Toggle Tweak control to the menu of the owner. Returns an error text or null.
            public string Add(ToggleGroup owner)
            {
                List<SimPage> chain = Chain(owner);

                // A group menu that does not exist yet starts with one empty page.
                if (chain.Count == 0)
                {
                    chain.Add(new SimPage { asset = null, count = 1, movable = 1 });
                    return null;
                }

                foreach (SimPage page in chain)
                {
                    if (page.count < VRCExpressionsMenu.MAX_CONTROLS)
                    {
                        page.count++;
                        page.movable++;
                        if (page.asset != null) touched.Add(page.asset);
                        return null;
                    }
                }

                // Every page is full. The last page gives its last Toggle Tweak control to a new page and
                // puts a "More" control in that slot, then the new control goes to the new page.
                SimPage last = chain[chain.Count - 1];
                if (last.movable <= 0)
                    return NoMovableControlMessage(rootMenu, owner);

                last.movable--;
                if (last.asset != null) touched.Add(last.asset);
                chain.Add(new SimPage { asset = null, count = 2, movable = 2 });
                newPages.Add(OwnerLabel(rootMenu, owner));
                return null;
            }
        }

        // Null when one more Toggle Tweak control fits in the menu of the owner (root menu when null), by the same rule as
        // AddToChain: a page with room, or a Toggle Tweak control on the last page that can move to a new "More" page. Else the
        // text AddToChain would stop with. `leaving`: controls that are removed before the new one is added (not counted). A
        // group menu that does not exist yet is not checked (Apply makes it). Nothing is changed.
        internal static string MenuRoomProblem(ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, ToggleGroup owner,
                                               System.Func<VRCExpressionsMenu, VRCExpressionsMenu.Control, bool> leaving)
        {
            List<VRCExpressionsMenu> pages = GetPages(project, rootMenu, owner);
            if (pages.Count == 0)
                return null;
            foreach (VRCExpressionsMenu page in pages)
            {
                int count = page.controls == null ? 0 : page.controls.Count(ctrl => leaving == null || !leaving(page, ctrl));
                if (count < VRCExpressionsMenu.MAX_CONTROLS)
                    return null;
            }
            VRCExpressionsMenu last = pages[pages.Count - 1];
            if (last.controls.Any(ctrl => IsOwnedControl(project, ctrl) && (leaving == null || !leaving(last, ctrl))))
                return null;
            return NoMovableControlMessage(rootMenu, owner);
        }

        // ------------------------------------------------------------ real changes

        // Adds a control to the first page that has room.
        private static void AddToChain(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, ToggleGroup owner,
            VRCExpressionsMenu.Control control)
        {
            List<VRCExpressionsMenu> pages = GetPages(project, rootMenu, owner);
            foreach (VRCExpressionsMenu page in pages)
            {
                if (page.controls.Count < VRCExpressionsMenu.MAX_CONTROLS)
                {
                    // Keep the "More" control in the last slot when a page has room again.
                    int last = page.controls.Count - 1;
                    if (last >= 0 && IsPageLink(project, page.controls[last]))
                        page.controls.Insert(last, control);
                    else
                        page.controls.Add(control);
                    EditorUtility.SetDirty(page);
                    return;
                }
            }

            // Every page is full: make an extra page. The last Toggle Tweak control of the last page
            // moves to the new page, and a "More" control takes its slot.
            VRCExpressionsMenu lastPage = pages[pages.Count - 1];
            int movedIndex = lastPage.controls.FindLastIndex(ctrl => IsOwnedControl(project, ctrl));
            if (movedIndex < 0)
                throw new System.InvalidOperationException(NoMovableControlMessage(rootMenu, owner));

            VRCExpressionsMenu newPage = CreatePageAsset(project, rootMenu, owner, pages.Count + 1);
            if (owner == null)
            {
                if (project.rootOverflowPages == null) project.rootOverflowPages = new List<VRCExpressionsMenu>();
                project.rootOverflowPages.Add(newPage);
            }
            else
            {
                if (owner.overflowPages == null) owner.overflowPages = new List<VRCExpressionsMenu>();
                owner.overflowPages.Add(newPage);
            }

            newPage.controls.Add(lastPage.controls[movedIndex]);
            lastPage.controls.RemoveAt(movedIndex);
            lastPage.controls.Add(NewMoreControl(newPage, owner != null ? owner.icon : null));   // "More" is always the last slot
            newPage.controls.Add(control);

            EditorUtility.SetDirty(lastPage);
            EditorUtility.SetDirty(newPage);
            EditorUtility.SetDirty(project);
        }

        // What the plan says about menus. Filled by PlanMenuChanges.
        private class MenuPlan
        {
            public readonly List<string> create = new List<string>();
            public readonly List<string> modify = new List<string>();
            public bool toggleInPlace;
            public bool anyChange;
            public bool rootTouched;
        }

        // Plans all menu changes for one toggle: the sub-menu assets and controls of the whole
        // group chain, and the toggle control. Errors go to plan.errors. Nothing is changed.
        private static MenuPlan PlanMenuChanges(
            ToggleTweakProjectData project, ToggleConfiguration toggle, Context c,
            string parameterName, ApplyPlan plan)
        {
            var result = new MenuPlan();
            var sim = new MenuSim(project, c.menu);
            string menusFolder = project.assetRoot.TrimEnd('/') + "/Menus";

            ToggleParameterKind menuKind = GetKind(project, toggle);
            bool direct = IsDirectChoiceCard(toggle);
            bool card = menuKind == ToggleParameterKind.ChoiceCard && !direct;
            ControlLocation toggleLoc = direct ? null : card
                ? FindSubMenuControlLocation(project, c.menu, toggle.choiceMenu)
                : FindToggleControlLocation(project, c.menu, parameterName, menuKind);
            result.toggleInPlace = toggleLoc != null && toggleLoc.owner == c.group;

            // Step 1: find controls that have to move, and take them out.
            var subInPlace = new bool[c.chain.Count];
            var subExisted = new bool[c.chain.Count];
            for (int i = 0; i < c.chain.Count; i++)
            {
                ToggleGroup g = c.chain[i];
                ToggleGroup parent = i == 0 ? null : c.chain[i - 1];
                ControlLocation loc = FindSubMenuControlLocation(project, c.menu, g.subMenu);
                subExisted[i] = loc != null;
                subInPlace[i] = loc != null && loc.owner == parent;

                if (loc != null && !subInPlace[i])
                {
                    sim.Remove(loc.owner, loc.pageIndex);
                    result.modify.Add("Move sub-menu control '" + g.groupName + "' from " +
                                      OwnerLabel(c.menu, loc.owner) + " to " + OwnerLabel(c.menu, parent));
                }
            }

            if (toggleLoc != null && !result.toggleInPlace)
            {
                sim.Remove(toggleLoc.owner, toggleLoc.pageIndex);
                result.modify.Add("Move menu control '" + toggle.toggleName + "' from '" +
                                  toggleLoc.page.name + "' to " + OwnerLabel(c.menu, c.group));
            }

            if (card)
                PlanRemoveChoiceButtons(project, c, parameterName, sim, result);

            // Step 2: add what is missing, from the top group down.
            string error;
            for (int i = 0; i < c.chain.Count; i++)
            {
                ToggleGroup g = c.chain[i];
                ToggleGroup parent = i == 0 ? null : c.chain[i - 1];

                if (g.subMenu == null)
                {
                    result.create.Add("Sub-menu asset for menu '" + g.groupName + "' in " + menusFolder);
                    result.anyChange = true;
                }

                if (!subInPlace[i])
                {
                    error = sim.Add(parent);
                    if (error != null) { plan.errors.Add(error); return result; }

                    if (!subExisted[i])
                        result.create.Add("Sub-menu control '" + g.groupName + "' in " + OwnerLabel(c.menu, parent));
                    result.anyChange = true;
                }
            }

            if (direct)
            {
                PlanDirectChoiceButtons(project, toggle, c, parameterName, sim, result, plan);
            }
            else if (toggleLoc == null || !result.toggleInPlace)
            {
                error = sim.Add(c.group);
                if (error != null) { plan.errors.Add(error); return result; }

                if (toggleLoc == null)
                    result.create.Add((card ? "Menu sub-menu control '" : "Menu Toggle control '") + toggle.toggleName + "' in " + OwnerLabel(c.menu, c.group));
                result.anyChange = true;
            }

            if (card)
                PlanChoiceCardMenu(project, toggle, result);

            foreach (string owner in sim.newPages)
                result.create.Add("Extra menu page ('" + MoreControlName + "') for " + owner);

            foreach (VRCExpressionsMenu touched in sim.touched)
            {
                result.modify.Add((touched == c.menu ? "Expressions Menu: " : "Menu asset: ") + AssetDatabase.GetAssetPath(touched));
                if (touched == c.menu) result.rootTouched = true;
            }

            return result;
        }

        // Puts the controls in the right menus. The steps are the same as in PlanMenuChanges:
        // first take out the controls that move, then add what is missing from the top group down.
        private static void EnsureMenuPlacement(
            ToggleTweakProjectData project, ToggleConfiguration toggle, Context c, string parameterName)
        {
            PrepareChainMenus(project, c);

            // A Choice card: its own menu with the option buttons.
            ToggleParameterKind menuKind = GetKind(project, toggle);
            bool direct = IsDirectChoiceCard(toggle);
            bool card = menuKind == ToggleParameterKind.ChoiceCard && !direct;
            if (card)
                EnsureChoiceCardMenu(project, toggle, parameterName);

            // Step 1: take out the controls that have to move. The control objects are kept.
            VRCExpressionsMenu.Control[] subControls;
            bool[] subInPlace;
            TakeOutChainControls(project, c, out subControls, out subInPlace);

            ControlLocation toggleLoc = direct ? null : card
                ? FindSubMenuControlLocation(project, c.menu, toggle.choiceMenu)
                : FindToggleControlLocation(project, c.menu, parameterName, menuKind);
            if (card)
                RemoveChoiceButtons(project, c.menu, parameterName);
            bool toggleInPlace = toggleLoc != null && toggleLoc.owner == c.group;
            if (toggleLoc != null && !toggleInPlace)
            {
                toggleLoc.page.controls.Remove(toggleLoc.control);
                EditorUtility.SetDirty(toggleLoc.page);
            }

            // Step 2: add what is missing.
            AddChainControls(project, c, subControls, subInPlace);

            if (direct)
            {
                EnsureDirectChoiceButtons(project, toggle, c, parameterName);
            }
            else if (toggleInPlace)
            {
                toggleLoc.control.name = toggle.toggleName;
                toggleLoc.control.icon = toggle.icon;
                if (card) toggleLoc.control.subMenu = toggle.choiceMenu;
                EditorUtility.SetDirty(toggleLoc.page);
            }
            else
            {
                VRCExpressionsMenu.Control control = toggleLoc != null
                    ? toggleLoc.control
                    : card ? NewChoiceCardControl(toggle) : NewToggleControl(toggle, parameterName, menuKind);
                control.name = toggle.toggleName;
                control.icon = toggle.icon;
                if (card) control.subMenu = toggle.choiceMenu;
                AddToChain(project, c.menu, c.group, control);
            }

            // Step 3: put the Toggle Tweak controls of every menu in the chain into the order of the Toggles tab.
            SortChainControls(project, c);
        }

        // Menu only context: the avatar menu and the group chain. No FX controller, no Expression Parameters, no actions.
        private static Context ResolveMenuOnlyContext(ToggleTweakProjectData project, GameObject avatar, string groupId, string label, List<string> errors)
        {
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor = ResolveBase(project, avatar, errors, false);
            if (descriptor == null)
                return null;
            var c = new Context { avatar = avatar, descriptor = descriptor, menu = descriptor.expressionsMenu };
            if (c.menu == null)
                errors.Add(ApplyProblems.NoExpressionsMenu);
            ResolveGroupChain(project, groupId, label, null, errors, out c.group, out c.chain);
            return errors.Count == 0 ? c : null;
        }

        // Applies a card that was only moved (menu or order): the control goes to its menu and the menus are sorted.
        // The FX layer, the clips and the parameters are not touched. One Undo step (or the caller's batch group).
        internal static bool ApplyMenuMove(ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar, out string message)
        {
            return RunMenuMove(project, avatar, toggle.groupId, "toggle", toggle.parameterName, toggle.choiceMenu,
                "Apply Toggle Tweak: " + toggle.toggleName,
                c => EnsureMenuPlacement(project, toggle, c, toggle.parameterName),
                () => toggle.menuMoved = false,
                "Moved '" + toggle.toggleName + "' in the menu.", out message);
        }

        internal static bool ApplyPresetMenuMove(ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar, out string message)
        {
            return RunMenuMove(project, avatar, preset.groupId, "preset", preset.parameterName, null,
                "Apply Toggle Tweak preset: " + preset.presetName,
                c => EnsurePresetMenu(project, preset, c, preset.parameterName),
                () => preset.menuMoved = false,
                "Moved the preset '" + preset.presetName + "' in the menu.", out message);
        }

        // Test hook: runs after the menus were changed, before the move is marked done (review #7).
        internal static System.Action AfterMenuMoveForTest;

        // The shared body of the two menu-only applies (review #7): the target menu must have room (checked before anything
        // changes, the window path has no plan before it), and an exception puts the menus back instead of leaving them half-moved.
        // In a batch the caller's Undo group takes the records and the caller undoes the batch (LastApplyThrew), like Apply.
        private static bool RunMenuMove(ToggleTweakProjectData project, GameObject avatar, string groupId, string label,
            string parameterName, VRCExpressionsMenu choiceMenu, string undoName, System.Action<Context> place, System.Action markDone,
            string doneMessage, out string message)
        {
            LastApplyThrew = false;
            var errors = new List<string>();
            Context c = ResolveMenuOnlyContext(project, avatar, groupId, label, errors);
            if (c == null)
            {
                message = string.Join("\n", errors);
                return false;
            }
            string room = BatchApply.MoveRoomProblem(project, avatar, groupId, parameterName, choiceMenu);
            if (room != null)
            {
                message = room;
                return false;
            }

            bool ownUndoGroup = saveBatchDepth == 0;
            int undoGroup = UndoGroup.Begin(undoName, ownUndoGroup);
            try
            {
                RegisterMenuUndo(project, c, undoName);
                place(c);
                if (AfterMenuMoveForTest != null)
                    AfterMenuMoveForTest();
                markDone();
                FinishMenuMove(project, c);
                if (ownUndoGroup)
                    RemoveEmptyExtraPages(project, avatar); // a batch does it at its end
                message = doneMessage;
                return true;
            }
            catch (System.Exception exception)
            {
                LastApplyThrew = true;
                if (!ownUndoGroup)
                {
                    message = UndoGroup.Failed("Moving the menu entry", exception);
                    return false;
                }
                Undo.CollapseUndoOperations(undoGroup);
                Undo.RevertAllDownToGroup(undoGroup);
                AssetDatabase.SaveAssets();
                message = UndoGroup.FailedReverted("Moving the menu entry", exception);
                return false;
            }
            finally
            {
                if (ownUndoGroup)
                    Undo.CollapseUndoOperations(undoGroup);
            }
        }

        private static void RegisterMenuUndo(ToggleTweakProjectData project, Context c, string undoName)
        {
            var undoObjects = new List<UnityEngine.Object> { project };
            foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                if (!undoObjects.Contains(page))
                    undoObjects.Add(page);
            Undo.RegisterCompleteObjectUndo(undoObjects.ToArray(), undoName);
        }

        private static void FinishMenuMove(ToggleTweakProjectData project, Context c)
        {
            foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                EditorUtility.SetDirty(page);
            EditorUtility.SetDirty(project);
            SaveAssetsUnlessBatch();
        }

        // The group chain steps shared by a toggle and a preset (EnsureMenuPlacement, EnsurePresetMenu).
        // Missing sub-menu assets first, for the whole chain.
        private static void PrepareChainMenus(ToggleTweakProjectData project, Context c)
        {
            foreach (ToggleGroup g in c.chain)
                if (g.subMenu == null)
                    g.subMenu = CreateSubMenuAsset(project, g);
            foreach (ToggleGroup g in c.chain)
                SyncSubMenuFileName(project, g);
        }

        // Takes out the sub-menu controls of the chain that sit in the wrong menu (the control objects are kept).
        private static void TakeOutChainControls(ToggleTweakProjectData project, Context c,
                                                 out VRCExpressionsMenu.Control[] subControls, out bool[] subInPlace)
        {
            subControls = new VRCExpressionsMenu.Control[c.chain.Count];
            subInPlace = new bool[c.chain.Count];
            for (int i = 0; i < c.chain.Count; i++)
            {
                ToggleGroup g = c.chain[i];
                ToggleGroup parent = i == 0 ? null : c.chain[i - 1];
                ControlLocation loc = FindSubMenuControlLocation(project, c.menu, g.subMenu);

                subInPlace[i] = loc != null && loc.owner == parent;
                if (loc != null)
                {
                    subControls[i] = loc.control;
                    if (!subInPlace[i])
                    {
                        loc.page.controls.Remove(loc.control);
                        EditorUtility.SetDirty(loc.page);
                    }
                }
            }
        }

        // Adds the missing sub-menu controls from the top group down (a parent menu exists before its child is linked).
        private static void AddChainControls(ToggleTweakProjectData project, Context c, VRCExpressionsMenu.Control[] subControls, bool[] subInPlace)
        {
            for (int i = 0; i < c.chain.Count; i++)
            {
                ToggleGroup g = c.chain[i];
                ToggleGroup parent = i == 0 ? null : c.chain[i - 1];

                if (subControls[i] == null)
                    subControls[i] = NewSubMenuControl(g);

                subControls[i].name = g.groupName;
                SyncMoreIcons(g, subControls[i]);
                subControls[i].icon = g.icon;
                subControls[i].subMenu = g.subMenu;

                if (!subInPlace[i])
                    AddToChain(project, c.menu, parent, subControls[i]);
            }
        }

        // Puts the Toggle Tweak controls of the root menu and every menu in the chain into the order of the Toggles tab.
        private static void SortChainControls(ToggleTweakProjectData project, Context c)
        {
            SortOwnerControls(project, c.menu, null);
            foreach (ToggleGroup g in c.chain)
                SortOwnerControls(project, c.menu, g);
        }

        // Why a menu cannot be the menu of this group, or null when it can.
        public static string CheckGroupMenu(ToggleTweakProjectData project, GameObject avatar, ToggleGroup group, VRCExpressionsMenu menu)
        {
            if (menu == null)
                return "A menu needs a menu file. Drag another menu file here to replace it.";
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (descriptor != null && menu == descriptor.expressionsMenu)
                return "This is the root menu of the avatar. It cannot be the menu file of a menu.";
            if (project.rootOverflowPages != null && project.rootOverflowPages.Contains(menu))
                return "This is a 'More' page of the root menu.";
            ToggleGroup other = project.groups.FirstOrDefault(g => g != null && g != group &&
                (g.subMenu == menu || (g.overflowPages != null && g.overflowPages.Contains(menu))));
            if (other != null)
                return "The menu '" + other.groupName + "' already uses this menu.";
            if (group.overflowPages != null && group.overflowPages.Count > 0)
                return "This menu has 'More' pages. Move some toggles out of it first, so it fits on one page.";
            return null;
        }

        // Uses another menu file for the group. Sub-menu controls that opened the old menu now open the new one,
        // and the group's toggles are moved into it on the next Apply. Undo works.
        public static void ReplaceGroupMenu(ToggleTweakProjectData project, GameObject avatar, ToggleGroup group, VRCExpressionsMenu menu)
        {
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            VRCExpressionsMenu old = group.subMenu;
            var touched = new List<UnityEngine.Object> { project };
            List<VRCExpressionsMenu> menus = descriptor != null && descriptor.expressionsMenu != null
                ? AllMenuAssets(project, descriptor.expressionsMenu)
                : new List<VRCExpressionsMenu>();
            touched.AddRange(menus.Cast<UnityEngine.Object>());
            Undo.RecordObjects(touched.ToArray(), "Toggle Tweak: Change Menu File");

            if (old != null)
            {
                foreach (VRCExpressionsMenu page in menus)
                {
                    if (page == null || page.controls == null)
                        continue;
                    foreach (VRCExpressionsMenu.Control control in page.controls)
                    {
                        if (control != null && control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu == old)
                        {
                            control.subMenu = menu;
                            EditorUtility.SetDirty(page);
                        }
                    }
                }
            }

            group.subMenu = menu;
            EditorUtility.SetDirty(project);
        }

        // Sorts every menu (root menu and all group menus) into the order of the Toggles tab. Undo works.
        public static void SortAllMenus(ToggleTweakProjectData project, GameObject avatar)
        {
            VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (project == null || descriptor == null || descriptor.expressionsMenu == null)
                return;

            List<VRCExpressionsMenu> menus = AllMenuAssets(project, descriptor.expressionsMenu);
            Undo.RecordObjects(menus.Cast<UnityEngine.Object>().ToArray(), "Toggle Tweak: Sort Menus");
            foreach (ToggleGroup owner in AllOwners(project))
                SortOwnerControls(project, descriptor.expressionsMenu, owner);
            SaveAssetsUnlessBatch();
        }

        // Sorts the Toggle Tweak controls of a menu (all its pages) into the order of the Toggles tab:
        // the shared order of the menu (sub-menus, toggles and presets mixed, "-->" last). The controls only swap among
        // the slots they already use, so "More" links and controls that are not Toggle Tweak's stay where they are.
        private static void SortOwnerControls(ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, ToggleGroup owner)
        {
            List<VRCExpressionsMenu> pages = GetPages(project, rootMenu, owner);
            var slots = new List<KeyValuePair<VRCExpressionsMenu, int>>();
            var controls = new List<VRCExpressionsMenu.Control>();
            // Main menu: the controls Import kept as is take part too, at their place in the creator's menu.
            var kept = new List<KeyValuePair<VRCExpressionsMenu.Control, int>>();

            foreach (VRCExpressionsMenu page in pages)
            {
                if (page.controls == null)
                    continue;
                for (int i = 0; i < page.controls.Count; i++)
                {
                    VRCExpressionsMenu.Control control = page.controls[i];
                    if (control == null || IsPageLink(project, control))
                        continue;
                    if (!IsOwnedControl(project, control))
                    {
                        KeptRootControl place = owner == null && page == rootMenu && project.keptRootControls != null
                            ? project.keptRootControls.FirstOrDefault(k => k != null && k.name == control.name) : null;
                        if (place == null)
                            continue;
                        kept.Add(new KeyValuePair<VRCExpressionsMenu.Control, int>(control, place.before));
                        slots.Add(new KeyValuePair<VRCExpressionsMenu, int>(page, i));
                        continue;
                    }
                    slots.Add(new KeyValuePair<VRCExpressionsMenu, int>(page, i));
                    controls.Add(control);
                }
            }
            if (controls.Count + kept.Count < 2)
                return;

            // Stable sort by place in the shared order; controls without a place keep their place relative to each other.
            var places = new Dictionary<string, int>();
            foreach (string id in MenuChildrenOrder(project, owner != null ? owner.Id : ""))
                if (!places.ContainsKey(id))
                    places[id] = places.Count;
            List<VRCExpressionsMenu.Control> sorted = controls
                .Select((control, index) => new { control, index, rank = ControlRank(project, control, places) })
                .OrderBy(x => x.rank)
                .ThenBy(x => x.index)
                .Select(x => x.control)
                .ToList();
            // A kept control goes after the number of Toggle Tweak entries that came before it in the creator's menu.
            foreach (KeyValuePair<VRCExpressionsMenu.Control, int> k in kept.OrderBy(k => k.Value))
            {
                int ownedSeen = 0, at = 0;
                while (at < sorted.Count && ownedSeen < k.Value)
                {
                    if (controls.Contains(sorted[at]))
                        ownedSeen++;
                    at++;
                }
                // After the other kept controls already at this place (creator order).
                while (at < sorted.Count && !controls.Contains(sorted[at]))
                    at++;
                sorted.Insert(at, k.Key);
            }

            for (int i = 0; i < slots.Count; i++)
            {
                VRCExpressionsMenu page = slots[i].Key;
                if (page.controls[slots[i].Value] == sorted[i])
                    continue;
                page.controls[slots[i].Value] = sorted[i];
                EditorUtility.SetDirty(page);
            }
        }

        // Order key of a Toggle Tweak control: its place in the shared order of the menu (places: id -> index), the "-->" menu
        // last. A control whose id is not in the menu's order (stale place) goes after the listed ones, by the old rule.
        private static long ControlRank(ToggleTweakProjectData project, VRCExpressionsMenu.Control control, Dictionary<string, int> places)
        {
            string id = ControlId(project, control);
            if (id != null && places != null && places.TryGetValue(id, out int place))
                return place;
            long legacy = ControlRankLegacy(project, control);
            return legacy >= 4000000 ? legacy : legacy + 100000;
        }

        // The id of the group, toggle (Choice card too) or preset a control belongs to, or null.
        private static string ControlId(ToggleTweakProjectData project, VRCExpressionsMenu.Control control)
        {
            if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu)
            {
                ToggleGroup group = project.groups.Find(x => x != null && x.subMenu == control.subMenu);
                if (group != null)
                    return group.Id;
                ToggleConfiguration card = project.toggles.Find(x => IsChoiceCard(x) && x.choiceMenu == control.subMenu);
                return card != null ? card.Id : null;
            }
            if (control.type == VRCExpressionsMenu.Control.ControlType.Button && control.parameter != null)
            {
                PresetConfiguration preset = project.presets.Find(x => x != null && !string.IsNullOrEmpty(x.parameterName) && x.parameterName == control.parameter.name);
                if (preset != null)
                    return preset.Id;
            }
            ToggleConfiguration toggle = FindToggleOfControl(project, control);
            return toggle != null ? toggle.Id : null;
        }

        // The rule before the shared order (sub-menus by group order, then toggles by toggle order). Kept for the "-->" menu and
        // for controls that are not in the order of their menu.
        private static long ControlRankLegacy(ToggleTweakProjectData project, VRCExpressionsMenu.Control control)
        {
            const long toggleBase = 1000000;
            if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu)
            {
                int g = project.groups.FindIndex(x => x != null && x.subMenu == control.subMenu);
                if (g >= 0)
                {
                    // The "-->" sub-menu that a full menu makes always stays at the end of its menu.
                    bool isOverflow = IsOverflowGroup(project.groups[g]);
                    return isOverflow ? toggleBase * 4 + g : g;
                }
                // The sub-menu of a Choice card is ordered like a toggle.
                int card = project.toggles.FindIndex(x => IsChoiceCard(x) && x.choiceMenu == control.subMenu);
                return card >= 0 ? toggleBase + project.ToggleRank(project.toggles[card]) : toggleBase * 3;
            }

            if (control.type == VRCExpressionsMenu.Control.ControlType.Button && control.parameter != null)
            {
                int p = project.presets.FindIndex(x => x != null && !string.IsNullOrEmpty(x.parameterName) && x.parameterName == control.parameter.name);
                if (p >= 0)
                    return toggleBase + project.PresetRank(project.presets[p]);
            }

            ToggleConfiguration toggle = FindToggleOfControl(project, control);
            int t = toggle != null ? project.toggles.IndexOf(toggle) : -1;
            return t >= 0 ? toggleBase + project.ToggleRank(toggle) : toggleBase * 3;
        }

        // The toggle that a menu control belongs to: the first toggle with the parameter of the control.
        internal static ToggleConfiguration FindToggleOfControl(ToggleTweakProjectData project, VRCExpressionsMenu.Control control)
        {
            string parameter = null;
            if (control.type == VRCExpressionsMenu.Control.ControlType.RadialPuppet ||
                control.type == VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet ||
                control.type == VRCExpressionsMenu.Control.ControlType.FourAxisPuppet)
            {
                if (control.subParameters != null && control.subParameters.Length > 0 && control.subParameters[0] != null)
                    parameter = control.subParameters[0].name;
            }
            else if (control.parameter != null)
            {
                parameter = control.parameter.name;
            }
            if (string.IsNullOrEmpty(parameter))
                return null;
            return project.toggles.FirstOrDefault(t => t != null && t.parameterName == parameter);
        }

        private static string NoMovableControlMessage(VRCExpressionsMenu rootMenu, ToggleGroup owner)
        {
            return (owner == null ? "The menu " : "The ") + OwnerLabel(rootMenu, owner) + " is full (" +
                   VRCExpressionsMenu.MAX_CONTROLS + " controls). " +
                   "Toggle Tweak cannot add a 'More' page because it never moves your own controls. " +
                   "Remove or move one of your controls, or put the toggle in another menu.";
        }
    }
}

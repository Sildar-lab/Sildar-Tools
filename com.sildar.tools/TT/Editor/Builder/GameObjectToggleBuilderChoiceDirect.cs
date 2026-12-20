using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Choice cards without a sub-menu ("Submenu" unchecked): the option buttons (value 1 and up) go straight into the
    // menu of the card's group, one slot for each button. A sub-menu from an earlier Apply is never deleted: only its
    // control is taken out of the menu, the menu file stays.
    internal static partial class GameObjectToggleBuilder
    {
        private static bool IsDirectChoiceCard(ToggleConfiguration toggle)
        {
            return IsChoiceCard(toggle) && !toggle.createSubMenu;
        }

        // Slots the toggle uses in its menu: one, or one for each option button of a Choice card without a sub-menu.
        public static int MenuSlotsOf(ToggleConfiguration toggle)
        {
            return IsDirectChoiceCard(toggle) ? Math.Max(1, CardButtonOptions(toggle).Count) : 1;
        }

        // The Toggle controls with the parameter of a card in the menus of the avatar (not in the card's own menu).
        private static List<ControlLocation> FindChoiceButtons(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, string parameterName)
        {
            var found = new List<ControlLocation>();
            if (string.IsNullOrEmpty(parameterName))
                return found;
            foreach (ToggleGroup owner in AllOwners(project))
            {
                List<VRCExpressionsMenu> pages = GetPages(project, rootMenu, owner);
                for (int i = 0; i < pages.Count; i++)
                    foreach (VRCExpressionsMenu.Control control in pages[i].controls)
                        if (ControlMatches(control, parameterName, ToggleParameterKind.Toggle))
                            found.Add(new ControlLocation { owner = owner, pageIndex = i, page = pages[i], control = control });
            }
            return found;
        }

        private static int ButtonValue(VRCExpressionsMenu.Control control)
        {
            return (int)Math.Round(control.value);
        }

        // A button that is in the right menu and belongs to an option is kept (the others go). The option is the one with
        // the same display name (same value first); only a button whose name no option has is matched by its number.
        // So after "Close number gaps" a button keeps its place and shows the option it showed before.
        private static bool KeepsButton(ToggleGroup group, ControlLocation loc, ToggleConfiguration toggle, List<int> unused, out int value)
        {
            value = 0;
            if (loc.owner != group)
                return false;
            int number = ButtonValue(loc.control);
            List<int> named = unused.Where(v => OptionDisplayName(toggle.FindChoiceOption(v)) == loc.control.name).ToList();
            if (named.Count > 0)
                value = named.Contains(number) ? number : named[0];
            else if (toggle.choiceOptions.Any(o => o != null && OptionDisplayName(o) == loc.control.name) || !unused.Contains(number))
                return false;
            else
                value = number;
            return unused.Remove(value);
        }

        // ------------------------------------------------------------ plan

        // Plan: the sub-menu control of the card goes (the file stays) and the option buttons are made. Nothing is changed.
        private static void PlanDirectChoiceButtons(
            ToggleTweakProjectData project, ToggleConfiguration toggle, Context c, string parameterName,
            MenuSim sim, MenuPlan result, ApplyPlan plan)
        {
            ControlLocation old = FindSubMenuControlLocation(project, c.menu, toggle.choiceMenu);
            if (old != null)
            {
                sim.Remove(old.owner, old.pageIndex);
                result.modify.Add("Remove the sub-menu control '" + toggle.toggleName + "' from " + OwnerLabel(c.menu, old.owner) + " (the menu file is kept)");
                result.anyChange = true;
            }

            List<int> unused = CardButtonOptions(toggle).Select(o => o.value).ToList();
            foreach (ControlLocation loc in FindChoiceButtons(project, c.menu, parameterName))
            {
                if (KeepsButton(c.group, loc, toggle, unused, out _))
                    continue;
                sim.Remove(loc.owner, loc.pageIndex);
                result.modify.Add("Remove the option button '" + loc.control.name + "' from " + OwnerLabel(c.menu, loc.owner));
                result.anyChange = true;
            }

            foreach (int value in unused)
            {
                string error = sim.Add(c.group);
                if (error != null)
                {
                    plan.errors.Add(error);
                    return;
                }
                result.anyChange = true;
            }
            if (unused.Count > 0)
                result.create.Add(ToggleTweakWindow.CountText(unused.Count, "option button", "option buttons") + " of '" + toggle.toggleName + "' in " + OwnerLabel(c.menu, c.group));
        }

        // Plan: buttons of an earlier "no sub-menu" Apply leave the menus when the card uses a sub-menu again.
        private static void PlanRemoveChoiceButtons(
            ToggleTweakProjectData project, Context c, string parameterName, MenuSim sim, MenuPlan result)
        {
            foreach (ControlLocation loc in FindChoiceButtons(project, c.menu, parameterName))
            {
                sim.Remove(loc.owner, loc.pageIndex);
                result.modify.Add("Remove the option button '" + loc.control.name + "' from " + OwnerLabel(c.menu, loc.owner) + " (the options are in the sub-menu again)");
                result.anyChange = true;
            }
        }

        // ------------------------------------------------------------ apply

        private static void FillChoiceButton(VRCExpressionsMenu.Control button, ChoiceOption option, string parameterName)
        {
            button.type = VRCExpressionsMenu.Control.ControlType.Toggle;
            button.parameter = new VRCExpressionsMenu.Control.Parameter { name = parameterName };
            button.subParameters = new VRCExpressionsMenu.Control.Parameter[0];
            button.name = OptionDisplayName(option);
            button.icon = option.icon;
            button.value = option.value;
        }

        // Takes the sub-menu control of the card out of the menus. The menu file stays.
        private static void RemoveCardSubMenuControl(ToggleTweakProjectData project, Context c, ToggleConfiguration toggle)
        {
            ControlLocation old = FindSubMenuControlLocation(project, c.menu, toggle.choiceMenu);
            if (old == null)
                return;
            old.page.controls.Remove(old.control);
            EditorUtility.SetDirty(old.page);
        }

        // Makes the option buttons in the menu of the card's group. Buttons that are in another menu or have no option go.
        private static void EnsureDirectChoiceButtons(
            ToggleTweakProjectData project, ToggleConfiguration toggle, Context c, string parameterName)
        {
            RemoveCardSubMenuControl(project, c, toggle);

            List<int> unused = CardButtonOptions(toggle).Select(o => o.value).ToList();
            foreach (ControlLocation loc in FindChoiceButtons(project, c.menu, parameterName))
            {
                if (KeepsButton(c.group, loc, toggle, unused, out int keptValue))
                {
                    FillChoiceButton(loc.control, toggle.FindChoiceOption(keptValue), parameterName);
                }
                else
                {
                    loc.page.controls.Remove(loc.control);
                }
                EditorUtility.SetDirty(loc.page);
            }

            foreach (int value in unused)
            {
                var button = new VRCExpressionsMenu.Control();
                FillChoiceButton(button, toggle.FindChoiceOption(value), parameterName);
                AddToChain(project, c.menu, c.group, button);
            }
        }

        // Takes the option buttons of an earlier "no sub-menu" Apply out of the menus.
        private static void RemoveChoiceButtons(ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, string parameterName)
        {
            foreach (ControlLocation loc in FindChoiceButtons(project, rootMenu, parameterName))
            {
                loc.page.controls.Remove(loc.control);
                EditorUtility.SetDirty(loc.page);
            }
        }

        // ------------------------------------------------------------ remove

        // Remove from avatar: plan lines for the option buttons. Nothing is changed.
        private static void PlanChoiceButtonRemoval(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, RemovalInfo info, RemovalPlan plan)
        {
            var counts = new Dictionary<VRCExpressionsMenu, int>();
            foreach (ControlLocation loc in info.choiceButtons)
            {
                plan.remove.Add("Option button '" + loc.control.name + "' in " + OwnerLabel(rootMenu, loc.owner));
                counts[loc.page] = PageCountOf(loc.page, counts) - 1;
            }
            foreach (ControlLocation loc in info.choiceButtons.GroupBy(l => l.page).Select(g => g.First()))
                PlanCleanup(project, rootMenu, loc.owner, loc.pageIndex, counts, plan.remove, plan.deleteFiles);
        }

        // Remove from avatar: the option buttons, then empty extra pages (the last page first, so the page numbers stay right).
        private static void RemoveChoiceButtonsAndCleanup(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, RemovalInfo info, List<string> deletePaths)
        {
            foreach (ControlLocation loc in info.choiceButtons.OrderByDescending(l => l.pageIndex))
                RemoveControlAndCleanup(project, rootMenu, loc, deletePaths);
        }
    }
}

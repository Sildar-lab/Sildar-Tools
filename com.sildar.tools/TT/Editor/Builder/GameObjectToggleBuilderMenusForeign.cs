using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Menu logic: controls in a menu file that Toggle Tweak did not make (foreign controls) and page links.
    internal static partial class GameObjectToggleBuilder
    {
        // A control that Toggle Tweak created: a Toggle control of one of its toggles or the
        // sub-menu control of one of its groups. Only these may be moved to another page.
        private static bool IsOwnedControl(ToggleTweakProjectData project, VRCExpressionsMenu.Control control)
        {
            if (control == null)
                return false;

            if (control.type == VRCExpressionsMenu.Control.ControlType.Toggle &&
                control.parameter != null && !string.IsNullOrEmpty(control.parameter.name))
            {
                string name = control.parameter.name;
                return project.toggles.Any(t => t != null && !string.IsNullOrEmpty(t.parameterName) && t.parameterName == name);
            }

            if (control.type == VRCExpressionsMenu.Control.ControlType.RadialPuppet &&
                control.subParameters != null && control.subParameters.Length > 0 && control.subParameters[0] != null)
            {
                string radialName = control.subParameters[0].name;
                return project.toggles.Any(t => t != null && !string.IsNullOrEmpty(t.parameterName) && t.parameterName == radialName);
            }

            if ((control.type == VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet ||
                 control.type == VRCExpressionsMenu.Control.ControlType.FourAxisPuppet) &&
                control.subParameters != null && control.subParameters.Length > 0 && control.subParameters[0] != null)
            {
                string puppetName = control.subParameters[0].name;
                return project.toggles.Any(t => t != null && IsPuppet(t) && PuppetParameterNames(t).Contains(puppetName));
            }

            if (control.type == VRCExpressionsMenu.Control.ControlType.Button &&
                control.parameter != null && !string.IsNullOrEmpty(control.parameter.name))
            {
                string buttonName = control.parameter.name;
                return project.presets.Any(p => p != null && !string.IsNullOrEmpty(p.parameterName) && p.parameterName == buttonName);
            }

            if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu != null)
                return project.groups.Any(g => g != null && g.subMenu == control.subMenu) ||
                       FindCardOfMenu(project, control.subMenu) != null;

            return false;
        }

        // Controls in the group's menu (all its pages) that Toggle Tweak did not make, without "More" links.
        // For example the controls of a pre-made menu. They use slots too.
        // group = null is the root menu: the avatar's main menu asset (needs the avatar) and its 'More' pages. Read only.
        public static int CountForeignControls(ToggleTweakProjectData project, ToggleGroup group, GameObject avatar = null)
        {
            return ListForeignControls(project, group, avatar).Count;
        }

        // One control in a menu file that Toggle Tweak did not make (see ListForeignControls). Read only.
        public sealed class ForeignControl
        {
            public VRCExpressionsMenu page;              // the menu file (page) that holds it
            public VRCExpressionsMenu.Control control;
        }

        // The same controls CountForeignControls counts, as a list (never null). Read only.
        public static List<ForeignControl> ListForeignControls(ToggleTweakProjectData project, ToggleGroup group, GameObject avatar = null)
        {
            var list = new List<ForeignControl>();
            if (project == null)
                return list;
            VRCExpressionsMenu rootMenu = null;
            if (group == null)
            {
                VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor = avatar != null ? AvatarDescriptorUtility.GetDescriptor(avatar) : null;
                rootMenu = descriptor != null ? descriptor.expressionsMenu : null;
                if (rootMenu == null)
                    return list;
            }
            else if (group.subMenu == null)
            {
                return list;
            }
            foreach (VRCExpressionsMenu page in GetPages(project, rootMenu, group))
            {
                if (page == null || page.controls == null)
                    continue;
                foreach (VRCExpressionsMenu.Control control in page.controls)
                    if (control != null && !IsPageLink(project, control) && !IsOwnedControl(project, control))
                        list.Add(new ForeignControl { page = page, control = control });
            }
            return list;
        }

        // True for a "More" control: it opens an extra page of a menu.
        private static bool IsPageLink(ToggleTweakProjectData project, VRCExpressionsMenu.Control control)
        {
            if (control == null || control.type != VRCExpressionsMenu.Control.ControlType.SubMenu || control.subMenu == null)
                return false;

            if (project.rootOverflowPages != null && project.rootOverflowPages.Contains(control.subMenu))
                return true;

            return project.groups.Any(g => g != null && g.overflowPages != null && g.overflowPages.Contains(control.subMenu)) ||
                   IsCardExtraPage(project, control.subMenu);
        }
    }
}

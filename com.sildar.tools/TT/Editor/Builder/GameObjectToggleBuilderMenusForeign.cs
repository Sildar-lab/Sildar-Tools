using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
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

        // The controls that are more than once on one menu page, as (name, how often): the same kind with the same parameter and
        // value, or the same sub-menu. The buttons of a Choice card have different values, so they do not count.
        internal static List<KeyValuePair<string, int>> DoubleControls(VRCExpressionsMenu menu)
        {
            var found = new List<KeyValuePair<string, int>>();
            if (menu == null || menu.controls == null)
                return found;
            foreach (IGrouping<string, VRCExpressionsMenu.Control> same in menu.controls.Where(c => c != null).GroupBy(SameControlKey))
                if (same.Key != null && same.Count() > 1)
                    found.Add(new KeyValuePair<string, int>(same.First().name, same.Count()));
            return found;
        }

        // What makes two controls the same one, or null for a control that opens or sets nothing.
        private static string SameControlKey(VRCExpressionsMenu.Control control)
        {
            string names = control.parameter != null ? control.parameter.name ?? "" : "";
            if (control.subParameters != null)
                foreach (VRCExpressionsMenu.Control.Parameter sub in control.subParameters)
                    names += "|" + (sub != null ? sub.name : "");
            // A sub-menu button can set a parameter too: the same menu with another value is another button.
            if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu)
                return control.subMenu != null ? "menu " + control.subMenu.GetInstanceID() + " " + control.value + " " + names.Trim('|') : null;
            return names.Trim('|').Length > 0 ? control.type + " " + control.value + " " + names : null;
        }

        // True when a component on an avatar that uses this root menu points at the menu file: an add-on (Modular Avatar, VRCFury)
        // may fill it at build, so an empty one is not removed. Reads any component: its object links, and texts with the file's
        // GUID (VRCFury keeps both). Only asked for an empty menu, so the scan is rare.
        private static bool IsMenuUsedByAddOn(VRCExpressionsMenu rootMenu, VRCExpressionsMenu menu)
        {
            if (rootMenu == null || menu == null)
                return false;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(menu));
            foreach (VRCAvatarDescriptor avatar in Object.FindObjectsOfType<VRCAvatarDescriptor>(true))
            {
                if (avatar.expressionsMenu != rootMenu)
                    continue;
                foreach (MonoBehaviour component in avatar.GetComponentsInChildren<MonoBehaviour>(true))
                    if (component != null && PointsAt(component, menu, guid))
                        return true;
            }
            return false;
        }

        internal static bool PointsAt(MonoBehaviour component, Object target, string guid)
        {
            using (var so = new SerializedObject(component))
            {
                // Links between [SerializeReference] objects can form a loop: each object is entered once.
                var entered = new HashSet<long>();
                SerializedProperty property = so.GetIterator();
                bool enter = true;
                while (property.Next(enter))
                {
                    enter = property.propertyType != SerializedPropertyType.ManagedReference || entered.Add(property.managedReferenceId);
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == target)
                        return true;
                    if (property.propertyType == SerializedPropertyType.String && !string.IsNullOrEmpty(guid) && property.stringValue.Contains(guid))
                        return true;
                }
            }
            return false;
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

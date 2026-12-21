using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Reads a menu and checks, for each control, what exists on the avatar and what is missing.
    // It only reads. Nothing is changed.
    internal static partial class MenuImportScanner
    {
        private class Ctx
        {
            public ToggleTweakProjectData project;
            public GameObject avatar;
            public VRCExpressionParameters parameters;
            public AnimatorController controller;
            // Where Import with actions reads drivers from: the avatar's FX first, then the FX of other avatars that use the
            // same menu (after Duplicate the avatar's TT_ copy has no toggle layers; the original FX still has them).
            public readonly List<AnimatorController> readFx = new List<AnimatorController>();
            // The creator's Expression Parameters from the avatar's prefab (after Duplicate the TT_ copy has none of the menu's
            // parameters). Only read for the kind, type check, saved, synced, default and size; never for the external mark.
            public VRCExpressionParameters sourceParameters;
            public VRCExpressionsMenu rootMenu;
            public readonly HashSet<VRCExpressionsMenu> visiting = new HashSet<VRCExpressionsMenu>();
            // Parameters of the Button controls found so far (a preset has one parameter and no value).
            public readonly HashSet<string> presetParameters = new HashSet<string>();
            // Menu parameters only gesture layers read (Snezha GesturesOn): left as is, never imported.
            public readonly HashSet<string> gestureOnlyParameters = new HashSet<string>();
            // Every parameter a creator's layer reads (the FX Import reads and the avatar's other playable layers). A menu
            // parameter in here with no driver Toggle Tweak can read is kept as is (a creator avatar: face and ear systems).
            public readonly HashSet<string> layerParameters = new HashSet<string>();
            // True when the avatar's FX or Expression Parameters hold face tracking (its menu controls are then kept as is).
            public bool hasFaceTracking;
            // The first control of each parameter: its name and menu. One card per parameter.
            public readonly Dictionary<string, KeyValuePair<string, VRCExpressionsMenu>> parameterOwners =
                new Dictionary<string, KeyValuePair<string, VRCExpressionsMenu>>();
            // Sub-menus already read, with the name of the control that opened them first. One Toggle Tweak menu per menu file.
            public readonly Dictionary<VRCExpressionsMenu, string> scannedMenus = new Dictionary<VRCExpressionsMenu, string>();
        }

        public static ImportScan Scan(ToggleTweakProjectData project, GameObject avatar, VRCExpressionsMenu menu, bool asRoot = false)
        {
            var scan = new ImportScan();
            var c = new Ctx { project = project, avatar = avatar };

            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (descriptor != null)
            {
                c.parameters = descriptor.expressionParameters;
                c.rootMenu = descriptor.expressionsMenu;
                c.controller = AvatarDescriptorUtility.GetFxController(descriptor, false);
                foreach (VRCAvatarDescriptor.CustomAnimLayer layer in (descriptor.baseAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0])
                             .Concat(descriptor.specialAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0]))
                    if (layer.animatorController is AnimatorController playable && playable != c.controller)
                        for (int i = 0; i < playable.layers.Length; i++)
                            c.layerParameters.UnionWith(AvatarPartKinds.LayerParameters(playable, i));
            }

            if (c.parameters == null)
                scan.problems.Add("The avatar has no Expression Parameters asset. Parameters cannot be checked.");

            if (c.controller != null)
                c.readFx.Add(c.controller);
            foreach (VRCAvatarDescriptor other in AvatarDescriptorUtility.SceneAvatars())
            {
                if (other == null || other.gameObject == avatar || !MenuReaches(other.expressionsMenu, menu, 0))
                    continue;
                AnimatorController fx = AvatarDescriptorUtility.GetFxController(other, false);
                if (fx != null && !c.readFx.Contains(fx))
                    c.readFx.Add(fx);
            }

            // Then the avatar's prefab, when its menu holds this menu (the only copy of the avatar was duplicated in place).
            VRCAvatarDescriptor source = AvatarCopies.PrefabSourceDescriptor(avatar);
            if (source != null && MenuReaches(source.expressionsMenu, menu, 0))
            {
                AnimatorController fx = AvatarDescriptorUtility.GetFxController(source, false);
                if (fx != null && !c.readFx.Contains(fx))
                    c.readFx.Add(fx);
                if (source.expressionParameters != c.parameters)
                    c.sourceParameters = source.expressionParameters;
            }

            FindHandsOffParameters(c, menu);

            // The old main menu (after Duplicate) is read as the main menu, not as one sub-menu. Also when it is dropped later:
            // a menu that is the main menu of another avatar in the scene (dcain: TT_<avatar> Menu/<avatar> Menu/... was one level too many).
            if (!asRoot && menu != null && menu != c.rootMenu &&
                AvatarDescriptorUtility.SceneAvatars().Any(o => o != null && o.gameObject != avatar && o.expressionsMenu == menu))
                asRoot = true;
            if (asRoot && menu != null)
                c.rootMenu = menu;
            scan.isAvatarRoot = menu == c.rootMenu;

            var container = new ImportItem
            {
                type = ImportItemType.Group,
                name = menu.name,
                vrcType = "SubMenu",
                result = "Sub-menu -> Menu",
                subMenu = menu,
                status = ImportStatus.Complete
            };
            scan.container = container;

            if (!scan.isAvatarRoot)
                DescribeContainer(c, container);

            c.visiting.Add(menu);
            ScanMenu(c, menu, container, scan.isAvatarRoot ? 0 : 1, !scan.isAvatarRoot);
            return scan;
        }

        // Gesture-only menu parameters and whether face tracking is on the avatar (AvatarPartKinds), read from every FX Import reads.
        private static void FindHandsOffParameters(Ctx c, VRCExpressionsMenu menu)
        {
            HashSet<string> menuParameters = AvatarPartKinds.MenuParameters(menu);
            var gesture = new HashSet<string>();
            var other = new HashSet<string>();
            foreach (AnimatorController fx in c.readFx)
            {
                for (int i = 0; i < fx.layers.Length; i++)
                {
                    AvatarPartKind kind = AvatarPartKinds.LayerKind(fx, i, menuParameters);
                    HashSet<string> used = AvatarPartKinds.LayerParameters(fx, i);
                    c.layerParameters.UnionWith(used);
                    if (kind == AvatarPartKind.Gestures)
                        gesture.UnionWith(used);
                    else if (kind != AvatarPartKind.Base && kind != AvatarPartKind.Vrchat)
                        other.UnionWith(used);
                    if (kind == AvatarPartKind.FaceTracking && fx == c.controller)
                        c.hasFaceTracking = true;
                }
            }
            foreach (string p in gesture)
                if (menuParameters.Contains(p) && !other.Contains(p) && !AvatarPartKinds.IsGestureParameter(p))
                    c.gestureOnlyParameters.Add(p);
            if (c.parameters != null && c.parameters.parameters != null &&
                c.parameters.parameters.Any(p => p != null && AvatarPartKinds.IsFaceTrackingParameter(p.name)))
                c.hasFaceTracking = true;
        }

        // For a dropped sub-menu: its name, and whether the avatar menu already has a control for it.
        private static void DescribeContainer(Ctx c, ImportItem container)
        {
            if (IsCardMenu(c.project, container.subMenu))
            {
                container.status = ImportStatus.AlreadyInTool;
                container.include = false;
                container.reason = "This menu is already a Choice card in Toggle Tweak.";
                return;
            }

            if (c.project.groups.Any(g => g != null && (g.subMenu == container.subMenu || g.importedFromMenu == container.subMenu)))
            {
                container.status = ImportStatus.AlreadyInTool;
                container.include = false;
                container.reason = "This menu is already in Toggle Tweak.";
                return;
            }

            VRCExpressionsMenu parent = null;
            VRCExpressionsMenu.Control control = null;
            bool inAvatarMenu = c.rootMenu != null &&
                                FindReference(c.rootMenu, container.subMenu, new HashSet<VRCExpressionsMenu>(), out parent, out control);

            if (!inAvatarMenu)
            {
                container.missing.Add("This menu is not in the avatar menu yet. Apply will add a sub-menu control for this menu in the root menu.");
            }
            else
            {
                container.name = string.IsNullOrEmpty(control.name) ? container.name : control.name;
                container.icon = control.icon;
                container.found.Add("Sub-menu control in '" + parent.name + "'");
                if (parent != c.rootMenu)
                    container.missing.Add("The control is inside '" + parent.name + "', which is not a Toggle Tweak menu. " +
                                          "Apply will add a second sub-menu control in the root menu.");
            }

            container.status = container.missing.Count == 0 ? ImportStatus.Complete : ImportStatus.Missing;
        }

        private static bool FindReference(
            VRCExpressionsMenu from, VRCExpressionsMenu target, HashSet<VRCExpressionsMenu> seen,
            out VRCExpressionsMenu parent, out VRCExpressionsMenu.Control control)
        {
            parent = null;
            control = null;
            if (from == null || from.controls == null || !seen.Add(from))
                return false;

            foreach (VRCExpressionsMenu.Control ctrl in from.controls)
            {
                if (ctrl != null && ctrl.type == VRCExpressionsMenu.Control.ControlType.SubMenu && ctrl.subMenu == target)
                {
                    parent = from;
                    control = ctrl;
                    return true;
                }
            }

            foreach (VRCExpressionsMenu.Control ctrl in from.controls)
            {
                if (ctrl != null && ctrl.type == VRCExpressionsMenu.Control.ControlType.SubMenu && ctrl.subMenu != null &&
                    FindReference(ctrl.subMenu, target, seen, out parent, out control))
                    return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ menus

        // depth = number of groups above this menu. "More" pages are read as part of the same menu.
        private static void ScanMenu(Ctx c, VRCExpressionsMenu menu, ImportItem owner, int depth, bool ownerIsGroup)
        {
            var pages = new List<VRCExpressionsMenu> { menu };

            // A parameter used by two or more Toggle controls of this menu is an Int choice list,
            // also when the parameter does not exist yet.
            var sharedParameters = new HashSet<string>();
            if (menu.controls != null)
            {
                sharedParameters = new HashSet<string>(menu.controls
                    .Where(ctrl => ctrl != null && ctrl.type == VRCExpressionsMenu.Control.ControlType.Toggle &&
                                   ctrl.parameter != null && !string.IsNullOrEmpty(ctrl.parameter.name))
                    .GroupBy(ctrl => ctrl.parameter.name)
                    .Where(g => g.Count() > 1)
                    .Select(g => g.Key));
            }

            for (int p = 0; p < pages.Count; p++)
            {
                if (pages[p].controls == null)
                    continue;

                foreach (VRCExpressionsMenu.Control control in pages[p].controls)
                {
                    if (control == null)
                        continue;

                    if (IsMoreLink(c, control))
                    {
                        VRCExpressionsMenu page = control.subMenu;
                        if (!pages.Contains(page) && !c.visiting.Contains(page))
                        {
                            pages.Add(page);
                            c.visiting.Add(page);
                            owner.overflowPages.Add(page);
                        }
                        continue;
                    }

                    ImportItem childItem = TypeOf(control) == VRCExpressionsMenu.Control.ControlType.SubMenu
                        ? ScanSubMenu(c, control, depth)
                        : ScanParameterControl(c, control, sharedParameters, menu);
                    childItem.source = control;
                    childItem.vrcType = TypeOf(control).ToString();
                    owner.children.Add(childItem);
                }
            }

            ResolveChoiceList(c, owner, ownerIsGroup);
        }

        private static bool IsMoreLink(Ctx c, VRCExpressionsMenu.Control control)
        {
            if (control.type != VRCExpressionsMenu.Control.ControlType.SubMenu || control.subMenu == null)
                return false;

            if (c.project.rootOverflowPages != null && c.project.rootOverflowPages.Contains(control.subMenu))
                return true;

            return string.Equals(control.name, "More", StringComparison.OrdinalIgnoreCase);
        }

        // A control whose type value was never set (0, for example a control added to an empty list in the inspector)
        // is not a defined ControlType. The VRChat inspector shows it as the first type, Button, so it is read as a Button.
        private static VRCExpressionsMenu.Control.ControlType TypeOf(VRCExpressionsMenu.Control control)
        {
            return (int)control.type == 0 ? VRCExpressionsMenu.Control.ControlType.Button : control.type;
        }

        private static string NameOf(VRCExpressionsMenu.Control control)
        {
            // A name of spaces only (a spacer control) is no name either: a menu named "  " would block Apply all.
            return string.IsNullOrWhiteSpace(control.name) ? "(no name)" : control.name;
        }

        private static ImportItem ScanSubMenu(Ctx c, VRCExpressionsMenu.Control control, int depth)
        {
            var item = new ImportItem
            {
                type = ImportItemType.Group,
                name = NameOf(control),
                icon = control.icon,
                vrcType = "SubMenu",
                result = "Sub-menu -> Menu",
                subMenu = control.subMenu,
                status = ImportStatus.Complete
            };

            if (control.subMenu == null)
                return Unsupported(item, "The control has no menu assigned.");

            // A menu of face tracking controls: Toggle Tweak never changes face tracking.
            if (AvatarPartKinds.IsFaceTrackingControl(control))
                return LeftAsIs(c, item, "Face tracking", c.hasFaceTracking);

            if (IsCardMenu(c.project, control.subMenu))
            {
                item.status = ImportStatus.AlreadyInTool;
                item.include = false;
                item.reason = "This sub-menu is already a Choice card in Toggle Tweak.";
                return item;
            }

            if (c.project.groups.Any(g => g != null && (g.subMenu == control.subMenu || g.importedFromMenu == control.subMenu)))
            {
                item.status = ImportStatus.AlreadyInTool;
                item.include = false;
                item.reason = "This sub-menu is already in Toggle Tweak.";
                return item;
            }

            if (depth + 1 > GameObjectToggleBuilder.MaxGroupDepth)
                return Unsupported(item, "It is nested more than " + GameObjectToggleBuilder.MaxGroupDepth + " levels deep.");

            if (c.visiting.Contains(control.subMenu))
                return Unsupported(item, "This menu is inside itself.");

            // The same menu file opened from a second place (Snezha: !style_top from two menus): one Toggle Tweak menu.
            // This control stays in the menu copy and opens the copy of that menu.
            if (c.scannedMenus.TryGetValue(control.subMenu, out string firstControl))
            {
                item.keepInCopy = true;
                item.keptAsIs = true;
                return Unsupported(item, "The same menu as '" + firstControl + "': one Toggle Tweak menu for both. This control stays in the menu copy and opens it.");
            }
            c.scannedMenus[control.subMenu] = item.name;

            item.found.Add("Sub-menu control");
            c.visiting.Add(control.subMenu);
            ScanMenu(c, control.subMenu, item, depth + 1, true);
            c.visiting.Remove(control.subMenu);

            // A menu with nothing Toggle Tweak can import (an add-on's own menu, for example GoGo Loco, merged by Modular Avatar at
            // upload): left out and kept in the menu copy, so it still opens there. Without this it came in as a Toggle Tweak
            // menu with no toggles, and Apply all stopped on its unnamed menus.
            // A menu with no control at all stays as before: it can be a place for items another add-on moves in at upload.
            if (item.children.Count > 0 && !HasImportableContent(item))
            {
                item.keepInCopy = true;
                item.keptAsIs = true;
                return Unsupported(item, "No toggles, sliders or buttons Toggle Tweak can import in this menu: left out. It stays in the menu copy and opens as before.");
            }
            return item;
        }

        // True when the menu holds, at any depth, an item Toggle Tweak can import (ticked or not: the tick is a default) or already has.
        private static bool HasImportableContent(ImportItem menu)
        {
            foreach (ImportItem child in menu.children)
            {
                if (child.status == ImportStatus.AlreadyInTool)
                    return true;
                if (child.type == ImportItemType.Group ? HasImportableContent(child) : child.Importable)
                    return true;
            }
            return false;
        }

        // Face tracking and gesture controls: never imported. Kept in the menu copy when the avatar still has what they drive.
        private static ImportItem LeftAsIs(Ctx c, ImportItem item, string what, bool keep)
        {
            item.keepInCopy = keep;
            item.keptAsIs = keep;
            return Unsupported(item, what + ": left as is" + (keep ? " in the menu copy" : " (not on the avatar's copies, so not in the menu copy)") +
                                     ". Toggle Tweak never changes it.");
        }

        private static ImportItem Unsupported(ImportItem item, string reason)
        {
            item.status = ImportStatus.Unsupported;
            item.include = false;
            item.reason = reason;
            return item;
        }

        // True when the menu is the menu (or an extra page) of a Choice card that Toggle Tweak already has.
        private static bool IsCardMenu(ToggleTweakProjectData project, VRCExpressionsMenu menu)
        {
            if (menu == null)
                return false;
            return project.toggles.Any(t => t != null && t.kind == ToggleKind.Choice &&
                                            (t.choiceMenu == menu || t.importedFromMenu == menu || (t.choiceMenuPages != null && t.choiceMenuPages.Contains(menu))));
        }

        // Option buttons of one Int parameter become a Choice card. A menu that holds only them becomes the card menu;
        // in any other menu each Int parameter becomes a card without a sub-menu and the other controls stay.
        private static void ResolveChoiceList(Ctx c, ImportItem owner, bool ownerIsGroup)
        {
            List<ImportItem> options = owner.children
                .Where(i => i.type == ImportItemType.ChoiceOption && i.status != ImportStatus.Unsupported &&
                            i.status != ImportStatus.AlreadyInTool)
                .ToList();
            if (options.Count == 0)
                return;

            string parameter = options[0].parameterName;
            bool onlyOptions = ownerIsGroup && owner.children.All(i =>
                (i.status == ImportStatus.Unsupported && !i.keepInCopy) ||
                (i.type == ImportItemType.ChoiceOption && i.parameterName == parameter));
            if (!onlyOptions)
            {
                foreach (IGrouping<string, ImportItem> set in options.GroupBy(o => o.parameterName).ToList())
                    AddDirectCard(c, owner, set.Key, set.ToList());
                return;
            }

            var valid = new List<ImportItem>();
            var usedValues = new HashSet<int>();
            foreach (ImportItem option in options)
            {
                if (!usedValues.Add(option.choiceValue))
                    Unsupported(option, "Another control of this menu already uses the value " + option.choiceValue + ".");
                else
                    valid.Add(option);
            }

            if (valid.Count == 0)
                return;

            FillCard(c, owner, owner, parameter, valid);
            owner.result = "Sub-menu -> Choice card (" + ToggleTweakWindow.CountText(valid.Count, "option", "options") + ")" +
                           (owner.parameterExternal ? "; parameter exists in the avatar: marked external" : "");
        }

        // Makes `card` the Choice card of these option buttons. The buttons leave the menu list of `holder`.
        private static void FillCard(Ctx c, ImportItem card, ImportItem holder, string parameter, List<ImportItem> valid)
        {
            card.type = ImportItemType.ChoiceCard;
            card.kind = ToggleParameterKind.ChoiceCard;
            card.parameterName = parameter;
            card.saved = valid[0].saved;
            card.synced = valid[0].synced;
            card.bitWidth = valid[0].bitWidth;
            card.defaultValue = valid[0].defaultValue;
            foreach (ImportItem option in valid)
            {
                card.options.Add(new ImportChoiceOption { value = option.choiceValue, name = option.name, icon = option.icon });
                card.optionItems.Add(option);
                holder.children.Remove(option);
            }

            card.found.Add(ToggleTweakWindow.CountText(valid.Count, "option button", "option buttons") + " on the Int parameter '" + parameter + "'");
            AddParameterWarnings(c, card, parameter);
            ReadActions(c, card);

            // The creator's layer drives more values than the menu has buttons for (the test avatar's Steppies 2.0: button 1, states 1-6,
            // set by contacts or parameter drivers). Apply keeps that layer for those values, so both run.
            if (card.driver != null && card.driver.options.Count > 0)
            {
                var covered = new HashSet<int>(card.options.Select(o => o.value)) { 0 };
                List<int> extra = card.driver.options.Keys.Where(v => !covered.Contains(v)).OrderBy(v => v).ToList();
                if (extra.Count > 0)
                    card.warnings.Add("The creator's layer also has value" + (extra.Count == 1 ? " " : "s ") +
                                      string.Join(", ", extra.Select(v => v.ToString()).ToArray()) + " with no menu button (set by a contact, " +
                                      "a parameter driver or another menu). Apply keeps the creator's layer for them, so both layers run. " +
                                      "Add options with these values to the card if you want Toggle Tweak to own them.");
            }

            if (card.status == ImportStatus.Complete || card.status == ImportStatus.Missing)
                card.status = card.missing.Count == 0 ? ImportStatus.Complete : ImportStatus.Missing;
        }

        // A menu that also holds other controls (or the main menu) keeps them. The option buttons of one Int parameter
        // become a Choice card without a sub-menu: the buttons stay in this menu.
        private static void AddDirectCard(Ctx c, ImportItem owner, string parameter, List<ImportItem> options)
        {
            var valid = new List<ImportItem>();
            var usedValues = new HashSet<int>();
            foreach (ImportItem option in options)
            {
                if (!usedValues.Add(option.choiceValue))
                    Unsupported(option, "Another control of this menu already uses the value " + option.choiceValue + ".");
                else
                    valid.Add(option);
            }

            if (valid.Count == 0)
                return;

            var card = new ImportItem { name = parameter, vrcType = "Toggle", createSubMenu = false, status = ImportStatus.Complete };
            owner.children.Insert(owner.children.IndexOf(valid[0]), card);
            FillCard(c, card, owner, parameter, valid);
            card.result = "Toggle (Int) -> Choice card without sub-menu (" + ToggleTweakWindow.CountText(valid.Count, "option", "options") + ")" +
                          (card.parameterExternal ? "; parameter exists in the avatar: marked external" : "");
        }

        // ------------------------------------------------------------- controls

        private static ImportItem ScanParameterControl(
            Ctx c, VRCExpressionsMenu.Control control, HashSet<string> sharedParameters, VRCExpressionsMenu menu)
        {
            VRCExpressionsMenu.Control.ControlType controlType = TypeOf(control);
            var item = new ImportItem { name = NameOf(control), icon = control.icon, vrcType = controlType.ToString() };

            string parameter;
            ToggleParameterKind kind;

            if (controlType == VRCExpressionsMenu.Control.ControlType.RadialPuppet)
            {
                parameter = control.subParameters != null && control.subParameters.Length > 0 && control.subParameters[0] != null
                    ? control.subParameters[0].name
                    : "";
                kind = ToggleParameterKind.Slider;
                item.type = ImportItemType.Slider;
            }
            else if (controlType == VRCExpressionsMenu.Control.ControlType.Toggle)
            {
                parameter = control.parameter != null ? control.parameter.name : "";
                kind = GuessKind(c, parameter, control.value, sharedParameters.Contains(parameter ?? ""));
                item.type = kind == ToggleParameterKind.Choice ? ImportItemType.ChoiceOption : ImportItemType.Toggle;
            }
            else if (controlType == VRCExpressionsMenu.Control.ControlType.Button)
            {
                return ScanButton(c, control, item, menu);
            }
            else if (controlType == VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet ||
                     controlType == VRCExpressionsMenu.Control.ControlType.FourAxisPuppet)
            {
                return ScanPuppetControl(c, control, item, controlType, menu);
            }
            else
            {
                // Any other control type: no Toggle Tweak kind. The control stays in the menu copy as it is.
                item.keepInCopy = true;
                item.keptAsIs = true;
                return Unsupported(item, controlType + ": Toggle Tweak has no kind for it. Kept as is in the menu copy.");
            }

            item.kind = kind;
            item.parameterName = parameter;
            if (string.IsNullOrEmpty(parameter))
                return Unsupported(item, "The control has no parameter.");

            if (MenuParameterCheck.IsBuiltIn(parameter))
            {
                item.keepInCopy = true;
                return Unsupported(item, "Built-in parameter '" + parameter + "': not imported, kept as is in the menu copy.");
            }

            if (AvatarPartKinds.IsFaceTrackingParameter(parameter))
                return LeftAsIs(c, item, "Face tracking", c.hasFaceTracking);
            if (c.gestureOnlyParameters.Contains(parameter))
                return LeftAsIs(c, item, "Gestures", true);

            VRCExpressionParameters.Parameter expr = FindExpression(c, parameter);
            bool exprFromSource = false;
            if (expr == null)
            {
                expr = FindSourceExpression(c, parameter);
                exprFromSource = expr != null;
            }

            // The type of an existing Expression Parameter must fit the control.
            VRCExpressionParameters.ValueType expectedExpr = ExpectedExpressionType(kind);
            if (expr != null && expr.valueType != expectedExpr)
                return Unsupported(item, "The Expression Parameter '" + parameter + "' is " + expr.valueType + ", but this control needs " + expectedExpr + ".");

            if (kind == ToggleParameterKind.Choice)
            {
                int value = Mathf.RoundToInt(control.value);
                // Value 0 is the card's default state; its button is kept (the card gets a value-0 button).
                if (value < 0 || !Mathf.Approximately(control.value, value))
                    return Unsupported(item, "Choice values must be whole numbers from 0 (this control uses " + control.value + ").");
                item.choiceValue = value;
            }

            if (kind == ToggleParameterKind.Choice &&
                c.project.toggles.Any(t => t != null && t.kind == ToggleKind.Choice && t.parameterName == parameter))
            {
                item.status = ImportStatus.AlreadyInTool;
                item.include = false;
                item.reason = "This control is already an option of a Choice card in Toggle Tweak.";
                return item;
            }

            if (c.project.toggles.Any(t => t != null && t.parameterName == parameter))
            {
                item.status = ImportStatus.AlreadyInTool;
                item.include = false;
                item.reason = "This control is already a toggle in Toggle Tweak.";
                return item;
            }

            // One card per parameter. The same parameter again in another menu (Snezha: '.bra V' in !wear_under and !wear_top)
            // is a second button for the first card: it stays in the menu copy. Choice options share it only inside one menu.
            if (c.parameterOwners.TryGetValue(parameter, out KeyValuePair<string, VRCExpressionsMenu> owner) &&
                (kind != ToggleParameterKind.Choice || owner.Value != menu))
            {
                item.keepInCopy = true;
                item.keptAsIs = true;
                return Unsupported(item, "Same parameter as '" + owner.Key + "' in '" + (owner.Value != null ? owner.Value.name : "") +
                                         "': one card for both. This button stays in the menu copy and works with that card.");
            }
            c.parameterOwners[parameter] = new KeyValuePair<string, VRCExpressionsMenu>(item.name, menu);

            item.found.Add("Menu control");

            // Saved, Synced, default value and size are copied from the Expression Parameter, when it exists.
            if (expr != null)
            {
                item.found.Add("Expression parameter (" + expr.valueType + ", " + (expr.saved ? "saved" : "not saved") + ")" +
                               (exprFromSource ? " in the prefab's '" + c.sourceParameters.name + "'" : ""));
                if (exprFromSource)
                    item.notes.Add("The parameter '" + parameter + "' is not in the avatar parameters yet. Apply creates it.");
                item.saved = expr.saved;
                item.synced = expr.networkSynced;
                item.defaultValue = expr.defaultValue;
                item.bitWidth = expr.GetBitWidthByType();
                float? lerp = expr.GetCustomLerpDuration();
                item.lerpDuration = lerp.HasValue ? lerp.Value : 0f;
            }
            else
            {
                item.notes.Add("The parameter '" + parameter + "' is not in the avatar parameters yet. Apply creates it.");
            }

            // An option of a Choice card gets its warnings (and the external mark) from the card.
            if (kind != ToggleParameterKind.Choice)
                AddParameterWarnings(c, item, parameter);

            string baseText = kind == ToggleParameterKind.Slider ? "RadialPuppet -> Radial (Float)"
                : kind == ToggleParameterKind.Choice ? "Toggle (Int) -> Choice option " + item.choiceValue
                : "Toggle -> Toggle (Bool)";
            item.result = baseText + (item.parameterExternal ? "; parameter exists in the avatar: marked external" : "");

            item.status = ImportStatus.Complete;
            if (kind != ToggleParameterKind.Choice)
                ReadActions(c, item);
            return item;
        }

        // ------------------------------------------------------------- actions from the FX

        // A control kept as is gets no card, so Apply never adds its parameter: the "Apply creates it" note of a missing parameter
        // would be wrong. It says instead that the control does nothing in game until the parameter is added.
        private static void KeptParameterNote(ImportItem item)
        {
            string missing = "The parameter '" + item.parameterName + "' is not in the avatar parameters yet.";
            if (item.notes.RemoveAll(n => n.StartsWith(missing, StringComparison.Ordinal)) > 0)
                item.notes.Add("The parameter '" + item.parameterName + "' is not in the avatar parameters, and a control kept as is " +
                               "does not get it from Apply: it does nothing in game until you add it in the Parameters tab.");
        }

        // Import with actions: the driver of the parameter, the rows from its clips and the curves kept as clip only.
        private static void ReadActions(Ctx c, ImportItem item)
        {
            string note = null;
            foreach (AnimatorController fx in c.readFx)
            {
                item.driver = item.type == ImportItemType.Puppet
                    ? FxImportReader.FindPuppet(fx, item.puppetParameters, out string fxNote)
                    : FxImportReader.Find(fx, item.parameterName, item.type, out fxNote,
                        item.source != null && item.type == ImportItemType.Toggle ? item.source.value : 1f);
                note = note ?? fxNote;
                if (item.driver == null)
                    continue;
                item.driverInAvatarFx = fx == c.controller;
                if (!item.driverInAvatarFx)
                    item.found.Add("actions read from '" + fx.name + "'");
                break;
            }
            bool layerUses = item.type == ImportItemType.Puppet
                ? item.puppetParameters.Any(c.layerParameters.Contains)
                : c.layerParameters.Contains(item.parameterName);
            if (item.driver == null && layerUses)
            {
                // The creator's layers use it in a way Toggle Tweak can't read: an empty card would only fail on Apply.
                item.keepInCopy = true;
                item.keptAsIs = true;
                Unsupported(item, "The creator's layers use '" + item.parameterName + "' in a way Toggle Tweak can't read" +
                                  (note != null ? " (" + note.TrimEnd('.') + ")" : "") + ": not imported, kept as is in the menu copy (it keeps working).");
                KeptParameterNote(item);
                return;
            }
            if (item.driver == null)
            {
                item.notes.Add("No actions found in the FX" + (note != null ? ": " + note : ".") + " Add the actions by hand.");
                return;
            }

            if (item.type == ImportItemType.ChoiceCard || item.type == ImportItemType.Puppet)
                item.importRows.AddRange(ClipImport.ChoiceRows(item.driver.options, Mathf.RoundToInt(item.defaultValue), c.avatar, item.keptCurves,
                    item.driver.writeDefaults));
            else
                item.importRows.AddRange(ClipImport.Rows(item.driver.on, item.driver.off, c.avatar, item.keptCurves, item.type == ImportItemType.Slider));

            // A puppet blends its rows: a GameObject, Component or material swap has no value between positions. It stays in the clips.
            if (item.type == ImportItemType.Puppet)
                foreach (ToggleAction row in item.importRows.ToArray())
                    if (row.actionType == ToggleActionType.GameObject || row.actionType == ToggleActionType.Component ||
                        row.actionType == ToggleActionType.MaterialSwap)
                    {
                        item.importRows.Remove(row);
                        item.keptCurves.Add(GameObjectToggleBuilder.DescribeAction(row, c.avatar) + " (a puppet blends its values: kept in the clip)");
                    }

            // A Toggle / Radial whose layer gives no row (it may only trigger other layers or drive parameters): an empty card
            // would take the layer over on Apply and stop it. Kept as is, like an unreadable layer (Sildar, 2026-12-03).
            if (item.NoActions && (item.type == ImportItemType.Toggle || item.type == ImportItemType.Slider))
            {
                item.keepInCopy = true;
                item.keptAsIs = true;
                Unsupported(item, "The FX layer '" + item.driver.layer + "' uses '" + item.parameterName + "' but changes nothing Toggle Tweak can show " +
                                  "as a row (it may only trigger other layers): not imported, kept as is in the menu copy (it keeps working).");
                KeptParameterNote(item);
                return;
            }

            item.found.Add(ToggleTweakWindow.CountText(item.importRows.Count, "action row", "action rows") + " from the FX");
            if (item.NoActions)
                item.notes.Add("The FX clips of '" + item.driver.layer + "' set what the scene already shows: no action row. " +
                               "Add the actions by hand.");
            if (item.driver.middle.Count > 0)
                item.found.Add(ToggleTweakWindow.CountText(item.driver.middle.Count, "middle step", "middle steps") + " from the creator's clips");
            if (item.keptCurves.Count > 0)
                item.notes.Add("Kept in the copied clip (no row for it): " + string.Join(", ", item.keptCurves.ToArray()));
            if (item.driver.shared)
                item.notes.Add("The creator's layer '" + item.driver.layer + "' also holds other toggles. In Toggle Tweak each gets its own layer, " +
                               "so turning this on no longer turns the others off.");

            // The creator's driver is in the avatar's FX: Apply takes it over (not "a second layer").
            if (item.driverInAvatarFx)
            {
                item.warnings.RemoveAll(w => w.StartsWith("The FX layer '", System.StringComparison.Ordinal));
                // In a TT_ copy the card takes the parameter over too: it is not external.
                if (GameObjectToggleBuilder.IsTtCopy(c.controller) && item.parameterExternal)
                {
                    item.parameterExternal = false;
                    int cut = item.result != null ? item.result.IndexOf("; parameter exists", System.StringComparison.Ordinal) : -1;
                    if (cut >= 0)
                        item.result = item.result.Substring(0, cut);
                }
                item.notes.Add(GameObjectToggleBuilder.IsTtCopy(c.controller)
                    ? "Apply removes the creator's driver for it from '" + c.controller.name + "' (a backup goes to Trash)."
                    : "The FX is not a TT_ copy: press Make TT copies first, or the creator's driver keeps running too.");
            }
        }

        internal static bool MenuReaches(VRCExpressionsMenu from, VRCExpressionsMenu target, int depth)
        {
            if (from == null || depth > 8)
                return false;
            if (from == target)
                return true;
            if (from.controls == null)
                return false;
            foreach (VRCExpressionsMenu.Control control in from.controls)
                if (control != null && control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu != null &&
                    MenuReaches(control.subMenu, target, depth + 1))
                    return true;
            return false;
        }

        // A VRC Button becomes a Toggle Tweak preset (name, icon, parameter). The rows stay empty.
        private static ImportItem ScanButton(Ctx c, VRCExpressionsMenu.Control control, ImportItem item, VRCExpressionsMenu menu)
        {
            string parameter = control.parameter != null ? control.parameter.name : "";
            item.type = ImportItemType.Preset;
            item.parameterName = parameter;
            item.buttonValue = control.value;

            if (string.IsNullOrEmpty(parameter))
            {
                item.keepInCopy = true;
                return Unsupported(item, "The Button has no parameter: not imported, kept as is in the menu copy.");
            }

            if (MenuParameterCheck.IsBuiltIn(parameter))
            {
                item.keepInCopy = true;
                return Unsupported(item, "Built-in parameter '" + parameter + "': not imported, kept as is in the menu copy.");
            }

            // Bool, Int and Float parameters are all imported as a preset. The parameter may not exist yet.
            VRCExpressionParameters.Parameter expr = FindExpression(c, parameter);

            // Already a preset: the same parameter, or the same name in the same group.
            string groupId = FindGroupId(c, menu);
            if (c.project.presets.Any(pr => pr != null &&
                    ((!string.IsNullOrEmpty(pr.parameterName) && pr.parameterName == parameter) ||
                     (groupId != null && pr.groupId == groupId && pr.presetName == item.name))))
            {
                item.status = ImportStatus.AlreadyInTool;
                item.include = false;
                item.reason = "This Button is already a preset in Toggle Tweak.";
                return item;
            }

            // A Button that drives a creator's layer (a creator avatar 'Tracking Recovery'): a preset would have no rows.
            if (c.layerParameters.Contains(parameter))
            {
                item.keepInCopy = true;
                item.keptAsIs = true;
                return Unsupported(item, "The creator's layers use '" + parameter + "': not imported, kept as is in the menu copy (it keeps working).");
            }

            if (!c.presetParameters.Add(parameter))
                return Unsupported(item, "Another Button already uses the parameter '" + parameter + "', so this Button is not imported.");

            item.found.Add("Menu control");
            if (expr != null)
                item.found.Add("Expression parameter (" + expr.valueType + ")");
            else
                item.notes.Add("The parameter '" + parameter + "' is not in the avatar parameters yet. The typed name is kept.");

            if (!Mathf.Approximately(control.value, 1f))
                item.warnings.Add("Value " + control.value + " is not stored. A preset has no value.");

            bool exists = IsExternalParameter(c, parameter);
            item.result = "Button -> Preset" + (exists
                ? "; parameter exists in the avatar: name kept (presets have no external mark)"
                : "");
            item.status = ImportStatus.Complete;
            return item;
        }

        // The Toggle Tweak group id of a menu: empty for the main menu, null when the menu is not a group yet.
        private static string FindGroupId(Ctx c, VRCExpressionsMenu menu)
        {
            if (menu == c.rootMenu)
                return "";
            ToggleGroup group = c.project.groups.FirstOrDefault(grp => grp != null &&
                (grp.subMenu == menu || grp.importedFromMenu == menu || (grp.overflowPages != null && grp.overflowPages.Contains(menu))));
            return group != null ? group.Id : null;
        }

        // True when the parameter exists in the Expression Parameters or the FX controller and no Toggle Tweak item owns it.
        private static bool IsExternalParameter(Ctx c, string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;
            if (c.project.toggles.Any(t => t != null && t.parameterName == name) ||
                c.project.presets.Any(pr => pr != null && pr.parameterName == name))
                return false;
            if (FindExpression(c, name) != null)
                return true;
            return c.controller != null && c.controller.parameters.Any(pm => pm.name == name);
        }

        // Only the Expression Parameter type is used to guess the kind. FX layers and clips are never read for this.
        private static ToggleParameterKind GuessKind(Ctx c, string parameter, float value, bool usedByMany)
        {
            VRCExpressionParameters.Parameter expr = FindExpression(c, parameter) ?? FindSourceExpression(c, parameter);
            if (expr != null)
                return expr.valueType == VRCExpressionParameters.ValueType.Int ? ToggleParameterKind.Choice : ToggleParameterKind.Toggle;

            return !usedByMany && Mathf.Approximately(value, 1f) ? ToggleParameterKind.Toggle : ToggleParameterKind.Choice;
        }

        private static VRCExpressionParameters.ValueType ExpectedExpressionType(ToggleParameterKind kind)
        {
            return kind == ToggleParameterKind.Slider ? VRCExpressionParameters.ValueType.Float
                : kind == ToggleParameterKind.Choice ? VRCExpressionParameters.ValueType.Int
                : VRCExpressionParameters.ValueType.Bool;
        }

        private static VRCExpressionParameters.Parameter FindExpression(Ctx c, string name)
        {
            if (c.parameters == null || c.parameters.parameters == null)
                return null;
            return c.parameters.parameters.FirstOrDefault(p => p != null && p.name == name);
        }

        private static VRCExpressionParameters.Parameter FindSourceExpression(Ctx c, string name)
        {
            if (c.sourceParameters == null || c.sourceParameters.parameters == null)
                return null;
            return c.sourceParameters.parameters.FirstOrDefault(p => p != null && p.name == name);
        }

        // ------------------------------------------------------- warnings
        // Import does not read the content of FX layers or clips. It only checks the NAME of the parameter,
        // to warn that Apply could create a second layer for a parameter that is already in use.
        private static void AddParameterWarnings(Ctx c, ImportItem item, string parameter)
        {
            // The parameter exists in the avatar and no Toggle Tweak item owns it: the toggle is marked external (the same rule Apply uses).
            item.parameterExternal = IsExternalParameter(c, parameter);

            string layer = FindLayerUsing(c, parameter);
            if (layer != null)
                item.warnings.Add("The FX layer '" + layer + "' already uses the parameter '" + parameter + "'. " +
                                  "Apply would make a second layer for it. Check the layer before you Apply.");
        }
    }
}

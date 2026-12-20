using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Creates the groups and toggles of a scan inside the Toggle Tweak data. With a driver found in the FX, the cards get their
    // action rows and copies of the creator's clips (in <project>/Animations). Nothing is applied: it never changes the avatar,
    // the FX controller, the parameters or the menus (Apply does that later).
    internal static class MenuImporter
    {
        public class Result
        {
            public int toggles;
            public int groups;
            public int presets;
            public int duplicated;
            public int rules;
        }

        // The avatar of the running import (scene values for the curves Write Defaults off needs).
        private static GameObject importAvatar;

        // Bool toggles of this import read from one creator layer they share (one state per toggle): layer -> toggle ids.
        private static readonly Dictionary<string, List<string>> sharedLayerToggles = new Dictionary<string, List<string>>();

        public static Result Import(
            ToggleTweakProjectData project, ImportScan scan, VRCExpressionsMenu avatarMenu, bool duplicate, GameObject avatar = null)
        {
            importAvatar = avatar;
            sharedLayerToggles.Clear();
            var result = new Result();
            Undo.RecordObject(project, "Toggle Tweak: Import Menu");

            // The groups use copies of the menu assets, so the original menus stay untouched.
            var map = new Dictionary<VRCExpressionsMenu, VRCExpressionsMenu>();
            if (duplicate)
                map = Duplicate(project, PlanDuplicates(project, scan, avatarMenu), scan);
            result.duplicated = map.Count;

            if (scan.isAvatarRoot)
            {
                foreach (ImportItem child in scan.container.children)
                    ImportNode(project, child, "", result, map);
                // Another main menu (the empty TT_ copy): the creator's main-menu controls that are kept as is go into it.
                if (avatarMenu != null && avatarMenu != scan.container.subMenu)
                    AddKeptMainMenuControls(project, scan.container, avatarMenu, map);

                // 'More' pages of another menu (for example the old main menu) are not pages of the avatar menu.
                if (scan.container.subMenu == avatarMenu)
                {
                    if (project.rootOverflowPages == null)
                        project.rootOverflowPages = new List<VRCExpressionsMenu>();
                    foreach (VRCExpressionsMenu page in scan.container.overflowPages)
                        if (!project.rootOverflowPages.Contains(page))
                            project.rootOverflowPages.Add(page);
                }
            }
            else
            {
                ImportNode(project, scan.container, "", result, map);
            }

            result.rules = AddExclusiveRules(project);
            project.EnsureIds();
            EditorUtility.SetDirty(project);
            return result;
        }

        // Controls kept as is (built-in parameters, puppets, creator systems Toggle Tweak can't read) stay in a copied sub-menu,
        // but a TT_ main menu starts empty: they are copied into it here, once (a creator avatar C1 'Hand sign').
        private static void AddKeptMainMenuControls(ToggleTweakProjectData project, ImportItem container, VRCExpressionsMenu avatarMenu,
            Dictionary<VRCExpressionsMenu, VRCExpressionsMenu> map)
        {
            int ttBefore = 0;
            foreach (ImportItem child in container.children)
            {
                VRCExpressionsMenu.Control source = child.source;
                // Imported items become Toggle Tweak main-menu entries (one each); they count for the kept controls' places.
                if (child.include && child.Importable && child.type != ImportItemType.ChoiceOption)
                {
                    ttBefore++;
                    continue;
                }
                if (child.status != ImportStatus.Unsupported || !child.keepInCopy || source == null)
                    continue;
                if (project.keptRootControls == null)
                    project.keptRootControls = new List<KeptRootControl>();
                project.keptRootControls.RemoveAll(k => k == null || k.name == source.name);
                project.keptRootControls.Add(new KeptRootControl { name = source.name, before = ttBefore });
                if (avatarMenu.controls == null)
                    avatarMenu.controls = new List<VRCExpressionsMenu.Control>();
                string parameter = source.parameter != null ? source.parameter.name : "";
                if (avatarMenu.controls.Any(c => c != null && c.name == source.name && c.type == source.type &&
                                                 (c.parameter != null ? c.parameter.name : "") == parameter))
                    continue;
                if (avatarMenu.controls.Count >= VRCExpressionsMenu.MAX_CONTROLS)
                {
                    Debug.LogWarning("Toggle Tweak: the main menu '" + avatarMenu.name + "' is full, so '" + source.name +
                                     "' (kept as is) was not added. Add it by hand.");
                    continue;
                }
                Undo.RecordObject(avatarMenu, "Toggle Tweak: Import Menu");
                avatarMenu.controls.Add(new VRCExpressionsMenu.Control
                {
                    name = source.name,
                    icon = source.icon,
                    type = source.type,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = parameter },
                    value = source.value,
                    style = source.style,
                    subMenu = source.subMenu != null && map.TryGetValue(source.subMenu, out VRCExpressionsMenu copy) ? copy : source.subMenu,
                    subParameters = source.subParameters != null
                        ? source.subParameters.Select(p => new VRCExpressionsMenu.Control.Parameter { name = p != null ? p.name : "" }).ToArray()
                        : null,
                    labels = source.labels != null
                        ? source.labels.Select(l => new VRCExpressionsMenu.Control.Label { name = l.name, icon = l.icon }).ToArray()
                        : null
                });
                EditorUtility.SetDirty(avatarMenu);
            }
        }

        // In the creator's layer only one of its toggles can be on (one state at a time). As separate cards they need an
        // Exclusive rule to keep that (Snezha Style/top: black, red, 3). A rule with the same toggles is not added twice.
        private static int AddExclusiveRules(ToggleTweakProjectData project)
        {
            int added = 0;
            if (project.rules == null)
                project.rules = new List<ToggleRule>();
            foreach (KeyValuePair<string, List<string>> set in sharedLayerToggles)
            {
                if (set.Value.Count < 2)
                    continue;
                var ids = new HashSet<string>(set.Value);
                if (project.rules.Any(r => r != null && r.type == ToggleRuleType.Exclusive && r.toggleIds != null && ids.SetEquals(r.toggleIds)))
                    continue;
                var rule = new ToggleRule { type = ToggleRuleType.Exclusive, toggleIds = set.Value.ToList() };
                rule.EnsureId();
                project.rules.Add(rule);
                added++;
            }
            sharedLayerToggles.Clear();
            return added;
        }

        // A group that is not included skips everything inside it.
        private static void ImportNode(
            ToggleTweakProjectData project, ImportItem item, string parentGroupId, Result result,
            Dictionary<VRCExpressionsMenu, VRCExpressionsMenu> map)
        {
            // Option buttons are imported by their Choice card (ImportCard), never alone.
            if (!item.include || !item.Importable || item.type == ImportItemType.ChoiceOption)
                return;

            if (item.type == ImportItemType.Group)
            {
                var group = new ToggleGroup
                {
                    groupName = item.name,
                    icon = item.icon,
                    subMenu = MapMenu(map, item.subMenu),
                    importedFromMenu = item.subMenu,
                    parentGroupId = parentGroupId,
                    overflowPages = item.overflowPages.Select(page => MapMenu(map, page)).ToList()
                };
                group.EnsureId();
                project.groups.Add(group);
                result.groups++;

                foreach (ImportItem child in item.children)
                    ImportNode(project, child, group.Id, result, map);
                return;
            }

            if (item.type == ImportItemType.ChoiceCard)
            {
                ImportCard(project, item, parentGroupId, result, map);
                return;
            }

            // A puppet never falls through to the Toggle code below.
            if (item.type == ImportItemType.Puppet)
            {
                ImportPuppet(project, item, parentGroupId, result);
                return;
            }

            // A VRC Button: a preset with no rows (applied stays false). The typed parameter name is kept.
            if (item.type == ImportItemType.Preset)
            {
                var preset = new PresetConfiguration
                {
                    presetName = item.name,
                    icon = item.icon,
                    groupId = parentGroupId,
                    parameterName = item.parameterName,
                    collapsed = true
                };
                preset.EnsureId();
                project.presets.Add(preset);
                result.presets++;
                return;
            }

            var toggle = new ToggleConfiguration
            {
                toggleName = item.name,
                icon = item.icon,
                kind = item.type == ImportItemType.Slider ? ToggleKind.Slider : ToggleKind.Toggle,
                parameterIsExternal = item.parameterExternal,
                saved = item.saved,
                synced = item.synced,
                groupId = parentGroupId,
                parameterName = item.parameterName,
                collapsed = true
            };
            toggle.EnsureId();

            if (item.type == ImportItemType.Slider)
            {
                toggle.defaultSlider = Mathf.Clamp01(item.defaultValue);
                // A width chosen for this parameter before (the card was removed, then imported again) wins over the creator's.
                int remembered = project.RememberedBitWidthOf(item.parameterName);
                toggle.sliderBitWidth = GameObjectToggleBuilder.ClampBits(remembered > 0 ? remembered : item.bitWidth);
                toggle.lerpDuration = Mathf.Clamp(item.lerpDuration, 0f, GameObjectToggleBuilder.MaxLerp);
                toggle.defaultEnabled = false;
            }
            else
            {
                toggle.defaultEnabled = item.defaultValue > 0.5f;
            }

            AddImportedActions(project, item, toggle);
            if (item.driver != null && item.driver.shared && toggle.kind == ToggleKind.Toggle)
            {
                if (!sharedLayerToggles.TryGetValue(item.driver.layer, out List<string> ids))
                    sharedLayerToggles[item.driver.layer] = ids = new List<string>();
                ids.Add(toggle.Id);
            }
            // Nothing is applied: the toggle shows as "Needs apply" (applied stays false).
            project.toggles.Add(toggle);
            result.toggles++;
        }

        // One Choice card for one Int parameter: the options, the action rows and the menu (a copy when duplicating).
        private static void ImportCard(
            ToggleTweakProjectData project, ImportItem item, string parentGroupId, Result result,
            Dictionary<VRCExpressionsMenu, VRCExpressionsMenu> map)
        {
            var toggle = new ToggleConfiguration
            {
                toggleName = item.name,
                icon = item.icon,
                kind = ToggleKind.Choice,
                saved = item.saved,
                synced = item.synced,
                groupId = parentGroupId,
                parameterName = item.parameterName,
                parameterIsExternal = item.parameterExternal,
                // A width chosen for this parameter before (the card was removed, then imported again) wins; else keep the
                // width of the existing parameter, so importing changes nothing.
                choiceBitWidth = project.RememberedBitWidthOf(item.parameterName) > 0 ? project.RememberedBitWidthOf(item.parameterName)
                    : item.bitWidth >= GameObjectToggleBuilder.MinBits ? item.bitWidth : 0,
                choiceMenu = MapMenu(map, item.subMenu),
                importedFromMenu = item.subMenu,
                choiceMenuPages = item.overflowPages.Select(page => MapMenu(map, page)).ToList(),
                createSubMenu = item.createSubMenu,
                collapsed = true
            };
            toggle.EnsureId();
            toggle.EnsureChoiceOptions();

            foreach (ImportChoiceOption option in item.options)
            {
                // The creator's value-0 button: the Default option takes its name and icon, at its place in the menu.
                if (option.value == 0)
                {
                    ChoiceOption zero = toggle.FindChoiceOption(0);
                    zero.optionName = option.name;
                    zero.icon = option.icon;
                    toggle.choiceOptions.Remove(zero);
                    toggle.choiceOptions.Add(zero);
                    toggle.choiceZeroButton = true;
                    continue;
                }
                toggle.choiceOptions.Add(new ChoiceOption { value = option.value, optionName = option.name, icon = option.icon });
            }

            int defaultValue = Mathf.RoundToInt(item.defaultValue);
            toggle.defaultChoice = toggle.FindChoiceOption(defaultValue) != null ? defaultValue : 0;

            AddImportedActions(project, item, toggle);
            // Nothing is applied: the card shows as "Needs apply".
            project.toggles.Add(toggle);
            result.toggles++;
        }

        // One Puppet card for one TwoAxis / FourAxis control: its parameters, the 4 labels, the rows and clips of the 5 positions.
        // The control stays where it is in the menu copy (Apply finds it by its parameters and keeps it).
        private static void ImportPuppet(ToggleTweakProjectData project, ImportItem item, string parentGroupId, Result result)
        {
            var toggle = new ToggleConfiguration
            {
                toggleName = item.name,
                icon = item.icon,
                kind = ToggleKind.Puppet,
                puppetAxes = item.puppetAxes == 4 ? 4 : 2,
                puppetParameters = new List<string>(item.puppetParameters),
                parameterName = item.puppetParameters.Count > 0 ? item.puppetParameters[0] : item.parameterName,
                parameterIsExternal = item.parameterExternal,
                saved = item.saved,
                synced = item.synced,
                groupId = parentGroupId,
                collapsed = true
            };
            toggle.EnsureId();
            GameObjectToggleBuilder.EnsurePuppetPositions(toggle);
            foreach (ImportChoiceOption label in item.puppetLabels)
            {
                ChoiceOption position = toggle.FindChoiceOption(label.value);
                if (position == null || label.value == 0)
                    continue;
                position.optionName = label.name ?? "";
                position.icon = label.icon;
            }

            AddImportedActions(project, item, toggle);
            // Nothing is applied: the card shows as "Needs apply".
            project.toggles.Add(toggle);
            result.toggles++;
        }

        // Import with actions: the rows read from the FX, copies of the creator's clips (the curves without a row stay in them
        // and keep working; Apply only rewrites the rows' curves), and the driver to take over on the first Apply.
        private static void AddImportedActions(ToggleTweakProjectData project, ImportItem item, ToggleConfiguration toggle)
        {
            if (item.driver != null)
                SetActionsFromDriver(project, toggle, item.driver, item.importRows, item.driverInAvatarFx, item.name, importAvatar);
        }

        // Shared by Import and "Fill actions from FX": the rows, copies of the creator's clips and the driver to take over.
        internal static void SetActionsFromDriver(ToggleTweakProjectData project, ToggleConfiguration toggle, FxDriver driver,
            List<ToggleAction> rows, bool driverInAvatarFx, string name, GameObject avatar)
        {
            toggle.actions = rows.Select(CloneAction).ToList();
            // Choice: only the values the card has (the creator's tree can have steps the menu does not offer).
            if (toggle.kind == ToggleKind.Choice)
            {
                var values = new HashSet<int>(toggle.choiceOptions.Select(o => o.value));
                foreach (ToggleAction a in toggle.actions)
                {
                    a.choiceValues = a.choiceValues.Where(values.Contains).ToList();
                    // A per-option row keeps option 0 (the default state) too.
                    a.optionValues = a.optionValues.Where(o => o.value == 0 || values.Contains(o.value)).ToList();
                }
                toggle.actions.RemoveAll(a => a.choiceValues.Count == 0 && !a.HasOptionValues);
                // The creator's value-0 state is empty and Write Defaults is OFF: it writes nothing, so value 0 keeps the last look.
                toggle.choiceZeroKeeps = !driver.writeDefaults && driver.options.TryGetValue(0, out AnimationClip zeroClip) &&
                                         zeroClip != null && AnimationUtility.GetCurveBindings(zeroClip).Length == 0 &&
                                         AnimationUtility.GetObjectReferenceCurveBindings(zeroClip).Length == 0;
            }

            // Puppet: the 5 fixed positions (value 0-4); never choiceZeroKeeps (a puppet blends, value 0 is the Center clip).
            bool puppet = toggle.kind == ToggleKind.Puppet;
            if (puppet)
            {
                foreach (ToggleAction a in toggle.actions)
                {
                    a.choiceValues = new List<int>();
                    a.optionValues = a.optionValues.Where(o => o.value >= 0 && o.value <= 4).ToList();
                }
                toggle.actions.RemoveAll(a => !a.HasOptionValues);
                toggle.choiceZeroKeeps = false;
                toggle.choiceZeroButton = false;
            }

            string folder = ToggleAssetManager.EnsureFolder(project.assetRoot.TrimEnd('/') + "/Animations");
            string baseName = SafeFileName(name);
            if (puppet)
            {
                foreach (ChoiceOption option in toggle.choiceOptions)
                    if (driver.options.TryGetValue(option.value, out AnimationClip clip) && clip != null)
                        option.clip = CopyClip(clip, folder, baseName + "_" + SafeFileName(GameObjectToggleBuilder.PuppetPositionLabel(option)));
                CompleteStates(toggle.choiceOptions.Select(o => o.clip).Where(c => c != null).ToList(), avatar);
            }
            else if (toggle.kind == ToggleKind.Choice)
            {
                foreach (ChoiceOption option in toggle.choiceOptions)
                    if (driver.options.TryGetValue(option.value, out AnimationClip clip) && clip != null)
                        option.clip = CopyClip(clip, folder, baseName + "_V" + option.value);
                // A value 0 that keeps the last look stays empty.
                CompleteStates(toggle.choiceOptions.Where(o => !(o.value == 0 && toggle.choiceZeroKeeps))
                    .Select(o => o.clip).Where(c => c != null).ToList(), avatar);
            }
            else
            {
                toggle.onClip = CopyClip(driver.on, folder, baseName + "_On");
                toggle.offClip = CopyClip(driver.off, folder, baseName + "_Off");
                // No Off clip (Write Defaults on in the creator's setup): make one, so curves without a row go back too.
                if (toggle.onClip != null && toggle.offClip == null && HasCurves(toggle.onClip))
                    toggle.offClip = NewClip(folder, baseName + "_Off");
                // A Radial's middle steps: copies of the creator's clips at their place (redesign plan Stage 2b).
                toggle.radialSteps = new List<RadialStep>();
                if (toggle.kind == ToggleKind.Slider)
                    for (int i = 0; i < driver.middle.Count; i++)
                        toggle.radialSteps.Add(new RadialStep
                        {
                            threshold = driver.middle[i].Key,
                            clip = CopyClip(driver.middle[i].Value, folder, baseName + "_Step" + (i + 1))
                        });
                CompleteStates(GameObjectToggleBuilder.ClipsOf(toggle), avatar);
            }

            // The rows' curves belong to Toggle Tweak from now on (the next Apply updates exactly these).
            toggle.appliedBindings = toggle.actions.SelectMany(GameObjectToggleBuilder.AppliedBindingsOf).ToList();
            toggle.importedDriver = driverInAvatarFx ? driver.Key : "";
            toggle.applied = false;
        }

        // Every state clip gets every curve the other states animate (Write Defaults off), at the avatar's scene value.
        internal static void CompleteStates(List<AnimationClip> clips, GameObject avatar)
        {
            foreach (AnimationClip target in clips)
                foreach (AnimationClip source in clips)
                    ClipImport.CompleteWith(target, source, avatar);
        }

        private static bool HasCurves(AnimationClip clip) =>
            AnimationUtility.GetCurveBindings(clip).Length > 0 || AnimationUtility.GetObjectReferenceCurveBindings(clip).Length > 0;

        private static AnimationClip NewClip(string folder, string name)
        {
            var clip = new AnimationClip { name = name };
            AssetDatabase.CreateAsset(clip, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".anim"));
            return clip;
        }

        private static AnimationClip CopyClip(AnimationClip source, string folder, string name)
        {
            if (source == null)
                return null;
            var copy = UnityEngine.Object.Instantiate(source);
            copy.name = name;
            AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".anim"));
            return copy;
        }

        private static ToggleAction CloneAction(ToggleAction a)
        {
            var copy = JsonUtility.FromJson<ToggleAction>(JsonUtility.ToJson(a));
            copy.onMaterial = a.onMaterial;
            copy.offMaterial = a.offMaterial;
            copy.choiceValues = a.choiceValues != null ? new List<int>(a.choiceValues) : new List<int>();
            copy.optionValues = (a.optionValues ?? new List<OptionValue>()).Select(o => new OptionValue
            {
                value = o.value, number = o.number, color = o.color, vector = o.vector, material = o.material
            }).ToList();
            return copy;
        }

        private static VRCExpressionsMenu MapMenu(Dictionary<VRCExpressionsMenu, VRCExpressionsMenu> map, VRCExpressionsMenu menu)
        {
            return menu != null && map.TryGetValue(menu, out VRCExpressionsMenu copy) ? copy : menu;
        }

        // The menu assets that will be copied: the dropped menu and the menus inside it, except menus
        // that are already part of the avatar menu or already belong to a Toggle Tweak group.
        public static List<VRCExpressionsMenu> PlanDuplicates(
            ToggleTweakProjectData project, ImportScan scan, VRCExpressionsMenu avatarMenu)
        {
            var inAvatar = new HashSet<VRCExpressionsMenu>();
            CollectMenus(avatarMenu, inAvatar);

            var result = new List<VRCExpressionsMenu>();
            var seen = new HashSet<VRCExpressionsMenu>();
            if (scan.isAvatarRoot)
            {
                foreach (ImportItem child in scan.container.children)
                    CollectSelected(project, child, inAvatar, seen, result);
            }
            else
            {
                CollectSelected(project, scan.container, inAvatar, seen, result);
            }
            return result;
        }

        // Only the menus of the groups that will be imported (checked and importable) are copied.
        private static void CollectSelected(
            ToggleTweakProjectData project, ImportItem item, HashSet<VRCExpressionsMenu> inAvatar,
            HashSet<VRCExpressionsMenu> seen, List<VRCExpressionsMenu> result)
        {
            if (item == null || !item.include || !item.Importable ||
                (item.type != ImportItemType.Group && item.type != ImportItemType.ChoiceCard))
                return;

            var menus = new List<VRCExpressionsMenu> { item.subMenu };
            menus.AddRange(item.overflowPages);
            foreach (VRCExpressionsMenu menu in menus)
            {
                if (menu == null || inAvatar.Contains(menu) || !seen.Add(menu))
                    continue;
                if (project.groups.Any(g => g != null && g.subMenu == menu))
                    continue;
                result.Add(menu);
            }

            foreach (ImportItem child in item.children)
                CollectSelected(project, child, inAvatar, seen, result);
        }

        private static void CollectMenus(VRCExpressionsMenu menu, HashSet<VRCExpressionsMenu> set)
        {
            if (menu == null || menu.controls == null || !set.Add(menu))
                return;

            foreach (VRCExpressionsMenu.Control control in menu.controls)
                if (control != null && control.type == VRCExpressionsMenu.Control.ControlType.SubMenu)
                    CollectMenus(control.subMenu, set);
        }

        // Copies the menus into the Menus folder of the project. A file with the same name is
        // overwritten, unless it is used by a Toggle Tweak group or by the avatar menu.
        private static Dictionary<VRCExpressionsMenu, VRCExpressionsMenu> Duplicate(
            ToggleTweakProjectData project, List<VRCExpressionsMenu> sources, ImportScan scan)
        {
            var map = new Dictionary<VRCExpressionsMenu, VRCExpressionsMenu>();
            if (sources.Count == 0)
                return map;

            // Controls of items that are not selected are not put in the copies.
            var excluded = new List<VRCExpressionsMenu.Control>();
            if (scan.isAvatarRoot)
                CollectExcluded(scan.container, true, excluded);
            else
                CollectExcluded(scan.container, scan.container.include && scan.container.Importable, excluded);

            string folder = ToggleAssetManager.EnsureFolder(project.assetRoot.TrimEnd('/') + "/Menus");
            var usedPaths = new HashSet<string>();

            foreach (VRCExpressionsMenu source in sources)
            {
                string baseName = SafeFileName(source.name);
                string path = folder + "/" + baseName + ".asset";
                int copyNumber = 0;
                while (IsPathTaken(project, sources, usedPaths, path))
                {
                    copyNumber++;
                    path = folder + "/" + baseName + "_Copy" + (copyNumber > 1 ? copyNumber.ToString() : "") + ".asset";
                }
                usedPaths.Add(path);

                var copy = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(path);
                if (copy == null)
                {
                    copy = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                    AssetDatabase.CreateAsset(copy, path);
                }

                EditorUtility.CopySerialized(source, copy);
                copy.name = System.IO.Path.GetFileNameWithoutExtension(path);
                // Remove the controls of items that were not selected. The copy has the same control order.
                if (source.controls != null && copy.controls != null && source.controls.Count == copy.controls.Count)
                {
                    var kept = new List<VRCExpressionsMenu.Control>();
                    for (int i = 0; i < source.controls.Count; i++)
                        if (source.controls[i] == null || !excluded.Any(e => ReferenceEquals(e, source.controls[i])))
                            kept.Add(copy.controls[i]);
                    copy.controls = kept;
                }

                map[source] = copy;
            }

            // The copies point to the other copies, not to the original sub-menus.
            foreach (VRCExpressionsMenu copy in map.Values)
            {
                if (copy.controls != null)
                    foreach (VRCExpressionsMenu.Control control in copy.controls)
                    {
                        if (control == null)
                            continue;
                        // A Toggle or Button can keep an old sub-menu reference (Snezha: '.bra V' -> !accessories_main). VRChat ignores
                        // it, but Toggle Tweak would not know the control as its own: it is cleared in the copy.
                        if (control.type != VRCExpressionsMenu.Control.ControlType.SubMenu)
                            control.subMenu = null;
                        else if (control.subMenu != null && map.TryGetValue(control.subMenu, out VRCExpressionsMenu inner))
                            control.subMenu = inner;
                    }
                EditorUtility.SetDirty(copy);
            }

            AssetDatabase.SaveAssets();
            return map;
        }

        private static void CollectExcluded(ImportItem item, bool included, List<VRCExpressionsMenu.Control> excluded)
        {
            foreach (ImportItem child in item.children)
            {
                bool childIncluded = included && child.include && child.Importable;
                if (!childIncluded && child.source != null && !child.keepInCopy)
                    excluded.Add(child.source);
                // A card without a sub-menu that is not imported: its option buttons leave the menu copy, like any unselected control.
                if (!childIncluded && child.type == ImportItemType.ChoiceCard && !child.createSubMenu && !child.keepInCopy)
                    foreach (ImportItem option in child.optionItems)
                        if (option.source != null)
                            excluded.Add(option.source);
                CollectExcluded(child, childIncluded, excluded);
            }
        }

        private static bool IsPathTaken(
            ToggleTweakProjectData project, List<VRCExpressionsMenu> sources, HashSet<string> usedPaths, string path)
        {
            if (usedPaths.Contains(path))
                return true;
            if (sources.Any(s => AssetDatabase.GetAssetPath(s) == path))
                return true;

            var existing = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(path);
            if (existing == null)
                return false;

            // Never overwrite a menu that a Toggle Tweak group, extra page or Choice card uses (the one shared check).
            return GameObjectToggleBuilder.MenuFileInUse(project, existing);
        }

        private static string SafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "Menu";

            foreach (char invalid in System.IO.Path.GetInvalidFileNameChars())
                name = name.Replace(invalid, '_');
            return name.Trim();
        }
    }
}

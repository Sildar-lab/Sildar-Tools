using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDKBase;

namespace Sildar.ToggleTweak.Editor
{
    // Presets (one Button sets several cards): plan, ApplyPreset, RemovePreset, outdated turn-off rows.

    // What Apply will do for a preset. Nothing is changed by the plan.
    internal class PresetPlan
    {
        public readonly List<string> errors = new List<string>();
        public readonly List<string> lines = new List<string>();
        public bool HasErrors { get { return errors.Count > 0; } }

        public string ToText()
        {
            var parts = new List<string>();
            if (errors.Count > 0)
                parts.Add("Cannot apply:\n  - " + string.Join("\n  - ", errors.ToArray()));
            if (lines.Count > 0)
                parts.Add(string.Join("\n", lines.Select(l => "  - " + l).ToArray()));
            return string.Join("\n\n", parts.ToArray());
        }
    }

    // Presets: one menu Button that sets several toggles, radials and Choice cards at once.
    // Apply makes: a Bool trigger parameter (not synced, 0 bits), one FX layer (Idle -> Run) where the state Run
    // has an empty clip and a VRC Avatar Parameter Driver, and a Button control in the menu.
    internal static partial class GameObjectToggleBuilder
    {
        private const string PresetLayerWord = "Preset ";
        private const string PresetIdleState = "Idle";
        private const string PresetRunState = "Run";
        private const string EmptyClipName = "TT_Empty";

        // ------------------------------------------------------------ targets and names

        public static ToggleConfiguration FindPresetTarget(ToggleTweakProjectData project, PresetRow row)
        {
            if (project == null || row == null || string.IsNullOrEmpty(row.targetToggleId))
                return null;
            return project.toggles.FirstOrDefault(t => t != null && t.Id == row.targetToggleId);
        }

        // "Turn off Menu(s)": the On/Off toggles in the chosen menus (and the menus inside them) that have no row.
        // A card without a menu switch has no parameter a preset could set, so it is never one of them.
        // onlyOnAvatar = true: only toggles that are on the avatar (they have a parameter to set).
        public static List<ToggleConfiguration> GetTurnOffTargets(
            ToggleTweakProjectData project, PresetConfiguration preset, bool onlyOnAvatar)
        {
            var result = new List<ToggleConfiguration>();
            if (project == null || preset == null || !preset.turnOffRest || preset.turnOffGroupIds == null)
                return result;

            var groupIds = new HashSet<string>();
            var queue = new Queue<string>(preset.turnOffGroupIds.Where(id => !string.IsNullOrEmpty(id)));
            while (queue.Count > 0)
            {
                string id = queue.Dequeue();
                if (!groupIds.Add(id))
                    continue;
                foreach (ToggleGroup child in project.groups)
                    if (child != null && child.parentGroupId == id)
                        queue.Enqueue(child.Id);
            }

            var inRows = new HashSet<string>((preset.rows ?? new List<PresetRow>())
                .Where(r => r != null && !string.IsNullOrEmpty(r.targetToggleId))
                .Select(r => r.targetToggleId));
            foreach (ToggleConfiguration toggle in project.toggles)
            {
                if (toggle == null || inRows.Contains(toggle.Id) || !groupIds.Contains(toggle.groupId ?? ""))
                    continue;
                if (GetKind(project, toggle) != ToggleParameterKind.Toggle || IsSwitchless(toggle))
                    continue;
                if (onlyOnAvatar && (!toggle.applied || string.IsNullOrEmpty(toggle.parameterName)))
                    continue;
                result.Add(toggle);
            }
            return result;
        }

        // The number of parameters the driver of this preset sets: the rows and the "turn off" toggles.
        private static int PresetDriverCount(ToggleTweakProjectData project, PresetConfiguration preset)
        {
            int rows = preset.rows == null ? 0 : preset.rows.Count(r => r != null);
            return rows + GetTurnOffTargets(project, preset, true).Count;
        }

        // True when an applied preset with 'Turn off Menu(s)' would now turn off other toggles than at its last Apply.
        public static bool IsTurnOffOutdated(ToggleTweakProjectData project, PresetConfiguration preset)
        {
            if (project == null || preset == null || !preset.applied || !preset.turnOffRest)
                return false;
            var now = new HashSet<string>(GetTurnOffTargets(project, preset, true).Select(t => t.Id));
            var before = new HashSet<string>(preset.appliedTurnOffIds ?? new List<string>());
            return !now.SetEquals(before);
        }

        // Marks every outdated 'Turn off Menu(s)' preset as not applied. Returns true when something changed.
        public static bool MarkOutdatedPresets(ToggleTweakProjectData project)
        {
            if (project == null || project.presets == null)
                return false;
            bool changed = false;
            foreach (PresetConfiguration preset in project.presets)
            {
                if (IsTurnOffOutdated(project, preset))
                {
                    preset.applied = false;
                    changed = true;
                }
            }
            return changed;
        }

        // The value the driver sets for this row. Returns false (and an error) when the row cannot be applied.
        private static bool TryGetPresetValue(ToggleConfiguration target, PresetRow row, out float value, out string error)
        {
            error = null;
            value = 0f;
            if (IsPuppet(target))
            {
                error = "'" + target.toggleName + "' is a puppet; a preset cannot set it. Remove the row.";
                return false;
            }

            if (target.kind == ToggleKind.Slider)
            {
                value = Mathf.Clamp01(row.floatValue);
                return true;
            }

            if (target.kind == ToggleKind.Choice)
            {
                if (target.FindChoiceOption(row.choiceValue) == null)
                {
                    error = "The option " + row.choiceValue + " of '" + target.toggleName + "' does not exist.";
                    return false;
                }
                value = row.choiceValue;
                return true;
            }

            value = row.boolValue ? 1f : 0f;
            return true;
        }

        private static string ResolvePresetParameterName(
            ToggleTweakProjectData project, PresetConfiguration preset, Context c)
        {
            if (!string.IsNullOrEmpty(preset.parameterName))
                return preset.parameterName;

            string baseName = ParameterPrefix + "Preset_" + Sanitize(preset.presetName);
            string[] candidates =
            {
                baseName,
                baseName + "_" + Short(preset.Id, 4),
                baseName + "_" + Short(preset.Id, 8)
            };

            foreach (string candidate in candidates)
            {
                bool used = c.controller.parameters.Any(p => p.name == candidate) ||
                            c.parameters.parameters.Any(p => p != null && p.name == candidate) ||
                            project.toggles.Any(t => t != null && t.parameterName == candidate) ||
                            project.presets.Any(p => p != null && p != preset && p.parameterName == candidate);
                if (!used)
                    return candidate;
            }

            return baseName + "_" + preset.Id;
        }

        private static string ResolvePresetLayerName(ToggleTweakProjectData project, PresetConfiguration preset, Context c)
        {
            if (!string.IsNullOrEmpty(preset.layerName) && FindLayerIndex(c.controller, preset.layerName) >= 0)
                return preset.layerName;

            string name = LayerPrefix + PresetLayerWord + preset.presetName.Trim();
            bool used = FindLayerIndex(c.controller, name) >= 0 ||
                        project.toggles.Any(t => t != null && t.layerName == name) ||
                        project.presets.Any(p => p != null && p != preset && p.layerName == name);
            return used ? name + " " + Short(preset.Id, 4) : name;
        }

        // ------------------------------------------------------------ context and plan

        private static Context ResolvePresetContext(
            ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar, List<string> errors)
        {
            VRCAvatarDescriptor descriptor = ResolveBase(project, avatar, errors, true);
            if (descriptor == null)
                return null;
            var c = new Context { avatar = avatar, descriptor = descriptor };
            c.controller = AddFxProblems(c.descriptor, errors);

            c.parameters = c.descriptor.expressionParameters;
            if (c.parameters == null)
                errors.Add("Assign an Expression Parameters asset in the Avatar Descriptor.");

            c.menu = c.descriptor.expressionsMenu;
            if (c.menu == null)
                errors.Add(ApplyProblems.NoExpressionsMenu);

            ResolveGroupChain(project, preset.groupId, "preset", "The menu of this preset was not found. Choose another menu.",
                              errors, out c.group, out c.chain);
            return errors.Count == 0 ? c : null;
        }

        // Problems with the rows of a preset. Used by the plan (errors) and by the Console check.
        public static List<string> GetPresetRowProblems(
            ToggleTweakProjectData project, PresetConfiguration preset, out List<string> notApplied)
        {
            var problems = new List<string>();
            notApplied = new List<string>();

            if (string.IsNullOrWhiteSpace(preset.presetName))
                problems.Add("The preset needs a name. It is the name of the menu button.");

            bool turnOffMenus = preset.turnOffRest && preset.turnOffGroupIds != null &&
                                preset.turnOffGroupIds.Any(id => project.groups.Any(g => g != null && g.Id == id));
            if (preset.turnOffRest && !turnOffMenus)
                problems.Add("'Turn off menus' is on, but no menu is chosen. Choose menus or turn it off.");

            if (preset.rows == null || preset.rows.Count == 0)
            {
                // A preset with only 'Turn off Menu(s)' is fine (for example an 'All off' button).
                if (!turnOffMenus)
                    problems.Add("The preset has no rows. Press '+ Row'.");
                return problems;
            }

            var used = new HashSet<string>();
            foreach (PresetRow row in preset.rows)
            {
                if (row == null)
                    continue;

                if (string.IsNullOrEmpty(row.targetToggleId))
                {
                    problems.Add("A row has no toggle. Pick one or remove the row.");
                    continue;
                }

                ToggleConfiguration target = FindPresetTarget(project, row);
                if (target == null)
                {
                    problems.Add("A row uses a toggle that no longer exists. Pick another or remove the row.");
                    continue;
                }

                // A puppet target is skipped (the plan says so), it never blocks the preset.
                if (IsPuppet(target))
                    continue;

                if (!used.Add(row.targetToggleId))
                    problems.Add("Two rows use '" + target.toggleName + "'. Remove one.");

                if (IsSwitchless(target))
                {
                    problems.Add("'" + target.toggleName + "' has no menu switch, so a preset cannot set it. " +
                                 "Tick 'Menu switch' on its card or remove the row.");
                    continue;
                }

                float value;
                string error;
                if (!TryGetPresetValue(target, row, out value, out error))
                    problems.Add(error);

                if (!target.applied || string.IsNullOrEmpty(target.parameterName))
                    notApplied.Add(target.toggleName);
            }

            return problems;
        }

        private static PresetPlan BuildPresetPlan(
            ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar, out Context c)
        {
            var plan = new PresetPlan();
            c = ResolvePresetContext(project, preset, avatar, plan.errors);

            List<string> notApplied;
            plan.errors.AddRange(GetPresetRowProblems(project, preset, out notApplied));
            foreach (string name in notApplied.Distinct())
                plan.errors.Add("'" + name + "' is not on the avatar yet. Apply it first, then apply the preset.");

            if (plan.HasErrors || c == null)
                return plan;

            string parameterName = ResolvePresetParameterName(project, preset, c);
            string layerName = ResolvePresetLayerName(project, preset, c);

            // Stop before anything is written when the FX already holds this name with something else.
            if (c.controller.parameters.Any(p => p.name == parameterName && p.type != AnimatorControllerParameterType.Bool))
                plan.errors.Add("The FX Controller already has a parameter '" + parameterName + "' that is not a Bool. " +
                                "Rename or remove it in the FX Controller, then apply the preset.");
            if (HasForeignPresetLayer(c.controller, layerName))
                plan.errors.Add("The FX Controller already has a layer '" + layerName + "' with other states. " +
                                "Rename or remove that layer, then apply the preset.");
            if (plan.HasErrors)
                return plan;

            string menuName = c.group != null ? c.group.groupName : c.menu.name;
            int rowCount = preset.rows.Count(r => r != null && !IsPuppet(FindPresetTarget(project, r)));
            List<string> skippedPuppets = preset.rows.Where(r => r != null).Select(r => FindPresetTarget(project, r))
                .Where(IsPuppet).Select(t => t.toggleName).ToList();
            List<ToggleConfiguration> turnOff = GetTurnOffTargets(project, preset, true);
            rowCount += turnOff.Count;

            plan.lines.Add("Shared empty clip: " + project.assetRoot.TrimEnd('/') + "/Animations/" + EmptyClipName + ".anim");
            plan.lines.Add("FX layer '" + layerName + "' with the states " + PresetIdleState + " and " + PresetRunState);
            plan.lines.Add("VRC Avatar Parameter Driver in the state " + PresetRunState + ": sets " + ToggleTweakWindow.CountText(rowCount, "parameter", "parameters"));
            if (preset.turnOffRest)
            {
                plan.lines.Add("Turn off menus - toggles: " + turnOff.Count +
                               (turnOff.Count > 0 ? " (" + string.Join(", ", turnOff.Take(8).Select(t => t.toggleName).ToArray()) +
                                                    (turnOff.Count > 8 ? ", ..." : "") + ")" : ""));
                List<string> waiting = GetTurnOffTargets(project, preset, false).Except(turnOff).Select(t => t.toggleName).ToList();
                if (waiting.Count > 0)
                    plan.lines.Add("Not turned off (not on the avatar yet): " + string.Join(", ", waiting.ToArray()));
            }
            if (skippedPuppets.Count > 0)
                plan.lines.Add("Skipped (a preset cannot set a puppet): " + string.Join(", ", skippedPuppets.ToArray()));
            plan.lines.Add("Animator Bool parameter '" + parameterName + "'");
            plan.lines.Add("Expression Bool parameter '" + parameterName + "' (not saved, not synced, 0 bits)");
            plan.lines.Add("Menu Button control '" + preset.presetName + "' in '" + menuName + "'");
            return plan;
        }

        public static string DescribePresetPlan(ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar)
        {
            Context c;
            return BuildPresetPlan(project, preset, avatar, out c).ToText();
        }

        // Problems of a preset that is applied in a batch after the toggles in 'pendingToggleIds'.
        // A target that is still pending is fine: the batch applies it first.
        public static List<string> GetPresetBatchProblems(
            ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar, ICollection<string> pendingToggleIds)
        {
            var problems = new List<string>();
            ResolvePresetContext(project, preset, avatar, problems);

            List<string> ignored;
            problems.AddRange(GetPresetRowProblems(project, preset, out ignored));

            var seen = new HashSet<string>();
            foreach (PresetRow row in preset.rows ?? new List<PresetRow>())
            {
                ToggleConfiguration target = FindPresetTarget(project, row);
                if (target == null || !seen.Add(target.Id) || IsSwitchless(target))
                    continue;
                bool onAvatar = target.applied && !string.IsNullOrEmpty(target.parameterName);
                if (!onAvatar && !pendingToggleIds.Contains(target.Id))
                    problems.Add("'" + target.toggleName + "'" + ApplyProblems.NotOnAvatar);
            }

            return problems;
        }

        // ------------------------------------------------------------ apply

        public static bool ApplyPreset(
            ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar, out string message)
        {
            TogglePreview.Stop(); // a running Scene preview is reset before the avatar is changed
            Context c;
            PresetPlan plan = BuildPresetPlan(project, preset, avatar, out c);
            if (plan.HasErrors || c == null)
            {
                message = plan.ToText();
                return false;
            }

            // In a batch (Apply all / Apply menu) everything goes into the caller's one Undo group.
            bool ownUndoGroup = saveBatchDepth == 0;
            int undoGroup = UndoGroup.Begin("Apply Toggle Tweak preset: " + preset.presetName, ownUndoGroup);

            try
            {
                var undoObjects = new List<UnityEngine.Object> { project, c.parameters, c.menu, c.controller };
                foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                    if (!undoObjects.Contains(page))
                        undoObjects.Add(page);
                Undo.RegisterCompleteObjectUndo(undoObjects.ToArray(), "Apply Toggle Tweak preset: " + preset.presetName);

                string parameterName = ResolvePresetParameterName(project, preset, c);
                string layerName = ResolvePresetLayerName(project, preset, c);
                bool writeDefaults = DetectWriteDefaults(c.controller, out _, out _);

                // What the driver sets.
                var driverRows = new List<VRC_AvatarParameterDriver.Parameter>();
                foreach (PresetRow row in preset.rows)
                {
                    if (row == null)
                        continue;
                    ToggleConfiguration target = FindPresetTarget(project, row);
                    if (IsPuppet(target))
                        continue;
                    float value;
                    string error;
                    TryGetPresetValue(target, row, out value, out error);
                    driverRows.Add(new VRC_AvatarParameterDriver.Parameter
                    {
                        type = VRC_AvatarParameterDriver.ChangeType.Set,
                        name = target.parameterName,
                        value = value
                    });
                }

                // Turn off Menu(s): Off for every On/Off toggle in the chosen menus without a row.
                List<ToggleConfiguration> turnOffNow = GetTurnOffTargets(project, preset, true);
                preset.appliedTurnOffIds = turnOffNow.Select(t => t.Id).ToList();
                foreach (ToggleConfiguration other in turnOffNow)
                {
                    driverRows.Add(new VRC_AvatarParameterDriver.Parameter
                    {
                        type = VRC_AvatarParameterDriver.ChangeType.Set,
                        name = other.parameterName,
                        value = 0f
                    });
                }

                AnimationClip empty = EnsureEmptyClip(project);
                EnsureAnimatorParameterOfKind(c.controller, parameterName, ToggleParameterKind.Toggle, 0f);
                EnsurePresetExpressionParameter(c.parameters, parameterName);
                EnsurePresetLayer(c.controller, layerName, parameterName, writeDefaults, empty, driverRows);
                EnsurePresetMenu(project, preset, c, parameterName);

                preset.parameterName = parameterName;
                preset.layerName = layerName;
                preset.applied = true;
                preset.menuMoved = false;

                EditorUtility.SetDirty(c.controller);
                EditorUtility.SetDirty(c.parameters);
                foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                    EditorUtility.SetDirty(page);
                EditorUtility.SetDirty(project);
                SaveAssetsUnlessBatch();

                RecordFinalState(undoObjects.ToArray());
                if (ownUndoGroup)
                    RemoveEmptyExtraPages(project, avatar); // a batch does it at its end
                message = "Applied the preset '" + preset.presetName + "'.\n\n" + plan.ToText();
                return true;
            }
            catch (Exception exception)
            {
                message = UndoGroup.Failed("Applying the preset", exception);
                return false;
            }
            finally
            {
                if (ownUndoGroup)
                    Undo.CollapseUndoOperations(undoGroup);
            }
        }

        private static AnimationClip EnsureEmptyClip(ToggleTweakProjectData project)
        {
            string folder = ToggleAssetManager.EnsureFolder(project.assetRoot.TrimEnd('/') + "/Animations");
            string path = folder + "/" + EmptyClipName + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip != null)
                return clip;

            clip = new AnimationClip { name = EmptyClipName };
            AssetDatabase.CreateAsset(clip, path);
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssetIfDirty(clip);
            return clip;
        }

        private static void EnsurePresetExpressionParameter(VRCExpressionParameters parameters, string name)
        {
            List<VRCExpressionParameters.Parameter> list = parameters.parameters.ToList();
            VRCExpressionParameters.Parameter existing = list.FirstOrDefault(p => p != null && p.name == name);
            if (existing == null)
            {
                list.Add(new VRCExpressionParameters.Parameter
                {
                    name = name,
                    valueType = VRCExpressionParameters.ValueType.Bool,
                    defaultValue = 0f,
                    saved = false,
                    networkSynced = false
                });
            }
            else
            {
                existing.valueType = VRCExpressionParameters.ValueType.Bool;
                existing.defaultValue = 0f;
                existing.saved = false;
                existing.networkSynced = false;
            }
            parameters.parameters = list.ToArray();
        }

        // A layer of that name whose states are not Idle / Run (not made by Toggle Tweak).
        private static bool HasForeignPresetLayer(AnimatorController controller, string layerName)
        {
            int index = FindLayerIndex(controller, layerName);
            if (index < 0)
                return false;
            AnimatorStateMachine machine = controller.layers[index].stateMachine;
            return machine != null && machine.states.Length > 0 &&
                   FindState(machine, PresetIdleState) == null && FindState(machine, PresetRunState) == null;
        }

        private static void EnsurePresetLayer(
            AnimatorController controller, string layerName, string parameterName, bool writeDefaults,
            AnimationClip empty, List<VRC_AvatarParameterDriver.Parameter> driverRows)
        {
            int index = FindLayerIndex(controller, layerName);
            if (index < 0)
                index = AddLayerFullWeight(controller, layerName);

            AnimatorStateMachine machine = controller.layers[index].stateMachine;
            AnimatorState idle = FindState(machine, PresetIdleState);
            AnimatorState run = FindState(machine, PresetRunState);

            if (idle == null && run == null && machine.states.Length > 0)
            {
                Debug.LogWarning("Toggle Tweak: layer '" + layerName + "' has a different structure than expected. It was left unchanged.");
                return;
            }

            if (idle == null)
            {
                idle = AddStateForUndo(machine, PresetIdleState, new Vector3(300f, 0f, 0f));
                idle.writeDefaultValues = writeDefaults;
            }
            if (run == null)
            {
                run = AddStateForUndo(machine, PresetRunState, new Vector3(300f, 100f, 0f));
                run.writeDefaultValues = writeDefaults;
                AddBoolTransition(idle, run, parameterName, true);
                AddBoolTransition(run, idle, parameterName, false);
            }

            SetMotion(idle, empty);
            SetMotion(run, empty);
            SetDefaultState(machine, idle);

            // One driver on the state Run. Re-applying replaces what it sets.
            VRCAvatarParameterDriver driver = run.behaviours.OfType<VRCAvatarParameterDriver>().FirstOrDefault();
            if (driver == null)
            {
                RecordNow(run);
                driver = run.AddStateMachineBehaviour<VRCAvatarParameterDriver>();
                Undo.RegisterCreatedObjectUndo(driver, UndoName);
            }
            RecordNow(driver);
            driver.localOnly = false;
            driver.debugString = "";
            driver.parameters = new List<VRC_AvatarParameterDriver.Parameter>(driverRows);

            EditorUtility.SetDirty(driver);
            EditorUtility.SetDirty(machine);
        }

        private static VRCExpressionsMenu.Control NewPresetControl(PresetConfiguration preset, string parameterName)
        {
            return new VRCExpressionsMenu.Control
            {
                name = preset.presetName,
                icon = preset.icon,
                type = VRCExpressionsMenu.Control.ControlType.Button,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = parameterName },
                value = 1f,
                subParameters = new VRCExpressionsMenu.Control.Parameter[0]
            };
        }

        private static ControlLocation FindPresetControlLocation(
            ToggleTweakProjectData project, VRCExpressionsMenu rootMenu, string parameterName)
        {
            if (string.IsNullOrEmpty(parameterName))
                return null;

            foreach (ToggleGroup owner in AllOwners(project))
            {
                List<VRCExpressionsMenu> pages = GetPages(project, rootMenu, owner);
                for (int i = 0; i < pages.Count; i++)
                {
                    VRCExpressionsMenu.Control control = pages[i].controls.FirstOrDefault(ctrl =>
                        ctrl != null && ctrl.type == VRCExpressionsMenu.Control.ControlType.Button &&
                        ctrl.parameter != null && ctrl.parameter.name == parameterName);
                    if (control != null)
                        return new ControlLocation { owner = owner, pageIndex = i, page = pages[i], control = control };
                }
            }
            return null;
        }

        // Same steps as EnsureMenuPlacement, for the sub-menu controls of the group chain and the preset Button.
        private static void EnsurePresetMenu(
            ToggleTweakProjectData project, PresetConfiguration preset, Context c, string parameterName)
        {
            PrepareChainMenus(project, c);
            VRCExpressionsMenu.Control[] subControls;
            bool[] subInPlace;
            TakeOutChainControls(project, c, out subControls, out subInPlace);

            ControlLocation buttonLoc = FindPresetControlLocation(project, c.menu, parameterName);
            bool buttonInPlace = buttonLoc != null && buttonLoc.owner == c.group;
            if (buttonLoc != null && !buttonInPlace)
            {
                buttonLoc.page.controls.Remove(buttonLoc.control);
                EditorUtility.SetDirty(buttonLoc.page);
            }

            AddChainControls(project, c, subControls, subInPlace);

            if (buttonInPlace)
            {
                buttonLoc.control.name = preset.presetName;
                buttonLoc.control.icon = preset.icon;
                EditorUtility.SetDirty(buttonLoc.page);
            }
            else
            {
                VRCExpressionsMenu.Control control = buttonLoc != null ? buttonLoc.control : NewPresetControl(preset, parameterName);
                control.name = preset.presetName;
                control.icon = preset.icon;
                AddToChain(project, c.menu, c.group, control);
            }

            SortChainControls(project, c);
        }

        // ------------------------------------------------------------ remove

        public static bool RemovePreset(
            ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar, out string message, bool keepFiles = false)
        {
            TogglePreview.Stop(); // a running Scene preview is reset before the avatar is changed
            var errors = new List<string>();
            Context c = ResolvePresetContext(project, preset, avatar, errors);
            if (c == null)
            {
                message = string.Join("\n", errors.ToArray());
                return false;
            }

            int undoGroup = UndoGroup.Begin("Remove Toggle Tweak preset: " + preset.presetName);

            try
            {
                var undoObjects = new List<UnityEngine.Object> { project, c.parameters, c.menu, c.controller };
                foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                    if (!undoObjects.Contains(page))
                        undoObjects.Add(page);
                Undo.RegisterCompleteObjectUndo(undoObjects.ToArray(), "Remove Toggle Tweak preset: " + preset.presetName);

                var done = new List<string>();
                var deletePaths = new List<string>();

                // The menu button. An empty menu page or an empty menu is cleaned up too (the control that opens it).
                ControlLocation loc = FindPresetControlLocation(project, c.menu, preset.parameterName);
                if (loc != null)
                {
                    RemoveControlAndCleanup(project, c.menu, loc, deletePaths);
                    done.Add("Menu Button control");
                    if (deletePaths.Count > 0)
                        done.Add(keepFiles
                            ? "Empty menu: its control was removed (the menu file stays in the project)"
                            : "Empty menu: its control was removed and its menu file moved to the Trash folder");
                }

                // The FX layer. A layer that was changed by hand stays, and so do its parameters.
                bool layerRemoved = true;
                int layerIndex = string.IsNullOrEmpty(preset.layerName) ? -1 : FindLayerIndex(c.controller, preset.layerName);
                if (layerIndex >= 0)
                {
                    if (IsPresetLayer(c.controller.layers[layerIndex]))
                    {
                        RemoveLayerWithTrees(c.controller, layerIndex);
                        done.Add("FX layer '" + preset.layerName + "'");
                    }
                    else
                    {
                        layerRemoved = false;
                        Debug.LogWarning("Toggle Tweak: the layer '" + preset.layerName + "' was changed by hand, so it stays on the avatar.");
                        done.Add("FX layer '" + preset.layerName + "' was changed by hand: kept");
                    }
                }

                if (layerRemoved && !string.IsNullOrEmpty(preset.parameterName))
                {
                    AnimatorControllerParameter[] animParams = c.controller.parameters;
                    for (int i = 0; i < animParams.Length; i++)
                    {
                        if (animParams[i].name == preset.parameterName)
                        {
                            c.controller.RemoveParameter(i);
                            done.Add("Animator parameter");
                            break;
                        }
                    }

                    List<VRCExpressionParameters.Parameter> list = c.parameters.parameters.ToList();
                    if (list.RemoveAll(p => p != null && p.name == preset.parameterName) > 0)
                    {
                        c.parameters.parameters = list.ToArray();
                        done.Add("Expression parameter");
                    }
                }

                if (layerRemoved)
                {
                    preset.parameterName = "";
                    preset.layerName = "";
                }
                preset.applied = false;

                EditorUtility.SetDirty(c.controller);
                EditorUtility.SetDirty(c.parameters);
                foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                    EditorUtility.SetDirty(page);
                EditorUtility.SetDirty(project);
                AssetDatabase.SaveAssets();
                if (!keepFiles)
                    DeleteToggleTweakFiles(project, deletePaths);

                RecordFinalState(undoObjects.ToArray());
                message = "Removed the preset '" + preset.presetName + "' from the avatar.\n  - " +
                          (done.Count == 0 ? "Nothing was found on the avatar." : string.Join("\n  - ", done.ToArray())) +
                          "\nThe preset stays in the tool.";
                return true;
            }
            catch (Exception exception)
            {
                message = UndoGroup.Failed("Removing the preset", exception);
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }

        // A layer made by Apply: the states Idle and Run, and nothing else.
        private static bool IsPresetLayer(AnimatorControllerLayer layer)
        {
            AnimatorState[] states = layer.stateMachine.states.Select(s => s.state).ToArray();
            return states.Length == 2 &&
                   states.Any(s => s.name == PresetIdleState) &&
                   states.Any(s => s.name == PresetRunState);
        }

        // ------------------------------------------------------------ check (Console tab)

        // Problems of an applied preset on the avatar: missing layer, parameter, menu button or driver rows.
        public static List<string> FindPresetAvatarProblems(
            ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar)
        {
            var problems = new List<string>();
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (descriptor == null)
                return problems;

            AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, true);

            if (fx != null)
            {
                int index = string.IsNullOrEmpty(preset.layerName) ? -1 : FindLayerIndex(fx, preset.layerName);
                if (index < 0)
                {
                    problems.Add("its FX layer is missing. Apply again.");
                }
                else
                {
                    AnimatorState run = fx.layers[index].stateMachine.states.Select(s => s.state)
                        .FirstOrDefault(s => s.name == PresetRunState);
                    VRCAvatarParameterDriver driver = run == null ? null : run.behaviours.OfType<VRCAvatarParameterDriver>().FirstOrDefault();
                    if (driver == null)
                        problems.Add("its Parameter Driver is missing. Apply again.");
                    else if (driver.parameters.Count != PresetDriverCount(project, preset))
                        problems.Add("its Parameter Driver sets " + ToggleTweakWindow.CountText(driver.parameters.Count, "parameter", "parameters") + ", but the preset needs " +
                                     PresetDriverCount(project, preset) + " (rows and 'Turn off menus'). Apply again.");
                }

                if (!string.IsNullOrEmpty(preset.parameterName) && !fx.parameters.Any(p => p.name == preset.parameterName))
                    problems.Add("its Animator parameter is missing. Apply again.");
            }

            if (descriptor.expressionParameters != null && !string.IsNullOrEmpty(preset.parameterName) &&
                descriptor.expressionParameters.FindParameter(preset.parameterName) == null)
                problems.Add("its Expression parameter is missing. Apply again.");

            if (descriptor.expressionsMenu != null &&
                FindPresetControlLocation(project, descriptor.expressionsMenu, preset.parameterName) == null)
                problems.Add("its menu Button is missing. Apply again.");

            return problems;
        }
    }
}

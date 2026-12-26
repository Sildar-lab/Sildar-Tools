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
    // The Apply core of Toggle Tweak: one card (toggle) -> clips, FX layer, parameters and menu control. Entry points:
    // BuildPlan (the ApplyPlan shown before Apply; a short list of steps in the nested BuildPlanRun), Apply, BeginSaveBatch/EndSaveBatch (Apply all). The other
    // GameObjectToggleBuilder*.cs files are parts of the same partial class (Choice, DBT, menus, clips, preview...).

    // Creates or updates one toggle: two clips, one FX layer, one Bool Animator parameter,
    // one Bool Expression Parameter and one Expressions Menu Toggle control. A toggle can
    // hold several actions (GameObject on/off and BlendShape values). All actions are written
    // into the same two clips, so one toggle still uses one parameter and one menu control.
    // Only content that belongs to this toggle is added or updated. Existing layers, states,
    // parameters, transitions and menu controls are not changed.
    internal static partial class GameObjectToggleBuilder
    {
        internal const string LayerPrefix = "TT ";
        internal const string ParameterPrefix = "TT_";
        private const string OffStateName = "Off";
        private const string OnStateName = "On";

        // "FX, Parameters" for the files Apply writes that are not TT_ copies, or null when all are copies.
        private static string CreatorFilesText(Context c)
        {
            var files = new List<string>();
            if (c.controller != null && !AvatarCopies.IsTtCopy(c.controller)) files.Add("FX");
            if (c.parameters != null && !AvatarCopies.IsTtCopy(c.parameters)) files.Add("Parameters");
            if (c.menu != null && !AvatarCopies.IsTtCopy(c.menu)) files.Add("Menu");
            return files.Count > 0 ? string.Join(", ", files.ToArray()) : null;
        }

        // True when the last Apply stopped on an exception (not a plan error): Apply all then stops and undoes the batch
        // (full-review TT-5).
        internal static bool LastApplyThrew;

        private class Context
        {
            public GameObject avatar;
            public VRCAvatarDescriptor descriptor;
            public AnimatorController controller;
            public VRCExpressionParameters parameters;
            public VRCExpressionsMenu menu;
            public ToggleGroup group;

            // The group and all its parents, from the top group (inside the root menu) down to the group.
            // Empty for a toggle without a group.
            public List<ToggleGroup> chain = new List<ToggleGroup>();
        }

        // ------------------------------------------------------- targets & actions

        public static GameObject ResolveTarget(GameObject avatar, string targetPath)
        {
            if (avatar == null || string.IsNullOrEmpty(targetPath))
                return null;

            Transform found = avatar.transform.Find(targetPath);
            return found != null ? found.gameObject : null;
        }

        public static SkinnedMeshRenderer GetRenderer(GameObject avatar, string targetPath)
        {
            GameObject target = ResolveTarget(avatar, targetPath);
            return target != null ? target.GetComponent<SkinnedMeshRenderer>() : null;
        }

        // ------------------------------------------------------------------ plan

        public static ApplyPlan BuildPlan(
            ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar)
        {
            var plan = new ApplyPlan();
            Context c = Resolve(project, toggle, avatar, plan.errors);
            if (c == null)
                return plan;

            var run = new BuildPlanRun { project = project, toggle = toggle, avatar = avatar, plan = plan, c = c };
            run.ResolveNames();
            run.AddDbtStayError();
            run.AddParameterClashErrors();
            run.AddPuppetExtraClashErrors();
            run.PlanMenu();

            if (plan.HasErrors)
                return plan;

            run.AddActionLines();
            run.PlanNeeds();
            run.PlanClips();
            run.AddStaleLines();
            run.PlanLayerAndParameters();
            run.PlanMenuAndFiles();
            run.AddSharedWarnings();
            run.AddSyncBudgetWarning();
            run.AddWriteDefaultsWarnings();
            run.AddCombinedDbtWarning();
            run.AddLiveLines();

            return plan;
        }

        // ----------------------------------------------------------------- apply

        // Apply all and Apply menu save the files once at the end, not after each toggle (faster).
        // In a batch, Apply also leaves the DBT folders, the vector defaults layer and the final Undo record
        // to the end of the batch: once for each FX controller instead of once for each toggle.
        private static int saveBatchDepth;

        private sealed class BatchLayers
        {
            public ToggleTweakProjectData project;
            public GameObject avatar;
            public bool writeDefaults;
            public bool rebuildDbt;
            public bool keepReactionsLast;
        }

        private static readonly Dictionary<AnimatorController, BatchLayers> batchLayers = new Dictionary<AnimatorController, BatchLayers>();
        private static readonly List<UnityEngine.Object> batchFinalState = new List<UnityEngine.Object>();

        // True when the end of the last batch (the DBT / vector defaults layers, the final Undo record) threw. The caller of
        // EndSaveBatch reads it and reverts the batch (review-2026-11-25 #4). Reset when a new outer batch begins.
        internal static bool BatchEndFailed;

        // Tests only: runs at the start of the batch end, so a test can make it throw.
        internal static Action FinishBatchLayersForTest;

        internal static void BeginSaveBatch()
        {
            if (saveBatchDepth == 0)
            {
                takeOverBackups.Clear();
                BatchEndFailed = false;
            }
            saveBatchDepth++;
        }

        internal static void EndSaveBatch()
        {
            if (saveBatchDepth > 0)
                saveBatchDepth--;
            if (saveBatchDepth != 0)
                return;
            try
            {
                FinishBatchLayers();
            }
            catch (Exception exception)
            {
                BatchEndFailed = true;
                Debug.LogException(exception);
            }
            finally
            {
                batchLayers.Clear();
                batchFinalState.Clear();
                AssetDatabase.SaveAssets();
            }
        }

        // The layer work Apply left for the end of the batch, then one final Undo record of every changed file.
        private static void FinishBatchLayers()
        {
            if (FinishBatchLayersForTest != null)
                FinishBatchLayersForTest();
            foreach (KeyValuePair<AnimatorController, BatchLayers> pair in batchLayers)
            {
                AnimatorController controller = pair.Key;
                if (controller == null)
                    continue;
                Undo.RegisterCompleteObjectUndo(controller, UndoName);
                if (pair.Value.rebuildDbt)
                    RebuildDbtStructure(pair.Value.project, controller);
                if (pair.Value.keepReactionsLast)
                    KeepReactionsLayerLast(pair.Value.project, AvatarDescriptorUtility.GetDescriptor(pair.Value.avatar), controller);
                EnsureVectorDefaultsLayer(pair.Value.project, pair.Value.avatar, controller, pair.Value.writeDefaults);
                EditorUtility.SetDirty(controller);
            }
            RecordFinalState(batchFinalState.ToArray());
        }

        private static BatchLayers BatchLayersFor(ToggleTweakProjectData project, GameObject avatar, AnimatorController controller, bool writeDefaults)
        {
            BatchLayers entry;
            if (!batchLayers.TryGetValue(controller, out entry))
            {
                entry = new BatchLayers();
                batchLayers[controller] = entry;
            }
            entry.project = project;
            entry.avatar = avatar;
            entry.writeDefaults = writeDefaults;
            return entry;
        }

        private static void SaveAssetsUnlessBatch()
        {
            if (saveBatchDepth == 0)
                AssetDatabase.SaveAssets();
        }

        public static bool Apply(
            ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar, out string message)
        {
            LastApplyThrew = false; // first: a plan error returns early and must never look like a crash of an earlier Apply
            TogglePreview.Stop(); // a running Scene preview is reset before the avatar is changed
            var errors = new List<string>();
            Context c = Resolve(project, toggle, avatar, errors);
            if (c == null)
            {
                message = string.Join("\n", errors);
                return false;
            }

            ApplyPlan plan = BuildPlan(project, toggle, avatar);
            if (plan.HasErrors)
            {
                message = plan.ToText();
                return false;
            }

            // In a batch every record goes into the caller's one Undo group (an own group here would split Ctrl+Z).
            bool ownUndoGroup = saveBatchDepth == 0;
            if (ownUndoGroup)
                takeOverBackups.Clear();
            int undoGroup = UndoGroup.Begin("Apply Toggle Tweak: " + toggle.toggleName, ownUndoGroup);
            bool reverted = false; // a reverted group is collapsed once, not again in finally

            try
            {
                List<UnityEngine.Object> undoObjects = RegisterApplyUndo(project, toggle, c);

                ToggleParameterKind kind = GetKind(project, toggle);
                PuppetSwitch puppetSwitch = kind == ToggleParameterKind.Puppet ? PrepareAxisSwitch(project, toggle, c) : null;
                string parameterName = ResolveParameterName(project, toggle, c);
                List<string> puppetNames = kind == ToggleParameterKind.Puppet ? ResolvePuppetNames(project, toggle, c) : null;
                bool external = DecideParameterExternal(toggle, c, parameterName);
                string layerName = ResolveLayerName(toggle, c);
                bool writeDefaults = DetectWriteDefaults(c.controller, out _, out _);
                bool staleDbt = HasStaleDbtFlag(toggle, c.controller, parameterName);
                bool useDbt = IsDbtKind(kind) && WantsDbt(project, toggle, c.controller, parameterName);

                // Import Menu with actions: the creator's driver leaves the TT_ copy before Toggle Tweak builds its own.
                TakeOverImportedDriver(project, c.descriptor, c.controller, toggle, parameterName);

                // The binding type of material actions depends on the renderer type.
                RefreshRendererTypes(toggle, avatar);

                // Read before the layer is rebuilt without it.
                bool switchLeft = HasSwitchOnAvatar(toggle, c.controller, parameterName);
                List<string> switchFiles = null;

                toggle.parameterName = parameterName;
                toggle.parameterIsExternal = external;
                NameLiveBone(project, toggle, avatar, parameterName);
                if (puppetNames != null)
                {
                    EnsurePuppetPositions(toggle);
                    toggle.puppetParameters = new List<string>(puppetNames);
                }

                EnsureApplyClips(project, toggle, avatar, kind);

                // Remember which curves this toggle wrote, for the next apply.
                toggle.appliedBindings = toggle.actions.SelectMany(a => AppliedBindingsOf(a)).ToList();

                float defaultValue = GetDefaultValue(toggle, kind);
                ApplyAnimatorSide(project, toggle, avatar, c, kind, parameterName, puppetNames, external, layerName, writeDefaults, staleDbt, useDbt, defaultValue);
                if (kind == ToggleParameterKind.ChoiceCard)
                    RemoveLegacyChoiceLayers(c.controller, toggle);
                if (!IsSwitchless(toggle))
                    foreach (string n in puppetNames ?? new List<string> { parameterName })
                        EnsureExpressionParameterOfKind(
                            c.parameters, n, kind, defaultValue, GetSaved(project, toggle), GetSynced(project, toggle),
                            GetSyncSettings(project, toggle, kind), external);
                FinishAxisSwitch(puppetSwitch, c, puppetNames);
                if (!IsSwitchless(toggle))
                    EnsureMenuPlacement(project, toggle, c, parameterName);
                else if (switchLeft)
                    switchFiles = RemoveSwitch(project, toggle, c, parameterName);

                // Vector parts (for example lilToon Hue = _MainTexHSVG.x): keep the other parts at the
                // material's values, so they never become 0.
                if (saveBatchDepth > 0)
                    BatchLayersFor(project, avatar, c.controller, writeDefaults);
                else
                    EnsureVectorDefaultsLayer(project, avatar, c.controller, writeDefaults);

                // A Reactions card's layer stays after every layer that writes its eyelid shapes (also after this toggle's).
                if (saveBatchDepth > 0)
                    BatchLayersFor(project, avatar, c.controller, writeDefaults).keepReactionsLast = true;
                else
                    KeepReactionsLayerLast(project, c.descriptor, c.controller);

                MarkAppliedAndSave(project, toggle, c);
                if (switchFiles != null && switchFiles.Count > 0)
                    DeleteToggleTweakFiles(project, switchFiles);

                if (saveBatchDepth > 0)
                {
                    foreach (UnityEngine.Object target in undoObjects)
                        if (!batchFinalState.Contains(target))
                            batchFinalState.Add(target);
                }
                else
                    RecordFinalState(undoObjects.ToArray());
                message = "Applied '" + toggle.toggleName + "'.\n\n" + plan.ToText();
                return true;
            }
            catch (Exception exception)
            {
                LastApplyThrew = true;
                if (!ownUndoGroup)
                {
                    // In a batch the caller stops and undoes the whole batch (Apply all stays one step).
                    message = UndoGroup.Failed("Applying the toggle", exception);
                    return false;
                }
                // A half-built controller never stays: undo what this Apply changed so far (full-review TT-5).
                Undo.CollapseUndoOperations(undoGroup);
                Undo.RevertAllDownToGroup(undoGroup);
                reverted = true;
                AssetDatabase.SaveAssets();
                message = UndoGroup.FailedReverted("Applying the toggle", exception);
                return false;
            }
            finally
            {
                if (ownUndoGroup && !reverted)
                    Undo.CollapseUndoOperations(undoGroup);
            }
        }

        // Step 1 of Apply: Undo needs every asset that can change.
        private static List<UnityEngine.Object> RegisterApplyUndo(
            ToggleTweakProjectData project, ToggleConfiguration toggle, Context c)
        {
            // Undo needs every asset that can change: all menus (also the extra pages).
            var undoObjects = new List<UnityEngine.Object> { project, c.parameters, c.menu, c.controller };
            foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                if (!undoObjects.Contains(page))
                    undoObjects.Add(page);
            foreach (VRCExpressionsMenu page in GetCardPages(toggle))
                if (!undoObjects.Contains(page))
                    undoObjects.Add(page);
            // The clips Apply rewrites (and the shared Vector defaults clip): Ctrl+Z after Apply brings their curves back
            // too (full-review TT-4). New clips are new files; they stay after Undo, unused.
            foreach (AnimationClip clip in ClipsOf(toggle))
                if (!undoObjects.Contains(clip))
                    undoObjects.Add(clip);
            AnimationClip vectorDefaults = ExistingVectorDefaultsClip(project);
            if (vectorDefaults != null && !undoObjects.Contains(vectorDefaults))
                undoObjects.Add(vectorDefaults);
            Undo.RegisterCompleteObjectUndo(undoObjects.ToArray(), "Apply Toggle Tweak: " + toggle.toggleName);
            return undoObjects;
        }

        // Step 3 of Apply: the clips the toggle needs (Choice card / Puppet clips, or its On / Off clips).
        private static void EnsureApplyClips(
            ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar, ToggleParameterKind kind)
        {
            string clipFolder = ToggleAssetManager.EnsureFolder(ClipFolderFor(project, toggle));
            if (kind == ToggleParameterKind.ChoiceCard || kind == ToggleParameterKind.Puppet)
            {
                EnsureChoiceCardClips(project, toggle, clipFolder);
                if (kind == ToggleParameterKind.Puppet && PuppetAxisCount(toggle) == 4)
                    EnsurePuppetDiffClips(project, toggle, clipFolder, avatar);
            }
            else
            {
                string clipBase = ClipBaseName(project, toggle, clipFolder);
                toggle.onClip = EnsureClip(toggle.onClip, clipFolder, clipBase + "_On", toggle, true);
                toggle.offClip = EnsureClip(toggle.offClip, clipFolder, clipBase + "_Off", toggle, false);
            }
        }

        // Step 4 of Apply: the animator side. Combined DBT child, or the Animator parameters, the layer and the Off / other On state.
        private static void ApplyAnimatorSide(
            ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar, Context c, ToggleParameterKind kind,
            string parameterName, List<string> puppetNames, bool external, string layerName, bool writeDefaults,
            bool staleDbt, bool useDbt, float defaultValue)
        {
            if (useDbt)
            {
                // Combined DBT: a Float Animator parameter (the Expression parameter keeps its type: Bool, Float or a Choice card's Int) and a child of the 'TT DBT' layer.
                // layerName stays empty: it would make Remove delete the shared layer.
                EnsureAnimatorParameterOfKind(c.controller, parameterName, ToggleParameterKind.Slider, defaultValue, external);
                EnsureDbtChild(c.controller, toggle, parameterName);
                toggle.inDbt = true;
                toggle.layerName = "";
                // The leaf goes into the folder of its menu (the whole folder structure is rebuilt from the data).
                if (saveBatchDepth > 0)
                    BatchLayersFor(project, avatar, c.controller, writeDefaults).rebuildDbt = true;
                else
                    RebuildDbtStructure(project, c.controller);
            }
            else
            {
                // Stale DBT flag (its DBT entry is gone): the old DBT Float goes back to a Bool / Int (BuildPlan checked it).
                if (staleDbt && CanTurnStaleFloatBack(c.controller, parameterName, kind))
                    FloatParameterBackToKind(c.controller, parameterName, kind);
                if (puppetNames != null)
                    foreach (string n in puppetNames)
                        EnsureAnimatorParameterOfKind(c.controller, n, kind, defaultValue, external);
                else if (!IsSwitchless(toggle))
                {
                    bool added = !c.controller.parameters.Any(p => p.name == parameterName);
                    EnsureAnimatorParameterOfKind(c.controller, parameterName, kind, defaultValue, external);
                    if (added && toggle.liveSetup)
                        RememberLiveParameter(toggle, parameterName);
                }
                toggle.layerName = EnsureLayer(c.controller, layerName, toggle, parameterName, writeDefaults, kind, project, avatar);
                toggle.inDbt = false;
                if (kind == ToggleParameterKind.Toggle)
                    EnsureOffOtherOnState(project, c.controller, toggle, parameterName, writeDefaults);
            }
        }

        // ------------------------------------------------------- a card without a menu switch

        // A Reaction card whose "Menu switch" tick is off: no Expression Parameter, no menu control, no switch condition.
        // parameterName stays: it is the name the switch gets back.
        internal static bool IsSwitchless(ToggleConfiguration toggle) =>
            toggle != null && toggle.liveSetup && toggle.live != null && !toggle.live.menuSwitch;

        // The tick is off, the switch Toggle Tweak made is still on the avatar and the next Apply takes it: the same decision
        // as Apply's, so a parameter that something else keeps stays counted. parameters: of the avatar in an open scene.
        internal static bool SwitchLeaves(ToggleTweakProjectData project, ToggleConfiguration toggle, VRCExpressionParameters parameters)
        {
            if (!IsSwitchless(toggle) || !IsOnAvatar(toggle) || toggle.parameterIsExternal ||
                !toggle.live.addedParameters.Contains(toggle.parameterName))
                return false;
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.SceneAvatars().FirstOrDefault(d => d.expressionParameters == parameters);
            AnimatorController fx = descriptor != null ? GetFxAnimatorController(descriptor) : null;
            if (fx == null || descriptor.expressionsMenu == null)
                return false;
            var c = new Context { descriptor = descriptor, controller = fx, parameters = parameters, menu = descriptor.expressionsMenu };
            return AnalyzeSwitch(project, toggle, c, toggle.parameterName, RebuiltBySwitchOff(project, toggle, fx, toggle.layerName)).kept == null;
        }

        // The layers Apply writes without the switch before it removes it: the card's layer (unless it was changed by hand)
        // and its exclusive partners' "Off (other on)" states.
        private static List<string> RebuiltBySwitchOff(ToggleTweakProjectData project, ToggleConfiguration toggle,
                                                       AnimatorController fx, string layerName)
        {
            List<string> rebuilt = ExclusivePartners(project, toggle, fx).Select(t => t.layerName).ToList();
            int own = FindLayerIndex(fx, layerName);
            AnimatorStateMachine machine = own >= 0 ? fx.layers[own].stateMachine : null;
            if (machine != null && machine.states.Length == 2 && FindState(machine, IdleStateName) != null &&
                FindState(machine, LiveStateName) != null)
                rebuilt.Add(layerName);
            return rebuilt;
        }

        // Also a switch on a parameter that is not Toggle Tweak's: then only the card's layer and menu control know it.
        private static bool HasSwitchOnAvatar(ToggleConfiguration toggle, AnimatorController fx, string name)
        {
            if (!IsSwitchless(toggle) || !IsOnAvatar(toggle) || string.IsNullOrEmpty(name))
                return false;
            if (toggle.live.addedParameters.Contains(name))
                return true;
            int own = FindLayerIndex(fx, toggle.layerName);
            return own >= 0 && StateMachineUsesParameter(fx.layers[own].stateMachine, name);
        }

        private sealed class SwitchRemoval
        {
            public ControlLocation control;   // the card's menu control; null when there is none
            public bool animator, expression; // that parameter is removed
            public string kept;               // why the parameters stay; null = nothing keeps them
        }

        // Read only. rebuilt: layers Apply writes without the switch before it removes anything (the plan asks before that).
        private static SwitchRemoval AnalyzeSwitch(ToggleTweakProjectData project, ToggleConfiguration toggle, Context c,
                                                   string name, IEnumerable<string> rebuilt = null)
        {
            var found = new SwitchRemoval { control = FindToggleControlLocation(project, c.menu, name, ToggleParameterKind.Toggle) };
            List<string> users = FindParameterUsers(c.descriptor, c.controller, name, -1);
            foreach (string layer in rebuilt ?? Enumerable.Empty<string>())
                users.Remove("layer '" + layer + "'");
            users.AddRange(project.toggles.Where(t => t != null && t != toggle && t.parameterName == name)
                .Select(t => "another toggle configuration '" + t.toggleName + "'"));
            users.AddRange(project.presets.Where(p => p != null && p.parameterName == name).Select(p => "preset '" + p.presetName + "'"));
            int controls = AllMenuAssets(project, c.menu).Sum(page => page.controls.Count(
                control => control != null && control.parameter != null && control.parameter.name == name));
            if (controls > (found.control != null ? 1 : 0))
                users.Add("another menu control");

            found.kept = toggle.parameterIsExternal ? "not made by Toggle Tweak"
                : users.Count > 0 ? "still used by " + string.Join(", ", users.ToArray()) : null;
            found.expression = found.kept == null && c.parameters.parameters.Any(p => p != null && p.name == name);
            found.animator = found.kept == null && toggle.live.addedParameters.Contains(name) && c.controller.parameters.Any(p => p.name == name);
            return found;
        }

        // The menu control goes, and the two parameters when nothing else uses them. Returns the files of emptied extra menu
        // pages, for the Trash folder. A group menu stays, also when empty (a group without cards has one too).
        private static List<string> RemoveSwitch(ToggleTweakProjectData project, ToggleConfiguration toggle, Context c, string name)
        {
            SwitchRemoval found = AnalyzeSwitch(project, toggle, c, name);
            var files = new List<string>();
            if (found.control != null)
            {
                found.control.page.controls.Remove(found.control.control);
                EditorUtility.SetDirty(found.control.page);
                // In a batch the emptied page goes at its end (RemoveEmptyExtraPages): no file is moved inside it.
                if (found.control.pageIndex > 0 && saveBatchDepth == 0)
                    CleanupEmptyPage(project, c.menu, found.control.owner, found.control.pageIndex, files);
            }
            if (found.animator)
                c.controller.RemoveParameter(Array.FindIndex(c.controller.parameters, p => p.name == name));
            if (found.expression)
                c.parameters.parameters = c.parameters.parameters.Where(p => p == null || p.name != name).ToArray();
            // Taken, or kept for another user: either way it is not the card's to remove anymore.
            toggle.live.addedParameters.Remove(name);
            return files;
        }

        // Step 5 of Apply: mark the toggle applied, set every changed asset dirty and save (not inside a batch).
        private static void MarkAppliedAndSave(ToggleTweakProjectData project, ToggleConfiguration toggle, Context c)
        {
            toggle.applied = true;
            toggle.menuMoved = false;
            toggle.appliedSignature = BuildClipSignature(project, toggle);

            EditorUtility.SetDirty(c.controller);
            EditorUtility.SetDirty(c.parameters);
            foreach (VRCExpressionsMenu page in AllMenuAssets(project, c.menu))
                EditorUtility.SetDirty(page);
            foreach (VRCExpressionsMenu page in GetCardPages(toggle))
                EditorUtility.SetDirty(page);
            foreach (AnimationClip clip in ClipsOf(toggle))
                EditorUtility.SetDirty(clip);
            EditorUtility.SetDirty(project);
            SaveAssetsUnlessBatch();
        }

        // --------------------------------------------------------------- resolve

        private static Context Resolve(
            ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar, List<string> errors)
        {
            VRCAvatarDescriptor descriptor = ResolveBase(project, avatar, errors, true);
            if (descriptor == null)
                return null;
            var c = new Context { avatar = avatar, descriptor = descriptor };

            if (string.IsNullOrEmpty(toggle.toggleName))
                errors.Add("The toggle needs a name.");

            errors.AddRange(ValidateActions(toggle, avatar));
            c.controller = AddFxProblems(c.descriptor, errors);

            c.parameters = c.descriptor.expressionParameters;
            if (c.parameters == null)
                errors.Add("Assign an Expression Parameters asset in the Avatar Descriptor.");

            c.menu = c.descriptor.expressionsMenu;
            ResolveGroupChain(project, toggle.groupId, "toggle", null, errors, out c.group, out c.chain);
            if (c.menu == null)
                errors.Add(ApplyProblems.NoExpressionsMenu);
            if (toggle.liveSetup && errors.Count == 0)
                errors.AddRange(PlanLive(project, toggle, avatar, c.controller, toggle.layerName, ResolveParameterName(project, toggle, c)).errors);

            return errors.Count == 0 ? c : null;
        }

        // The other avatars in the open scenes (not the NDMF preview scene).
        internal static List<VRCAvatarDescriptor> FindOtherAvatars(VRCAvatarDescriptor self)
        {
            List<VRCAvatarDescriptor> others = AvatarDescriptorUtility.SceneAvatars();
            others.Remove(self);
            return others;
        }

        private static List<string> FindSharedUsers(
            List<VRCAvatarDescriptor> others, UnityEngine.Object asset,
            Func<VRCAvatarDescriptor, UnityEngine.Object> getter)
        {
            var names = new List<string>();
            foreach (VRCAvatarDescriptor d in others)
                if (getter(d) == asset && !names.Contains(d.gameObject.name))
                    names.Add(d.gameObject.name);
            return names;
        }

        private static void AddSharedWarning(
            ApplyPlan plan, string label, UnityEngine.Object asset, bool willChange, List<string> users)
        {
            if (!willChange || users.Count == 0)
                return;

            plan.warnings.Add("The " + label + " '" + asset.name + "' is also used by " + ToggleTweakWindow.CountText(users.Count, "other avatar", "other avatars") +
                " in the loaded scenes: " + string.Join(", ", users) +
                ". The change will affect all of them.");
        }

        // ----------------------------------------------------------------- names

        // Writes all actions of the toggle into one clip. Curves that this toggle wrote
        // earlier and that are no longer needed are removed. Curves that you added to the
        // clip by hand are kept.
        // Notes for the plan when this toggle and another toggle change the same renderer with a material value
        // and a material swap.
        public static List<string> SwapOverlapNotes(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            var notes = new List<string>();
            if (project == null || toggle == null || toggle.actions == null)
                return notes;

            foreach (ToggleAction mine in toggle.actions.Where(a => a != null))
            {
                bool isValue = mine.actionType == ToggleActionType.MaterialProperty;
                bool isSwap = mine.actionType == ToggleActionType.MaterialSwap;
                if (!isValue && !isSwap)
                    continue;

                foreach (ToggleConfiguration other in project.toggles)
                {
                    if (other == null || other.actions == null)
                        continue;
                    foreach (ToggleAction theirs in other.actions)
                    {
                        if (theirs == null || theirs == mine || theirs.targetPath != mine.targetPath)
                            continue;
                        bool overlap = isValue ? theirs.actionType == ToggleActionType.MaterialSwap
                                               : theirs.actionType == ToggleActionType.MaterialProperty;
                        if (!overlap)
                            continue;
                        ToggleAction swap = isSwap ? mine : theirs;
                        ToggleAction value = isValue ? mine : theirs;
                        string note = "'" + (isValue ? other.toggleName : toggle.toggleName) + "' swaps material slot " + swap.materialSlot +
                                      " on '" + LastPart(mine.targetPath) + "', and '" + (isValue ? toggle.toggleName : other.toggleName) +
                                      "' changes '" + value.materialProperty + "' there. The value works on every material that has this " +
                                      "property name; a Renamed name only works on its own material, so check it with the swapped-in material too.";
                        if (!notes.Contains(note))
                            notes.Add(note);
                    }
                }
            }
            return notes;
        }

        private static string LastPart(string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;
            int slash = path.LastIndexOf('/');
            return slash >= 0 ? path.Substring(slash + 1) : path;
        }

        private static string BindingKey(ToggleAction action)
        {
            return action.targetPath + "|" + action.BindingTypeName + "|" + action.BindingProperty;
        }

        private static AnimationClip EnsureClip(
            AnimationClip clip, string folder, string name, ToggleConfiguration toggle, bool toggleOn)
        {
            if (clip == null)
            {
                string assetPath = folder + "/" + name + ".anim";
                AnimationClip existingClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
                if (existingClip != null)
                {
                    // A file with this name exists: overwrite it (keeps the same GUID).
                    clip = existingClip;
                    clip.ClearCurves();
                }
                else
                {
                    clip = new AnimationClip { name = name };
                    AssetDatabase.CreateAsset(clip, assetPath);
                }
            }

            if (!GuardClipWrite(clip, toggle.actions.Any(a => a != null) || toggle.appliedBindings.Any(b => b != null)))
                return clip;

            foreach (AppliedBinding old in toggle.appliedBindings)
            {
                if (old == null || toggle.actions.Any(a => IsSameBinding(old, a)))
                    continue;

                if (IsMaterialSlotProperty(old.propertyName))
                    AnimationUtility.SetObjectReferenceCurve(clip, ToReferenceBinding(old.path, old.typeName, old.propertyName), null);
                else
                    AnimationUtility.SetEditorCurve(
                        clip, ToEditorBinding(old.path, old.typeName, old.propertyName), null);
            }

            foreach (ToggleAction action in toggle.actions)
            {
                if (action.actionType == ToggleActionType.MaterialSwap)
                {
                    // A material slot: the On or Off material, from the first frame.
                    Material material = action.GetMaterial(toggleOn);
                    AnimationUtility.SetObjectReferenceCurve(clip,
                        ToReferenceBinding(action.targetPath, action.BindingTypeName, action.BindingProperty), ConstantKeys(material));
                    continue;
                }

                foreach (KeyValuePair<string, float> curve in ActionCurves(action, toggleOn))
                    AnimationUtility.SetEditorCurve(clip,
                        ToEditorBinding(action.targetPath, action.BindingTypeName, curve.Key),
                        ConstantCurve(curve.Value));
            }

            EditorUtility.SetDirty(clip);
            // Save the clip file now, as EnsureCardClip does: a new clip that is only marked dirty can be imported again from its
            // empty first version and lose its curves (review #8).
            if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(clip)))
                AssetDatabase.SaveAssetIfDirty(clip);
            return clip;
        }

        // The curve of a value a clip holds: one key at 0. The Blink setup's Off clip keeps two keys (0 and 1/60 s), because its
        // state moves on at exit time and needs a clip one frame long.
        internal static AnimationCurve ConstantCurve(float value) => new AnimationCurve(new Keyframe(0f, value));

        // The same for a material slot.
        internal static ObjectReferenceKeyframe[] ConstantKeys(UnityEngine.Object value) =>
            new[] { new ObjectReferenceKeyframe { time = 0f, value = value } };

        private static string EnsureLayer(
            AnimatorController controller, string layerName, ToggleConfiguration toggle,
            string parameterName, bool writeDefaults, ToggleParameterKind kind, ToggleTweakProjectData project = null,
            GameObject avatar = null)
        {
            int index = FindLayerIndex(controller, layerName);
            if (index < 0)
            {
                index = AddLayerFullWeight(controller, layerName);
                if (toggle.liveSetup && kind == ToggleParameterKind.Toggle)
                    index = PlaceNewLiveLayer(controller, project, index);
            }

            AnimatorControllerLayer layer = controller.layers[index];
            AnimatorStateMachine machine = layer.stateMachine;

            if (toggle.loopSetup && kind == ToggleParameterKind.Toggle)
            {
                // Blink setup: Off (reset once), Idle (the loop while a picked gesture is held), On (the loop).
                EnsureLoopStates(machine, toggle, parameterName, writeDefaults, layer.name);
                return layer.name;
            }

            if (toggle.reactionSetup && kind == ToggleParameterKind.Toggle)
            {
                // Eyes setup, Reactions: Idle / Headpat / Poke Both / Poke L / Poke R, layer weight 0 while idle.
                if (EnsureReactionStates(controller, machine, toggle, index, writeDefaults, layer.name))
                    SetReactionLayerWeightZero(controller, index);
                return layer.name;
            }

            if (toggle.liveSetup && kind == ToggleParameterKind.Toggle)
            {
                // Reaction card: Idle / Live, layer weight 0 while idle.
                if (EnsureLiveStates(project, controller, machine, toggle, avatar, index, writeDefaults, layer.name, parameterName))
                    SetReactionLayerWeightZero(controller, index);
                return layer.name;
            }

            if (kind == ToggleParameterKind.Slider)
            {
                toggle.layerName = layer.name;
                EnsureSliderStates(controller, machine, toggle, parameterName, writeDefaults);
                return layer.name;
            }

            if (kind == ToggleParameterKind.Puppet)
            {
                toggle.layerName = layer.name;
                EnsurePuppetStates(controller, machine, toggle, PuppetParameterNames(toggle), writeDefaults);
                return layer.name;
            }

            if (kind == ToggleParameterKind.ChoiceCard)
            {
                toggle.layerName = layer.name;
                EnsureChoiceCardStates(machine, toggle, parameterName, writeDefaults);
                return layer.name;
            }

            AnimatorState off = FindState(machine, OffStateName);
            AnimatorState on = FindState(machine, OnStateName);

            if (off == null && on == null && machine.states.Length == 0)
            {
                off = AddStateForUndo(machine, OffStateName, new Vector3(300f, 0f, 0f));
                on = AddStateForUndo(machine, OnStateName, new Vector3(300f, 100f, 0f));

                SetMotion(off, toggle.offClip);
                SetMotion(on, toggle.onClip);
                off.writeDefaultValues = writeDefaults;
                on.writeDefaultValues = writeDefaults;

                AddBoolTransition(off, on, parameterName, true);
                AddBoolTransition(on, off, parameterName, false);
            }
            else if (off != null && on != null)
            {
                // The layer already exists. Only fill empty motions and update the default state.
                if (off.motion == null) SetMotion(off, toggle.offClip);
                if (on.motion == null) SetMotion(on, toggle.onClip);
            }
            else
            {
                Debug.LogWarning("Toggle Tweak: layer '" + layer.name +
                    "' has a different structure than expected. It was left unchanged.");
                return layer.name;
            }

            UseFloatConditions(controller, machine);
            SetDefaultState(machine, toggle.defaultEnabled ? on : off);
            EditorUtility.SetDirty(machine);
            return layer.name;
        }

        // A Bool toggle whose Animator parameter is already a Float (the creator's Direct Blend Tree weight, a Modular Avatar
        // proxy that another part still uses): If / IfNot never fire on a Float, so the toggle would do nothing in play.
        // Its conditions test the Float against 0.5 instead (VRChat sends a Bool parameter as 0 / 1). The other way round, a
        // Greater / Less 0.5 left on a parameter that is a Bool now (the Float went when the creator's part was taken over) goes back to If / IfNot.
        internal static void UseFloatConditions(AnimatorController controller, AnimatorStateMachine machine)
        {
            AnimatorControllerParameter[] parameters = controller.parameters;
            foreach (AnimatorTransitionBase transition in MenuImportScanner.AllTransitions(machine))
            {
                AnimatorCondition[] conditions = transition.conditions;
                bool changed = false;
                for (int i = 0; i < conditions.Length; i++)
                {
                    AnimatorCondition condition = conditions[i];
                    AnimatorControllerParameter parameter = parameters.FirstOrDefault(p => p.name == condition.parameter);
                    if (parameter == null)
                        continue;
                    if ((condition.mode == AnimatorConditionMode.If || condition.mode == AnimatorConditionMode.IfNot) &&
                        parameter.type == AnimatorControllerParameterType.Float)
                    {
                        conditions[i].mode = condition.mode == AnimatorConditionMode.If ? AnimatorConditionMode.Greater : AnimatorConditionMode.Less;
                        conditions[i].threshold = 0.5f;
                        changed = true;
                    }
                    else if ((condition.mode == AnimatorConditionMode.Greater || condition.mode == AnimatorConditionMode.Less) &&
                             Mathf.Approximately(condition.threshold, 0.5f) && parameter.type == AnimatorControllerParameterType.Bool)
                    {
                        conditions[i].mode = condition.mode == AnimatorConditionMode.Greater ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot;
                        conditions[i].threshold = 0f;
                        changed = true;
                    }
                }
                if (!changed)
                    continue;
                Undo.RecordObject(transition, "Toggle Tweak: Float conditions");
                transition.conditions = conditions;
                EditorUtility.SetDirty(transition);
            }
        }

        private static AnimatorStateTransition AddBoolTransition(AnimatorState from, AnimatorState to, string parameterName, bool whenTrue)
        {
            AnimatorStateTransition transition = AddInstantTransition(from, to);
            transition.AddCondition(
                whenTrue ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, parameterName);
            return transition;
        }

        // A transition with no exit time, no blend and no interruption, and no condition yet.
        private static AnimatorStateTransition AddInstantTransition(AnimatorState from, AnimatorState to)
        {
            AnimatorStateTransition transition = AddTransitionForUndo(from, to);
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = 0f;
            transition.exitTime = 0f;
            transition.interruptionSource = TransitionInterruptionSource.None;
            return transition;
        }
    }
}

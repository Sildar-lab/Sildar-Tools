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
    // The steps of GameObjectToggleBuilder.BuildPlan (nested BuildPlanRun), moved out of GameObjectToggleBuilder.cs unchanged.

    internal static partial class GameObjectToggleBuilder
    {
        // The steps of BuildPlan. The fields have the names of the old locals of BuildPlan, so every step reads as it did
        // inside the one long method; BuildPlan creates the run, then calls the steps in this order.
        private sealed class BuildPlanRun
        {
            public ToggleTweakProjectData project;
            public ToggleConfiguration toggle;
            public GameObject avatar;
            public ApplyPlan plan;
            public Context c;
            public ToggleParameterKind kind;
            public string parameterName;
            public List<string> puppetNames;
            public string layerName;
            public bool staleDbt;
            public bool useDbt;
            public AnimatorControllerParameter animParam;
            public bool staleFloatBack;
            public VRCExpressionParameters.Parameter exprParam;
            public MenuPlan menuPlan;
            public bool card;
            public bool puppet;
            public bool needLayer;
            public bool needAnimParam;
            public bool needExprParam;
            public SyncSettings sync;
            public bool external;
            public bool needSyncUpdate;
            public SwitchRemoval switchOff = new SwitchRemoval(); // a card without a menu switch: what Apply takes of the old one

            // Kind, parameter / layer names, puppet names, kind errors, take-over plan.
            public void ResolveNames()
            {
                kind = GetKind(project, toggle);
                parameterName = ResolveParameterName(project, toggle, c);
                puppetNames = IsPuppet(toggle) ? ResolvePuppetNames(project, toggle, c) : null;
                layerName = ResolveLayerName(toggle, c);
                AddKindErrors(toggle, parameterName, plan.errors);
                AddPuppetApplyErrors(toggle, plan.errors);
                PlanTakeOver(c.descriptor, toggle, c.controller, parameterName, plan);
            }

            // Combined DBT: the stale flag, whether the toggle uses the DBT, and the error when it cannot stay in it.
            public void AddDbtStayError()
            {
                // Combined DBT: a plain toggle can be a child of the shared 'TT DBT' layer instead of having its own layer.
                // A card marked as DBT whose DBT entry is gone is planned like a fresh card (plan tt-dbt-stale-flag).
                staleDbt = HasStaleDbtFlag(toggle, c.controller, parameterName);
                useDbt = IsDbtKind(kind) && WantsDbt(project, toggle, c.controller, parameterName);
                if (useDbt && toggle.inDbt && !staleDbt)
                {
                    string dbtBlocker = GetDbtBlocker(project, toggle);
                    if (dbtBlocker.Length > 0)
                    {
                        // Sync DBT is the way out, unless it cannot move the card back either: then say what blocks that too.
                        string backBlocker = GetMigrateBackBlocker(project, toggle, c.controller);
                        plan.errors.Add(ApplyProblems.DbtCannotStay + ": " + dbtBlocker + (backBlocker.Length == 0
                            ? " Press the orange Sync DBT button at the top (it moves the toggle back to its own FX layer), then Apply again."
                            : " Sync DBT cannot move it back to its own FX layer either: " + backBlocker +
                              " Fix that first, then press the orange Sync DBT button at the top and Apply again."));
                    }
                }
            }

            // Errors for an Animator or Expression parameter of another type.
            public void AddParameterClashErrors()
            {
                if (IsSwitchless(toggle))
                    return; // no switch is written, so its name can clash with nothing

                // Check for conflicts with existing content.
                animParam =
                    c.controller.parameters.FirstOrDefault(p => p.name == parameterName);
                // A taken-over driver frees its parameter during Apply, so its old type does not block.
                // A stale DBT card that gets its own layer turns its old DBT Float back into a Bool / Int (when nothing else uses the Float).
                staleFloatBack = staleDbt && !useDbt && CanTurnStaleFloatBack(c.controller, parameterName, kind);
                // A Bool toggle on a Float Animator parameter that stays (a creator's Direct Blend Tree weight, a Modular Avatar
                // proxy another part still uses) works when the avatar already pairs it with a Bool Expression parameter:
                // its conditions test the Float against 0.5 (UseFloatConditions). A Float with no such Expression parameter stays an error.
                bool boolOnFloat = animParam != null && !useDbt && kind == ToggleParameterKind.Toggle &&
                                   animParam.type == AnimatorControllerParameterType.Float && !WillTakeOver(toggle, c.controller) && !staleFloatBack &&
                                   c.parameters.parameters.Any(p => p != null && p.name == parameterName && p.valueType == VRCExpressionParameters.ValueType.Bool);
                if (boolOnFloat)
                    plan.warnings.Add("Parameter '" + parameterName + "' is a Float in the FX controller. " +
                                      "This toggle tests it against 0.5, so it works; the Float stays.");
                else if (animParam != null && animParam.type != (useDbt ? AnimatorControllerParameterType.Float : AnimatorTypeOf(kind)) &&
                    !WillTakeOver(toggle, c.controller) && !staleFloatBack)
                    plan.errors.Add("Parameter '" + parameterName + "'" + ApplyProblems.FxTypeClash +
                                    animParam.type + ", but this toggle needs " + (useDbt ? "Float" : KindTypeName(kind)) +
                                    ". Use another parameter name" +
                                    (IsOnAvatar(toggle) ? ", or remove the toggle from the avatar first." : "."));

                exprParam = c.parameters.parameters
                    .FirstOrDefault(p => p != null && p.name == parameterName);
                if (exprParam != null && exprParam.valueType != ExpressionTypeOf(kind))
                    plan.errors.Add("Parameter '" + parameterName + "'" + ApplyProblems.ExpressionTypeClash +
                                    exprParam.valueType + ", but this toggle needs " + KindTypeName(kind) +
                                    ". Use another parameter name" +
                                    (IsOnAvatar(toggle) ? ", or remove the toggle from the avatar first." : "."));
            }

            // The same errors for the extra parameters of a puppet card.
            public void AddPuppetExtraClashErrors()
            {
                if (puppetNames != null)
                    foreach (string extra in puppetNames.Skip(1))
                    {
                        AnimatorControllerParameter other = c.controller.parameters.FirstOrDefault(p => p.name == extra);
                        if (other != null && other.type != AnimatorControllerParameterType.Float)
                            plan.errors.Add("Parameter '" + extra + "'" + ApplyProblems.FxTypeClash + other.type + ", but a puppet needs Float. Use another parameter name.");
                        VRCExpressionParameters.Parameter otherExpr = c.parameters.parameters.FirstOrDefault(p => p != null && p.name == extra);
                        if (otherExpr != null && otherExpr.valueType != VRCExpressionParameters.ValueType.Float)
                            plan.errors.Add("Parameter '" + extra + "'" + ApplyProblems.ExpressionTypeClash + otherExpr.valueType + ", but a puppet needs Float. Use another parameter name.");
                    }
            }

            // Menu placement for the whole chain of groups.
            public void PlanMenu()
            {
                if (IsSwitchless(toggle))
                {
                    menuPlan = PlanSwitchOff();
                    return;
                }

                // Menu placement for the whole chain of groups. Every menu on the chain is checked here,
                // before anything is changed.
                menuPlan = PlanMenuChanges(project, toggle, c, parameterName, plan);
            }

            // The menu part of a card without a menu switch: nothing is added; a switch still on the avatar is taken.
            private MenuPlan PlanSwitchOff()
            {
                var menu = new MenuPlan();
                if (!HasSwitchOnAvatar(toggle, c.controller, parameterName))
                    return menu;
                switchOff = AnalyzeSwitch(project, toggle, c, parameterName, RebuiltBySwitchOff(project, toggle, c.controller, layerName));

                if (switchOff.control != null)
                {
                    menu.modify.Add("Remove menu control '" + switchOff.control.control.name + "' from " +
                                    OwnerLabel(c.menu, switchOff.control.owner) + " (the menu switch is off)");
                    menu.rootTouched = switchOff.control.owner == null;
                }
                if (switchOff.animator) menu.modify.Add("Remove Animator parameter '" + parameterName + "'");
                if (switchOff.expression) menu.modify.Add("Remove Expression parameter '" + parameterName + "'");
                if (switchOff.kept != null)
                    plan.warnings.Add("Parameter '" + parameterName + "' stays on the avatar (" + switchOff.kept + ").");
                menu.anyChange = menu.modify.Count > 0;
                return menu;
            }

            // Action lines, action warnings, the creator's files warning and the Choice card lines.
            public void AddActionLines()
            {
                card = kind == ToggleParameterKind.ChoiceCard;
                puppet = puppetNames != null;
                foreach (ToggleAction action in toggle.actions)
                    plan.actions.Add(card || puppet ? DescribeCardAction(action, avatar) : DescribeAction(action, avatar));

                // Warnings from actions, for example a material property that was not found.
                plan.warnings.AddRange(GetActionWarnings(toggle, avatar));
                // STYLE.md: work on TT_ copies, never the creator's files, and say so. Not blocked, only said (full-review TT-24).
                string creatorFiles = CreatorFilesText(c);
                if (creatorFiles != null)
                    plan.warnings.Add("Changes the creator's own " + creatorFiles + " (not TT_ copies). Make TT copies in Settings to keep the originals.");
                if (card)
                {
                    plan.warnings.AddRange(GetChoiceCardWarnings(toggle));
                    if (toggle.legacyLayerNames != null && toggle.legacyLayerNames.Count > 0)
                        plan.modify.Add("Remove " + ToggleTweakWindow.CountText(toggle.legacyLayerNames.Count, "old FX layer", "old FX layers") + " of the options: " +
                                        string.Join(", ", toggle.legacyLayerNames.Select(n => "'" + n + "'").ToArray()) +
                                        " (a layer that was changed by hand is kept)");
                }
            }

            // What is missing on the avatar (layer, parameters, sync update) and the external parameter warning.
            public void PlanNeeds()
            {
                needLayer = useDbt ? !DbtHasChild(c.controller, parameterName) : FindLayerIndex(c.controller, layerName) < 0;
                needAnimParam = puppet ? puppetNames.Any(n => !c.controller.parameters.Any(p => p.name == n)) : animParam == null;
                needExprParam = puppet ? puppetNames.Any(n => !c.parameters.parameters.Any(p => p != null && p.name == n)) : exprParam == null;
                sync = GetSyncSettings(project, toggle, kind);
                external = DecideParameterExternal(toggle, c, parameterName);
                needSyncUpdate = !needExprParam && !external && SyncDiffers(exprParam, kind, sync);
                if (IsSwitchless(toggle))
                    needAnimParam = needExprParam = needSyncUpdate = external = false;
                if (external && (!needAnimParam || !needExprParam))
                    plan.warnings.Add("Parameter '" + parameterName + "' already exists. It is reused unchanged. Remove will not delete it.");
            }

            // Clip lines (create or refresh).
            public void PlanClips()
            {
                string clipFolder = ClipFolderFor(project, toggle);
                if (card || puppet)
                {
                    string cardBase = CardClipBaseName(project, toggle, clipFolder);
                    foreach (ChoiceOption option in CardOptions(toggle))
                    {
                        if (option.clip == null) plan.create.Add("Clip: " + clipFolder + "/" + cardBase + "_V" + option.value + ".anim");
                        else plan.modify.Add("Clip (refresh actions): " + AssetDatabase.GetAssetPath(option.clip));
                    }
                }
                else
                {
                    string clipBase = ClipBaseName(project, toggle, clipFolder);
                    if (toggle.onClip == null) plan.create.Add("Clip: " + clipFolder + "/" + clipBase + "_On.anim");
                    else plan.modify.Add("Clip (refresh actions): " + AssetDatabase.GetAssetPath(toggle.onClip));
                    if (toggle.offClip == null) plan.create.Add("Clip: " + clipFolder + "/" + clipBase + "_Off.anim");
                    else plan.modify.Add("Clip (refresh actions): " + AssetDatabase.GetAssetPath(toggle.offClip));
                }
            }

            // Stale DBT flag lines.
            public void AddStaleLines()
            {
                if (staleDbt)
                    plan.warnings.Add("Was marked as DBT, but its DBT entry is gone. " +
                                      (useDbt ? "Apply builds its blend tree again." : "It gets its own FX layer."));
                if (staleFloatBack)
                    plan.modify.Add("Animator parameter '" + parameterName + "': Float -> " + KindTypeName(kind) + " (it was a DBT parameter)");
            }

            // FX layer, Animator and Expression parameter lines and the sync update.
            public void PlanLayerAndParameters()
            {
                if (useDbt) AddDbtPlanLines(plan, c, project, toggle, parameterName, kind);
                else if (needLayer) plan.create.Add("FX layer '" + layerName + "' with " +
                    (kind == ToggleParameterKind.Slider ? "one state and a blend tree"
                        : puppet ? (PuppetAxisCount(toggle) == 4 ? "one state and a Direct blend tree (Center clip + 4 difference clips)" : "one state and a 2D blend tree with the 5 position clips")
                        : card ? "one state per option (" + CardOptions(toggle).Count + ")"
                        : toggle.liveSetup ? "states Idle and Live" : "states Off and On"));
                else if (card) plan.modify.Add("FX layer '" + layerName + "': states and transitions of the options");
                if (puppet)
                {
                    foreach (string n in puppetNames)
                    {
                        if (!c.controller.parameters.Any(p => p.name == n)) plan.create.Add("Animator Float parameter '" + n + "'");
                        if (!c.parameters.parameters.Any(p => p != null && p.name == n))
                            plan.create.Add("Expression Float parameter '" + n + "' (" + (GetSaved(project, toggle) ? "saved" : "not saved") + ", " +
                                (GetSynced(project, toggle) ? "synced, " + DescribeSync(kind, sync) : "not synced") + ")");
                    }
                }
                else if (needAnimParam) plan.create.Add("Animator " + (useDbt ? "Float" : KindTypeName(kind)) + " parameter '" + parameterName + "'");
                if (!puppet && needExprParam) plan.create.Add("Expression " + KindTypeName(kind) + " parameter '" + parameterName + "' (" +
                    (GetSaved(project, toggle) ? "saved" : "not saved") + ", " + (GetSynced(project, toggle) ? "synced, " + DescribeSync(kind, sync) : "not synced") + ")");
                if (needSyncUpdate) plan.modify.Add("Expression parameter '" + parameterName + "': " +
                    DescribeSyncChange(exprParam, kind, sync));
            }

            // Menu lines, the files that change, and the already-on-the-avatar warning.
            public void PlanMenuAndFiles()
            {
                plan.create.AddRange(menuPlan.create);

                if (needLayer || needAnimParam || switchOff.animator)
                    plan.modify.Add("FX controller: " + AssetDatabase.GetAssetPath(c.controller));
                if (needExprParam || needSyncUpdate || switchOff.expression)
                    plan.modify.Add("Expression Parameters: " + AssetDatabase.GetAssetPath(c.parameters));
                plan.modify.AddRange(menuPlan.modify);

                if (!needLayer && !needAnimParam && !needExprParam && !needSyncUpdate && !menuPlan.anyChange)
                    plan.warnings.Add("This toggle is already on the avatar. Applying again refreshes the clips and the default state.");
            }

            // Shared asset warnings, swap notes and the vector defaults layer line.
            public void AddSharedWarnings()
            {
                // Shared asset warnings. The other avatars of the scene are searched once.
                List<VRCAvatarDescriptor> otherAvatars = FindOtherAvatars(c.descriptor);
                AddSharedWarning(plan, "FX controller", c.controller, needLayer || needAnimParam || switchOff.animator,
                    FindSharedUsers(otherAvatars, c.controller, d => AvatarDescriptorUtility.GetFxController(d, false)));
                // A material value and a material swap on the same renderer: a value or a Renamed name belongs to one
                // material, so after a swap it may do nothing on the new material.
                foreach (string note in SwapOverlapNotes(project, toggle))
                    plan.warnings.Add(note);
                if (UsesVectorParts(toggle))
                    plan.modify.Add("FX layer '" + VectorDefaultsLayerName + "': keeps the other parts of the Vector properties " +
                                    "of this toggle at the material's values (created if needed).");
                AddSharedWarning(plan, "Expression Parameters", c.parameters, needExprParam || needSyncUpdate || switchOff.expression,
                    FindSharedUsers(otherAvatars, c.parameters, d => d.expressionParameters));
                AddSharedWarning(plan, "Expressions Menu", c.menu, menuPlan.rootTouched,
                    FindSharedUsers(otherAvatars, c.menu, d => d.expressionsMenu));
            }

            // Sync budget.
            public void AddSyncBudgetWarning()
            {
                // Sync budget.
                if (needExprParam || needSyncUpdate)
                {
                    int current = c.parameters.CalcTotalCost();
                    int cost = puppet
                        ? puppetNames.Sum(n => SyncCostOf(project, toggle, kind, sync) - ExistingCost(c.parameters.parameters.FirstOrDefault(p => p != null && p.name == n)))
                        : SyncCostOf(project, toggle, kind, sync) - ExistingCost(exprParam);
                    int after = current + cost;
                    int max = VRCExpressionParameters.MAX_PARAMETER_COST;
                    if (current > max)
                        plan.warnings.Add("Sync budget is over the limit (" + current + " / " + max +
                            " bits). This toggle adds " + ToggleTweakWindow.CountText(cost, "bit", "bits") + ". To save bits, use fewer parameters or one Choice card instead of several toggles.");
                    else if (after > max)
                        plan.warnings.Add("This toggle would raise the sync budget to " + after + " / " + max + " bits.");
                    else if (cost != 0)
                        plan.warnings.Add("Sync budget: " + current + " -> " + after + " / " + max + " bits.");
                }
            }

            // Write Defaults.
            public void AddWriteDefaultsWarnings()
            {
                // Write Defaults.
                bool writeDefaults = DetectWriteDefaults(c.controller, out int onCount, out int offCount);
                if (needLayer)
                {
                    plan.warnings.Add("New states will use Write Defaults " + (writeDefaults ? "on" : "off") +
                        " (existing states: " + onCount + " on, " + offCount + " off).");
                    if (onCount > 0 && offCount > 0)
                        plan.warnings.Add("The existing FX controller mixes Write Defaults on and off. Toggle Tweak matches the majority and does not change existing states.");
                }
            }

            // Reaction card: the name an unnamed PhysBone gets, and the card's notes (its errors came with Resolve).
            public void AddLiveLines()
            {
                if (!toggle.liveSetup)
                    return;
                LiveWanted wanted = PlanLive(project, toggle, avatar, c.controller, toggle.layerName, parameterName);
                if (wanted.naming != null)
                    plan.modify.Add(wanted.naming);
                plan.warnings.AddRange(wanted.notes);
            }

            // Combined DBT is on but the toggle gets its own layer.
            public void AddCombinedDbtWarning()
            {
                if (!useDbt && project.combinedDbt && IsDbtKind(kind))
                {
                    string why = !string.IsNullOrEmpty(toggle.layerName)
                        ? "it already has its own FX layer (use 'Move into DBT' or the DBT sync to move it)"
                        : GetDbtBlocker(project, toggle);
                    if (why.Length == 0)
                        why = FxReaderBlocker(project, toggle, c.controller, parameterName);
                    if (why.Length > 0)
                        plan.warnings.Add("Combined DBT is on, but this toggle gets its own FX layer: " + why);
                }
            }
        }
    }
}

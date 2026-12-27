using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;

namespace Sildar.ToggleTweak.Editor
{
    // One FX layer that Apply rules would make: Idle -> Fire when the trigger is met, Fire -> Idle when it is not.
    internal class RuleLayerPlan
    {
        public string layerName;
        public string summary;
        public string triggerParameter;
        // True: the trigger is "parameter is true". False: "parameter is false".
        public bool fireWhenTrue;
        public List<string> targetParameters = new List<string>();
        // The value the driver sets on every target.
        public bool targetValue;
        // A Choice trigger reads its Int parameter: fires when it equals (Link) or differs from (Requires) triggerValue.
        public bool triggerIsInt;
        public int triggerValue;
        // Parallel to targetParameters: the value the driver sets (Bool 1 / 0, Choice option value).
        public List<float> targetValues = new List<float>();
        // True when the plan involves a Choice card; then the signature carries the option values too.
        public bool usesChoice;
    }

    // The result of the dry run. Nothing is changed by it.
    internal class RuleReport
    {
        public readonly List<string> problems = new List<string>();
        public readonly List<RuleLayerPlan> plans = new List<RuleLayerPlan>();
        public int oldLayerCount;
        public bool HasProblems { get { return problems.Count > 0; } }
    }

    // Phase 3, stage 2: applies the rules (Exclusive, Link, Requires) to the avatar with Parameter Drivers.
    // Rules live in their own FX layers whose names start with RuleLayerPrefix. No other layer, parameter
    // or menu item is touched, and no parameter is added.
    // (A partial of the toggle builder, so it can reuse its private helpers.)
    internal static partial class GameObjectToggleBuilder
    {
        internal const string RuleLayerPrefix = "TT_Rule_";
        private const string RuleIdleState = "Idle";
        private const string RuleFireState = "Fire";

        // ------------------------------------------------------------ avatar

        private static AnimatorController ResolveRuleController(GameObject avatar, List<string> problems)
        {
            if (avatar == null)
            {
                problems.Add("Select the avatar in the Settings tab first.");
                return null;
            }

            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (descriptor == null)
            {
                problems.Add("Add a VRC Avatar Descriptor to the avatar.");
                return null;
            }

            return AddFxProblems(descriptor, problems);
        }

        private static int CountRuleLayers(AnimatorController controller)
        {
            return controller.layers.Count(l => l.name != null && l.name.StartsWith(RuleLayerPrefix, StringComparison.Ordinal));
        }

        // The number of TT_Rule_ layers on the avatar FX controller, or -1 (and problems) when there is no controller.
        internal static int CountRuleLayersOnAvatar(GameObject avatar, List<string> problems)
        {
            AnimatorController controller = ResolveRuleController(avatar, problems);
            return controller == null ? -1 : CountRuleLayers(controller);
        }

        // ------------------------------------------------------------ plan

        internal static string RuleToggleName(ToggleConfiguration toggle)
        {
            return string.IsNullOrEmpty(toggle.toggleName) ? "(no name)" : toggle.toggleName;
        }

        private static string RuleToggleIssue(ToggleConfiguration toggle, AnimatorController controller)
        {
            // First: such a card keeps a parameterName that is not on the avatar.
            if (IsSwitchless(toggle))
                return "has no menu switch, so a rule cannot use it. Tick 'Menu switch' on its card or take it out of the rule.";
            if (!toggle.applied || string.IsNullOrEmpty(toggle.parameterName))
                return "is not applied to the avatar yet.";
            if (controller != null && !controller.parameters.Any(p => p.name == toggle.parameterName))
                return "has no parameter in the FX controller.";
            return null;
        }

        private static string RuleOptionName(ToggleConfiguration card, int value)
        {
            ChoiceOption option = card.choiceOptions == null ? null : card.choiceOptions.FirstOrDefault(o => o != null && o.value == value);
            return option == null || string.IsNullOrEmpty(option.optionName) ? "option " + value : option.optionName;
        }

        // The value a driver sets on a target: Link on (Bool 1 / the slot's option), Requires off (Bool 0 / option 0 = Default).
        private static float RuleTargetValue(ToggleRule rule, int slot, ToggleConfiguration target)
        {
            if (target.kind == ToggleKind.Choice)
                return rule.type == ToggleRuleType.Link ? rule.OptionAt(slot) : 0f;
            return rule.type == ToggleRuleType.Link ? 1f : 0f;
        }

        private static RuleLayerPlan NewRulePlan(
            ToggleRule rule, string ruleKey, ToggleConfiguration source, int sourceSlot, bool fireWhenTrue, bool targetValue,
            List<ToggleConfiguration> targets, List<int> targetSlots, HashSet<string> usedNames)
        {
            string baseName = RuleLayerPrefix + rule.type + "_" + Sanitize(RuleToggleName(source)) + "_" + ruleKey;
            string layerName = baseName;
            int counter = 2;
            while (!usedNames.Add(layerName))
                layerName = baseName + "_" + counter++;

            var plan = new RuleLayerPlan
            {
                layerName = layerName,
                triggerParameter = source.parameterName,
                fireWhenTrue = fireWhenTrue,
                targetValue = targetValue
            };
            if (source.kind == ToggleKind.Choice)
            {
                plan.triggerIsInt = true;
                plan.triggerValue = rule.OptionAt(sourceSlot);
                plan.usesChoice = true;
            }
            var names = new List<string>();
            for (int i = 0; i < targets.Count; i++)
            {
                ToggleConfiguration target = targets[i];
                float value = RuleTargetValue(rule, targetSlots[i], target);
                plan.targetParameters.Add(target.parameterName);
                plan.targetValues.Add(value);
                if (target.kind == ToggleKind.Choice)
                {
                    plan.usesChoice = true;
                    names.Add(RuleToggleName(target) + " = " + RuleOptionName(target, (int)value));
                }
                else
                    names.Add(RuleToggleName(target) + " " + (targetValue ? "on" : "off"));
            }

            string trigger = source.kind == ToggleKind.Choice
                ? RuleToggleName(source) + " is " + (fireWhenTrue ? "" : "not ") + RuleOptionName(source, plan.triggerValue)
                : RuleToggleName(source) + " is " + (fireWhenTrue ? "on" : "off");
            // Bool-only rules keep the old text: "when A is on: B, C on".
            plan.summary = plan.usesChoice
                ? "when " + trigger + ": " + string.Join(", ", names.ToArray())
                : "when " + trigger + ": " + string.Join(", ", targets.Select(t => RuleToggleName(t)).ToArray()) + " " + (targetValue ? "on" : "off");
            return plan;
        }

        // A Choice card in a Link / Requires slot. Slot 0 is the trigger: it needs an option above 0 (option 0 is on after
        // load, so it would fire at once). A Link target needs an option (0 = Default is fine); a Requires target is set
        // to 0 and needs none. False (and a problem) when the slot cannot be built.
        internal static bool CheckChoiceSlot(
            ToggleRule rule, int slot, ToggleConfiguration card, AnimatorController controller, string label, List<string> problems)
        {
            string name = RuleToggleName(card);
            bool ok = true;
            if (controller != null)
            {
                AnimatorControllerParameter parameter = controller.parameters.FirstOrDefault(p => p.name == card.parameterName);
                if (parameter != null && parameter.type != AnimatorControllerParameterType.Int)
                {
                    problems.Add(label + ": " + name + " has a " + parameter.type + " parameter and is not a Choice (Int).");
                    ok = false;
                }
            }
            bool isTrigger = slot == 0;
            if (!isTrigger && rule.type != ToggleRuleType.Link)
                return ok;

            int option = rule.OptionAt(slot);
            if (option < 0)
            {
                problems.Add(label + ": pick an option of " + name + ".");
                return false;
            }
            if (isTrigger && option == 0)
            {
                problems.Add(label + ": option 0 of " + name + " cannot be the trigger (it is on when the avatar loads).");
                ok = false;
            }
            if (card.choiceOptions == null || !card.choiceOptions.Any(o => o != null && o.value == option))
            {
                problems.Add(label + ": " + name + " has no option " + option + " any more.");
                ok = false;
            }
            return ok;
        }

        // The dry run. It reads the project and the avatar and changes nothing.
        // getWarnings gives the stage 1 warnings of a rule; a rule with a warning is a problem and is never applied.
        internal static RuleReport CheckRules(
            ToggleTweakProjectData project, GameObject avatar, Func<ToggleRule, List<string>> getWarnings)
        {
            var report = new RuleReport();
            AnimatorController controller = ResolveRuleController(avatar, report.problems);
            if (controller != null)
                report.oldLayerCount = CountRuleLayers(controller);
            if (project == null)
            {
                report.problems.Add("No Toggle Tweak data.");
                return report;
            }
            if (project.rules == null)
                return report;

            var usedNames = new HashSet<string>();
            var reportedToggles = new HashSet<string>();
            int number = 0;
            foreach (ToggleRule rule in project.rules)
            {
                number++;
                if (rule == null)
                    continue;
                string label = "Rule " + number + " (" + rule.type + ")";

                List<string> warnings = getWarnings != null ? getWarnings(rule) : new List<string>();
                if (warnings.Count > 0)
                {
                    foreach (string warning in warnings)
                        report.problems.Add(label + ": " + warning);
                    continue;
                }

                var toggles = new List<ToggleConfiguration>();
                bool ok = true;
                bool choiceAllowed = rule.type != ToggleRuleType.Exclusive;
                for (int slot = 0; slot < rule.toggleIds.Count; slot++)
                {
                    string id = rule.toggleIds[slot];
                    ToggleConfiguration toggle = project.toggles.FirstOrDefault(t => t != null && t.Id == id);
                    bool isChoice = toggle != null && toggle.kind == ToggleKind.Choice && choiceAllowed;
                    if (toggle == null || (toggle.kind != ToggleKind.Toggle && !isChoice))
                    {
                        report.problems.Add(label + ": a toggle is missing or is not a Bool toggle" + (choiceAllowed ? " or Choice card." : "."));
                        ok = false;
                        continue;
                    }
                    string issue = RuleToggleIssue(toggle, controller);
                    if (issue != null)
                    {
                        if (reportedToggles.Add(toggle.Id + issue))
                            report.problems.Add(RuleToggleName(toggle) + " " + issue);
                        ok = false;
                    }
                    if (isChoice && !CheckChoiceSlot(rule, slot, toggle, controller, label, report.problems))
                        ok = false;
                    toggles.Add(toggle);
                }
                // The same Choice card on both sides: the layer would read and write one Int.
                foreach (string dup in rule.toggleIds.GroupBy(i => i).Where(g => g.Count() > 1).Select(g => g.Key))
                {
                    ToggleConfiguration card = project.toggles.FirstOrDefault(t => t != null && t.Id == dup);
                    if (card != null && card.kind == ToggleKind.Choice)
                    {
                        report.problems.Add(label + ": " + RuleToggleName(card) + " is on both sides of the rule.");
                        ok = false;
                    }
                }
                if (!ok)
                    continue;

                string ruleKey = string.IsNullOrEmpty(rule.Id) ? "r" + number : Short(rule.Id, 4);
                var sources = new List<ToggleConfiguration>();
                switch (rule.type)
                {
                    case ToggleRuleType.Exclusive:
                        sources.AddRange(toggles);
                        break;
                    default:
                        sources.Add(toggles[0]);
                        break;
                }

                foreach (ToggleConfiguration source in sources)
                {
                    // The trigger must be a Bool Animator parameter (a toggle in the Combined DBT has a Float one).
                    // A Choice trigger was checked for an Int one in CheckChoiceSlot.
                    if (controller != null && source.kind == ToggleKind.Toggle)
                    {
                        AnimatorControllerParameter parameter = controller.parameters.FirstOrDefault(p => p.name == source.parameterName);
                        if (parameter != null && parameter.type != AnimatorControllerParameterType.Bool)
                        {
                            if (reportedToggles.Add(source.Id + "float"))
                                report.problems.Add(RuleToggleName(source) + " has a " + parameter.type +
                                                    " parameter (Combined DBT) and cannot be the trigger of a rule.");
                            continue;
                        }
                    }

                    var targets = new List<ToggleConfiguration>();
                    var targetSlots = new List<int>();
                    for (int slot = 0; slot < toggles.Count; slot++)
                    {
                        if (toggles[slot].Id == source.Id)
                            continue;
                        targets.Add(toggles[slot]);
                        targetSlots.Add(slot);
                    }
                    int sourceSlot = toggles.IndexOf(source);
                    bool whenTrue = rule.type != ToggleRuleType.Requires;
                    bool value = rule.type == ToggleRuleType.Link;
                    report.plans.Add(NewRulePlan(rule, ruleKey, source, sourceSlot, whenTrue, value, targets, targetSlots, usedNames));
                }
            }
            return report;
        }

        // ------------------------------------------------------------ apply and remove

        // A text that describes the layers a rule set would make. Compared with the saved one for the status dot.
        internal static string RuleSignature(RuleReport report)
        {
            var parts = new List<string>();
            foreach (RuleLayerPlan plan in report.plans)
            {
                string part = plan.layerName + "|" + plan.triggerParameter + "|" + plan.fireWhenTrue + "|" +
                              string.Join(",", plan.targetParameters.ToArray()) + "|" + plan.targetValue;
                // Only a Choice rule adds its option values: the signature of a Bool-only rule stays as saved (Rules dot).
                if (plan.usesChoice)
                    part += "|" + (plan.triggerIsInt ? plan.triggerValue.ToString() : "-") + "|" +
                            string.Join(",", plan.targetValues.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray());
                parts.Add(part);
            }
            return string.Join(";", parts.ToArray());
        }

        internal static bool ApplyRules(
            ToggleTweakProjectData project, GameObject avatar, Func<ToggleRule, List<string>> getWarnings, out string message)
        {
            RuleReport report = CheckRules(project, avatar, getWarnings);
            if (report.HasProblems)
            {
                message = "Cannot apply:\n  - " + string.Join("\n  - ", report.problems.ToArray());
                return false;
            }

            AnimatorController controller = ResolveRuleController(avatar, new List<string>());
            if (controller == null)
            {
                message = "The FX controller was not found.";
                return false;
            }

            int undoGroup = UndoGroup.Begin("Apply Toggle Tweak rules");

            try
            {
                // The project too: appliedRulesSignature is written below, and Undo must bring the old one back (Rules dot).
                Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { controller, project }, "Apply Toggle Tweak rules");

                // Idempotent: all old rule layers go first, then the layers of all valid rules are added.
                int replaced = RemoveRuleLayers(controller);
                bool writeDefaults = DetectWriteDefaults(controller, out _, out _);
                AnimationClip empty = EnsureEmptyClip(project);
                foreach (RuleLayerPlan plan in report.plans)
                    AddRuleLayer(controller, plan, writeDefaults, empty);

                EditorUtility.SetDirty(controller);
                SaveAssetsUnlessBatch();
                RecordFinalState(controller);

                project.appliedRulesSignature = RuleSignature(report);
                EditorUtility.SetDirty(project);

                message = "Applied rules: " + "Layers created: " + report.plans.Count + ", old layers replaced: " + replaced + ".";
                return true;
            }
            catch (Exception exception)
            {
                message = UndoGroup.Failed("Applying the rules", exception);
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }

        internal static bool RemoveRules(GameObject avatar, out string message)
        {
            var problems = new List<string>();
            AnimatorController controller = ResolveRuleController(avatar, problems);
            if (controller == null)
            {
                message = string.Join("\n", problems.ToArray());
                return false;
            }

            int undoGroup = UndoGroup.Begin("Remove Toggle Tweak rules");

            try
            {
                Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { controller }, "Remove Toggle Tweak rules");
                int removed = RemoveRuleLayers(controller);

                EditorUtility.SetDirty(controller);
                SaveAssetsUnlessBatch();
                RecordFinalState(controller);

                message = "Rule layers removed: " + removed + ".";
                return true;
            }
            catch (Exception exception)
            {
                message = UndoGroup.Failed("Removing the rules", exception);
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }

        // Removes only the layers whose name starts with the rule prefix. Returns how many were removed.
        private static int RemoveRuleLayers(AnimatorController controller)
        {
            int removed = 0;
            for (int i = controller.layers.Length - 1; i >= 0; i--)
            {
                string name = controller.layers[i].name;
                if (name == null || !name.StartsWith(RuleLayerPrefix, StringComparison.Ordinal))
                    continue;
                GameObjectToggleBuilder.RemoveLayerWithTrees(controller, i);
                removed++;
            }
            return removed;
        }

        // Int trigger: equals (whenEquals) or differs from the value.
        private static AnimatorStateTransition AddIntTransition(AnimatorState from, AnimatorState to, string parameterName, int value, bool whenEquals)
        {
            AnimatorStateTransition transition = AddInstantTransition(from, to);
            transition.AddCondition(whenEquals ? AnimatorConditionMode.Equals : AnimatorConditionMode.NotEqual, value, parameterName);
            return transition;
        }

        private static void AddRuleLayer(AnimatorController controller, RuleLayerPlan plan, bool writeDefaults, AnimationClip empty)
        {
            int index = AddLayerFullWeight(controller, plan.layerName);
            AnimatorStateMachine machine = controller.layers[index].stateMachine;
            AnimatorState idle = AddStateForUndo(machine, RuleIdleState, new Vector3(300f, 0f, 0f));
            idle.writeDefaultValues = writeDefaults;
            AnimatorState fire = AddStateForUndo(machine, RuleFireState, new Vector3(300f, 100f, 0f));
            fire.writeDefaultValues = writeDefaults;

            if (plan.triggerIsInt)
            {
                AddIntTransition(idle, fire, plan.triggerParameter, plan.triggerValue, plan.fireWhenTrue);
                AddIntTransition(fire, idle, plan.triggerParameter, plan.triggerValue, !plan.fireWhenTrue);
            }
            else
            {
                AddBoolTransition(idle, fire, plan.triggerParameter, plan.fireWhenTrue);
                AddBoolTransition(fire, idle, plan.triggerParameter, !plan.fireWhenTrue);
            }

            SetMotion(idle, empty);
            SetMotion(fire, empty);
            SetDefaultState(machine, idle);

            RecordNow(fire);
            VRCAvatarParameterDriver driver = fire.AddStateMachineBehaviour<VRCAvatarParameterDriver>();
            Undo.RegisterCreatedObjectUndo(driver, UndoName);
            RecordNow(driver);
            driver.localOnly = false;
            driver.debugString = "";
            driver.parameters = plan.targetParameters.Select((name, i) => new VRC_AvatarParameterDriver.Parameter
            {
                type = VRC_AvatarParameterDriver.ChangeType.Set,
                name = name,
                value = i < plan.targetValues.Count ? plan.targetValues[i] : (plan.targetValue ? 1f : 0f)
            }).ToList();

            EditorUtility.SetDirty(driver);
            EditorUtility.SetDirty(machine);
        }
    }
}

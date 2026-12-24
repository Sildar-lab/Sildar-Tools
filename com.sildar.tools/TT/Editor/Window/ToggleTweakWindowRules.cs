using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Phase 3, stage 1: rules between Bool toggles (Exclusive, Link, Requires). Data, editor UI, tree lines and checks only.
    // Nothing here changes the avatar, the Animator or any avatar asset.
    public partial class ToggleTweakWindow
    {
        private static readonly string[] RuleTypeNames = { "Exclusive", "Link", "Requires" };

        // How often each Bool toggle name is used (the popup label then adds the menu name).
        private readonly Dictionary<string, int> ruleNameCounts = new Dictionary<string, int>();

        // The report box of the rules section (Check, Apply rules, Remove rules). It is cleared when a rule changes.
        private VisualElement rulesReportHost;
        private string rulesReportTitle;
        private bool rulesReportBad;
        private List<string> rulesReportProblems = new List<string>();
        private List<string> rulesReportInfo = new List<string>();


        // Changes the rules with Undo, saves the data and redraws the tree and the rules section.
        private void EditRules(string undoName, Action change)
        {
            rulesReportTitle = null;
            Undo.RecordObject(projectData, "Toggle Tweak: " + undoName);
            if (projectData.rules == null)
                projectData.rules = new List<ToggleRule>();
            change();
            MarkDirty();
            RebuildList();
        }

        private void AddRule(string firstToggleId)
        {
            var newRule = new ToggleRule();
            newRule.EnsureId();
            newRule.type = ToggleRuleType.Exclusive;
            if (!string.IsNullOrEmpty(firstToggleId))
                newRule.toggleIds.Add(firstToggleId);
            projectData.rules.Add(newRule);
        }

        private ToggleConfiguration FindRuleToggle(string toggleId)
        {
            if (string.IsNullOrEmpty(toggleId))
                return null;
            return projectData.toggles.FirstOrDefault(t => t != null && t.Id == toggleId);
        }

        // Link and Requires rules take Choice cards too (with an option); Exclusive stays Bool-only.
        private static bool RuleAllowsChoice(ToggleRule rule)
        {
            return rule != null && rule.type != ToggleRuleType.Exclusive;
        }

        // Sets the option of slot i (-1 = none), padding the parallel list first.
        private static void SetSlotOption(ToggleRule rule, int slot, int value)
        {
            if (rule.slotOptions == null)
                rule.slotOptions = new List<int>();
            while (rule.slotOptions.Count <= slot)
                rule.slotOptions.Add(-1);
            rule.slotOptions[slot] = value;
        }

        // The slot shows an option popup: a Choice card, as trigger (slot 0) or as a Link target. A Requires target is set to 0.
        private bool SlotNeedsOption(ToggleRule rule, int slot)
        {
            ToggleConfiguration card = FindRuleToggle(rule.toggleIds[slot]);
            return card != null && card.kind == ToggleKind.Choice && RuleAllowsChoice(rule) &&
                   (slot == 0 || rule.type == ToggleRuleType.Link);
        }

        private string RuleToggleLabel(string toggleId, bool choiceOk = false)
        {
            if (string.IsNullOrEmpty(toggleId))
                return "(none)";
            ToggleConfiguration toggle = FindRuleToggle(toggleId);
            if (toggle == null)
                return "(missing toggle)";
            string text = GameObjectToggleBuilder.RuleToggleName(toggle);
            bool choice = toggle.kind == ToggleKind.Choice && choiceOk;
            if (toggle.kind != ToggleKind.Toggle && !choice)
                return text + " (not Bool)";
            int count;
            if (ruleNameCounts.TryGetValue(text, out count) && count > 1)
            {
                ToggleGroup group = string.IsNullOrEmpty(toggle.groupId) ? null : GameObjectToggleBuilder.FindGroup(projectData, toggle.groupId);
                string menu = group != null ? (group.groupName ?? "").Replace('/', '-') : "Root";
                text += " (" + menu + ")";
            }
            return choice ? text + " (Choice)" : text;
        }

        // ------------------------------------------------------------ rules section

        // Fold state of the Rules section (memory only, not saved). Default: open.
        private bool rulesFolded;

        private VisualElement BuildRulesSection()
        {
            ruleNameCounts.Clear();
            foreach (ToggleConfiguration toggle in projectData.toggles)
            {
                if (toggle == null || (toggle.kind != ToggleKind.Toggle && toggle.kind != ToggleKind.Choice))
                    continue;
                string key = GameObjectToggleBuilder.RuleToggleName(toggle);
                int count;
                ruleNameCounts.TryGetValue(key, out count);
                ruleNameCounts[key] = count + 1;
            }

            if (projectData.rules == null)
                projectData.rules = new List<ToggleRule>();

            var section = new VisualElement();
            section.style.marginTop = 10;
            section.style.paddingTop = 4;
            section.style.borderTopWidth = 1;
            section.style.borderTopColor = ToggleTweakStyle.BoxBorder;

            var header = new VisualElement();
            ToggleTweakUi.Row(header);
            header.style.flexWrap = Wrap.Wrap;
            header.Add(MakeFoldButton(rulesFolded, () =>
            {
                rulesFolded = !rulesFolded;
                RebuildTreeList();
            }));
            var title = new Label("Rules (" + projectData.rules.Count + ")");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.fontSize = 13;
            // The buttons sit at the right edge (ADR 2026-11-23, Sildar 2026-11-28): the title does not grow, the button group has an auto left margin.
            ToggleTweakUi.Flex(title, 0, 0);
            title.tooltip = RulesTitleTip;
            rulesTitle = title;
            header.Add(title);
            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.style.flexShrink = 1;
            buttons.style.justifyContent = Justify.FlexStart;
            buttons.style.marginLeft = StyleKeyword.Auto;
            buttons.Add(MakeRulesHeaderButton("Preview", null, CheckRulesClicked));
            rulesDot = MakeStatusDot(ToggleTweakStyle.Grey);
            rulesDot.style.alignSelf = Align.Center;
            buttons.Add(rulesDot);
            buttons.Add(MakeRulesHeaderButton("Apply rules", null, () => ApplyRulesClicked()));
            buttons.Add(ToggleTweakUi.MakeRedTrashButton("Remove rules", RemoveRulesClicked, 3f));
            buttons.Add(MakeRulesHeaderButton("+ Rule", null, () => EditRules("Add Rule", () => AddRule(null))));
            header.Add(buttons);
            section.Add(header);
            UpdateRulesDot();

            // Folded: the report and the rule boxes are hidden (the header row stays).
            rulesReportHost = new VisualElement();
            rulesReportHost.style.display = rulesFolded ? DisplayStyle.None : DisplayStyle.Flex;
            section.Add(rulesReportHost);
            FillRulesReport();

            var ruleBoxes = new VisualElement();
            ruleBoxes.style.display = rulesFolded ? DisplayStyle.None : DisplayStyle.Flex;
            foreach (ToggleRule item in projectData.rules)
                if (item != null)
                    ruleBoxes.Add(BuildRuleBox(item));
            section.Add(ruleBoxes);
            return section;
        }

        // ------------------------------------------------------------ apply (stage 2)

        private void ShowRulesReport(string title, bool bad, List<string> problems, List<string> info)
        {
            rulesReportTitle = title;
            rulesReportBad = bad;
            rulesReportProblems = problems ?? new List<string>();
            rulesReportInfo = info ?? new List<string>();
            FillRulesReport();
        }

        private void FillRulesReport()
        {
            if (rulesReportHost == null)
                return;
            rulesReportHost.Clear();
            if (rulesReportTitle == null)
            {
                rulesReportHost.style.display = DisplayStyle.None;
                return;
            }

            rulesReportHost.style.display = DisplayStyle.Flex;
            var box = new VisualElement();
            ToggleTweakStyle.StyleBox(box);
            box.style.marginTop = 3;
            ToggleTweakUi.Pad(box, 3, 4, 3, 4);

            var title = new Label(rulesReportTitle);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.fontSize = 11;
            title.style.whiteSpace = WhiteSpace.Normal;
            title.style.color = rulesReportBad ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText;
            box.Add(title);

            foreach (string line in rulesReportProblems)
                box.Add(MakeRulesReportLine(line, ToggleTweakStyle.Orange));
            foreach (string line in rulesReportInfo)
                box.Add(MakeRulesReportLine(line, ToggleTweakStyle.LightGrey));
            rulesReportHost.Add(box);
        }

        private void ShowRuleCheck(string prefix, RuleReport report)
        {
            var info = new List<string>();
            if (report.plans.Count == 0)
                info.Add("No layers would be created.");
            else
            {
                info.Add(report.HasProblems ? "Layers for the valid rules (" + report.plans.Count + "):" : "Would create " + CountText(report.plans.Count, "layer", "layers") + ":");
                foreach (RuleLayerPlan plan in report.plans.Take(12))
                    info.Add("  " + plan.layerName + ": " + plan.summary);
                if (report.plans.Count > 12)
                    info.Add("  ... and " + (report.plans.Count - 12) + " more");
            }
            info.Add("Would replace old " + GameObjectToggleBuilder.RuleLayerPrefix + " layers: " + report.oldLayerCount + ".");

            string title = report.HasProblems
                ? prefix + ": " + CountText(report.problems.Count, "problem", "problems")
                : prefix + ": OK";
            ShowRulesReport(title, report.HasProblems, report.problems, info);
        }

        // Dot between Check and Apply rules: green = the rule layers on the avatar match the rules, orange = not applied,
        // changed or problems, grey = no avatar.
        private VisualElement rulesDot;
        private Label rulesTitle; // its tooltip says why the dot is orange
        private const string RulesTitleTip = "Rules between Bool toggles. Apply rules writes them as TT_Rule_ layers.";

        private void UpdateRulesDot()
        {
            if (rulesDot == null || projectData == null)
                return;

            Color color;
            string why = null;
            if (avatarRoot == null)
                color = ToggleTweakStyle.Grey;
            else
            {
                RuleReport report;
                string tip;
                bool ok = GetRulesState(out report, out tip) == CheckLevel.Ok;
                color = ok ? ToggleTweakStyle.Green : ToggleTweakStyle.Orange;
                if (!ok)
                    why = tip;
            }
            rulesDot.style.backgroundColor = color;
            if (rulesTitle != null)
                rulesTitle.tooltip = WithReason(RulesTitleTip, why);
        }

        // The one place that decides if the rules match the avatar. Used by the Rules dot and by the Console tab.
        // Ok = green dot, Warning = orange dot. The avatar must not be null.
        private CheckLevel GetRulesState(out RuleReport report, out string tip)
        {
            report = GameObjectToggleBuilder.CheckRules(projectData, avatarRoot, GetRuleWarnings);
            if (report.HasProblems)
            {
                tip = "The rules have problems. Press Preview.";
                return CheckLevel.Warning;
            }
            if (report.plans.Count == 0)
            {
                bool clean = report.oldLayerCount == 0;
                tip = clean ? "No rules, and no rule layers on the avatar." : "There are no rules, but the avatar still has rule layers.";
                return clean ? CheckLevel.Ok : CheckLevel.Warning;
            }
            if (report.oldLayerCount == report.plans.Count &&
                projectData.appliedRulesSignature == GameObjectToggleBuilder.RuleSignature(report))
            {
                tip = "The rules are applied.";
                return CheckLevel.Ok;
            }
            tip = "The rules are not applied yet, or they changed. Press Apply rules.";
            return CheckLevel.Warning;
        }

        private void CheckRulesClicked()
        {
            RuleReport report = GameObjectToggleBuilder.CheckRules(projectData, avatarRoot, GetRuleWarnings);
            ShowRuleCheck("Preview", report);
            UpdateRulesDot();
        }

        private void ApplyRulesClicked(bool skipConfirm = false)
        {
            RuleReport report = GameObjectToggleBuilder.CheckRules(projectData, avatarRoot, GetRuleWarnings);
            if (report.HasProblems)
            {
                ShowRuleCheck("Cannot apply", report);
                return;
            }

            if (!skipConfirm && !EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Apply rules to '" + avatarRoot.name + "'?\n\nNew layers: " + report.plans.Count + ". Old " + GameObjectToggleBuilder.RuleLayerPrefix + " layers that are replaced: " + report.oldLayerCount + " (in the FX controller).\n\nOther layers are not changed. You can undo it with Edit > Undo.",
                    "Apply", "Cancel"))
                return;

            string message;
            bool success = GameObjectToggleBuilder.ApplyRules(projectData, avatarRoot, GetRuleWarnings, out message);
            ActionLog.Add("Apply rules", success ? message : "Apply failed: " + message, success ? ActionLevel.Ok : ActionLevel.Error);
            if (success)
            {
                Debug.Log("Toggle Tweak: " + message);
                ShowRulesReport(message, false, null, null);
            }
            else
                ShowRulesReport("Apply failed", true, new List<string>(message.Split('\n')), null);
            UpdateRulesDot();
        }

        private void RemoveRulesClicked()
        {
            var problems = new List<string>();
            int count = GameObjectToggleBuilder.CountRuleLayersOnAvatar(avatarRoot, problems);
            if (count < 0)
            {
                ShowRulesReport("Cannot remove", true, problems, null);
                return;
            }
            if (count == 0)
            {
                ShowRulesReport("No " + GameObjectToggleBuilder.RuleLayerPrefix + " layers on the avatar.", false, null, null);
                return;
            }

            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Remove rules from '" + avatarRoot.name + "'? This removes " + count + " " + GameObjectToggleBuilder.RuleLayerPrefix + (count == 1 ? " layer" : " layers") + " from the FX controller.\n\nOther layers are not changed. You can undo it with Edit > Undo.",
                    "Remove", "Cancel"))
                return;

            string message;
            bool success = GameObjectToggleBuilder.RemoveRules(avatarRoot, out message);
            ActionLog.Add("Remove rules", success ? message : "Remove failed: " + message, success ? ActionLevel.Ok : ActionLevel.Error);
            if (success)
            {
                Debug.Log("Toggle Tweak: " + message);
                ShowRulesReport(message, false, null, null);
            }
            else
                ShowRulesReport("Remove failed", true, new List<string>(message.Split('\n')), null);
            UpdateRulesDot();
        }

        
private VisualElement BuildRuleBox(ToggleRule rule)
        {
            ToggleRule captured = rule;
            if (captured.toggleIds == null)
                captured.toggleIds = new List<string>();

            var box = new VisualElement();
            ToggleTweakStyle.StyleBox(box);
            box.style.marginTop = 3;
            ToggleTweakUi.Pad(box, 3, 4, 3, 4);

            var top = new VisualElement();
            ToggleTweakUi.Row(top);

            var types = new List<string>(RuleTypeNames);
            var typePopup = new PopupField<string>("", types, Mathf.Clamp((int)captured.type, 0, types.Count - 1));
            typePopup.style.width = 100;
            typePopup.style.flexShrink = 1;
            typePopup.style.minWidth = 0;
            typePopup.style.marginLeft = 0;
            RelaxMinWidth(typePopup);
            typePopup.tooltip = "Exclusive: one on at a time. Link: A on turns the others on. Requires: the others work only while A is on.";
            typePopup.RegisterValueChangedCallback(evt =>
            {
                int at = types.IndexOf(evt.newValue);
                if (at < 0 || at == (int)captured.type)
                    return;
                EditRules("Change Rule Type", () => captured.type = (ToggleRuleType)at);
            });
            top.Add(typePopup);

            // "+" and the red remove button sit together at the right edge (ADR 2026-11-23, Sildar 2026-11-28).
            var add = MakeSmallButton("+", "Add a toggle to this rule.", () => EditRules("Add Rule Toggle", () => captured.toggleIds.Add("")));
            StyleBarButton(add, ToggleTweakStyle.DarkGrey, Color.white);

            top.Add(MakeRowEnd(add, MakeRemoveButton(() => EditRules("Remove Rule", () => projectData.rules.Remove(captured)))));
            box.Add(top);

            if (captured.toggleIds.Count > 0)
            {
                var slots = new VisualElement();
                slots.style.flexDirection = FlexDirection.Row;
                slots.style.flexWrap = Wrap.Wrap;
                for (int i = 0; i < captured.toggleIds.Count; i++)
                    slots.Add(BuildRuleSlot(captured, i));
                box.Add(slots);
            }

            foreach (string warning in GetRuleWarnings(captured))
            {
                var label = new Label(warning);
                label.tooltip = warning;
                label.style.color = ToggleTweakStyle.Orange;
                label.style.fontSize = 10;
                label.style.marginTop = 1;
                ToggleTweakUi.Ellipsis(label, true);
                box.Add(label);
            }
            return box;
        }

        private VisualElement BuildRuleSlot(ToggleRule rule, int index)
        {
            ToggleRule captured = rule;
            int slot = index;
            string ruleId = captured.Id;
            string current = captured.toggleIds[slot] ?? "";

            var holder = new VisualElement();
            ToggleTweakUi.Row(holder);
            ToggleTweakUi.Flex(holder, 1, 1);
            holder.style.flexBasis = 130;
            holder.style.minWidth = 110;
            holder.style.marginTop = 2;
            holder.style.marginRight = 4;

            string caption = null;
            if (captured.type == ToggleRuleType.Link)
                caption = slot == 0 ? "A" : "then";
            else if (captured.type == ToggleRuleType.Requires)
                caption = slot == 0 ? "A" : "needs A";
            if (caption != null)
            {
                var captionLabel = new Label(caption);
                captionLabel.style.fontSize = 10;
                captionLabel.style.color = ToggleTweakStyle.LightGrey;
                captionLabel.style.flexShrink = 0;
                captionLabel.style.marginRight = 3;
                holder.Add(captionLabel);
            }

            // The Bool toggles (Link / Requires: and the Choice cards) grouped by menu (the toggle picker).
            // A chosen toggle that is no longer listed stays listed.
            bool choiceOk = RuleAllowsChoice(captured);
            var popup = MakeTogglePicker(choiceOk ? "A Bool toggle or a Choice card of this rule." : "A Bool toggle of this rule.",
                () => captured.toggleIds[slot] ?? "",
                () =>
                {
                    var ids = new List<string>();
                    foreach (ToggleConfiguration toggle in projectData.toggles)
                        if (toggle != null && !GameObjectToggleBuilder.IsSwitchless(toggle) &&
                            (toggle.kind == ToggleKind.Toggle || (choiceOk && toggle.kind == ToggleKind.Choice)))
                            ids.Add(toggle.Id);
                    string now = captured.toggleIds[slot] ?? "";
                    if (now != "" && !ids.Contains(now))
                        ids.Add(now);
                    return ids;
                },
                id => RuleToggleLabel(id, choiceOk), true,
                pickedId =>
                {
                    // The rule object may be an old one (Undo made new objects): act on the live rule with this id.
                    ToggleRule live = LiveRule(ruleId);
                    if (live == null || slot >= live.toggleIds.Count)
                    {
                        RebuildList();   // the row is old (Undo or another data): draw the rules again
                        return;
                    }
                    string picked = pickedId ?? "";
                    if (picked == (live.toggleIds[slot] ?? ""))
                        return;
                    EditRules("Change Rule Toggle", () =>
                    {
                        live.toggleIds[slot] = picked;
                        if (live.slotOptions != null && slot < live.slotOptions.Count)
                            live.slotOptions[slot] = -1;   // an option belongs to the old card
                    });
                });
            StretchPicker(popup);
            popup.style.marginRight = 0;
            holder.Add(popup);

            if (SlotNeedsOption(captured, slot))
                holder.Add(BuildRuleOptionPopup(captured, slot));

            if (slot > 0)
            {
                holder.Add(MakeSmallRemoveButton(() =>
                {
                    ToggleRule live = LiveRule(ruleId);
                    if (live == null || slot >= live.toggleIds.Count)
                    {
                        RebuildList();   // the row is old (Undo or another data): draw the rules again
                        return;
                    }
                    EditRules("Remove Rule Toggle", () =>
                    {
                        live.toggleIds.RemoveAt(slot);
                        if (live.slotOptions != null && slot < live.slotOptions.Count)
                            live.slotOptions.RemoveAt(slot);
                    });
                }));
            }
            return holder;
        }

        // The option of a Choice card in a rule slot. -1 = none yet (a warning asks for one). The trigger (slot 0) cannot
        // use option 0 (it is on after load): it is listed with the reason, and picking it puts the popup back. A saved
        // value that no longer fits stays listed so the warning can name it.
        private VisualElement BuildRuleOptionPopup(ToggleRule rule, int slot)
        {
            string ruleId = rule.Id;
            ToggleConfiguration card = FindRuleToggle(rule.toggleIds[slot]);
            card.EnsureChoiceOptions();
            int current = rule.OptionAt(slot);
            var values = new List<int> { -1 };
            values.AddRange(card.choiceOptions.Where(o => o != null).Select(o => o.value).Distinct().OrderBy(v => v));
            if (current >= 0 && !values.Contains(current))
                values.Add(current);
            System.Func<int, string> label = v =>
            {
                if (v < 0)
                    return "(option)";
                ChoiceOption option = card.FindChoiceOption(v);
                string text = option == null ? v + ": (missing)" : v + ": " + (string.IsNullOrEmpty(option.optionName) ? "Option " + v : option.optionName);
                return slot == 0 && v == 0 ? text + " (default, can't trigger)" : text;
            };
            PopupField<int> popup = null;
            popup = MakeFixedPopup(values, Mathf.Max(0, values.IndexOf(current)), 96f,
                slot == 0 ? "The option of this Choice that triggers the rule. Option 0 is the default: it is on when the avatar loads, so it cannot trigger." : "The option the rule sets this Choice to.",
                value =>
                {
                    if (slot == 0 && value == 0)
                    {
                        // Option 0 cannot be the trigger: keep the saved option.
                        ToggleRule saved = LiveRule(ruleId);
                        int keep = saved != null && slot < saved.toggleIds.Count ? saved.OptionAt(slot) : -1;
                        popup.SetValueWithoutNotify(values.Contains(keep) ? keep : -1);
                        return;
                    }
                    ToggleRule live = LiveRule(ruleId);
                    if (live == null || slot >= live.toggleIds.Count)
                    {
                        RebuildList();
                        return;
                    }
                    if (value == live.OptionAt(slot))
                        return;
                    EditRules("Change Rule Option", () => SetSlotOption(live, slot, value));
                }, label, false);
            popup.style.marginLeft = 3;
            return popup;
        }

        // The rule with this id in the open Avatar Data, or null (Undo or another data replaced it).
        private ToggleRule LiveRule(string ruleId)
        {
            return projectData != null && projectData.rules != null && !string.IsNullOrEmpty(ruleId)
                ? projectData.rules.FirstOrDefault(r => r != null && r.Id == ruleId)
                : null;
        }

        // ------------------------------------------------------------ checks

        private List<string> GetRuleWarnings(ToggleRule rule)
        {
            var warnings = new List<string>();
            List<string> ids = rule.toggleIds;
            int filled = 0;
            var seen = new HashSet<string>();
            var duplicates = new List<string>();

            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i];
                if (string.IsNullOrEmpty(id))
                {
                    warnings.Add("Slot " + (i + 1) + ": no toggle chosen.");
                    continue;
                }
                filled++;
                ToggleConfiguration toggle = FindRuleToggle(id);
                if (toggle == null)
                    warnings.Add("Slot " + (i + 1) + ": toggle no longer exists.");
                else if (GameObjectToggleBuilder.IsSwitchless(toggle))
                    warnings.Add("Slot " + (i + 1) + ": " + GameObjectToggleBuilder.RuleToggleName(toggle) +
                                 " has no menu switch, so a rule cannot use it. Tick 'Menu switch' on its card or pick another.");
                else if (toggle.kind == ToggleKind.Choice && RuleAllowsChoice(rule))
                    GameObjectToggleBuilder.CheckChoiceSlot(rule, i, toggle, null, "Slot " + (i + 1), warnings);
                else if (toggle.kind != ToggleKind.Toggle)
                    warnings.Add("Slot " + (i + 1) + ": " + GameObjectToggleBuilder.RuleToggleName(toggle) + " is not a Bool toggle" + (RuleAllowsChoice(rule) ? " or Choice card." : "."));

                if (!seen.Add(id) && !duplicates.Contains(id))
                    duplicates.Add(id);
            }

            if (filled < 2)
                warnings.Add("A rule needs at least 2 toggles.");

            foreach (string id in duplicates)
            {
                ToggleConfiguration toggle = FindRuleToggle(id);
                warnings.Add("Same toggle twice: " + (toggle != null ? GameObjectToggleBuilder.RuleToggleName(toggle) : "(missing)") + ".");
            }

            if (rule.type == ToggleRuleType.Requires && HasRequiresLoop(rule))
                warnings.Add("Requires loop: the toggles need each other.");

            if (HasRuleConflict(rule))
                warnings.Add("Conflict: Exclusive and Link/Requires on the same toggles.");

            return warnings;
        }

        // Edges of the Requires rules: a toggle in slot 2 or later needs the toggle in slot 1 (A).
        private bool RequiresReaches(string from, string to)
        {
            var seen = new HashSet<string>();
            var stack = new Stack<string>();
            stack.Push(from);
            while (stack.Count > 0)
            {
                string current = stack.Pop();
                if (!seen.Add(current))
                    continue;
                if (current == to)
                    return true;
                foreach (ToggleRule other in projectData.rules)
                {
                    if (other == null || other.type != ToggleRuleType.Requires || other.toggleIds == null || other.toggleIds.Count < 2)
                        continue;
                    string a = other.toggleIds[0];
                    if (string.IsNullOrEmpty(a))
                        continue;
                    for (int i = 1; i < other.toggleIds.Count; i++)
                        if (other.toggleIds[i] == current)
                        {
                            stack.Push(a);
                            break;
                        }
                }
            }
            return false;
        }

        // A needs B (this rule) and B needs A again, directly or through other Requires rules.
        private bool HasRequiresLoop(ToggleRule rule)
        {
            if (rule.toggleIds.Count < 2 || string.IsNullOrEmpty(rule.toggleIds[0]))
                return false;
            string a = rule.toggleIds[0];
            for (int i = 1; i < rule.toggleIds.Count; i++)
            {
                string b = rule.toggleIds[i];
                if (string.IsNullOrEmpty(b) || b == a)
                    continue;
                if (RequiresReaches(a, b))
                    return true;
            }
            return false;
        }

        // The pairs of a Link or Requires rule are (A, each other toggle). An Exclusive rule that holds both is a conflict.
        private static bool RulePairsInside(ToggleRule linkLike, ToggleRule exclusive)
        {
            if (linkLike.toggleIds == null || exclusive.toggleIds == null || linkLike.toggleIds.Count < 2)
                return false;
            string a = linkLike.toggleIds[0];
            if (string.IsNullOrEmpty(a) || !exclusive.toggleIds.Contains(a))
                return false;
            for (int i = 1; i < linkLike.toggleIds.Count; i++)
            {
                string b = linkLike.toggleIds[i];
                if (!string.IsNullOrEmpty(b) && b != a && exclusive.toggleIds.Contains(b))
                    return true;
            }
            return false;
        }

        private bool HasRuleConflict(ToggleRule rule)
        {
            foreach (ToggleRule other in projectData.rules)
            {
                if (other == null || other == rule)
                    continue;
                if (rule.type == ToggleRuleType.Exclusive && other.type != ToggleRuleType.Exclusive && RulePairsInside(other, rule))
                    return true;
                if (rule.type != ToggleRuleType.Exclusive && other.type == ToggleRuleType.Exclusive && RulePairsInside(rule, other))
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------ tree

        // The +R button of a Bool toggle row: adds an Exclusive rule that starts with this toggle.
        private Button MakeQuickRuleButton(ToggleConfiguration toggle)
        {
            string toggleId = toggle.Id;
            var button = MakeSmallButton("+R", "Add a rule that starts with this toggle.", () => EditRules("Add Rule", () => AddRule(toggleId)));
            ToggleTweakUi.Size(button, 24, 16);
            button.style.minWidth = 24;
            button.style.fontSize = 9;
            ToggleTweakUi.Pad(button, 0);
            ToggleTweakUi.Margin(button, 0, 0, 0, 4);
            // A card without a menu switch cannot be in a rule. Hidden, not removed: the row keeps its columns.
            if (GameObjectToggleBuilder.IsSwitchless(toggle))
                button.style.visibility = Visibility.Hidden;
            return button;
        }

        private string RuleNamesText(List<string> ids, string skipId)
        {
            var names = new List<string>();
            foreach (string id in ids)
            {
                if (string.IsNullOrEmpty(id) || id == skipId)
                    continue;
                ToggleConfiguration toggle = FindRuleToggle(id);
                if (toggle == null)
                    continue;
                string text = GameObjectToggleBuilder.RuleToggleName(toggle);
                if (!names.Contains(text))
                    names.Add(text);
            }
            return string.Join(", ", names.ToArray());
        }

        private List<string> GetRuleLines(string toggleId)
        {
            var lines = new List<string>();
            if (projectData.rules == null || string.IsNullOrEmpty(toggleId))
                return lines;

            foreach (ToggleRule item in projectData.rules)
            {
                if (item == null || item.toggleIds == null || !item.toggleIds.Contains(toggleId))
                    continue;
                bool isFirst = item.toggleIds[0] == toggleId;
                string others = RuleNamesText(item.toggleIds, toggleId);
                string first = RuleNamesText(new List<string> { item.toggleIds[0] }, toggleId);

                switch (item.type)
                {
                    case ToggleRuleType.Exclusive:
                        if (others.Length > 0)
                            lines.Add("Exclusive with: " + others);
                        break;
                    case ToggleRuleType.Link:
                        if (isFirst)
                        {
                            if (others.Length > 0)
                                lines.Add("Link: also turns on " + others);
                        }
                        else if (first.Length > 0)
                            lines.Add("Turned on by: " + first);
                        break;
                    case ToggleRuleType.Requires:
                        if (isFirst)
                        {
                            if (others.Length > 0)
                                lines.Add("Required by: " + others);
                        }
                        else if (first.Length > 0)
                            lines.Add("Needs: " + first);
                        break;
                }
            }
            return lines;
        }

        // The tree row of a toggle with small italic rule lines under it (the row itself if it has no rule).
        private VisualElement WrapWithRuleLines(VisualElement row, ToggleConfiguration toggle)
        {
            if (toggle == null)
                return row;
            List<string> lines = GetRuleLines(toggle.Id);
            if (lines.Count == 0)
                return row;

            var wrapper = new VisualElement();
            wrapper.Add(row);
            foreach (string line in lines)
            {
                var label = new Label(line);
                label.tooltip = line;
                label.style.fontSize = 10;
                label.style.unityFontStyleAndWeight = FontStyle.Italic;
                label.style.color = ToggleTweakStyle.LightGrey;
                label.style.marginLeft = 30;
                ToggleTweakUi.Ellipsis(label, true);
                wrapper.Add(label);
            }
            return wrapper;
        }
    }
}

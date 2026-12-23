using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Choice cards: one card (ToggleKind.Choice) = one Int parameter with several options.
    // Each action row has the values for which it is "On"; for every other value it is "Off".
    //   FX:   one layer, one state per option ("1: Sport"), Any State transitions "parameter equals value".
    //   Clip: one clip per option. For each property: the row that is On for the value gives its On value;
    //         when no row is On, the Off value of the first row with that property is used.
    //   Menu: a sub-menu control in the group menu that opens the card's own menu, with one Toggle button
    //         per option (value 1 and up). Value 0 has no button: VRChat goes back to 0 when the active
    //         button is turned off.
    internal static partial class GameObjectToggleBuilder
    {
        private static readonly Regex CardStateNamePattern = new Regex(@"^(\d+):", RegexOptions.CultureInvariant);

        public static bool IsChoiceCard(ToggleConfiguration toggle)
        {
            return toggle != null && toggle.kind == ToggleKind.Choice;
        }

        // ------------------------------------------------------------ bits

        // Auto bits of a Choice card: the smallest width that fits the highest option value.
        public static int GetCardAutoChoiceBits(ToggleConfiguration toggle)
        {
            return MinBitsFor(toggle != null ? toggle.MaxChoiceValue() : 0);
        }

        public static int GetCardChoiceBits(ToggleConfiguration toggle)
        {
            if (toggle == null)
                return MaxBits;
            if (toggle.choiceBitWidth == 0)
                return GetCardAutoChoiceBits(toggle);
            return ClampBits(toggle.choiceBitWidth);
        }

        // ------------------------------------------------------------ options

        internal static List<ChoiceOption> CardOptions(ToggleConfiguration toggle)
        {
            return (toggle.choiceOptions ?? new List<ChoiceOption>()).Where(o => o != null).ToList();
        }

        // The options that have a menu button (value 1 and up, and value 0 when the card asks for it), in menu order.
        private static List<ChoiceOption> CardButtonOptions(ToggleConfiguration toggle)
        {
            return CardOptions(toggle).Where(o => o.value > 0 || (o.value == 0 && toggle.choiceZeroButton)).ToList();
        }

        public static string OptionDisplayName(ChoiceOption option)
        {
            return string.IsNullOrEmpty(option.optionName) ? "Option " + option.value : option.optionName;
        }

        // The row that gives a property its value in one option, and whether that is its On value. A row with a value per
        // option wins (a copy of it with that option's value as On is returned); otherwise the first row that is On for the
        // value, else the first row with its Off value (redesign plan Stage 2b).
        internal static ToggleAction ChoiceSource(List<ToggleAction> rows, int value, out bool isOn)
        {
            ToggleAction perOption = rows.FirstOrDefault(r => r.HasOptionValues);
            if (perOption != null)
            {
                isOn = true;
                return ForOption(perOption, value);
            }
            ToggleAction on = rows.FirstOrDefault(r => r.IsOnForChoice(value));
            isOn = on != null;
            return on ?? rows[0];
        }

        // A copy of a per-option row whose On values are the option's value (an option without an entry uses option 0,
        // else the first entry).
        internal static ToggleAction ForOption(ToggleAction row, int value)
        {
            OptionValue v = row.optionValues.FirstOrDefault(o => o.value == value) ??
                            row.optionValues.FirstOrDefault(o => o.value == 0) ?? row.optionValues[0];
            ToggleAction copy = row.ShallowCopy();
            copy.onValue = v.number;
            copy.activeWhenOn = v.number > 0.5f;
            copy.onColor = v.color;
            copy.onVector = v.vector;
            copy.onMaterial = v.material;
            return copy;
        }

        // The value of a row in an option as an OptionValue (used to merge old rows into one per-option row).
        internal static OptionValue OptionValueOf(ToggleAction source, bool isOn, int value)
        {
            return new OptionValue
            {
                value = value,
                number = source.GetValue(isOn),
                color = source.GetColor(isOn),
                vector = source.GetVector(isOn),
                material = source.GetMaterial(isOn)
            };
        }

        // "V0 0 / V1 100 / V2 50": the values of a per-option row, for plans and tooltips.
        internal static string OptionValuesText(ToggleAction action)
        {
            return string.Join(" / ", action.optionValues.OrderBy(o => o.value).Select(o => "V" + o.value + " " + OptionValueText(action, o)).ToArray());
        }

        internal static string OptionValueText(ToggleAction action, OptionValue o)
        {
            if (action.actionType == ToggleActionType.MaterialSwap)
                return o.material != null ? o.material.name : "none";
            if (action.IsColorAction)
                return ColorHex.Format(o.color);
            if (action.IsTransformAction)
                return FormatVector(o.vector);
            if (action.actionType == ToggleActionType.GameObject || action.actionType == ToggleActionType.Component)
                return o.number > 0.5f ? "on" : "off";
            return o.number.ToString("0.##");
        }

        private static string ValuesText(ToggleAction action)
        {
            List<int> values = (action.choiceValues ?? new List<int>()).Distinct().OrderBy(v => v).ToList();
            return values.Count == 0 ? "none" : string.Join(", ", values.Select(v => v.ToString()).ToArray());
        }

        // Plan line of one row of a Choice card.
        private static string DescribeCardAction(ToggleAction action, GameObject avatar)
        {
            if (action.HasOptionValues)
            {
                string text = DescribeAction(action, avatar);
                int colon = text.IndexOf(": ", System.StringComparison.Ordinal);
                return (colon > 0 ? text.Substring(0, colon) : text) + ": " + OptionValuesText(action);
            }
            return DescribeAction(action, avatar).Replace(" when on", " in options: " + ValuesText(action))
                                                 .Replace(" when off", " in the other options");
        }

        // All clips of a toggle: On/Off, and the option clips of a Choice card.
        public static List<AnimationClip> ClipsOf(ToggleConfiguration toggle)
        {
            var clips = new List<AnimationClip>();
            if (toggle == null)
                return clips;
            if (toggle.onClip != null) clips.Add(toggle.onClip);
            if (toggle.offClip != null && !clips.Contains(toggle.offClip)) clips.Add(toggle.offClip);
            if (toggle.radialSteps != null)
                foreach (RadialStep step in toggle.radialSteps)
                    if (step != null && step.clip != null && !clips.Contains(step.clip))
                        clips.Add(step.clip);
            if (toggle.choiceOptions != null)
                foreach (ChoiceOption option in toggle.choiceOptions)
                    if (option != null && option.clip != null && !clips.Contains(option.clip))
                        clips.Add(option.clip);
            if (toggle.puppetDiffClips != null)
                foreach (AnimationClip clip in toggle.puppetDiffClips)
                    if (clip != null && !clips.Contains(clip))
                        clips.Add(clip);
            if (toggle.eyeReactions != null)
                foreach (EyeReaction reaction in toggle.eyeReactions)
                    if (reaction != null && reaction.clip != null && !clips.Contains(reaction.clip))
                        clips.Add(reaction.clip);
            return clips;
        }

        // ------------------------------------------------------------ checks

        // Errors of a Choice card. Nothing is changed.
        private static void AddChoiceCardErrors(ToggleConfiguration toggle, List<string> errors)
        {
            if (!IsChoiceCard(toggle))
                return;

            List<ChoiceOption> options = CardOptions(toggle);
            if (!options.Any(o => o.value > 0))
                errors.Add("Add at least one option (value 1 or more). Value 0 is the default state.");

            ChoiceOption zero = toggle.FindChoiceOption(0);
            if (toggle.choiceZeroButton && zero != null && string.IsNullOrWhiteSpace(zero.optionName))
                errors.Add("Option 0 needs a name. It is the name of its menu button.");

            foreach (IGrouping<int, ChoiceOption> same in options.GroupBy(o => o.value).Where(g => g.Count() > 1))
                errors.Add("Two options use the value " + same.Key + ".");

            foreach (ChoiceOption option in options)
                if (option.value > 0 && string.IsNullOrWhiteSpace(option.optionName))
                    errors.Add("Option " + option.value + " needs a name. It is the name of its menu button.");

            if (toggle.FindChoiceOption(toggle.defaultChoice) == null)
                errors.Add("The default option (value " + toggle.defaultChoice + ") does not exist anymore. Choose another default.");

            int max = toggle.MaxChoiceValue();
            int bits = GetCardChoiceBits(toggle);
            if (max > MaxIntValue(bits))
                errors.Add("The option value " + max + " does not fit in " + bits + " bits (values up to " + MaxIntValue(bits) +
                           "). Choose at least " + MinBitsFor(max) + " bits, or Auto.");
        }

        // The errors of a Choice card (the same ones that stop Apply), for the Console tab. Nothing is changed.
        public static List<string> GetChoiceCardErrors(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            var errors = new List<string>();
            AddChoiceCardErrors(toggle, errors);
            return errors;
        }

        // Two rows of a Choice card that change the same property in the same option. Used by ValidateActions.
        private static void AddChoiceRowConflicts(ToggleConfiguration toggle, List<string> issues)
        {
            var rows = new List<KeyValuePair<int, ToggleAction>>();
            for (int i = 0; i < toggle.actions.Count; i++)
                if (toggle.actions[i] != null && !string.IsNullOrEmpty(toggle.actions[i].targetPath))
                    rows.Add(new KeyValuePair<int, ToggleAction>(i, toggle.actions[i]));

            for (int a = 0; a < rows.Count; a++)
            {
                for (int b = a + 1; b < rows.Count; b++)
                {
                    if (BindingKey(rows[a].Value) != BindingKey(rows[b].Value))
                        continue;
                    if (rows[a].Value.HasOptionValues || rows[b].Value.HasOptionValues)
                    {
                        issues.Add("Action " + (rows[a].Key + 1) + " and action " + (rows[b].Key + 1) + " change the same property, and one " +
                                   "of them has a value per option (it wins). Keep it in one row only.");
                        continue;
                    }
                    List<int> shared = (rows[a].Value.choiceValues ?? new List<int>())
                        .Intersect(rows[b].Value.choiceValues ?? new List<int>()).OrderBy(v => v).ToList();
                    if (shared.Count > 0)
                        issues.Add("Action " + (rows[a].Key + 1) + " and action " + (rows[b].Key + 1) +
                                   " change the same property in the same option (value " +
                                   string.Join(", ", shared.Select(v => v.ToString()).ToArray()) + "). Keep it in one row only.");
                }
            }
        }

        // Warnings of a Choice card (shown in the Apply plan and in the Console). Nothing is changed.
        public static List<string> GetChoiceCardWarnings(ToggleConfiguration toggle)
        {
            var warnings = new List<string>();
            if (!IsChoiceCard(toggle) || toggle.actions == null)
                return warnings;

            for (int i = 0; i < toggle.actions.Count; i++)
            {
                ToggleAction action = toggle.actions[i];
                if (action == null || action.HasOptionValues)
                    continue;
                List<int> values = (action.choiceValues ?? new List<int>()).Distinct().ToList();
                if (values.Count == 0)
                    warnings.Add("Action " + (i + 1) + " is not in any option: it shows its Off value in every option.");
                List<int> unknown = values.Where(v => toggle.FindChoiceOption(v) == null).OrderBy(v => v).ToList();
                if (unknown.Count > 0)
                    warnings.Add("Action " + (i + 1) + " uses " + ToggleTweakWindow.CountText(unknown.Count, "value", "values") + " (" + string.Join(", ", unknown.Select(v => v.ToString()).ToArray()) +
                                 ") that no option has.");
            }

            // An option that looks exactly like the default state changes nothing (a value 0 that writes nothing is never the same).
            // The curves of the option clips that no row writes count too: a card can do its work through its own clips.
            Dictionary<string, string> defaultState = ResolvedCardState(toggle, 0);
            List<ClipExtra> extras = ClipExtras(toggle);
            AnimationClip defaultClip = toggle.FindChoiceOption(0)?.clip;
            foreach (ChoiceOption option in CardButtonOptions(toggle))
            {
                if (option.value == 0 || toggle.choiceZeroKeeps)
                    continue;
                Dictionary<string, string> state = ResolvedCardState(toggle, option.value);
                bool same = state.Count == defaultState.Count && state.All(pair =>
                    defaultState.TryGetValue(pair.Key, out string other) && other == pair.Value);
                if (same && !ClipExtrasDiffer(extras, option.clip, defaultClip))
                    warnings.Add("Option " + option.value + " '" + OptionDisplayName(option) +
                                 "' looks the same as the default state (value 0): it changes nothing.");
            }

            int pages = CardPageCount(CardButtonOptions(toggle).Count);
            if (pages > 1)
                warnings.Add("This Choice card has " + CardButtonOptions(toggle).Count + " option buttons. A menu has " +
                             VRCExpressionsMenu.MAX_CONTROLS + " slots, so its menu gets " + ToggleTweakWindow.CountText(pages - 1, "'More' page", "'More' pages") + ".");

            return warnings;
        }

        private static string OffValueText(ToggleAction action)
        {
            if (action.actionType == ToggleActionType.MaterialSwap)
                return action.offMaterial != null ? action.offMaterial.GetInstanceID().ToString() : "none";
            if (action.IsColorAction)
                return action.GetColor(false).ToString("F5");
            if (action.IsTransformAction)
                return action.GetVector(false).ToString("F5");
            return action.GetValue(false).ToString("R");
        }

        private static string OnValueText(ToggleAction action)
        {
            if (action.actionType == ToggleActionType.MaterialSwap)
                return action.onMaterial != null ? action.onMaterial.GetInstanceID().ToString() : "none";
            if (action.IsColorAction)
                return action.GetColor(true).ToString("F5");
            if (action.IsTransformAction)
                return action.GetVector(true).ToString("F5");
            return action.GetValue(true).ToString("R");
        }

        // True when the two clips differ in a curve that no row writes. A curve only one of them has counts as different.
        // A clip that does not exist yet says nothing: the rows alone decide.
        private static bool ClipExtrasDiffer(List<ClipExtra> extras, AnimationClip clip, AnimationClip defaultClip)
        {
            if (clip == null || defaultClip == null)
                return false;
            foreach (ClipExtra extra in extras)
                for (int i = 0; i < extra.bindings.Count; i++)
                {
                    if (extra.isReference[i])
                    {
                        ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, extra.bindings[i]);
                        ObjectReferenceKeyframe[] others = AnimationUtility.GetObjectReferenceCurve(defaultClip, extra.bindings[i]);
                        if (keys == null || others == null ? keys != others : !keys.SequenceEqual(others))
                            return true;
                    }
                    else
                    {
                        AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, extra.bindings[i]);
                        AnimationCurve other = AnimationUtility.GetEditorCurve(defaultClip, extra.bindings[i]);
                        if (curve == null || other == null ? curve != other : !curve.keys.SequenceEqual(other.keys))
                            return true;
                    }
                }
            return false;
        }

        // What every property of the card is in one option: binding key -> value text.
        private static Dictionary<string, string> ResolvedCardState(ToggleConfiguration toggle, int value)
        {
            var state = new Dictionary<string, string>();
            foreach (IGrouping<string, ToggleAction> same in toggle.actions.Where(a => a != null && !string.IsNullOrEmpty(a.targetPath))
                         .GroupBy(BindingKey))
            {
                List<ToggleAction> rows = same.ToList();
                ToggleAction source = ChoiceSource(rows, value, out bool isOn);
                state[same.Key] = isOn ? OnValueText(source) : OffValueText(source);
            }
            return state;
        }

        // ------------------------------------------------------------ clips

        // The clip file name base of a card. When another toggle already uses files with this base, a short ID is added.
        private static string CardClipBaseName(ToggleTweakProjectData project, ToggleConfiguration toggle, string folder)
        {
            string baseName = Sanitize(toggle.toggleName);
            string[] candidates = { baseName, baseName + "_" + Short(toggle.Id, 4), baseName + "_" + Short(toggle.Id, 8) };
            foreach (string candidate in candidates)
            {
                string prefix = folder + "/" + candidate + "_V";
                bool usedByOther = project.toggles.Any(t => t != null && t != toggle &&
                    ClipsOf(t).Any(clip => AssetDatabase.GetAssetPath(clip).StartsWith(prefix, StringComparison.Ordinal)));
                if (!usedByOther)
                    return candidate;
            }
            return baseName + "_" + toggle.Id;
        }

        // Writes one clip per option.
        private static void EnsureChoiceCardClips(ToggleTweakProjectData project, ToggleConfiguration toggle, string folder)
        {
            string clipBase = CardClipBaseName(project, toggle, folder);
            foreach (ChoiceOption option in CardOptions(toggle))
            {
                string name = clipBase + "_V" + option.value;
                if (option.clip == null) name = FreeClipName(folder, name, toggle, option);
                option.clip = EnsureCardClip(option.clip, folder, name, toggle, option.value);
            }
        }

        // tt-menu-polish P17: an option without a clip must not take over a file that another option of the same card still
        // holds (Close gaps leaves a leftover <base>_V<n> behind when it cannot rename onto it). A leftover that no option
        // holds is still reused, as before. Taken name -> <name>_2, <name>_3, ...
        internal static string FreeClipName(string folder, string name, ToggleConfiguration toggle, ChoiceOption option)
        {
            string candidate = name;
            for (int n = 2; n < 100; n++)
            {
                string path = folder + "/" + candidate + ".anim";
                bool heldByOther = toggle.choiceOptions != null && toggle.choiceOptions.Any(o =>
                    o != null && o != option && o.clip != null && AssetDatabase.GetAssetPath(o.clip) == path);
                if (!heldByOther) return candidate;
                candidate = name + "_" + n;
            }
            return candidate;
        }

        private static AnimationClip EnsureCardClip(
            AnimationClip clip, string folder, string name, ToggleConfiguration toggle, int value)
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

            if (!GuardClipWrite(clip, toggle.actions.Any(a => a != null) || toggle.appliedBindings.Any(b => b != null) ||
                                      (value == 0 && toggle.choiceZeroKeeps)))
                return clip;

            // Curves that this card wrote earlier and that are no longer needed are removed.
            foreach (AppliedBinding old in toggle.appliedBindings)
            {
                if (old == null || toggle.actions.Any(a => a != null && IsSameBinding(old, a)))
                    continue;
                if (IsMaterialSlotProperty(old.propertyName))
                    AnimationUtility.SetObjectReferenceCurve(clip, ToReferenceBinding(old.path, old.typeName, old.propertyName), null);
                else
                    AnimationUtility.SetEditorCurve(clip, ToEditorBinding(old.path, old.typeName, old.propertyName), null);
            }

            foreach (IGrouping<string, ToggleAction> same in toggle.actions.Where(a => a != null).GroupBy(BindingKey))
            {
                List<ToggleAction> rows = same.ToList();
                ToggleAction source = ChoiceSource(rows, value, out bool isOn);

                if (source.actionType == ToggleActionType.MaterialSwap)
                {
                    Material material = source.GetMaterial(isOn);
                    ObjectReferenceKeyframe[] keys = ConstantKeys(material);
                    AnimationUtility.SetObjectReferenceCurve(clip,
                        ToReferenceBinding(source.targetPath, source.BindingTypeName, source.BindingProperty), keys);
                    continue;
                }

                foreach (KeyValuePair<string, float> curve in ActionCurves(source, isOn))
                    AnimationUtility.SetEditorCurve(clip,
                        ToEditorBinding(source.targetPath, source.BindingTypeName, curve.Key),
                        ConstantCurve(curve.Value));
            }

            // Value 0 that keeps the last option's look writes nothing: its clip is emptied (also the creator's kept curves).
            if (value == 0 && toggle.choiceZeroKeeps)
                clip.ClearCurves();

            EditorUtility.SetDirty(clip);
            // Save the clip file now. A new clip that is only marked dirty can be imported again
            // from its empty first version and lose its curves.
            if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(clip)))
                AssetDatabase.SaveAssetIfDirty(clip);
            return clip;
        }

        // ------------------------------------------------------------ FX layer

        private static bool TryCardStateValue(AnimatorState state, out int value)
        {
            value = 0;
            if (state == null)
                return false;
            Match match = CardStateNamePattern.Match(state.name ?? "");
            return match.Success && int.TryParse(match.Groups[1].Value, out value);
        }

        // A Choice card layer: no sub-state machines, and every state is named "<value>: <name>".
        public static bool IsChoiceCardLayerStructure(AnimatorStateMachine machine)
        {
            if (machine == null || machine.stateMachines.Length != 0 || machine.states.Length == 0)
                return false;
            foreach (ChildAnimatorState child in machine.states)
                if (!TryCardStateValue(child.state, out _))
                    return false;
            return true;
        }

        private static string CardStateName(ChoiceOption option)
        {
            // A dot in a state name breaks Animator paths.
            return option.value + ": " + OptionDisplayName(option).Replace('.', ' ');
        }

        private static void EnsureChoiceCardStates(
            AnimatorStateMachine machine, ToggleConfiguration toggle, string parameterName, bool writeDefaults)
        {
            if (machine.states.Length > 0 && !IsChoiceCardLayerStructure(machine))
            {
                Debug.LogWarning("Toggle Tweak: layer '" + toggle.layerName +
                    "' has a different structure than expected. It was left unchanged.");
                return;
            }

            // The transitions are made again from the options.
            foreach (AnimatorStateTransition transition in machine.anyStateTransitions.ToArray())
                machine.RemoveAnyStateTransition(transition);

            // A state belongs to the option whose clip it plays (so it stays with its option after "Close number gaps").
            // A state without such a clip is matched by its number, but only when its clip is no option's clip: a state is
            // never reused for another option. The rest (old numbers, duplicates) is removed.
            var byValue = new Dictionary<int, AnimatorState>();
            var claimed = new HashSet<AnimatorState>();
            List<ChildAnimatorState> children = machine.states.ToList();
            List<ChoiceOption> options = CardOptions(toggle).ToList();
            foreach (ChoiceOption option in options)
            {
                if (option.clip == null) continue;
                ChildAnimatorState match = children.FirstOrDefault(ch => !claimed.Contains(ch.state) && ch.state.motion == option.clip);
                if (match.state == null) continue;
                claimed.Add(match.state);
                byValue[option.value] = match.state;
            }
            foreach (ChoiceOption option in options)
            {
                if (byValue.ContainsKey(option.value)) continue;
                ChildAnimatorState match = children.FirstOrDefault(ch =>
                {
                    if (claimed.Contains(ch.state)) return false;
                    return TryCardStateValue(ch.state, out int stateValue) && stateValue == option.value &&!options.Any(o => o.clip != null && o.clip == ch.state.motion);
                });
                if (match.state == null) continue;
                claimed.Add(match.state);
                byValue[option.value] = match.state;
            }
            foreach (ChildAnimatorState child in children)
                if (!claimed.Contains(child.state))
                    machine.RemoveState(child.state);

            int row = 0;
            foreach (ChoiceOption option in CardOptions(toggle))
            {
                if (!byValue.TryGetValue(option.value, out AnimatorState state))
                {
                    state = AddStateForUndo(machine, CardStateName(option), new Vector3(300f, 70f * row, 0f));
                    state.writeDefaultValues = writeDefaults;
                    byValue[option.value] = state;
                }
                RecordNow(state);
                state.name = CardStateName(option);
                SetMotion(state, option.clip);
                row++;

                AnimatorStateTransition enter = AddAnyStateTransitionForUndo(machine, state);
                enter.hasExitTime = false;
                enter.hasFixedDuration = true;
                enter.duration = 0f;
                enter.exitTime = 0f;
                enter.canTransitionToSelf = false;
                enter.interruptionSource = TransitionInterruptionSource.None;
                enter.AddCondition(AnimatorConditionMode.Equals, option.value, parameterName);
            }

            AnimatorState defaultState;
            if (byValue.TryGetValue(toggle.defaultChoice, out defaultState) || byValue.TryGetValue(0, out defaultState))
                SetDefaultState(machine, defaultState);
            EditorUtility.SetDirty(machine);
        }

        // ------------------------------------------------------------ menu

        public static List<VRCExpressionsMenu> GetCardPages(ToggleConfiguration toggle)
        {
            var pages = new List<VRCExpressionsMenu>();
            if (toggle == null || toggle.choiceMenu == null)
                return pages;
            pages.Add(toggle.choiceMenu);
            if (toggle.choiceMenuPages != null)
                foreach (VRCExpressionsMenu page in toggle.choiceMenuPages)
                    if (page != null && !pages.Contains(page))
                        pages.Add(page);
            return pages;
        }

        // The Choice card whose menu (page 1) this is, or null.
        public static ToggleConfiguration FindCardOfMenu(ToggleTweakProjectData project, VRCExpressionsMenu menu)
        {
            if (project == null || menu == null)
                return null;
            return project.toggles.FirstOrDefault(t => IsChoiceCard(t) && t.choiceMenu == menu);
        }

        // True for an extra page ("More" page) of a Choice card menu.
        public static bool IsCardExtraPage(ToggleTweakProjectData project, VRCExpressionsMenu menu)
        {
            if (project == null || menu == null)
                return false;
            return project.toggles.Any(t => IsChoiceCard(t) && t.choiceMenuPages != null && t.choiceMenuPages.Contains(menu));
        }

        // Number of pages the card menu needs: 8 slots per page; a page that is not the last uses one slot for "More".
        public static int CardPageCount(int itemCount)
        {
            int max = VRCExpressionsMenu.MAX_CONTROLS;
            int pages = 1;
            int remaining = itemCount;
            while (remaining > max)
            {
                remaining -= max - 1;
                pages++;
            }
            return pages;
        }

        // The one "is this menu file in use" check of every menu writer (Choice card pages, group menus, extra pages).
        // True when the menu is a root extra page, a menu or extra page of a group, or a page of a Choice card. The
        // asker is skipped: ignoreToggle (its own card pages) and ignoreGroup (its own menu and extra pages).
        internal static bool MenuFileInUse(
            ToggleTweakProjectData project, VRCExpressionsMenu menu,
            ToggleConfiguration ignoreToggle = null, ToggleGroup ignoreGroup = null)
        {
            if (menu == null || project == null)
                return false;
            if (project.rootOverflowPages != null && project.rootOverflowPages.Contains(menu))
                return true;
            if (project.groups != null && project.groups.Any(g => g != null && g != ignoreGroup &&
                    (g.subMenu == menu || (g.overflowPages != null && g.overflowPages.Contains(menu)))))
                return true;
            return project.toggles != null && project.toggles.Any(t => t != null && t != ignoreToggle && GetCardPages(t).Contains(menu));
        }

        // Creates a page of the card menu in the Menus folder. A file that belongs to something else is never used.
        private static VRCExpressionsMenu CreateCardMenuAsset(ToggleTweakProjectData project, ToggleConfiguration toggle, int pageNumber)
        {
            string folder = ToggleAssetManager.EnsureFolder(project.assetRoot.TrimEnd('/') + "/Menus");
            string baseName = "Choice_" + Sanitize(toggle.toggleName);
            string suffix = pageNumber > 1 ? "_Page" + pageNumber : "";
            string[] candidates = { baseName, baseName + "_" + Short(toggle.Id, 4), baseName + "_" + Short(toggle.Id, 8), baseName + "_" + toggle.Id };
            foreach (string candidate in candidates)
            {
                string path = folder + "/" + candidate + suffix + ".asset";
                VRCExpressionsMenu existing = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(path);
                if (existing == null || !MenuFileInUse(project, existing, toggle))
                    return CreateOrOverwriteMenuAsset(path);
            }
            return CreateOrOverwriteMenuAsset(folder + "/" + baseName + "_" + toggle.Id + suffix + ".asset");
        }

        private static VRCExpressionsMenu.Control NewChoiceCardControl(ToggleConfiguration toggle)
        {
            return new VRCExpressionsMenu.Control
            {
                name = toggle.toggleName,
                icon = toggle.icon,
                type = VRCExpressionsMenu.Control.ControlType.SubMenu,
                subMenu = toggle.choiceMenu,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = "" },
                subParameters = new VRCExpressionsMenu.Control.Parameter[0]
            };
        }

        // Fills the card menu: one Toggle button per option (value 1 and up), in option order.
        // Controls that you added to the card menu by hand are kept after the buttons. Pages are added when needed.
        private static void EnsureChoiceCardMenu(ToggleTweakProjectData project, ToggleConfiguration toggle, string parameterName)
        {
            if (toggle.choiceMenu == null)
                toggle.choiceMenu = CreateCardMenuAsset(project, toggle, 1);

            List<VRCExpressionsMenu> pages = GetCardPages(toggle);
            var pageSet = new HashSet<VRCExpressionsMenu>(pages);
            var buttons = new List<VRCExpressionsMenu.Control>();
            var foreign = new List<VRCExpressionsMenu.Control>();
            foreach (VRCExpressionsMenu page in pages)
            {
                if (page.controls == null)
                    continue;
                foreach (VRCExpressionsMenu.Control control in page.controls)
                {
                    if (control == null)
                        continue;
                    if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && pageSet.Contains(control.subMenu))
                        continue; // "More" link, made again below
                    if (control.type == VRCExpressionsMenu.Control.ControlType.Toggle &&
                        control.parameter != null && control.parameter.name == parameterName)
                        buttons.Add(control);
                    else
                        foreign.Add(control);
                }
            }

            var items = new List<VRCExpressionsMenu.Control>();
            foreach (ChoiceOption option in CardButtonOptions(toggle))
            {
                VRCExpressionsMenu.Control button = buttons.FirstOrDefault(b => Mathf.Approximately(b.value, option.value));
                if (button != null)
                    buttons.Remove(button);
                else
                    button = new VRCExpressionsMenu.Control
                    {
                        type = VRCExpressionsMenu.Control.ControlType.Toggle,
                        parameter = new VRCExpressionsMenu.Control.Parameter { name = parameterName },
                        subParameters = new VRCExpressionsMenu.Control.Parameter[0]
                    };
                button.name = OptionDisplayName(option);
                button.icon = option.icon;
                button.value = option.value;
                items.Add(button);
            }
            items.AddRange(foreign);

            int pageCount = CardPageCount(items.Count);
            while (pages.Count < pageCount)
                pages.Add(CreateCardMenuAsset(project, toggle, pages.Count + 1));

            // Pages that are not needed anymore are emptied and left out of the card (the Trash tab can clean the files).
            for (int i = pageCount; i < pages.Count; i++)
            {
                pages[i].controls = new List<VRCExpressionsMenu.Control>();
                EditorUtility.SetDirty(pages[i]);
            }
            toggle.choiceMenuPages = pages.Skip(1).Take(pageCount - 1).ToList();

            int index = 0;
            for (int p = 0; p < pageCount; p++)
            {
                VRCExpressionsMenu page = pages[p];
                page.controls = new List<VRCExpressionsMenu.Control>();
                bool last = p == pageCount - 1;
                int take = last ? items.Count - index : VRCExpressionsMenu.MAX_CONTROLS - 1;
                for (int k = 0; k < take && index < items.Count; k++)
                    page.controls.Add(items[index++]);
                if (!last)
                    page.controls.Add(NewMoreControl(pages[p + 1], toggle.icon));
                EditorUtility.SetDirty(page);
            }
        }

        // Plan lines for the card menu. Nothing is changed.
        private static void PlanChoiceCardMenu(ToggleTweakProjectData project, ToggleConfiguration toggle, MenuPlan result)
        {
            string menusFolder = project.assetRoot.TrimEnd('/') + "/Menus";
            int buttons = CardButtonOptions(toggle).Count;
            if (toggle.choiceMenu == null)
                result.create.Add("Menu asset for the options of '" + toggle.toggleName + "' in " + menusFolder);
            else
                result.modify.Add("Menu asset: " + AssetDatabase.GetAssetPath(toggle.choiceMenu));
            result.modify.Add("Option buttons in the menu of '" + toggle.toggleName + "': " + buttons);
            int pages = CardPageCount(buttons);
            int existingPages = GetCardPages(toggle).Count;
            if (pages > Math.Max(1, existingPages))
                result.create.Add(ToggleTweakWindow.CountText(pages - Math.Max(1, existingPages), "extra menu page", "extra menu pages") + " ('" + MoreControlName + "') for '" + toggle.toggleName + "'");
            result.anyChange = true;
        }
    }
}

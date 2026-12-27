using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Animation tab, clip -> card (tt-animation-tab P1, logic only): reads an existing clip into one card's rows with the same
    // reading Import uses (ClipImport.Rows / ChoiceRows). Plan() changes nothing and lists what would happen; Run() does it as
    // one Undo step. Curves with no row (extras) go only into the card's own Toggle Tweak clip of that target. [also defines: ClipTarget, ClipToCardPlan]
    internal enum ClipTargetKind { On, Off, RadialStep, ChoiceOption }

    // Where the dropped clip goes: the On or Off state (Toggle, Radial), a Radial middle step (index) or a Choice option (value).
    internal sealed class ClipTarget
    {
        public ClipTargetKind kind;
        public int index;

        public static ClipTarget On() { return new ClipTarget { kind = ClipTargetKind.On }; }
        public static ClipTarget Off() { return new ClipTarget { kind = ClipTargetKind.Off }; }
        public static ClipTarget Step(int stepIndex) { return new ClipTarget { kind = ClipTargetKind.RadialStep, index = stepIndex }; }
        public static ClipTarget Option(int value) { return new ClipTarget { kind = ClipTargetKind.ChoiceOption, index = value }; }
    }

    internal sealed class ClipRowChange
    {
        public ToggleAction existing;
        public ToggleAction fresh;
        public OptionValue entry;     // Choice: the new value of the option; null for On / Off
    }

    internal sealed class ClipToCardPlan
    {
        public ToggleTweakProjectData project;
        public ToggleConfiguration card;
        public AnimationClip clip;
        public ClipTarget target;
        public GameObject avatar;
        public string error = "";

        public readonly List<ToggleAction> newRows = new List<ToggleAction>();
        public readonly List<ClipRowChange> replaced = new List<ClipRowChange>();
        public readonly List<string> rowLines = new List<string>();
        public readonly List<string> skipped = new List<string>();
        public readonly List<string> notAdded = new List<string>();
        public readonly List<string> extraLines = new List<string>();
        public readonly List<string> completedLines = new List<string>();

        public AnimationClip extraClip;
        public readonly List<EditorCurveBinding> extraFloats = new List<EditorCurveBinding>();
        public readonly List<EditorCurveBinding> extraRefs = new List<EditorCurveBinding>();
        public readonly List<AnimationClip> completeClips = new List<AnimationClip>();

        public bool HasExtras => extraClip != null && (extraFloats.Count > 0 || extraRefs.Count > 0);
        public bool HasChanges => error.Length == 0 && (newRows.Count > 0 || replaced.Count > 0 || HasExtras);
    }

    internal static class ClipToCard
    {
        private const int SceneSentinel = -1;   // a Choice value no option has: ChoiceRows gives it the avatar's value

        public static ClipToCardPlan Plan(ToggleTweakProjectData project, ToggleConfiguration card, AnimationClip clip, ClipTarget target, GameObject avatar)
        {
            var plan = new ClipToCardPlan { project = project, card = card, clip = clip, target = target, avatar = avatar };
            if (project == null || card == null || clip == null || target == null)
            {
                plan.error = "No card, clip or target.";
                return plan;
            }
            plan.error = TargetProblem(card, target);
            if (plan.error.Length > 0)
                return plan;
            if (ClipOf(card, target) == clip)
            {
                // A card with no rows keeps the curves of its own clip as Clip extras: say where the rows come from.
                plan.error = card.actions.Count == 0
                    ? "This is the card's own clip, and no row writes its curves yet. Pick the creator's original clip to read them into rows."
                    : "This is the card's own clip for that target.";
                return plan;
            }

            var kept = new List<string>();
            var fresh = new List<ToggleAction>();
            if (target.kind == ClipTargetKind.ChoiceOption)
                MergeChoice(plan, ClipImport.ChoiceRows(new SortedDictionary<int, AnimationClip> { { SceneSentinel, null }, { target.index, clip } }, 0, avatar, kept), fresh);
            else if (target.kind != ClipTargetKind.RadialStep)
                MergeEnds(plan, ClipImport.Rows(clip, null, avatar, kept, card.kind == ToggleKind.Slider), fresh);

            PlanExtras(plan, kept, fresh);
            return plan;
        }

        // One Undo step: rows into the Avatar Data, extras into the card's own clip, Write Defaults off: the reset values into the
        // card's other state clips. Returns a short result text. No Apply is needed for extras; rows change the status dot by themselves.
        public static string Run(ClipToCardPlan plan)
        {
            bool ok;
            return Run(plan, out ok);
        }

        // ok = false when Run failed (its text says what; the Undo group was reverted as far as it got).
        public static string Run(ClipToCardPlan plan, out bool ok)
        {
            ok = false;
            if (plan == null || plan.error.Length > 0 || !plan.HasChanges)
                return "Nothing to add.";
            int group = UndoGroup.Begin("Toggle Tweak: Add clip to card");
            try
            {
                if (plan.newRows.Count > 0 || plan.replaced.Count > 0)
                {
                    Undo.RecordObject(plan.project, "Toggle Tweak: Add clip to card");
                    foreach (ClipRowChange change in plan.replaced)
                    {
                        if (change.entry != null)
                            SetEntry(change.existing, plan.target.index, change.entry);
                        else
                            CopyEnd(change.existing, change.fresh, plan.target.kind == ClipTargetKind.On);
                    }
                    plan.card.actions.AddRange(plan.newRows);
                    EditorUtility.SetDirty(plan.project);
                }
                if (plan.HasExtras)
                {
                    Undo.RecordObject(plan.extraClip, "Toggle Tweak: Add clip to card");
                    foreach (EditorCurveBinding b in plan.extraFloats)
                        AnimationUtility.SetEditorCurve(plan.extraClip, b, AnimationUtility.GetEditorCurve(plan.clip, b));
                    foreach (EditorCurveBinding b in plan.extraRefs)
                        AnimationUtility.SetObjectReferenceCurve(plan.extraClip, b, AnimationUtility.GetObjectReferenceCurve(plan.clip, b));
                    EditorUtility.SetDirty(plan.extraClip);
                    foreach (AnimationClip other in plan.completeClips)
                    {
                        Undo.RecordObject(other, "Toggle Tweak: Add clip to card");
                        ClipImport.CompleteWith(other, plan.extraClip, plan.avatar);
                        EditorUtility.SetDirty(other);
                    }
                }
            }
            catch (Exception e)
            {
                return UndoGroup.Failed("Add clip", e);
            }
            Undo.CollapseUndoOperations(group);
            AssetDatabase.SaveAssets();
            ok = true;
            return ResultText(plan.newRows.Count, plan.replaced.Count, plan.extraFloats.Count + plan.extraRefs.Count);
        }

        // The words of the action log line.
        internal static string ResultText(int rows, int replaced, int curves)
        {
            return CountText.Of(rows, "row") + " added, " + replaced + " replaced, " + CountText.Of(curves, "extra curve") + " added.";
        }

        // ---------------------------------------------------------------- rows

        private static string TargetProblem(ToggleConfiguration card, ClipTarget target)
        {
            switch (target.kind)
            {
                case ClipTargetKind.On:
                case ClipTargetKind.Off:
                    return GameObjectToggleBuilder.UsesOptions(card) ? (card.kind == ToggleKind.Puppet ? "A puppet card takes a clip on a position." : "A Choice card takes a clip on an option.") : "";
                case ClipTargetKind.RadialStep:
                    return card.kind == ToggleKind.Slider && card.radialSteps != null && target.index >= 0 && target.index < card.radialSteps.Count &&
                           card.radialSteps[target.index] != null ? "" : "This Radial has no such step.";
                default:
                    if (card.kind == ToggleKind.Choice && card.choiceZeroKeeps && target.index == 0)
                        return "Value 0 keeps the last look, so it takes no clip (Apply would empty it).";  // audit ANIM-3
                    return GameObjectToggleBuilder.UsesOptions(card) && (card.choiceOptions ?? new List<ChoiceOption>()).Any(o => o != null && o.value == target.index)
                        ? "" : (card.kind == ToggleKind.Puppet ? "This card has no such position." : "This card has no such option.");
            }
        }

        private static AnimationClip ClipOf(ToggleConfiguration card, ClipTarget target)
        {
            switch (target.kind)
            {
                case ClipTargetKind.On: return card.onClip;
                case ClipTargetKind.Off: return card.offClip;
                case ClipTargetKind.RadialStep: return card.radialSteps[target.index].clip;
                default: return card.choiceOptions.First(o => o != null && o.value == target.index).clip;
            }
        }

        private static string Key(ToggleAction a) => a.targetPath + "|" + a.BindingTypeName + "|" + a.BindingProperty;

        // Toggle / Radial: ClipImport.Rows reads the clip as the On state (the Off side is the avatar's value). For the Off
        // target the two sides are swapped, so the clip's values land on the Off side.
        private static void MergeEnds(ClipToCardPlan plan, List<ToggleAction> rows, List<ToggleAction> fresh)
        {
            bool on = plan.target.kind == ClipTargetKind.On;
            foreach (ToggleAction row in rows)
            {
                // A Radial writes blend shape and material values only: a Transform stays an extra (see PlanExtras).
                if (plan.card.kind == ToggleKind.Slider && row.actionType == ToggleActionType.Transform)
                    continue;
                ToggleAction f = on ? row : SwapEnds(row);
                fresh.Add(f);
                ToggleAction existing = plan.card.actions.FirstOrDefault(a => a != null && Key(a) == Key(f));
                string text = GameObjectToggleBuilder.DescribeAction(f, plan.avatar);
                if (existing != null)
                {
                    plan.replaced.Add(new ClipRowChange { existing = existing, fresh = f });
                    plan.rowLines.Add("replaced: " + text);
                }
                else
                {
                    plan.newRows.Add(f);
                    plan.rowLines.Add("new: " + text);
                }
            }
        }

        private static ToggleAction SwapEnds(ToggleAction a)
        {
            ToggleAction s = a.ShallowCopy();
            s.onValue = a.offValue; s.offValue = a.onValue;
            s.onColor = a.offColor; s.offColor = a.onColor;
            s.onVector = a.offVector; s.offVector = a.onVector;
            s.onMaterial = a.offMaterial; s.offMaterial = a.onMaterial;
            if (a.actionType == ToggleActionType.GameObject || a.actionType == ToggleActionType.Component)
                s.activeWhenOn = !a.activeWhenOn;
            return s;
        }

        // Only the target end changes; the other end of the row stays as it was.
        private static void CopyEnd(ToggleAction row, ToggleAction f, bool on)
        {
            if (row.actionType == ToggleActionType.GameObject || row.actionType == ToggleActionType.Component)
                row.activeWhenOn = f.activeWhenOn;
            if (on)
            {
                row.onValue = f.onValue; row.onColor = f.onColor; row.onVector = f.onVector; row.onMaterial = f.onMaterial;
            }
            else
            {
                row.offValue = f.offValue; row.offColor = f.offColor; row.offVector = f.offVector; row.offMaterial = f.offMaterial;
            }
        }

        // Choice: ChoiceRows gives each row an entry for the option and one for the avatar's value (the sentinel). A new row gets
        // the clip's value for the option and the avatar's value for every other option; an existing row only changes the option.
        private static void MergeChoice(ClipToCardPlan plan, List<ToggleAction> rows, List<ToggleAction> fresh)
        {
            int value = plan.target.index;
            List<int> values = (plan.card.choiceOptions ?? new List<ChoiceOption>()).Where(o => o != null).Select(o => o.value).ToList();
            if (!values.Contains(0))
                values.Insert(0, 0);
            bool puppet = plan.card.kind == ToggleKind.Puppet;
            foreach (ToggleAction row in rows)
            {
                // A puppet blends its rows: a GameObject, Component or material swap row has no value between positions.
                if (puppet && (row.actionType == ToggleActionType.GameObject || row.actionType == ToggleActionType.Component || row.actionType == ToggleActionType.MaterialSwap))
                {
                    plan.skipped.Add(GameObjectToggleBuilder.DescribeAction(row, plan.avatar) + " (a puppet blends its values: no row for it)");
                    continue;
                }
                fresh.Add(row);
                OptionValue entry = row.optionValues.First(o => o.value == value);
                OptionValue scene = row.optionValues.First(o => o.value == SceneSentinel);
                string text = GameObjectToggleBuilder.DescribeAction(row, plan.avatar);
                ToggleAction existing = plan.card.actions.FirstOrDefault(a => a != null && Key(a) == Key(row));
                if (existing != null && !existing.HasOptionValues)
                {
                    plan.skipped.Add(text + " (the card's row uses the old on / off values; edit it by hand)");
                    continue;
                }
                if (existing != null)
                {
                    plan.replaced.Add(new ClipRowChange { existing = existing, fresh = row, entry = entry });
                    plan.rowLines.Add("replaced: " + text);
                    continue;
                }
                row.optionValues = values.Select(u => Clone(u == value ? entry : scene, u)).ToList();
                plan.newRows.Add(row);
                plan.rowLines.Add("new: " + text);
            }
        }

        private static OptionValue Clone(OptionValue o, int value)
        {
            return new OptionValue { value = value, number = o.number, color = o.color, vector = o.vector, material = o.material };
        }

        private static void SetEntry(ToggleAction row, int value, OptionValue entry)
        {
            OptionValue existing = row.optionValues.FirstOrDefault(o => o.value == value);
            if (existing == null)
                row.optionValues.Add(Clone(entry, value));
            else
            {
                existing.number = entry.number; existing.color = entry.color; existing.vector = entry.vector; existing.material = entry.material;
            }
        }

        // ---------------------------------------------------------------- extras

        private static string Describe(EditorCurveBinding b) =>
            (string.IsNullOrEmpty(b.path) ? "(root)" : b.path) + ": " + b.type.Name + "." + b.propertyName;

        private static bool OnAvatar(GameObject avatar, string path) =>
            avatar == null || string.IsNullOrEmpty(path) || avatar.transform.Find(path) != null;

        // `kept` is what ClipImport could not turn into a row: a curve it lists as plain text (no row type, animated over time, a
        // Radial has no row) is an extra; one it lists with another reason (dead target) is skipped. A curve no row covers and
        // ClipImport did not list had the same value as the avatar now.
        private static void PlanExtras(ClipToCardPlan plan, List<string> kept, List<ToggleAction> fresh)
        {
            var covered = new HashSet<string>(fresh.SelectMany(GameObjectToggleBuilder.AppliedBindingsOf).Select(b => b.path + "|" + b.propertyName));
            bool all = plan.target.kind == ClipTargetKind.RadialStep;
            var floats = new List<EditorCurveBinding>();
            var refs = new List<EditorCurveBinding>();
            var extraTexts = new List<string>();
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(plan.clip).Concat(AnimationUtility.GetObjectReferenceCurveBindings(plan.clip)))
            {
                if (covered.Contains(b.path + "|" + b.propertyName))
                    continue;
                string d = Describe(b);
                string line = kept.FirstOrDefault(k => k == d || k.StartsWith(d + " (", StringComparison.Ordinal));
                bool radialTransform = plan.card.kind == ToggleKind.Slider && b.type == typeof(Transform);
                bool extra = all || radialTransform || line == d || (line != null && (line.EndsWith("(animated over time, kept in the clip)", StringComparison.Ordinal) ||
                                                                    line.EndsWith("(a Radial has no row for it)", StringComparison.Ordinal)));
                if (extra && !OnAvatar(plan.avatar, b.path))
                    plan.skipped.Add(d + " (not on the avatar)");
                else if (extra)
                {
                    (AnimationUtility.GetObjectReferenceCurve(plan.clip, b) != null && AnimationUtility.GetEditorCurve(plan.clip, b) == null ? refs : floats).Add(b);
                    extraTexts.Add(d);
                }
                else
                    plan.skipped.Add(line ?? d + (OnAvatar(plan.avatar, b.path) ? " (same value as the avatar now, no row needed)" : " (not on the avatar)"));
            }
            if (extraTexts.Count == 0)
                return;

            AnimationClip dest = ClipOf(plan.card, plan.target);
            string problem = DestinationProblem(plan, dest);
            if (problem != null)
            {
                foreach (string d in extraTexts)
                    plan.notAdded.Add(d + " (" + problem + ")");
                return;
            }
            plan.extraClip = dest;
            plan.extraFloats.AddRange(floats);
            plan.extraRefs.AddRange(refs);
            plan.extraLines.AddRange(extraTexts.Select(d => "extra into " + dest.name + ": " + d));

            // Write Defaults off: every state must set the curve, or the value stays changed after the state is left.
            var controller = plan.avatar != null ? AvatarDescriptorUtility.GetFxController(plan.avatar, false) : null;
            if (controller == null || GameObjectToggleBuilder.DetectWriteDefaults(controller, out _, out _))
                return;
            foreach (AnimationClip other in GameObjectToggleBuilder.ClipsOf(plan.card))
            {
                if (other == dest)
                    continue;
                if (plan.card.choiceZeroKeeps && (plan.card.choiceOptions ?? new List<ChoiceOption>()).Any(o => o != null && o.value == 0 && o.clip == other))
                    continue;
                string otherProblem = DestinationProblem(plan, other);
                if (otherProblem != null)
                    plan.notAdded.Add("reset value in " + other.name + " (" + otherProblem + ")");
                else
                {
                    plan.completeClips.Add(other);
                    plan.completedLines.Add("Write Defaults off: " + other.name + " also gets the avatar's value, so it reverts");
                }
            }
        }

        // Why a clip may not take extras (null = it may): no clip yet, read-only, outside Toggle Tweak's clip folder (a creator clip)
        // or also used by another card.
        private static string DestinationProblem(ClipToCardPlan plan, AnimationClip dest)
        {
            if (dest == null)
                return "Apply first, then add the clip again";
            if (!GameObjectToggleBuilder.IsEditableClip(dest))
                return "the card's clip is read-only";
            string root = (plan.project.assetRoot ?? "").TrimEnd('/') + "/";
            if (!AssetDatabase.GetAssetPath(dest).StartsWith(root, StringComparison.Ordinal))
                return "the card's clip is not one of Toggle Tweak's (a creator clip)";
            ToggleConfiguration other = plan.project.toggles.FirstOrDefault(t => t != null && t != plan.card && GameObjectToggleBuilder.ClipsOf(t).Contains(dest));
            return other != null ? "the card's clip is also used by '" + other.toggleName + "'" : null;
        }
    }
}

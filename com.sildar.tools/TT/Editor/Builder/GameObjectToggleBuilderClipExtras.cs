using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Curves in a card's clips that no row writes ("clip extras"): a Transform from an imported clip, an Animator parameter,
    // a component property Toggle Tweak has no row for. Apply keeps them (EnsureClip only removes curves rows wrote before),
    // so they keep working; the card shows them so they are not hidden (redesign plan A1, dcain 2026-11-10).
    internal sealed class ClipExtra
    {
        public string path = "";
        public string typeName = "";
        public string property = "";            // base name: "m_LocalScale" for .x/.y/.z, "material._Color" for .r/.g/.b/.a
        public readonly List<EditorCurveBinding> bindings = new List<EditorCurveBinding>();
        public readonly List<bool> isReference = new List<bool>();
        public readonly List<AnimationClip> clips = new List<AnimationClip>();
        public string values = "";               // per clip, e.g. "Off 1.11, 1.11, 1.11 / On 0.95, 0.95, 0.95"
        // True when every state clip has it with the same value: it only holds a value and changes nothing between states.
        public bool sameInEveryState;
    }

    // What "Remove all" did: extras removed (a curve group counts once), curves kept because another card writes them,
    // clips skipped because they are read-only.
    internal sealed class ClipExtraRemoval
    {
        public int removed;
        public int keptShared;
        public int skippedReadOnly;
    }

    internal static partial class GameObjectToggleBuilder
    {
        private static readonly string[] ExtraChannels = { ".x", ".y", ".z", ".w", ".r", ".g", ".b", ".a" };

        // A component row stores the full type name ("VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone"), a clip binding gives
        // Type.Name ("VRCPhysBone"). Both sides are compared by the short name, or a component row's own curve counts as an extra.
        private static string ShortTypeName(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
                return "";
            int dot = typeName.LastIndexOf('.');
            return dot >= 0 ? typeName.Substring(dot + 1) : typeName;
        }

        // The curves of ClipsOf(toggle) that no row writes, grouped per object, type and property (x/y/z or r/g/b/a together).
        internal static List<ClipExtra> ClipExtras(ToggleConfiguration toggle)
        {
            var result = new List<ClipExtra>();
            // The clips of the Blink and Reactions cards are their loop and their reactions (made and written by Eyes setup): never
            // offered as extras to remove (removing them would leave an empty card).
            if (toggle == null || toggle.reactionSetup || toggle.loopSetup)
                return result;
            var rowKeys = new HashSet<string>((toggle.actions ?? new List<ToggleAction>())
                .Where(a => a != null)
                .SelectMany(AppliedBindingsOf)
                .Select(b => b.path + "|" + ShortTypeName(b.typeName) + "|" + b.propertyName));

            var byKey = new Dictionary<string, ClipExtra>();
            List<AnimationClip> clips = ClipsOf(toggle);
            foreach (AnimationClip clip in clips)
            {
                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
                    AddExtra(byKey, result, rowKeys, binding, false, clip);
                foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                    AddExtra(byKey, result, rowKeys, binding, true, clip);
            }
            foreach (ClipExtra extra in result)
            {
                extra.values = ExtraValues(toggle, extra);
                extra.sameInEveryState = clips.Count > 1 && extra.clips.Count == clips.Count && SameInEveryClip(extra);
            }
            return result;
        }

        private static void AddExtra(Dictionary<string, ClipExtra> byKey, List<ClipExtra> result, HashSet<string> rowKeys,
            EditorCurveBinding binding, bool reference, AnimationClip clip)
        {
            string typeName = binding.type != null ? binding.type.Name : "";
            if (rowKeys.Contains(binding.path + "|" + typeName + "|" + binding.propertyName))
                return;
            string baseProperty = binding.propertyName;
            foreach (string channel in ExtraChannels)
                if (baseProperty.EndsWith(channel, System.StringComparison.Ordinal))
                {
                    baseProperty = baseProperty.Substring(0, baseProperty.Length - channel.Length);
                    break;
                }
            string key = binding.path + "|" + typeName + "|" + baseProperty;
            if (!byKey.TryGetValue(key, out ClipExtra extra))
            {
                extra = new ClipExtra { path = binding.path, typeName = typeName, property = baseProperty };
                byKey[key] = extra;
                result.Add(extra);
            }
            if (!extra.bindings.Any(b => b.propertyName == binding.propertyName && b.type == binding.type))
            {
                extra.bindings.Add(binding);
                extra.isReference.Add(reference);
            }
            if (!extra.clips.Contains(clip))
                extra.clips.Add(clip);
        }

        // "Off 1.11, 1.11, 1.11 / On 0.95, 0.95, 0.95" (Choice: "V1 ... / V2 ..."). Object curves show the object name.
        private static string ExtraValues(ToggleConfiguration toggle, ClipExtra extra)
        {
            var parts = new List<string>();
            foreach (AnimationClip clip in SliderOrder(toggle, extra.clips))
            {
                string label = clip == toggle.onClip ? "On" : clip == toggle.offClip ? "Off" : ChoiceLabel(toggle, clip);
                var values = new List<string>();
                for (int i = 0; i < extra.bindings.Count; i++)
                {
                    if (extra.isReference[i])
                    {
                        ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, extra.bindings[i]);
                        if (keys != null && keys.Length > 0)
                            values.Add(keys[0].value != null ? keys[0].value.name : "none");
                    }
                    else
                    {
                        AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, extra.bindings[i]);
                        if (curve != null && curve.length > 0)
                            values.Add(curve.Evaluate(0f).ToString("0.###", CultureInfo.InvariantCulture));
                    }
                }
                if (values.Count > 0)
                    parts.Add(label + " " + string.Join(", ", values.ToArray()));
            }
            return string.Join(" / ", parts.ToArray());
        }

        private static bool SameInEveryClip(ClipExtra extra)
        {
            for (int i = 0; i < extra.bindings.Count; i++)
            {
                if (extra.isReference[i])
                {
                    UnityEngine.Object first = null;
                    bool any = false;
                    foreach (AnimationClip clip in extra.clips)
                    {
                        ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, extra.bindings[i]);
                        UnityEngine.Object value = keys != null && keys.Length > 0 ? keys[0].value : null;
                        if (any && value != first)
                            return false;
                        first = value;
                        any = true;
                    }
                }
                else
                {
                    float? first = null;
                    foreach (AnimationClip clip in extra.clips)
                    {
                        AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, extra.bindings[i]);
                        if (curve == null || curve.length == 0)
                            return false;
                        float value = curve.Evaluate(0f);
                        if (first.HasValue && !Mathf.Approximately(first.Value, value))
                            return false;
                        first = value;
                    }
                }
            }
            return true;
        }

        // A Radial lists its clips in slider order: Off, the steps by threshold, On. A step clip with no RadialStep goes last.
        // Other kinds keep the order they have.
        private static List<AnimationClip> SliderOrder(ToggleConfiguration toggle, List<AnimationClip> clips)
        {
            if (toggle.kind != ToggleKind.Slider)
                return clips;
            return clips.OrderBy(c => c == toggle.offClip ? -1f : c == toggle.onClip ? 2f : StepOf(toggle, c) is RadialStep s ? s.threshold : 3f).ToList();
        }

        private static RadialStep StepOf(ToggleConfiguration toggle, AnimationClip clip)
        {
            return toggle.radialSteps?.FirstOrDefault(s => s != null && s.clip == clip);
        }

        private static string ChoiceLabel(ToggleConfiguration toggle, AnimationClip clip)
        {
            if (toggle.kind == ToggleKind.Slider && StepOf(toggle, clip) is RadialStep step)
                return Mathf.RoundToInt(step.threshold * 100f) + "%";
            ChoiceOption option = toggle.choiceOptions?.FirstOrDefault(o => o != null && o.clip == clip);
            return option != null ? (IsPuppet(toggle) ? PuppetPositionLabel(option) : "V" + option.value) : clip.name;
        }

        // True for a card made by Import Menu / Take over (its clips keep the creator's curves on purpose).
        internal static bool IsImportedCard(ToggleConfiguration toggle)
        {
            return toggle != null && (!string.IsNullOrEmpty(toggle.importedDriver) || toggle.importedFromMenu != null);
        }

        // The extras "Remove all" takes: not the "same value in every state" group, and none for an imported card unless asked.
        internal static List<ClipExtra> RemovableExtras(ToggleConfiguration toggle, bool includeImported = false)
        {
            if (IsImportedCard(toggle) && !includeImported)
                return new List<ClipExtra>();
            return ClipExtras(toggle).Where(e => !e.sameInEveryState).ToList();
        }

        // One card with removable extras, for the Check tab line "Remove extras" (AddClipExtrasLine).
        internal sealed class ExtrasCard
        {
            public ToggleConfiguration toggle;
            public List<ClipExtra> extras;
            public bool imported;
        }

        // Every card with rows and removable extras (imported cards included, flagged), in list order. The header button counts the
        // cards that are not imported; the dialog offers the imported ones with a choice.
        internal static List<ExtrasCard> CardsWithRemovableExtras(IEnumerable<ToggleConfiguration> toggles)
        {
            var result = new List<ExtrasCard>();
            foreach (ToggleConfiguration toggle in toggles ?? new List<ToggleConfiguration>())
            {
                // No rows: the card works only through its own clips, so removing their curves would leave an empty card.
                if (toggle == null || toggle.actions == null || !toggle.actions.Any(a => a != null))
                    continue;
                List<ClipExtra> extras = RemovableExtras(toggle, true);
                if (extras.Count > 0)
                    result.Add(new ExtrasCard { toggle = toggle, extras = extras, imported = IsImportedCard(toggle) });
            }
            return result;
        }

        // A clip file Toggle Tweak may change: a .anim in the project (or a clip not saved yet), not a package or FBX clip.
        internal static bool IsEditableClip(AnimationClip clip)
        {
            if (clip == null || (clip.hideFlags & HideFlags.NotEditable) != 0)
                return false;
            string path = AssetDatabase.GetAssetPath(clip);
            if (string.IsNullOrEmpty(path))
                return true;
            return !path.StartsWith("Packages/", System.StringComparison.Ordinal) &&
                   path.EndsWith(".anim", System.StringComparison.OrdinalIgnoreCase);
        }

        // Review #8: a clip Toggle Tweak is about to write. True = write. A read-only clip with nothing to write is left alone
        // (a card that only holds a creator clip keeps working); with curves to write it stops the Apply (which reverts) and names the clip.
        internal static bool GuardClipWrite(AnimationClip clip, bool hasWork)
        {
            if (clip == null || IsEditableClip(clip))
                return true;
            if (!hasWork)
                return false;
            throw new System.InvalidOperationException("The clip '" + clip.name + "' is read-only (a package, a model or a locked clip), " +
                "so Toggle Tweak does not write into it. Remove it from the card or use a copy of it in your project.");
        }

        // Removes the extras' curves from the owner's clips as one Undo step. A curve that another card's rows write into the
        // same (shared) clip stays; a clip that is read-only stays. Nothing is asked here (the window asks first).
        internal static ClipExtraRemoval RemoveClipExtras(ToggleConfiguration owner, IEnumerable<ClipExtra> extras,
            IEnumerable<ToggleConfiguration> allToggles)
        {
            var result = new ClipExtraRemoval();
            var list = (extras ?? new List<ClipExtra>()).Where(e => e != null).ToList();
            if (list.Count == 0)
                return result;

            // Curves other cards write, per shared clip.
            var otherKeys = new Dictionary<AnimationClip, HashSet<string>>();
            foreach (ToggleConfiguration other in allToggles ?? new List<ToggleConfiguration>())
            {
                if (other == null || other == owner)
                    continue;
                List<AnimationClip> otherClips = ClipsOf(other);
                if (otherClips.Count == 0)
                    continue;
                var keys = (other.actions ?? new List<ToggleAction>()).Where(a => a != null).SelectMany(AppliedBindingsOf)
                    .Select(b => b.path + "|" + ShortTypeName(b.typeName) + "|" + b.propertyName).ToList();
                foreach (AnimationClip clip in otherClips)
                {
                    if (!otherKeys.TryGetValue(clip, out HashSet<string> set))
                        otherKeys[clip] = set = new HashSet<string>();
                    foreach (string key in keys)
                        set.Add(key);
                }
            }

            int group = UndoGroup.Begin("Toggle Tweak: Remove Clip Extras");
            var changed = new HashSet<AnimationClip>();
            var readOnlyClips = new HashSet<AnimationClip>();
            foreach (ClipExtra extra in list)
            {
                bool removedAny = false;
                foreach (AnimationClip clip in extra.clips)
                {
                    if (clip == null)
                        continue;
                    if (!IsEditableClip(clip))
                    {
                        readOnlyClips.Add(clip);
                        continue;
                    }
                    otherKeys.TryGetValue(clip, out HashSet<string> shared);
                    for (int i = 0; i < extra.bindings.Count; i++)
                    {
                        EditorCurveBinding binding = extra.bindings[i];
                        if (shared != null && shared.Contains(binding.path + "|" + extra.typeName + "|" + binding.propertyName))
                        {
                            result.keptShared++;
                            continue;
                        }
                        if (changed.Add(clip))
                            Undo.RecordObject(clip, "Toggle Tweak: Remove Clip Extras");
                        if (extra.isReference[i])
                            AnimationUtility.SetObjectReferenceCurve(clip, binding, null);
                        else
                            AnimationUtility.SetEditorCurve(clip, binding, null);
                        removedAny = true;
                    }
                }
                if (removedAny)
                    result.removed++;
            }
            foreach (AnimationClip clip in changed)
                EditorUtility.SetDirty(clip);
            result.skippedReadOnly = readOnlyClips.Count;
            Undo.CollapseUndoOperations(group);
            if (changed.Count > 0)
                AssetDatabase.SaveAssets();
            return result;
        }
    }
}

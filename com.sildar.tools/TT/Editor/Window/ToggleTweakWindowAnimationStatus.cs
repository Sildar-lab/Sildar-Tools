using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Status dots of the Animation tab. Everything here only reads: no clip, asset or toggle is changed.
    // green = applied and nothing is wrong, grey = unknown (no signature saved yet) or a preset, orange = needs attention.
    public partial class ToggleTweakWindow
    {
        private class AnimToggleState
        {
            public bool notApplied;
            public bool missingClip;
            public bool outOfDate;
            public bool targetMissing;
            public bool unknown;
            public Color color;
            public string tooltip;
            public bool Orange { get { return notApplied || missingClip || outOfDate || targetMissing; } }
        }

        // Per rebuild caches: a path is checked once, a clip is read once.
        private readonly Dictionary<string, bool> animPathExists = new Dictionary<string, bool>();
        private readonly Dictionary<AnimationClip, List<string>> animClipMissingPaths = new Dictionary<AnimationClip, List<string>>();
        private readonly Dictionary<string, AnimToggleState> animToggleStates = new Dictionary<string, AnimToggleState>();
        private readonly HashSet<string> animOrangeGroups = new HashSet<string>();

        private void PrepareAnimStatus()
        {
            animPathExists.Clear();
            animClipMissingPaths.Clear();
            animToggleStates.Clear();
            animOrangeGroups.Clear();

            foreach (ToggleConfiguration toggle in projectData.toggles)
            {
                if (toggle == null)
                    continue;
                AnimToggleState state = ComputeAnimToggleState(toggle);
                animToggleStates[toggle.Id] = state;
                if (!state.Orange)
                    continue;
                var seen = new HashSet<string>();
                string current = toggle.groupId;
                while (!string.IsNullOrEmpty(current) && seen.Add(current))
                {
                    animOrangeGroups.Add(current);
                    ToggleGroup parent = GameObjectToggleBuilder.FindGroup(projectData, current);
                    if (parent == null)
                        break;
                    current = parent.parentGroupId;
                }
            }
        }

        // The curve paths of a clip that do not exist on the avatar. Empty when no avatar is set.
        private List<string> AnimMissingPathsOf(AnimationClip clip)
        {
            List<string> result;
            if (animClipMissingPaths.TryGetValue(clip, out result))
                return result;

            result = new List<string>();
            if (avatarRoot != null)
            {
                var paths = new List<string>();
                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
                    paths.Add(binding.path);
                foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                    paths.Add(binding.path);
                foreach (string path in paths.Distinct())
                {
                    if (string.IsNullOrEmpty(path))
                        continue;
                    bool exists;
                    if (!animPathExists.TryGetValue(path, out exists))
                    {
                        exists = avatarRoot.transform.Find(path) != null;
                        animPathExists[path] = exists;
                    }
                    if (!exists)
                        result.Add(path);
                }
            }
            animClipMissingPaths[clip] = result;
            return result;
        }

        private AnimToggleState ComputeAnimToggleState(ToggleConfiguration toggle)
        {
            var state = new AnimToggleState();
            var reasons = new List<string>();

            ToggleStatus status = GameObjectToggleBuilder.GetStatus(toggle, avatarRoot);
            if (status != ToggleStatus.Applied)
            {
                state.notApplied = true;
                reasons.Add(GetStatusText(toggle));
            }

            var missingLabels = new List<string>();
            var missingPaths = new List<string>();
            foreach (AnimClipRow row in AnimClipRowsOf(toggle))
            {
                if (AnimClipMissing(row.clip))
                {
                    missingLabels.Add(row.label);
                    continue;
                }
                foreach (string path in AnimMissingPathsOf(row.clip))
                    if (!missingPaths.Contains(path))
                        missingPaths.Add(path);
            }
            if (missingLabels.Count > 0)
            {
                state.missingClip = true;
                reasons.Add("A clip is missing: " + string.Join(", ", missingLabels.ToArray()) + ". Apply again.");
            }

            if (missingPaths.Count > 0)
            {
                state.targetMissing = true;
                reasons.Add("Target missing on the avatar: " + string.Join(", ", missingPaths.Take(3).ToArray()) +
                            (missingPaths.Count > 3 ? " and " + (missingPaths.Count - 3) + " more." : "."));
            }

            state.unknown = string.IsNullOrEmpty(toggle.appliedSignature);
            if (!state.unknown && toggle.applied &&
                GameObjectToggleBuilder.SignatureDiffers(toggle.appliedSignature, GameObjectToggleBuilder.BuildClipSignature(projectData, toggle)))
            {
                state.outOfDate = true;
                reasons.Add("The toggle changed after the last Apply. Apply again.");
            }

            if (state.Orange)
            {
                state.color = ToggleTweakStyle.Orange;
                state.tooltip = string.Join("\n", reasons.ToArray());
            }
            else if (state.unknown)
            {
                state.color = ToggleTweakStyle.Grey;
                state.tooltip = "Not checked yet. Apply this toggle once to enable the check.";
            }
            else
            {
                state.color = ToggleTweakStyle.Green;
                state.tooltip = "Applied. Clips and targets are found. Nothing changed since the last Apply.";
            }
            return state;
        }

        private AnimToggleState AnimStateOf(ToggleConfiguration toggle)
        {
            AnimToggleState state;
            if (!animToggleStates.TryGetValue(toggle.Id, out state))
            {
                state = ComputeAnimToggleState(toggle);
                animToggleStates[toggle.Id] = state;
            }
            return state;
        }

        // A menu gets an orange dot when a toggle in it (or in a sub-menu) is orange.
        private void AddAnimGroupDot(VisualElement header, ToggleGroup group)
        {
            if (animOrangeGroups.Contains(group.Id))
                header.Add(MakeStatusDot(ToggleTweakStyle.Orange, "A toggle in this menu or its sub-menus needs attention."));
        }

        private void AddAnimItemDot(VisualElement row, object item)
        {
            var toggle = item as ToggleConfiguration;
            if (toggle == null)
            {
                row.Add(MakeStatusDot(ToggleTweakStyle.Grey, "A preset has no clip of its own."));
                return;
            }
            AnimToggleState state = AnimStateOf(toggle);
            row.Add(MakeStatusDot(state.color, state.tooltip));
        }

        // A clip row only gets a dot when the clip is missing or a target of its curves is missing.
        private void AddAnimClipDot(VisualElement line, AnimClipRow clipRow)
        {
            if (AnimClipMissing(clipRow.clip))
            {
                line.Add(MakeStatusDot(ToggleTweakStyle.Orange, "The clip is missing (no reference, or the file is gone). Apply again."));
                return;
            }
            List<string> paths = AnimMissingPathsOf(clipRow.clip);
            if (paths.Count > 0)
                line.Add(MakeStatusDot(ToggleTweakStyle.Orange, "Target missing on the avatar: " + string.Join(", ", paths.Take(3).ToArray()) +
                                                               (paths.Count > 3 ? " and " + (paths.Count - 3) + " more." : ".")));
        }

        // Filter options 6 to 8: Not applied, Out of date, Target missing (toggles only).
        private bool AnimExtraFilterMatches(ToggleConfiguration toggle, PresetConfiguration preset)
        {
            if (animFilter < 6)
                return true;
            if (toggle == null)
                return false;
            AnimToggleState state = AnimStateOf(toggle);
            switch (animFilter)
            {
                case 6: return state.notApplied;
                case 7: return state.outOfDate;
                default: return state.targetMissing;
            }
        }
    }
}

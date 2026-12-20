using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // The key positions of a clip that a creator slider plays by Motion Time (creator avatar Breast: 3 looks + 2 switch keys, Ear_Type: 5 holds). Keys within
    // MergeWithin of a position's first key count as that position (a look held for one frame is a pair of keys). Both keys around a switch flip are positions too. A clip with more than MaxPoints
    // positions is a smooth motion, not a list of looks: Import keeps reading only its start and end then.
    internal static class MotionTimePoints
    {
        public const int MaxPoints = 8;
        public const float MergeWithin = 0.04f;
        private const float FlipSame = 0.005f;

        // The start time of each position, lowest first.
        public static List<float> Of(AnimationClip clip)
        {
            var times = new List<float>();
            var flips = new List<float>();      // both keys around every change of an on / off switch
            var switchTimes = new List<float>(); // every key of the switches (used only when the clip has no value curve)
            if (clip == null)
                return times;
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
            {
                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, b);
                if (curve == null)
                    continue;
                // An on / off switch (creator avatar Breast: a PhysBone enabled between two keys) is not a look of its own, but the blend tree
                // fades it between two points: its flip needs a point before and after it, or it switches too late.
                if (b.propertyName == "m_Enabled" || b.propertyName == "m_IsActive")
                {
                    Keyframe[] k = curve.keys;
                    switchTimes.AddRange(k.Select(x => x.time));
                    for (int i = 0; i + 1 < k.Length; i++)
                        if (!Mathf.Approximately(k[i].value, k[i + 1].value))
                        {
                            flips.Add(k[i].time);
                            flips.Add(k[i + 1].time);
                        }
                }
                else
                    times.AddRange(curve.keys.Select(k => k.time));
            }
            foreach (EditorCurveBinding b in AnimationUtility.GetObjectReferenceCurveBindings(clip))
            {
                ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, b);
                if (keys == null)
                    continue;
                switchTimes.AddRange(keys.Select(k => k.time));
                for (int i = 0; i + 1 < keys.Length; i++)
                    if (keys[i].value != keys[i + 1].value)
                    {
                        flips.Add(keys[i].time);
                        flips.Add(keys[i + 1].time);
                    }
            }
            bool onlySwitches = times.Count == 0;
            if (onlySwitches)
                times = switchTimes;
            times.Sort();
            var points = new List<float>();
            foreach (float t in times)
                if (points.Count == 0 || t - points[points.Count - 1] > MergeWithin)
                    points.Add(t);
            if (!onlySwitches)
            {
                // A flip outside the first and last look would move the Off / On ends of the slider: only flips between them count.
                float low = points.Count > 0 ? points[0] : 0f, high = points.Count > 0 ? points[points.Count - 1] : 0f;
                foreach (float t in flips)
                    if (t > low && t < high && !points.Any(p => Mathf.Abs(p - t) < FlipSame))
                        points.Add(t);
                points.Sort();
            }
            return points;
        }

        // The clip a Motion Time state plays: its own clip, or the one clip a 1D tree repeats (Snezha: Hair/hue). Null otherwise.
        public static AnimationClip ClipOf(UnityEditor.Animations.AnimatorState state)
        {
            if (state == null)
                return null;
            if (state.motion is AnimationClip own)
                return own;
            if (state.motion is UnityEditor.Animations.BlendTree tree && tree.children.Length > 0 &&
                tree.children.All(c => c.motion is AnimationClip && c.motion == tree.children[0].motion))
                return (AnimationClip)tree.children[0].motion;
            return null;
        }

        // True when the clip is a list of looks Import should read as slider points (3 to MaxPoints positions).
        public static bool IsPointList(List<float> points)
        {
            return points != null && points.Count > 2 && points.Count <= MaxPoints;
        }
    }
}

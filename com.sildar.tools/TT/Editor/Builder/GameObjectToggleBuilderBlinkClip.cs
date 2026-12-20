using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Blink setup, Make from shapes: the looping blink clip made in memory from a shape list (the card keeps its own copy of it).
    internal static partial class GameObjectToggleBuilder
    {
        internal const float DefaultBlinkEvery = 4f;
        internal const float DefaultBlinkClosed = 0.1f;

        // Null when the shapes and the timing can make a blink loop, else why not (nothing is changed).
        internal static string BlinkShapesRefusal(List<ReactionShape> shapes, GameObject avatar, float every, float closed)
        {
            string refusal = ReactionShapesRefusal(shapes, avatar);
            if (refusal != null)
                return refusal;
            if (shapes.All(s => s.value <= 0f))
                return "Set at least one blend shape above 0, or the eyes would not close.";
            if (!(closed >= 0.02f))
                return "The blink must last at least 0.02 seconds.";
            if (!(every >= closed * 2f + 0.02f && every <= 60f))
                return "'Blink every' must be longer than twice the blink time, and at most 60 seconds.";
            return null;
        }

        // A looping clip: the shapes rest at 0, close over `closed` seconds and open again, once per `every` seconds. One curve per
        // shape per mesh that has it. Never saved; the caller destroys it.
        internal static AnimationClip MakeBlinkLoopClip(GameObject avatar, List<ReactionShape> shapes, float every, float closed)
        {
            var clip = new AnimationClip { name = "Blink_Loop", hideFlags = HideFlags.HideAndDontSave };
            float t1 = every - 2f * closed;
            float t2 = every - closed;
            foreach (ReactionShape s in shapes)
            {
                AnimationCurve curve = BlinkCurve(every, t1, t2, s.value);
                foreach (string path in ReactionShapePaths(avatar, s.shape))
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(SkinnedMeshRenderer), "blendShape." + s.shape), curve);
            }
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        // 0 until t1, closes to `value` at t2, back to 0 at `every`; straight segments.
        private static AnimationCurve BlinkCurve(float every, float t1, float t2, float value)
        {
            float down = value / (t2 - t1);
            float up = -value / (every - t2);
            return new AnimationCurve(
                new Keyframe(0f, 0f, 0f, 0f),
                new Keyframe(t1, 0f, 0f, down),
                new Keyframe(t2, value, down, up),
                new Keyframe(every, 0f, up, 0f));
        }
    }
}

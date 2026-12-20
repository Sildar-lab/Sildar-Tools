using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Read only (Eyes setup gesture preview): what the creator's FX does to the face for each hand gesture 1..7. Walks the FX layers
    // (Toggle Tweak's own "TT " layers skipped, later layer wins), takes the states reached by a transition with
    // "Gesture<Hand> Equals n" (matched by the value, never by the state name) and samples their motion at its END (a Motion Time
    // clip such as Fist shows nothing at time 0). Only blend shapes are read; a shape counts as a change when it differs from the
    // mesh's rest weight by more than 0.5. Clip() builds a new in-memory clip (one key per curve at time 0) for TogglePreview, which
    // owns and destroys it. Nothing is written to the avatar or to any asset.
    internal sealed class GesturePart
    {
        public string path = "";
        public string shape = "";
        public float value;
    }

    internal sealed class GestureLook
    {
        public bool left;
        public int gesture;
        public readonly List<GesturePart> parts = new List<GesturePart>();
        // The FX layers the parts came from (layer order).
        public readonly List<string> layers = new List<string>();
        // Why there is nothing to show; empty when the gesture changes the face.
        public string reason = "";
        public bool CanShow => reason.Length == 0;
    }

    internal sealed class GestureLooks
    {
        private readonly Dictionary<int, GestureLook> looks = new Dictionary<int, GestureLook>();

        internal void Set(GestureLook look) => looks[(look.left ? 0 : 100) + look.gesture] = look;

        public GestureLook Look(bool left, int gesture)
        {
            GestureLook look;
            return looks.TryGetValue((left ? 0 : 100) + gesture, out look) ? look : null;
        }
    }

    internal static class GesturePreview
    {
        internal const string NoFxReason = "No FX controller.";
        internal const string NoStateReason = "No FX state for this gesture.";
        internal const string NothingReason = "Changes nothing on the face.";
        internal const string BlendTreeReason = "Blend tree: not shown.";
        internal const float RestTolerance = 0.5f;
        private const string ShapePrefix = "blendShape.";

        // Rest weights ("path|shape" -> weight), read only while no preview runs: with AnimationMode on, the renderer shows the preview.
        private static readonly Dictionary<string, float> restCache = new Dictionary<string, float>();

        public static GestureLooks Find(AnimatorController fx, GameObject avatar)
        {
            CacheRest(avatar);
            var result = new GestureLooks();
            for (int hand = 0; hand < 2; hand++)
                for (int n = 1; n <= 7; n++)
                {
                    GestureLook look = BuildLook(fx, hand == 0, n);
                    if (fx == null)
                        look.reason = NoFxReason;
                    else
                        Finish(look, avatar);
                    result.Set(look);
                }
            return result;
        }

        // The parts whose value differs from the mesh's rest weight.
        public static List<GesturePart> Changes(GestureLook look, GameObject avatar)
        {
            var list = new List<GesturePart>();
            if (look == null)
                return list;
            // A no-op while a preview runs; fills the cache when Find has not run for this avatar yet.
            CacheRest(avatar);
            foreach (GesturePart part in look.parts)
            {
                float rest;
                if (!TryRest(avatar, part, out rest))
                    continue;
                if (Mathf.Abs(part.value - rest) > RestTolerance)
                    list.Add(part);
            }
            return list;
        }

        // A new in-memory clip with one key per changed curve at time 0; null when nothing changes.
        public static AnimationClip Clip(GestureLook look, GameObject avatar)
        {
            List<GesturePart> changes = Changes(look, avatar);
            if (changes.Count == 0)
                return null;
            var clip = new AnimationClip { name = "TT gesture preview" };
            foreach (GesturePart part in changes)
                clip.SetCurve(part.path, typeof(SkinnedMeshRenderer), ShapePrefix + part.shape, GameObjectToggleBuilder.ConstantCurve(part.value));
            return clip;
        }

        private static GestureLook BuildLook(AnimatorController fx, bool left, int gesture)
        {
            var look = new GestureLook { left = left, gesture = gesture };
            if (fx == null)
                return look;

            string parameter = left ? GameObjectToggleBuilder.GestureLeftParameter : GameObjectToggleBuilder.GestureRightParameter;
            bool foundState = false;
            bool treeSkipped = false;
            var values = new Dictionary<string, GesturePart>();
            foreach (AnimatorControllerLayer layer in fx.layers)
            {
                if (layer.stateMachine == null || layer.name.StartsWith(GameObjectToggleBuilder.LayerPrefix, StringComparison.Ordinal))
                    continue;
                AnimatorState reached = null;
                foreach (AnimatorTransitionBase transition in MenuImportScanner.AllTransitions(layer.stateMachine))
                    if (transition.destinationState != null && ReadsGesture(transition, parameter, gesture))
                        reached = transition.destinationState;
                if (reached == null)
                    continue;

                foundState = true;
                List<GesturePart> parts = SampleMotion(reached.motion, parameter + "Weight", ref treeSkipped);
                if (parts.Count == 0)
                    continue;
                look.layers.Add(layer.name);
                foreach (GesturePart part in parts)
                    values[part.path + "|" + part.shape] = part;
            }

            look.parts.AddRange(values.Values);
            if (!foundState)
                look.reason = NoStateReason;
            else if (look.parts.Count == 0)
                look.reason = treeSkipped ? BlendTreeReason : NothingReason;
            return look;
        }

        // Rest comparison needs the avatar: a look with parts but no changed shape says "nothing".
        private static void Finish(GestureLook look, GameObject avatar)
        {
            if (look.reason.Length == 0 && Changes(look, avatar).Count == 0)
                look.reason = NothingReason;
        }

        private static bool ReadsGesture(AnimatorTransitionBase transition, string parameter, int gesture)
        {
            foreach (AnimatorCondition condition in transition.conditions)
                if (condition.parameter == parameter && condition.mode == AnimatorConditionMode.Equals
                    && Mathf.Approximately(condition.threshold, gesture))
                    return true;
            return false;
        }

        // Blend shape values of a motion at its end: a clip at its length, a 1D tree on the weight parameter at its highest threshold.
        private static List<GesturePart> SampleMotion(Motion motion, string weightParameter, ref bool treeSkipped)
        {
            var parts = new List<GesturePart>();
            var clip = motion as AnimationClip;
            if (clip == null)
            {
                var tree = motion as BlendTree;
                if (tree == null)
                    return parts;
                if (tree.blendType != BlendTreeType.Simple1D || tree.blendParameter != weightParameter || tree.children.Length == 0)
                {
                    treeSkipped = true;
                    return parts;
                }
                ChildMotion top = tree.children.OrderByDescending(c => c.threshold).First();
                clip = top.motion as AnimationClip;
                if (clip == null)
                {
                    treeSkipped = true;
                    return parts;
                }
            }

            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.type != typeof(SkinnedMeshRenderer) || !binding.propertyName.StartsWith(ShapePrefix, StringComparison.Ordinal))
                    continue;
                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
                if (curve == null || curve.length == 0)
                    continue;
                parts.Add(new GesturePart
                {
                    path = binding.path,
                    shape = binding.propertyName.Substring(ShapePrefix.Length),
                    value = curve.Evaluate(clip.length)
                });
            }
            return parts;
        }

        private static void CacheRest(GameObject avatar)
        {
            if (avatar == null || AnimationMode.InAnimationMode())
                return;
            foreach (SkinnedMeshRenderer renderer in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.sharedMesh == null)
                    continue;
                string path = AnimationUtility.CalculateTransformPath(renderer.transform, avatar.transform);
                for (int i = 0; i < renderer.sharedMesh.blendShapeCount; i++)
                    restCache[avatar.GetInstanceID() + "|" + path + "|" + renderer.sharedMesh.GetBlendShapeName(i)] = renderer.GetBlendShapeWeight(i);
            }
        }

        // False when the avatar has no such shape (the part is not shown at all).
        private static bool TryRest(GameObject avatar, GesturePart part, out float rest)
        {
            rest = 0f;
            if (avatar == null)
                return false;
            Transform target = string.IsNullOrEmpty(part.path) ? avatar.transform : avatar.transform.Find(part.path);
            var renderer = target == null ? null : target.GetComponent<SkinnedMeshRenderer>();
            if (renderer == null || renderer.sharedMesh == null || renderer.sharedMesh.GetBlendShapeIndex(part.shape) < 0)
                return false;
            return restCache.TryGetValue(avatar.GetInstanceID() + "|" + part.path + "|" + part.shape, out rest);
        }
    }
}

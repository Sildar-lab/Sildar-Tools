using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Turns the creator's clips into Toggle Tweak action rows (the reverse of what Apply writes: ToggleAction.BindingProperty /
    // BindingTypeName). Curves Toggle Tweak has no row for are listed in `kept`: they stay in the copied clip and keep working.
    // Read only.
    internal static class ClipImport
    {
        private static readonly string[] ColorChannels = { ".r", ".g", ".b", ".a" };
        private const float ShortFadeSeconds = 0.25f;

        // Toggle and Radial: rows from the On clip; Off values from the Off clip, else the avatar's value in the scene.
        // radial: a Radial (Float card) only takes BlendShape and Material value rows; other curves stay in the clip.
        public static List<ToggleAction> Rows(AnimationClip on, AnimationClip off, GameObject avatar, List<string> kept, bool radial = false)
        {
            var rows = new List<ToggleAction>();
            if (on == null)
                return rows;

            var colors = new Dictionary<string, ToggleAction>();
            var transforms = new Dictionary<string, ToggleAction>();
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(on))
            {
                // A curve that changes over time (Snezha's dissolve) stays in the copied clip, so it still plays like the creator's.
                if (!radial && IsAnimated(on, b))
                {
                    AddOnce(kept, Describe(b) + " (animated over time, kept in the clip)");
                    continue;
                }

                float vOn = ValueAt(on, b, avatar);
                float vOff = off != null && HasCurve(off, b) ? ValueAt(off, b, avatar) : SceneValue(avatar, b);
                // No Off curve (or the same clip for On and Off, played backwards: creator avatar) and a short fade in the On clip: the fade
                // starts at the Off value (the scene may already show On).
                if (!radial && (off == null || off == on || !HasCurve(off, b)) && IsShortFade(on, b))
                    vOff = AnimationUtility.GetEditorCurve(on, b).keys[0].value;

                // Position / rotation (Euler) / scale: x, y, z become one Transform row (redesign plan Stage 2a).
                if (TrySplitTransform(b, out string transformProperty, out int axis))
                {
                    string key = b.path + "|" + transformProperty;
                    if (!transforms.TryGetValue(key, out ToggleAction t))
                    {
                        t = NewTransformRow(b.path, transformProperty, avatar);
                        transforms[key] = t;
                    }
                    Vector3 vectorOn = t.onVector, vectorOff = t.offVector;
                    vectorOn[axis] = vOn;
                    vectorOff[axis] = vOff;
                    t.onVector = vectorOn;
                    t.offVector = vectorOff;
                    continue;
                }

                if (IsMaterialBinding(b) && TrySplitColor(b.propertyName, out string baseName, out int channel))
                {
                    string key = b.path + "|" + b.type.Name + "|" + baseName;
                    if (!colors.TryGetValue(key, out ToggleAction color))
                    {
                        color = NewColorRow(b, baseName, avatar);
                        colors[key] = color;
                    }
                    Color c1 = color.onColor, c0 = color.offColor;
                    c1[channel] = vOn;
                    c0[channel] = vOff;
                    color.onColor = c1;
                    color.offColor = c0;
                    continue;
                }

                ToggleAction row = MakeRow(b, vOn, vOff);
                string why = row == null ? null : Unusable(row, avatar, radial);
                if (row == null)
                    kept.Add(Describe(b));
                else if (why != null)
                    kept.Add(Describe(b) + " (" + why + ")");
                else if (Changes(row))
                    rows.Add(row);
            }
            foreach (ToggleAction t in transforms.Values.Where(t => t.onVector != t.offVector))
            {
                string why = Unusable(t, avatar, radial);
                if (why == null)
                    rows.Add(t);
                else
                    kept.Add(t.targetPath + ": " + t.transformProperty + " (" + why + ")");
            }
            foreach (ToggleAction color in colors.Values.Where(c => c.onColor != c.offColor))
            {
                string why = Unusable(color, avatar, radial);
                if (why == null)
                    rows.Add(color);
                else
                    kept.Add(color.targetPath + ": " + color.materialProperty + " (" + why + ")");
            }

            foreach (EditorCurveBinding b in AnimationUtility.GetObjectReferenceCurveBindings(on))
            {
                if (!radial && IsAnimatedRef(on, b))
                {
                    AddOnce(kept, Describe(b) + " (animated over time, kept in the clip)");
                    continue;
                }
                ToggleAction swap = MakeSwap(b, RefAt(on, b), off != null && HasRef(off, b) ? RefAt(off, b) : SceneRef(avatar, b));
                string why = swap == null ? null : Unusable(swap, avatar, radial);
                if (swap == null || why != null)
                    kept.Add(Describe(b) + (why != null ? " (" + why + ")" : ""));
                else if (swap.onMaterial != swap.offMaterial)
                    rows.Add(swap);
            }
            return rows;
        }

        // Choice (Int): one row per property with a value per option. An option without the curve: with the creator's Write
        // Defaults ON the property goes back to the avatar's scene value; with OFF it keeps the default option's value.
        public static List<ToggleAction> ChoiceRows(SortedDictionary<int, AnimationClip> options, int defaultValue, GameObject avatar, List<string> kept,
            bool writeDefaults = false)
        {
            // Redesign plan Stage 2b: one row per property with the value of every option (0 = the default state too), so a
            // property with several values, a color, a transform or a material slot is a row now instead of a kept curve.
            var rows = new List<ToggleAction>();
            options.TryGetValue(defaultValue, out AnimationClip defaultClip);
            if (writeDefaults)
                defaultClip = null;
            var values = options.Keys.ToList();
            if (!values.Contains(0))
                values.Insert(0, 0);

            // Float curves grouped per property: x/y/z of a Transform and r/g/b/a of a color are one row.
            var groups = new Dictionary<string, List<EditorCurveBinding>>();
            var order = new List<string>();
            var references = new List<EditorCurveBinding>();
            foreach (AnimationClip clip in options.Values)
            {
                if (clip == null)
                    continue;
                foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
                {
                    string key = b.path + "|" + b.type.Name + "|" + GroupProperty(b);
                    if (!groups.TryGetValue(key, out List<EditorCurveBinding> list))
                    {
                        groups[key] = list = new List<EditorCurveBinding>();
                        order.Add(key);
                    }
                    if (!list.Any(x => Same(x, b)))
                        list.Add(b);
                }
                foreach (EditorCurveBinding b in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                    if (!references.Any(x => Same(x, b)))
                        references.Add(b);
            }

            foreach (string key in order)
            {
                List<EditorCurveBinding> bindings = groups[key];
                EditorCurveBinding first = bindings[0];
                // A property that changes over time in any option stays in the copied clips (no row).
                if (options.Values.Any(c => c != null && bindings.Any(b => IsAnimated(c, b))))
                {
                    AddOnce(kept, Describe(first) + " (animated over time, kept in the clip)");
                    continue;
                }
                ToggleAction row;
                if (TrySplitTransform(first, out string transformProperty, out _))
                    row = NewTransformRow(first.path, transformProperty, avatar);
                else if (IsMaterialBinding(first) && TrySplitColor(first.propertyName, out string baseName, out _))
                    row = NewColorRow(first, baseName, avatar);
                else
                    row = MakeRow(first, 0f, 0f);
                string why = row == null ? null : Unusable(row, avatar, false);
                if (row == null || why != null)
                {
                    AddOnce(kept, Describe(first) + (why != null ? " (" + why + ")" : ""));
                    continue;
                }

                foreach (int v in values)
                {
                    options.TryGetValue(v, out AnimationClip clip);
                    var entry = new OptionValue { value = v, color = row.offColor, vector = row.offVector };
                    foreach (EditorCurveBinding b in bindings)
                    {
                        float f = clip != null && HasCurve(clip, b) ? ValueAt(clip, b, avatar)
                            : defaultClip != null && HasCurve(defaultClip, b) ? ValueAt(defaultClip, b, avatar)
                            : SceneValue(avatar, b);
                        if (row.IsTransformAction && TrySplitTransform(b, out _, out int axis))
                        {
                            Vector3 vec = entry.vector;
                            vec[axis] = f;
                            entry.vector = vec;
                        }
                        else if (row.IsColorAction && TrySplitColor(b.propertyName, out _, out int channel))
                        {
                            Color c = entry.color;
                            c[channel] = f;
                            entry.color = c;
                        }
                        else
                        {
                            entry.number = f;
                        }
                    }
                    row.optionValues.Add(entry);
                }
                if (!OptionValuesDiffer(row))
                    continue;
                row.choiceValues = new List<int>();
                rows.Add(row);
            }

            // Material slots: one swap row with the material of every option.
            foreach (EditorCurveBinding b in references)
            {
                UnityEngine.Object scene = SceneRef(avatar, b);
                ToggleAction row = MakeSwap(b, scene, scene);
                string why = row == null ? null : Unusable(row, avatar, false);
                if (row == null || why != null)
                {
                    AddOnce(kept, Describe(b) + (why != null ? " (" + why + ")" : ""));
                    continue;
                }
                foreach (int v in values)
                {
                    options.TryGetValue(v, out AnimationClip clip);
                    UnityEngine.Object m = clip != null && HasRef(clip, b) ? RefAt(clip, b)
                        : defaultClip != null && HasRef(defaultClip, b) ? RefAt(defaultClip, b) : scene;
                    row.optionValues.Add(new OptionValue { value = v, material = m as Material });
                }
                if (OptionValuesDiffer(row))
                    rows.Add(row);
            }
            return rows;
        }

        // "m_LocalScale" for m_LocalScale.x, "material._Color" for material._Color.r, else the property itself.
        private static string GroupProperty(EditorCurveBinding b)
        {
            if (TrySplitTransform(b, out string transform, out _))
                return transform;
            if (IsMaterialBinding(b) && TrySplitColor(b.propertyName, out string color, out _))
                return "material." + color;
            return b.propertyName;
        }

        private static bool OptionValuesDiffer(ToggleAction row)
        {
            OptionValue a = row.optionValues[0];
            return row.optionValues.Any(o => !Mathf.Approximately(o.number, a.number) || o.color != a.color ||
                                             o.vector != a.vector || o.material != a.material);
        }

        // Why a row cannot be used (null = fine): a target that is not on the avatar (the creator's clip may have dead curves),
        // or a row type a Radial does not take. Checked with the same rules as ValidateActions.
        private static string Unusable(ToggleAction row, GameObject avatar, bool radial)
        {
            if (radial && (row.actionType == ToggleActionType.GameObject || row.actionType == ToggleActionType.Component ||
                           row.actionType == ToggleActionType.MaterialSwap))
                return "a Radial has no row for it";
            if (avatar == null)
                return null;
            Transform target = string.IsNullOrEmpty(row.targetPath) ? avatar.transform : avatar.transform.Find(row.targetPath);
            if (target == null)
                return "not on the avatar";
            if (row.actionType == ToggleActionType.BlendShape)
            {
                var smr = target.GetComponent<SkinnedMeshRenderer>();
                if (smr == null || smr.sharedMesh == null || smr.sharedMesh.GetBlendShapeIndex(row.blendShapeName) < 0)
                    return "blend shape not on this mesh";
            }
            if (row.actionType == ToggleActionType.Component)
            {
                Type type = GameObjectToggleBuilder.FindComponentType(row.componentType);
                if (type == null || target.GetComponent(type) == null)
                    return "component not on this object";
            }
            return null;
        }

        // Write Defaults off: a state must set every curve the other states animate, or the value stays changed (a transform
        // never goes back). Adds each curve of `source` that `target` lacks, with the avatar's value in the scene.
        // Returns the number of curves added.
        public static int CompleteWith(AnimationClip target, AnimationClip source, GameObject avatar)
        {
            if (target == null || source == null || target == source)
                return 0;
            int added = 0;
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(source))
            {
                if (AnimationUtility.GetEditorCurve(target, b) != null)
                    continue;
                AnimationUtility.SetEditorCurve(target, b, AnimationCurve.Constant(0f, 0f, SceneValue(avatar, b)));
                added++;
            }
            foreach (EditorCurveBinding b in AnimationUtility.GetObjectReferenceCurveBindings(source))
            {
                if (AnimationUtility.GetObjectReferenceCurve(target, b) != null)
                    continue;
                UnityEngine.Object value = SceneRef(avatar, b);
                if (value == null)
                    continue;
                AnimationUtility.SetObjectReferenceCurve(target, b, new[] { new ObjectReferenceKeyframe { time = 0f, value = value } });
                added++;
            }
            if (added > 0)
                EditorUtility.SetDirty(target);
            return added;
        }

        // One float curve -> one row, or null when Toggle Tweak has no row for it.
        private static ToggleAction MakeRow(EditorCurveBinding b, float vOn, float vOff)
        {
            if (b.type == typeof(GameObject) && b.propertyName == "m_IsActive")
                return new ToggleAction { actionType = ToggleActionType.GameObject, targetPath = b.path, activeWhenOn = vOn > 0.5f, offValue = vOff, onValue = vOn };

            if (b.type == typeof(SkinnedMeshRenderer) && b.propertyName.StartsWith("blendShape.", StringComparison.Ordinal))
                return new ToggleAction
                {
                    actionType = ToggleActionType.BlendShape, targetPath = b.path,
                    blendShapeName = b.propertyName.Substring("blendShape.".Length), onValue = vOn, offValue = vOff
                };

            if (IsMaterialBinding(b))
                return new ToggleAction
                {
                    actionType = ToggleActionType.MaterialProperty, targetPath = b.path, rendererTypeName = RendererType(b),
                    materialProperty = b.propertyName.Substring("material.".Length), onValue = vOn, offValue = vOff
                };

            if (typeof(Behaviour).IsAssignableFrom(b.type) && b.propertyName == "m_Enabled")
                return new ToggleAction
                {
                    actionType = ToggleActionType.Component, targetPath = b.path, componentType = b.type.FullName,
                    activeWhenOn = vOn > 0.5f, offValue = vOff, onValue = vOn
                };
            return null;
        }

        private static ToggleAction MakeSwap(EditorCurveBinding b, UnityEngine.Object on, UnityEngine.Object off)
        {
            if ((b.type != typeof(SkinnedMeshRenderer) && b.type != typeof(MeshRenderer)) ||
                !b.propertyName.StartsWith("m_Materials.Array.data[", StringComparison.Ordinal))
                return null;
            string index = b.propertyName.Substring("m_Materials.Array.data[".Length).TrimEnd(']');
            if (!int.TryParse(index, out int slot))
                return null;
            return new ToggleAction
            {
                actionType = ToggleActionType.MaterialSwap, targetPath = b.path, rendererTypeName = RendererType(b),
                materialSlot = slot, onMaterial = on as Material, offMaterial = off as Material
            };
        }

        private static ToggleAction NewColorRow(EditorCurveBinding b, string baseName, GameObject avatar)
        {
            // Channels the clips do not animate keep the scene value (a missing alpha must not become 0).
            Color scene = Color.white;
            for (int i = 0; i < 4; i++)
                scene[i] = SceneValue(avatar, EditorCurveBinding.FloatCurve(b.path, b.type, "material." + baseName + ColorChannels[i]));
            return new ToggleAction
            {
                actionType = ToggleActionType.MaterialProperty, targetPath = b.path, rendererTypeName = RendererType(b),
                materialProperty = baseName, isColor = true, onColor = scene, offColor = scene, onValue = 1f, offValue = 0f
            };
        }

        // True when the row changes something between Off and On.
        private static readonly string[] TransformProperties = { "m_LocalPosition", "localEulerAnglesRaw", "m_LocalScale" };

        private static bool TrySplitTransform(EditorCurveBinding b, out string property, out int axis)
        {
            property = null;
            axis = -1;
            if (b.type != typeof(Transform) || b.propertyName.Length < 3 || b.propertyName[b.propertyName.Length - 2] != '.')
                return false;
            axis = "xyz".IndexOf(b.propertyName[b.propertyName.Length - 1]);
            property = b.propertyName.Substring(0, b.propertyName.Length - 2);
            return axis >= 0 && System.Array.IndexOf(TransformProperties, property) >= 0;
        }

        // Axes the clips do not animate keep the scene value.
        private static ToggleAction NewTransformRow(string path, string property, GameObject avatar)
        {
            var scene = new Vector3(
                SceneValue(avatar, EditorCurveBinding.FloatCurve(path, typeof(Transform), property + ".x")),
                SceneValue(avatar, EditorCurveBinding.FloatCurve(path, typeof(Transform), property + ".y")),
                SceneValue(avatar, EditorCurveBinding.FloatCurve(path, typeof(Transform), property + ".z")));
            return new ToggleAction
            {
                actionType = ToggleActionType.Transform, targetPath = path, transformProperty = property,
                onVector = scene, offVector = scene
            };
        }

        private static bool Changes(ToggleAction row)
        {
            if (row.actionType == ToggleActionType.GameObject || row.actionType == ToggleActionType.Component)
                return (row.onValue > 0.5f) != (row.offValue > 0.5f);
            return !Mathf.Approximately(row.onValue, row.offValue);
        }

        private static bool TrySplitColor(string property, out string baseName, out int channel)
        {
            baseName = null;
            channel = -1;
            for (int i = 0; i < ColorChannels.Length; i++)
                if (property.EndsWith(ColorChannels[i], StringComparison.Ordinal))
                {
                    baseName = property.Substring("material.".Length, property.Length - "material.".Length - 2);
                    channel = i;
                    return true;
                }
            return false;
        }

        private static bool IsMaterialBinding(EditorCurveBinding b)
        {
            return (b.type == typeof(SkinnedMeshRenderer) || b.type == typeof(MeshRenderer)) &&
                   b.propertyName.StartsWith("material.", StringComparison.Ordinal);
        }

        private static string RendererType(EditorCurveBinding b) => b.type == typeof(MeshRenderer) ? "MeshRenderer" : "SkinnedMeshRenderer";

        private static bool HasCurve(AnimationClip clip, EditorCurveBinding b) => AnimationUtility.GetEditorCurve(clip, b) != null;

        // True when a clip that plays once fades this value in a quarter second or less (a step in practice).
        private static bool IsShortFade(AnimationClip clip, EditorCurveBinding b)
        {
            if (clip == null || clip.isLooping)
                return false;
            AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, b);
            return curve != null && curve.length >= 2 && FadeSeconds(curve) <= ShortFadeSeconds &&
                   curve.keys.Any(k => !Mathf.Approximately(k.value, curve.keys[0].value));
        }

        // How long the value takes to reach its final value: keys that only hold it afterwards do not count (creator avatar Rim_Shade on
        // the AFK Neko meshes: 0 at 0 s, 1 at 0.17 s, 1 at 0.33 s is a 0.17 s fade, not a 0.33 s one).
        private static float FadeSeconds(AnimationCurve curve)
        {
            Keyframe[] keys = curve.keys;
            float last = keys[keys.Length - 1].value;
            int i = keys.Length - 1;
            while (i > 0 && Mathf.Approximately(keys[i - 1].value, last))
                i--;
            return keys[i].time - keys[0].time;
        }

        // True when a clip that plays once changes this value over time (a fade, a dissolve).
        private static bool IsAnimated(AnimationClip clip, EditorCurveBinding b)
        {
            if (clip == null || clip.isLooping)
                return false;
            AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, b);
            if (curve == null || curve.length < 2)
                return false;
            // A fade of a quarter second or less is a step in practice (creator avatar: 0 -> 1 over 0.17 s), so it gets a row; the
            // clip copy plays the same fade. Longer ones (Snezha's dissolve) stay in the clip (Sildar, 2026-12-04).
            if (FadeSeconds(curve) <= ShortFadeSeconds)
                return false;
            float first = curve.keys[0].value;
            return curve.keys.Any(k => !Mathf.Approximately(k.value, first));
        }

        private static bool IsAnimatedRef(AnimationClip clip, EditorCurveBinding b)
        {
            if (clip == null || clip.isLooping)
                return false;
            ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, b);
            return keys != null && keys.Length > 1 && keys.Any(k => k.value != keys[0].value);
        }

        private static bool HasRef(AnimationClip clip, EditorCurveBinding b) => AnimationUtility.GetObjectReferenceCurve(clip, b) != null;

        // The value the clip holds: the start of a looping clip, the end of a clip that plays once (a state stays on its last
        // frame; Snezha's dissolve-out clips go from shown to hidden).
        private static float ValueAt(AnimationClip clip, EditorCurveBinding b, GameObject avatar)
        {
            AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, b);
            if (curve == null || curve.length == 0)
                return SceneValue(avatar, b);
            return curve.keys[clip.isLooping ? 0 : curve.length - 1].value;
        }

        private static UnityEngine.Object RefAt(AnimationClip clip, EditorCurveBinding b)
        {
            ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, b);
            if (keys == null || keys.Length == 0)
                return null;
            return keys[clip.isLooping ? 0 : keys.Length - 1].value;
        }

        private static float SceneValue(GameObject avatar, EditorCurveBinding b)
        {
            return avatar != null && AnimationUtility.GetFloatValue(avatar, b, out float v) ? v : 0f;
        }

        private static UnityEngine.Object SceneRef(GameObject avatar, EditorCurveBinding b)
        {
            return avatar != null && AnimationUtility.GetObjectReferenceValue(avatar, b, out UnityEngine.Object o) ? o : null;
        }

        private static bool Same(EditorCurveBinding a, EditorCurveBinding b) =>
            a.path == b.path && a.type == b.type && a.propertyName == b.propertyName;

        private static string Describe(EditorCurveBinding b) =>
            (string.IsNullOrEmpty(b.path) ? "(root)" : b.path) + ": " + b.type.Name + "." + b.propertyName;

        private static void AddOnce(List<string> list, string text)
        {
            if (!list.Contains(text))
                list.Add(text);
        }
    }
}

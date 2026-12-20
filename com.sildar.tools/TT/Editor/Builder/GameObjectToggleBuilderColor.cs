using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Color rows: hex text of a color, which material properties are colors, reading the current color (TryReadColor).

    // The hex text of a color: #RRGGBBAA.
    internal static class ColorHex
    {
        public static string Format(Color color)
        {
            return "#" + ColorUtility.ToHtmlStringRGBA(color);
        }

        // 6 or 8 hex digits, with or without "#". Six digits keep the alpha of 'current'.
        public static bool TryParse(string text, Color current, out Color color)
        {
            color = current;
            string digits = (text ?? "").Trim();
            if (digits.StartsWith("#", StringComparison.Ordinal))
                digits = digits.Substring(1);
            if ((digits.Length != 6 && digits.Length != 8) || !digits.All(Uri.IsHexDigit))
                return false;
            if (!ColorUtility.TryParseHtmlString("#" + digits, out Color parsed))
                return false;
            color = digits.Length == 6 ? new Color(parsed.r, parsed.g, parsed.b, current.a) : parsed;
            return true;
        }
    }

    // Color material actions. A Color property is animated with four curves: <property>.r .g .b .a.
    internal static partial class GameObjectToggleBuilder
    {
        private static readonly string[] ColorChannels = { ".r", ".g", ".b", ".a" };

        // The curves one action writes for On or Off: curve property name -> value.
        // A float (or any other action) is one curve, a color is four.
        private static List<KeyValuePair<string, float>> ActionCurves(ToggleAction action, bool toggleOn)
        {
            var curves = new List<KeyValuePair<string, float>>();
            if (action.IsTransformAction)
            {
                Vector3 v = action.GetVector(toggleOn);
                curves.Add(new KeyValuePair<string, float>(action.BindingProperty + ".x", v.x));
                curves.Add(new KeyValuePair<string, float>(action.BindingProperty + ".y", v.y));
                curves.Add(new KeyValuePair<string, float>(action.BindingProperty + ".z", v.z));
                return curves;
            }
            if (!action.IsColorAction)
            {
                curves.Add(new KeyValuePair<string, float>(action.BindingProperty, action.GetValue(toggleOn)));
                return curves;
            }

            Color color = action.GetColor(toggleOn);
            for (int i = 0; i < ColorChannels.Length; i++)
                curves.Add(new KeyValuePair<string, float>(action.BindingProperty + ColorChannels[i], color[i]));
            return curves;
        }

        // The records of the curves an action writes (one per curve), for the next apply.
        internal static IEnumerable<AppliedBinding> AppliedBindingsOf(ToggleAction action)
        {
            return ActionCurves(action, true).Select(curve => new AppliedBinding
            {
                path = action.targetPath,
                typeName = action.BindingTypeName,
                propertyName = curve.Key
            });
        }

        // True when the property is a Color property of a material of the renderer
        // (a renamed Poiyomi name is checked by its base name).
        public static bool IsColorProperty(Renderer renderer, string property)
        {
            if (renderer == null || string.IsNullOrEmpty(property))
                return false;

            string baseName = ShaderAdapters.BaseNameOf(renderer, property);
            foreach (Material material in renderer.sharedMaterials.Distinct())
            {
                if (material == null || material.shader == null)
                    continue;
                foreach (string name in new[] { property, baseName })
                {
                    int index = material.shader.FindPropertyIndex(name);
                    if (index >= 0)
                        return material.shader.GetPropertyType(index) == UnityEngine.Rendering.ShaderPropertyType.Color;
                }
            }
            return false;
        }

        // The color the first material of the renderer has now (by the final name, else by the base name).
        public static bool TryReadColor(Renderer renderer, string property, out Color color)
        {
            color = Color.white;
            if (renderer == null || string.IsNullOrEmpty(property))
                return false;

            string baseName = ShaderAdapters.BaseNameOf(renderer, property);
            foreach (Material material in renderer.sharedMaterials.Distinct())
            {
                if (material == null)
                    continue;
                if (material.HasProperty(property))
                {
                    color = material.GetColor(property);
                    return true;
                }
                if (material.HasProperty(baseName))
                {
                    color = material.GetColor(baseName);
                    return true;
                }
            }
            return false;
        }

        // Names of the clips of the controller that already change this color (the clips of this toggle are not counted).
        public static List<string> FindClipsDriving(AnimatorController controller, ToggleConfiguration toggle, ToggleAction action)
        {
            var names = new List<string>();
            if (controller == null || toggle == null || action == null || !action.IsColorAction ||
                string.IsNullOrEmpty(action.materialProperty))
                return names;

            var own = new HashSet<AnimationClip>(ClipsOf(toggle));
            var wanted = new HashSet<string>(ActionCurves(action, true).Select(curve => curve.Key));
            foreach (AnimationClip clip in controller.animationClips.Distinct())
            {
                if (clip == null || own.Contains(clip))
                    continue;
                bool drives = AnimationUtility.GetCurveBindings(clip).Any(binding =>
                    binding.path == action.targetPath &&
                    (binding.type == typeof(SkinnedMeshRenderer) || binding.type == typeof(MeshRenderer)) &&
                    wanted.Contains(binding.propertyName));
                if (drives)
                    names.Add(clip.name);
            }
            return names;
        }
    }
}

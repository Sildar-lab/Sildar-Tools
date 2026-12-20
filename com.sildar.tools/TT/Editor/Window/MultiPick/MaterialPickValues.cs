using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // The Off / On numbers of the Materials '++' window: which value a property accepts (range limits, whole numbers, 0 or 1),
    // the value the checked materials have now, and 'Set all'. No UI and no project data here.
    internal static class MaterialPickValues
    {
        // True when a number property of a shader is an On / Off switch: a Toggle attribute, a Poiyomi UDIM discard tile
        // (_UDIMDiscardRow*, always 0 or 1), or a property that a ThryMultiFloatButtons(...) attribute owns or lists.
        // ownAttributes = the property's attributes; allAttributes = the attributes of every property of the shader.
        public static bool IsOnOffProperty(string name, string[] ownAttributes, IEnumerable<string> allAttributes)
        {
            if (string.IsNullOrEmpty(name))
                return false;
            if (IsToggleAttribute(ownAttributes) || name.StartsWith("_UDIMDiscardRow", StringComparison.Ordinal))
                return true;
            if (ownAttributes != null)
                foreach (string attribute in ownAttributes)
                    if (attribute != null && attribute.StartsWith("ThryMultiFloatButtons", StringComparison.Ordinal))
                        return true;
            if (allAttributes != null)
                foreach (string attribute in allAttributes)
                {
                    if (attribute == null || !attribute.StartsWith("ThryMultiFloatButtons", StringComparison.Ordinal))
                        continue;
                    int open = attribute.IndexOf('('), close = attribute.LastIndexOf(')');
                    if (open < 0 || close <= open)
                        continue;
                    foreach (string part in attribute.Substring(open + 1, close - open - 1).Split(','))
                        if (part.Trim() == name)
                            return true;
                }
            return false;
        }

        // The same for a material property of a shader (false when the shader does not have it).
        public static bool IsOnOffProperty(Shader shader, string name)
        {
            if (shader == null || string.IsNullOrEmpty(name))
                return false;
            int index = shader.FindPropertyIndex(name);
            if (index < 0)
                return false;
            var type = shader.GetPropertyType(index);
            if (type != UnityEngine.Rendering.ShaderPropertyType.Float && type != UnityEngine.Rendering.ShaderPropertyType.Range)
                return false;
            return IsOnOffProperty(name, shader.GetPropertyAttributes(index), ThryButtonAttributes(shader));
        }

        // The ThryMultiFloatButtons attributes of a shader, read once per shader (Poiyomi has thousands of properties and
        // the card asks for every per-option row on each redraw).
        private static readonly Dictionary<Shader, List<string>> thryButtonCache = new Dictionary<Shader, List<string>>();

        // Forgets the cached shader attributes (a shader edited since would otherwise keep its old answer).
        public static void ClearThryButtonCache()
        {
            thryButtonCache.Clear();
        }

        private static List<string> ThryButtonAttributes(Shader shader)
        {
            if (thryButtonCache.TryGetValue(shader, out List<string> cached))
                return cached;
            var list = new List<string>();
            int count = shader.GetPropertyCount();
            for (int i = 0; i < count; i++)
                foreach (string attribute in shader.GetPropertyAttributes(i))
                    if (attribute != null && attribute.StartsWith("ThryMultiFloatButtons", StringComparison.Ordinal))
                        list.Add(attribute);
            thryButtonCache[shader] = list;
            return list;
        }

        // True when a shader property's attributes mark it as an On / Off switch (a Float shown as a checkbox).
        public static bool IsToggleAttribute(string[] attributes)
        {
            if (attributes == null)
                return false;
            foreach (string attribute in attributes)
            {
                if (string.IsNullOrEmpty(attribute))
                    continue;
                if (attribute.StartsWith("Toggle", StringComparison.OrdinalIgnoreCase) ||
                    attribute.StartsWith("MaterialToggle", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // The value the property accepts: Bool = 0 or 1, Int = a whole number, Range = inside its limits.
        public static float Normalize(PropertyPick pick, float value)
        {
            if (pick == null || float.IsNaN(value) || float.IsInfinity(value))
                return 0f;
            if (pick.isBool)
                return Mathf.Abs(value) < 0.5f ? 0f : 1f;
            if (pick.isRange)
                value = Mathf.Clamp(value, pick.min, pick.max);
            if (pick.isInt)
                value = Mathf.Round(value);
            return value;
        }

        // The Off / On numbers of a pick go into the new row (card Add and menu Add both call this; a color's On color is set by the caller).
        public static void ApplyTo(ToggleAction action, PropertyPick pick)
        {
            if (action == null || pick == null)
                return;
            action.onValue = Normalize(pick, pick.onValue);
            action.offValue = Normalize(pick, pick.offValue);
        }

        // Off or On of every number property in the list (Colors keep their own On color). Each keeps its limits.
        public static void SetAll(IList<PropertyPick> picks, bool isOn, float value)
        {
            if (picks == null)
                return;
            foreach (PropertyPick pick in picks)
            {
                if (pick == null || pick.isColor)
                    continue;
                if (isOn)
                    pick.onValue = Normalize(pick, value);
                else
                    pick.offValue = Normalize(pick, value);
            }
        }
    }
}

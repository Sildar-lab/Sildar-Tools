using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // One radial of the helper: a slider on one or more material properties.
    internal class RadialSpec
    {
        public string name = "Radial";
        // Property names WITHOUT rename suffix. A Renamed property is resolved per material.
        // More than one name: for materials that use a different property for the same idea
        // (for example "Brightness" on one material and "Value Adjust" on another).
        public readonly List<string> properties = new List<string>();
        public float min;
        public float max = 1f;
        public int bits = 8;
        public float lerp;
    }

    // The radials of one group and the materials they change.
    internal class ColorRadialRequest
    {
        public readonly List<Material> materials = new List<Material>();
        public readonly List<RadialSpec> radials = new List<RadialSpec>();
    }

    // The Animated/Renamed mark of the property that a radial uses on one material.
    internal class MarkStatus
    {
        public Material material;
        public string property;
        public string mark = "";       // "", "Animated" or "Renamed"
        public bool locked;
        public bool supportsMarks;      // false: the shader has no marks (nothing to do)
    }

    // A property for the picker, seen across all selected materials.
    internal class PickerProperty
    {
        public string baseName;
        public string label;
        public bool isRange;
        public bool isColor;
        // A shader Int property (whole numbers) and a Float with a toggle attribute (0 or 1).
        public bool isInt;
        public bool isBool;
        public float min;
        public float max = 1f;
        public int commonOrder = -1;
        public string commonGroup = "";
        // Template that lists this property as common (templates without marks get their own section).
        public string commonTemplate = "";
        public bool commonTemplateMarks;
        // material name -> "Animated" / "Renamed" (only marked materials).
        public readonly List<KeyValuePair<string, string>> marks = new List<KeyValuePair<string, string>>();
        public readonly List<string> valueMaterials = new List<string>();
        public readonly List<float> values = new List<float>();

        public bool Marked => marks.Count > 0;

        public string MarkText
        {
            get
            {
                if (marks.Count == 0)
                    return "";
                if (marks.All(m => m.Value == marks[0].Value))
                    return marks[0].Value + ": " + string.Join(", ", marks.Select(m => m.Key).ToArray());
                return string.Join(", ", marks.Select(m => m.Key + " " + m.Value).ToArray());
            }
        }

        public string ValueText
        {
            get
            {
                if (values.Count == 0)
                    return "";
                if (values.All(v => Mathf.Approximately(v, values[0])))
                    return "= " + Format(values[0]);
                var parts = new List<string>();
                for (int i = 0; i < values.Count; i++)
                    parts.Add(valueMaterials[i] + " = " + Format(values[i]));
                return string.Join(", ", parts.ToArray());
            }
        }

        private static string Format(float v)
        {
            return v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    // Builds radial sliders on material properties (colors, emission, and so on) inside a group.
    internal static class ColorRadialBuilder
    {
        // Every material on the renderers of the avatar.
        public static List<Material> FindMaterials(GameObject avatar)
        {
            var result = new List<Material>();
            if (avatar == null)
                return result;
            foreach (Renderer renderer in avatar.GetComponentsInChildren<Renderer>(true))
            {
                if (GameObjectToggleBuilder.GetRendererTypeName(renderer) == null)
                    continue;
                foreach (Material material in renderer.sharedMaterials)
                    if (material != null && !result.Contains(material))
                        result.Add(material);
            }
            return result.OrderBy(m => m.name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // "H - Back Hair, H - Front Strands".
        public static string RendererNames(GameObject avatar, Material material)
        {
            if (avatar == null)
                return "";
            return string.Join(", ", avatar.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.sharedMaterials.Contains(material))
                .Select(r => r.name).Distinct().ToArray());
        }

        // Renamed name -> base name, for the marked properties of a material.
        private static Dictionary<string, string> RenamedToBase(Material material, IShaderAdapter adapter, Dictionary<string, string> marks)
        {
            var map = new Dictionary<string, string>();
            if (adapter == null)
                return map;
            foreach (KeyValuePair<string, string> mark in marks)
            {
                if (mark.Value != "Renamed")
                    continue;
                string renamed = adapter.GetRenamedName(material, mark.Key);
                if (renamed != null)
                    map[renamed] = mark.Key;
            }
            return map;
        }

        // Float and range properties of the selected materials, by name without rename suffix.
        public static List<PickerProperty> GetPickerProperties(IEnumerable<Material> materials)
        {
            var byName = new Dictionary<string, PickerProperty>();
            foreach (Material material in materials)
            {
                if (material == null || material.shader == null)
                    continue;

                IShaderAdapter adapter = ShaderAdapters.For(material);
                Dictionary<string, string> marks = adapter != null ? adapter.GetMarkedProperties(material) : new Dictionary<string, string>();
                Dictionary<string, string> renamedToBase = RenamedToBase(material, adapter, marks);

                Shader shader = material.shader;
                int count = shader.GetPropertyCount();
                var seenHere = new HashSet<string>();
                for (int i = 0; i < count; i++)
                {
                    var type = shader.GetPropertyType(i);
                    bool isVector = type == UnityEngine.Rendering.ShaderPropertyType.Vector;
                    bool isColor = type == UnityEngine.Rendering.ShaderPropertyType.Color;
                    bool isInt = type == UnityEngine.Rendering.ShaderPropertyType.Int;
                    if (type != UnityEngine.Rendering.ShaderPropertyType.Float && type != UnityEngine.Rendering.ShaderPropertyType.Range && !isInt && !isVector && !isColor)
                        continue;
                    if ((shader.GetPropertyFlags(i) & UnityEngine.Rendering.ShaderPropertyFlags.HideInInspector) != 0)
                        continue;

                    string shaderName = shader.GetPropertyName(i);
                    string vectorBase = renamedToBase.TryGetValue(shaderName, out string b) ? b : shaderName;
                    string description = ShaderAdapters.CleanLabel(shader.GetPropertyDescription(i), vectorBase);

                    // A Vector gives four entries: .x .y .z .w.
                    int[] parts = isVector ? new[] { 0, 1, 2, 3 } : new[] { -1 };
                    foreach (int part in parts)
                    {
                        string baseName = vectorBase + MaterialPropertyName.Part(part);
                        if (!seenHere.Add(baseName))
                            continue;

                        if (!byName.TryGetValue(baseName, out PickerProperty entry))
                        {
                            entry = new PickerProperty
                            {
                                baseName = baseName,
                                label = part >= 0 ? description + " " + "XYZW"[part] : description,
                                isRange = type == UnityEngine.Rendering.ShaderPropertyType.Range,
                                isColor = isColor,
                                isInt = isInt,
                                isBool = MaterialPickValues.IsToggleAttribute(shader.GetPropertyAttributes(i))
                            };
                            if (entry.isRange)
                            {
                                Vector2 limits = shader.GetPropertyRangeLimits(i);
                                entry.min = limits.x;
                                entry.max = limits.y;
                            }
                            if (adapter != null)
                            {
                                // Readable label and range from the template (for example lilToon).
                                if (adapter.TryGetPropertyInfo(baseName, out string infoLabel, out bool hasRange, out float min, out float max))
                                {
                                    if (!string.IsNullOrEmpty(infoLabel))
                                        entry.label = infoLabel;
                                    if (hasRange)
                                    {
                                        entry.isRange = true;
                                        entry.min = min;
                                        entry.max = max;
                                    }
                                }

                                string[] common = adapter.CommonProperties;
                                for (int c = 0; c < common.Length; c++)
                                {
                                    string rule = common[c];
                                    int bar = rule.IndexOf('|');
                                    string pattern = bar >= 0 ? rule.Substring(0, bar) : rule;
                                    bool match = pattern.EndsWith("*")
                                        ? baseName.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.Ordinal)
                                        : pattern == baseName;
                                    if (!match)
                                        continue;
                                    entry.commonOrder = c;
                                    entry.commonGroup = bar >= 0 ? rule.Substring(bar + 1) : "";
                                    entry.commonTemplate = adapter.DisplayName;
                                    entry.commonTemplateMarks = adapter.NeedsAnimatedMark;
                                    break;
                                }
                            }
                            byName[baseName] = entry;
                        }

                        if (marks.TryGetValue(vectorBase, out string mark))
                            entry.marks.Add(new KeyValuePair<string, string>(material.name, mark));
                        if (isColor)
                            continue;
                        entry.valueMaterials.Add(material.name);
                        entry.values.Add(part >= 0 ? material.GetVector(shaderName)[part] : isInt ? material.GetInteger(shaderName) : material.GetFloat(shaderName));
                    }
                }
            }

            return byName.Values
                .OrderBy(p => p.Marked ? 0 : 1)
                .ThenBy(p => p.commonOrder >= 0 ? 0 : 1)
                .ThenBy(p => p.commonOrder)
                // Common entries keep the property order (Vector parts x, y, z, w); others are sorted by label.
                .ThenBy(p => p.commonOrder >= 0 ? MaterialPropertyName.SortKey(p.baseName) : p.label, StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.baseName, StringComparer.Ordinal)
                .ToList();
        }

        // The name to animate for this material: the renamed name when the property is marked Renamed.
        public static string AnimatedName(Material material, string baseName)
        {
            // A Vector part keeps its part: "_X.y" becomes "_X_Suffix.y".
            string property = MaterialPropertyName.Base(baseName, out int part);
            IShaderAdapter adapter = ShaderAdapters.For(material);
            if (adapter != null && adapter.GetAnimatedMark(material, property) == "Renamed")
                return (adapter.GetRenamedName(material, property) ?? property) + MaterialPropertyName.Part(part);
            return baseName;
        }

        // True when the material has this property now, or will have it after locking.
        private static bool MaterialHas(Material material, string baseName, string animatedName)
        {
            if (MaterialPropertyName.Has(material, baseName) || MaterialPropertyName.Has(material, animatedName))
                return true;
            IShaderAdapter adapter = ShaderAdapters.For(material);
            return adapter != null && adapter.GetAnimatedMark(material, MaterialPropertyName.Base(baseName)).Length > 0;
        }

        private static readonly System.Text.RegularExpressions.Regex ShowCondition =
            new System.Text.RegularExpressions.Regex(@"condition_show:\(\s*(_\w+)\s*==\s*(-?[0-9.]+)\s*\)");

        // True when the property is visible in the material inspector. Some shaders (Poiyomi) show a
        // property only when another property has a value, for example "Brightness" only when
        // "Saturation Style" = 1. Only this simple form is read; anything else counts as visible.
        private static bool IsShown(Material material, string baseName, string animatedName)
        {
            Shader shader = material.shader;
            int index = shader.FindPropertyIndex(MaterialPropertyName.Base(animatedName));
            if (index < 0)
                index = shader.FindPropertyIndex(MaterialPropertyName.Base(baseName));
            if (index < 0)
                return true;

            var match = ShowCondition.Match(shader.GetPropertyDescription(index) ?? "");
            if (!match.Success || !material.HasProperty(match.Groups[1].Value))
                return true;
            if (!float.TryParse(match.Groups[2].Value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float wanted))
                return true;
            return Mathf.Approximately(material.GetFloat(match.Groups[1].Value), wanted);
        }

        // The properties of the radial that this material uses.
        //   One property: that one (if the material has it).
        //   Several: the first that is visible in the material inspector; if none is visible, the first it has.
        private static List<string> PropertiesFor(Material material, RadialSpec spec)
        {
            var has = spec.properties.Where(p => MaterialHas(material, p, AnimatedName(material, p))).ToList();
            if (has.Count <= 1)
                return has;
            string shown = has.FirstOrDefault(p => IsShown(material, p, AnimatedName(material, p)));
            return new List<string> { shown ?? has[0] };
        }

        // The mark of the property that each material uses for this radial.
        public static List<MarkStatus> GetMarkStatus(IEnumerable<Material> materials, RadialSpec spec)
        {
            var result = new List<MarkStatus>();
            foreach (Material material in materials)
            {
                if (material == null)
                    continue;
                IShaderAdapter adapter = ShaderAdapters.For(material);
                foreach (string baseName in PropertiesFor(material, spec))
                {
                    result.Add(new MarkStatus
                    {
                        material = material,
                        property = baseName,
                        supportsMarks = adapter != null && adapter.NeedsAnimatedMark,
                        mark = adapter != null ? adapter.GetAnimatedMark(material, MaterialPropertyName.Base(baseName)) : "",
                        locked = adapter != null && adapter.IsLocked(material)
                    });
                }
            }
            return result;
        }

        // Marks every property that the radials use and that is not marked yet ("Animated" or "Renamed").
        // Only unlocked materials; existing marks are never changed. Locked ones are listed in 'skipped'.
        // save: writes only the materials that got a mark (never every dirty asset of the project, wave 2 bug 7).
        // save false: the caller saves them (SaveMaterials) once it knows the marks stay. changedMaterials (optional)
        // gets each marked material once.
        public static int MarkUnmarked(ColorRadialRequest request, string mark, List<string> skipped, bool save = true, List<Material> changedMaterials = null)
        {
            int changed = 0;
            var done = new HashSet<string>();
            var marked = new List<Material>();
            foreach (RadialSpec spec in request.radials)
            {
                foreach (MarkStatus status in GetMarkStatus(request.materials, spec))
                {
                    if (!status.supportsMarks || status.mark.Length > 0)
                        continue;
                    string key = status.material.GetInstanceID() + "|" + MaterialPropertyName.Base(status.property);
                    if (!done.Add(key))
                        continue;
                    if (status.locked)
                    {
                        skipped.Add(status.material.name + ": " + status.property);
                        continue;
                    }
                    if (ShaderAdapters.For(status.material).SetMark(status.material, MaterialPropertyName.Base(status.property), mark))
                    {
                        changed++;
                        if (!marked.Contains(status.material))
                            marked.Add(status.material);
                    }
                }
            }
            if (changedMaterials != null)
                changedMaterials.AddRange(marked);
            if (save)
                SaveMaterials(marked);
            return changed;
        }

        // The materials MarkUnmarked would write a mark on: an unlocked material with an unmarked property of a radial whose
        // shader uses marks. ++ Add with Mark copies only these to TT_ copies (a lilToon material needs no mark, no copy).
        public static HashSet<Material> MaterialsToMark(ColorRadialRequest request)
        {
            var result = new HashSet<Material>();
            foreach (RadialSpec spec in request.radials)
                foreach (MarkStatus status in GetMarkStatus(request.materials, spec))
                    if (status.supportsMarks && status.mark.Length == 0 && !status.locked)
                        result.Add(status.material);
            return result;
        }

        // Writes these materials to disk, and nothing else.
        public static void SaveMaterials(IEnumerable<Material> materials)
        {
            foreach (Material material in materials)
                if (material != null && EditorUtility.IsPersistent(material))
                    AssetDatabase.SaveAssetIfDirty(material);
        }
    }
}

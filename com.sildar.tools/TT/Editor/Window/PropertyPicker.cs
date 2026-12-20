using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Material property picker: the list of shader properties to animate (names, labels, renamed / locked marks).

    // One entry of the material property picker.
    internal class PickerItem
    {
        // The value to use when the entry is picked (a final name, or a name before renaming).
        public string name;
        // The text shown in the menu (label, name, range, value, marks).
        public string display;
        public string label;
        public bool isRange;
        public bool isColor;
        public bool isInt;
        public bool isBool;
        public float min;
        public float max = 1f;
        // "Animated", "Renamed", "Mixed" (Animated in some materials, Renamed in others) or "" (not marked).
        public string mark = "";
        // For a Renamed entry in the single-renderer picker: the material the renamed name belongs to.
        public string renamedMaterial = "";
        // Common property of a template (shown first; templates without marks get their own section).
        public bool common;
        public string commonGroup = "";
        public string commonTemplate = "";
        public bool commonTemplateMarks;
        // BlendShape picker: the section the entry is listed in ("" = the one "BlendShapes" section).
        public string section = "";
    }

    // The material property picker used by the material action "..." button and by Multi-Radial (Shader).
    // The window is in PropertyPickerPopup.cs, the sections and groups are in PropertyPickerSections.cs.
    // Both get the same sections and order; only the data source differs:
    //   ForRenderer:  one renderer, the final name to animate (a Renamed property is listed per material).
    //   ForMaterials: several materials, the name before renaming (each material is resolved later).
    internal static partial class PropertyPicker
    {
        public const int MaxEntries = 80;

        private static string Range(bool isRange, float min, float max)
        {
            return isRange ? "   [" + min.ToString("0.##") + " to " + max.ToString("0.##") + "]" : "";
        }

        // ------------------------------------------------------------------ data sources

        public static List<PickerItem> ForRenderer(Renderer renderer, out bool anyMarks)
        {
            var items = new List<PickerItem>();
            anyMarks = renderer != null && renderer.sharedMaterials.Any(m =>
            {
                IShaderAdapter a = ShaderAdapters.For(m);
                return a != null && a.NeedsAnimatedMark;
            });
            if (renderer == null)
                return items;

            List<ShaderFloatProperty> marked = ShaderAdapters.GetMarkedFloatProperties(renderer);
            List<ShaderFloatProperty> all = ShaderAdapters.GetFloatProperties(renderer, out IShaderAdapter _);
            var markedNames = new HashSet<string>(marked.Select(p => p.name));

            foreach (ShaderFloatProperty p in marked)
                items.Add(FromShaderProperty(p, p.mark, p.mark == "Renamed"));
            foreach (ShaderFloatProperty p in all.Where(p => !markedNames.Contains(p.name)))
                items.Add(FromShaderProperty(p, "", false));
            return items;
        }

        private static PickerItem FromShaderProperty(ShaderFloatProperty p, string mark, bool renamed)
        {
            string text = p.label == p.name ? p.name : p.label + "   (" + p.name + ")";
            text += Range(p.isRange, p.min, p.max);
            if (p.isColor)
                text += "   [Color]";
            string value = p.ValueText;
            if (value.Length > 0)
                text += "   " + value;
            // A Renamed entry is shown under a header with its material; the others name their materials
            // (unless the value text already lists them).
            if (!renamed && !string.IsNullOrEmpty(p.materials) && (value.Length == 0 || value.StartsWith("=")))
                text += "   - " + p.materials;

            return new PickerItem
            {
                name = p.name,
                display = text,
                label = p.label,
                isRange = p.isRange,
                isColor = p.isColor,
                min = p.min,
                max = p.max,
                mark = mark,
                renamedMaterial = renamed ? p.materials : "",
                common = p.common,
                commonGroup = p.commonGroup ?? "",
                commonTemplate = p.commonTemplate ?? "",
                commonTemplateMarks = p.commonTemplateMarks
            };
        }

        public static List<PickerItem> ForMaterials(IEnumerable<Material> materials, out bool anyMarks)
        {
            List<Material> list = materials.Where(m => m != null).ToList();
            anyMarks = list.Any(m =>
            {
                IShaderAdapter a = ShaderAdapters.For(m);
                return a != null && a.NeedsAnimatedMark;
            });

            var items = new List<PickerItem>();
            foreach (PickerProperty p in ColorRadialBuilder.GetPickerProperties(list))
            {
                string text = p.label == p.baseName ? p.baseName : p.label + "   (" + p.baseName + ")";
                text += Range(p.isRange, p.min, p.max);
                if (p.isColor)
                    text += "   [Color]";
                else if (p.isBool)
                    text += "   [On / Off]";
                else if (p.isInt)
                    text += "   [Int]";
                if (p.ValueText.Length > 0)
                    text += "   " + p.ValueText;
                if (p.Marked)
                    text += "   - " + p.MarkText;

                string mark = !p.Marked ? ""
                    : p.marks.All(m => m.Value == "Animated") ? "Animated"
                    : p.marks.All(m => m.Value == "Renamed") ? "Renamed"
                    : "Mixed";

                items.Add(new PickerItem
                {
                    name = p.baseName,
                    display = text,
                    label = p.label,
                    isRange = p.isRange,
                    isColor = p.isColor,
                    isInt = p.isInt,
                    isBool = p.isBool,
                    min = p.min,
                    max = p.max,
                    mark = mark,
                    common = p.commonOrder >= 0,
                    commonGroup = p.commonGroup ?? "",
                    commonTemplate = p.commonTemplate ?? "",
                    commonTemplateMarks = p.commonTemplateMarks
                });
            }
            return items;
        }
    }
}

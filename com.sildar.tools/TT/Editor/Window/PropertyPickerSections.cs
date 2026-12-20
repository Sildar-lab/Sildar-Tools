using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // A named block of the property picker: a heading, then its entries in collapsible sub-groups.
    internal class PickerSection
    {
        public string title = "";
        // Shown instead of entries (for example "nothing is marked").
        public string note = "";
        // Templates without marks (lilToon) keep their own groups; every other section uses the name rules.
        public bool byTemplateGroup;
        // Open when the picker opens (sections are folded otherwise, and all open while searching).
        public bool openAtStart;
        public List<PickerItem> items = new List<PickerItem>();
    }

    internal class PickerGroup
    {
        public string name;
        public List<PickerItem> items;
    }

    // The sub-groups inside a section of the property picker. The property name decides (case-insensitive);
    // the first matching rule wins, in the order of the lists below.
    internal static class PropertyGroups
    {
        private static readonly Regex MatcapNumber = new Regex("matcap_?([1-4])(?!\\d)", RegexOptions.IgnoreCase);

        // Group name, then the words that put a property in it. "Matcap 1" to "Matcap 4" are checked before these.
        private static readonly string[][] Rules =
        {
            new[] { "Matcap", "matcap" },
            new[] { "Alpha / Decal", "decal", "alpha" },
            new[] { "Emission", "emission", "emissive" },
            new[] { "Color", "color" },
            new[] { "Lighting", "lighting" },
            new[] { "Hue", "hue" },
            new[] { "Saturation", "saturation" },
            new[] { "Value", "value" },
            new[] { "Outline", "outline", "linewidth" },
            new[] { "Discard", "discard" },
            // Second pass (rules for the groups that were missing). The more specific words come first.
            new[] { "AudioLink", "audiolink" },
            new[] { "Text", "text" },
            new[] { "Vertex", "vertex" },
            new[] { "Glitter", "glitter", "sparkle" },
            new[] { "Dissolve", "dissolve" },
            new[] { "Distortion", "distortion" },
            new[] { "Parallax", "parallax" },
            new[] { "Flipbook", "flipbook" },
            new[] { "Constellation", "constellation" },
            new[] { "Reflection / Cubemap", "reflection", "cubemap", "cube" },
            new[] { "Rim", "rim" },
            new[] { "Shadow", "shadow" },
            new[] { "Backlight", "backlight" },
            new[] { "Fog", "fog" },
            new[] { "Shine", "shine" },
            new[] { "Gradient", "gradient" },
            new[] { "Skin / SSS", "skin", "sss", "bss" },
            new[] { "Specular / PBR", "pbr", "specular", "aniso", "metallic", "smoothness", "coat", "roughness", "mochie" },
            new[] { "Normal / Detail", "normal", "bump", "detail" },
            new[] { "TPS / SSAO", "tps", "ssao", "contact", "penetrator" },
            new[] { "Look At", "lookat" },
            new[] { "Noise / Voronoi", "voronoi", "noise", "truchet", "stochastic", "chrono" },
            new[] { "Mask", "mask", "rgba" },
            new[] { "Texture / UV", "texture", "tex", "uv", "pan", "scroll", "tiling", "offset", "map" },
            new[] { "Global", "global" },
            new[] { "Path", "path" },
            new[] { "Blend / Render", "blend", "cull", "zwrite", "ztest", "stencil", "render", "depth", "debug" },
            new[] { "Light", "light" }
        };

        // The display order of the groups.
        public static readonly string[] Names = new[] { "Matcap 1", "Matcap 2", "Matcap 3", "Matcap 4" }
            .Concat(Rules.Select(r => r[0])).Concat(new[] { "Other" }).ToArray();

        public static string Of(string name)
        {
            name = name ?? "";
            Match number = MatcapNumber.Match(name);
            if (number.Success)
                return "Matcap " + number.Groups[1].Value;
            foreach (string[] rule in Rules)
                for (int i = 1; i < rule.Length; i++)
                    if (name.IndexOf(rule[i], StringComparison.OrdinalIgnoreCase) >= 0)
                        return rule[0];
            return "Other";
        }

        // The groups of one section; a group with no entries is not returned.
        public static List<PickerGroup> Split(List<PickerItem> items, bool byTemplateGroup)
        {
            if (byTemplateGroup)
                return items.GroupBy(i => i.commonGroup.Length > 0 ? i.commonGroup : "Other")
                    .Select(g => new PickerGroup { name = g.Key, items = g.ToList() }).ToList();
            ILookup<string, PickerItem> byName = items.ToLookup(i => Of(i.name));
            return Names.Where(n => byName.Contains(n))
                .Select(n => new PickerGroup { name = n, items = byName[n].ToList() }).ToList();
        }
    }

    // The sections of the shared property picker (the material action and Multi-Radial (Shader) use the same ones).
    internal static partial class PropertyPicker
    {
        // Opens the picker window under the given rect (window coordinates of the focused window).
        public static void Show(Rect rect, List<PickerItem> items, string filter, bool anyMarks, bool renamedPerMaterial,
            string current, Action<PickerItem> onPick, bool allowColor = true, IEnumerable<Material> watch = null,
            Func<bool> hostAlive = null)
        {
            PropertyPickerPopup.Show(rect, items, filter, anyMarks, renamedPerMaterial, current, onPick, allowColor, false, watch, hostAlive);
        }

        // Entries that contain the text in the name or the label; marked ones first. No text: all entries.
        public static List<PickerItem> Filter(List<PickerItem> items, string text)
        {
            if (text.Length == 0)
                return items;
            return items.Where(i => i.mark.Length > 0).Concat(items.Where(i => i.mark.Length == 0)).Where(i =>
                i.name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (i.label ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }

        // Sections: Animated, Renamed (per material, or one section), mixed, one section per template without
        // marks (lilToon), the "not marked" note, then "All properties".
        public static List<PickerSection> BuildSections(List<PickerItem> items, bool anyMarks, bool renamedPerMaterial, bool searching)
        {
            List<PickerItem> marked = items.Where(i => i.mark.Length > 0).ToList();
            List<PickerItem> unmarked = items.Where(i => i.mark.Length == 0).ToList();
            var sections = new List<PickerSection>();

            AddSection(sections, "Animated", marked.Where(i => i.mark == "Animated"));
            AddRenamed(sections, marked.Where(i => i.mark == "Renamed").ToList(), renamedPerMaterial);
            AddSection(sections, "Animated in some materials, Renamed in others", marked.Where(i => i.mark == "Mixed"));

            List<PickerItem> template = unmarked.Where(i => i.common && !i.commonTemplateMarks && i.commonTemplate.Length > 0).ToList();
            foreach (IGrouping<string, PickerItem> section in template.GroupBy(i => i.commonTemplate))
                AddSection(sections, section.Key == "lilToon" ? "lilToon" : section.Key + " - common properties", section, true);

            if (!searching && marked.Count == 0 && anyMarks)
                sections.Add(new PickerSection { note = "No property is marked Animated or Renamed in these materials" });
            AddSection(sections, "All properties", unmarked.Except(template));
            return sections;
        }

        private static void AddSection(List<PickerSection> sections, string title, IEnumerable<PickerItem> items, bool byTemplateGroup = false)
        {
            List<PickerItem> list = items.ToList();
            if (list.Count > 0)
                sections.Add(new PickerSection { title = title, items = list, byTemplateGroup = byTemplateGroup });
        }

        // Each renamed name belongs to one material, so there is one section per material.
        private static void AddRenamed(List<PickerSection> sections, List<PickerItem> renamed, bool perMaterial)
        {
            if (!perMaterial)
            {
                AddSection(sections, "Renamed (each material gets its own name)", renamed);
                return;
            }
            List<IGrouping<string, PickerItem>> groups = renamed.GroupBy(i => i.renamedMaterial).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (IGrouping<string, PickerItem> group in groups)
                AddSection(sections, groups.Count > 1 && group.Key.Length > 0 ? "Renamed_" + group.Key : "Renamed", group);
        }
    }
}

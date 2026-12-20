#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sildar.TextureExtractor
{
    // Read-only logic: split a lilToon shader into the same three sections as Poiyomi (Color & Normals, Shading, Outlines).
    // lilToon has no marker properties, so each sub-section starts at its on/off property ("_UseShadow") and runs to the next
    // known start (property index order). Properties of features that are not listed (Parallax, AudioLink, Dissolve, ID Mask,
    // UDIM, Tessellation, render state) fall between a stop property and are never returned. The data classes are SyncSection
    // and SyncProperty of MaterialSyncSections.cs.
    internal static class LilToonSyncSections
    {
        private class Sub
        {
            public string Section;
            public string Label;
            public string Start;     // First property of the sub-section.
            public string Switch;    // Its on/off property (the Start), or null when it has none.
        }

        private static Sub Make(string section, string label, string start, bool hasSwitch)
        {
            return new Sub { Section = section, Label = label, Start = start, Switch = hasSwitch ? start : null };
        }

        // Display order inside a section is the shader's property order, not this order.
        private static readonly Sub[] Subs =
        {
            Make("Color & Normals", "Main color", "_Color", false),
            Make("Color & Normals", "Main 2nd", "_UseMain2ndTex", true),
            Make("Color & Normals", "Main 3rd", "_UseMain3rdTex", true),
            Make("Color & Normals", "Normal map", "_UseBumpMap", true),
            Make("Color & Normals", "Normal 2nd", "_UseBump2ndMap", true),
            Make("Color & Normals", "Anisotropy", "_UseAnisotropy", true),
            Make("Shading", "Shadow", "_UseShadow", true),
            Make("Shading", "Rim Shade", "_UseRimShade", true),
            Make("Shading", "Backlight", "_UseBacklight", true),
            Make("Shading", "Reflection", "_UseReflection", true),
            Make("Shading", "MatCap", "_UseMatCap", true),
            Make("Shading", "MatCap 2nd", "_UseMatCap2nd", true),
            Make("Shading", "Rim light", "_UseRim", true),
            Make("Shading", "Glitter", "_UseGlitter", true),
            Make("Shading", "Emission", "_UseEmission", true),
            Make("Shading", "Emission 2nd", "_UseEmission2nd", true),
            Make("Outlines", "Outline", "_OutlineColor", false),
        };

        // Where a listed sub-section ends when the next feature is not one of ours: Alpha Mask, Parallax / Distance Fade /
        // AudioLink, and Tessellation (after the outline block).
        private static readonly string[] StopNames = { "_AlphaMaskMode", "_UseParallax", "_TessEdge" };

        private static readonly string[] SectionOrder = { "Color & Normals", "Shading", "Outlines" };

        // Version and base copies of the main values, ignore flags and render state: never copied.
        private static readonly Regex HiddenNameRegex = new Regex(
            @"^(_lilToonVersion|_Base|_Ignore|_Src|_Dst|_ZWrite|_ZTest|_Cull|_BlendOp|_Stencil|_Offset|_Outline(Src|Dst|Cull|ZWrite|ZTest|BlendOp|Stencil|Offset))",
            RegexOptions.Compiled);
        private static readonly Regex ProtectedNameRegex = new Regex("Mask", RegexOptions.Compiled);
        private static readonly Regex LabelSplitRegex = new Regex(
            @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])|(?<=[A-Za-z])(?=[0-9])", RegexOptions.Compiled);
        private static readonly HashSet<string> LookTextureNames = new HashSet<string> { "_MatCapTex", "_MatCap2ndTex" };

        // A lilToon shader (any variant, Multi included): its name has "lilToon", or it has the version property.
        internal static bool IsLilToon(Material material)
        {
            if (material == null || material.shader == null) return false;
            return material.shader.name.IndexOf("lilToon", StringComparison.OrdinalIgnoreCase) >= 0
                || material.HasProperty("_lilToonVersion");
        }

        // lilToon Multi turns its features on with shader keywords: copying the values alone would not switch them on.
        internal static bool IsMulti(Material material)
        {
            return material != null && material.shader != null
                && material.shader.name.IndexOf("Multi", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The three sections (a section with nothing in it is left out). A sub-section whose start property is missing in this
        // lilToon version is dropped. A Multi shader reads the same way (its property names are lilToon's).
        internal static List<SyncSection> ReadWanted(Shader shader)
        {
            var result = new List<SyncSection>();
            if (shader == null) return result;

            // Every start (ours and the stops) by property index.
            var starts = new List<KeyValuePair<int, Sub>>();
            foreach (Sub sub in Subs)
            {
                int index = shader.FindPropertyIndex(sub.Start);
                if (index >= 0) starts.Add(new KeyValuePair<int, Sub>(index, sub));
            }
            foreach (string stop in StopNames)
            {
                int index = shader.FindPropertyIndex(stop);
                if (index >= 0) starts.Add(new KeyValuePair<int, Sub>(index, null));
            }
            starts.Sort((a, b) => a.Key.CompareTo(b.Key));

            int count = shader.GetPropertyCount();
            var sections = new Dictionary<string, SyncSection>();
            for (int s = 0; s < starts.Count; s++)
            {
                Sub sub = starts[s].Value;
                if (sub == null) continue;
                int end = s + 1 < starts.Count ? starts[s + 1].Key : count;
                SyncSection section;
                if (!sections.TryGetValue(sub.Section, out section))
                {
                    section = new SyncSection { Label = sub.Section };
                    sections[sub.Section] = section;
                }
                for (int i = starts[s].Key; i < end; i++) AddProperty(shader, i, sub, section);
            }

            foreach (string label in SectionOrder)
            {
                SyncSection found;
                if (sections.TryGetValue(label, out found) && found.Properties.Count > 0) result.Add(found);
            }
            return result;
        }

        private static void AddProperty(Shader shader, int index, Sub sub, SyncSection section)
        {
            string name = shader.GetPropertyName(index);
            if (HiddenNameRegex.IsMatch(name)) return;
            var property = new SyncProperty
            {
                Name = name,
                Label = LabelOf(name),
                Type = shader.GetPropertyType(index),
                SubSection = sub.Label,
                SubSwitch = sub.Switch,
                Protected = ProtectedNameRegex.IsMatch(name)
            };
            property.LookTexture = property.Type == ShaderPropertyType.Texture && LookTextureNames.Contains(name);
            MaterialSyncSections.ReadDrawers(shader.GetPropertyAttributes(index), property);
            property.Group = property.Type == ShaderPropertyType.Texture ? SyncGroup.Texture
                           : name == sub.Switch ? SyncGroup.Switch : SyncGroup.Values;
            section.Properties.Add(property);
        }

        // lilToon display names are translation keys ("sShadow"), so the label comes from the property name:
        // "_ShadowBorderColor" -> "Shadow Border Color", "_Main2ndTexAngle" -> "Main 2nd Tex Angle".
        internal static string LabelOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string text = LabelSplitRegex.Replace(name.TrimStart('_').Replace('_', ' '), " ");
            text = Regex.Replace(text, " +", " ").Trim();
            return text.Replace("Mat Cap", "MatCap");
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sildar.TextureExtractor
{
    // Read-only logic: split a Poiyomi shader into its sections through the hidden marker properties (Color & Normals,
    // Shading, Outlines). The data classes come first, MaterialSyncSections itself is further down.

    // What a property is for the Sync tab: normal value, an on/off switch of a section, or a texture (and its companions).
    internal enum SyncGroup { Values, Switch, Texture }

    // One shader property that can be copied from one material to another.
    internal class SyncProperty
    {
        public string Name;
        public string Label;
        public ShaderPropertyType Type;
        public SyncGroup Group;
        public string SubSection;        // Label of the nearest sub-section ("m_start_..."), "" when none.
        public string Keyword;           // Toggle drawer: this keyword is on while the value is not 0.
        public string[] EnumKeywords;    // KeywordEnum drawer: the keyword of each value (index = value).
        public bool KeywordUnsupported;  // A keyword drawer we do not understand: the property is not copied.
        public bool Protected;           // A mask, AO or packed map of the avatar (or a value of one): Plain values and All never tick it.
        public bool LookTexture;         // The Matcap / CubeMap image: it is the look, so Plain values ticks it.
        public string SubSwitch;         // The on/off property of the nearest sub-section ("_MatcapEnable"), or null.

        // What the "Plain values" button ticks: plain values and the look textures, never switches, other textures,
        // protected properties or what we cannot copy right.
        public bool DefaultOn { get { return (Group == SyncGroup.Values || LookTexture) && !Protected && !KeywordUnsupported; } }
    }

    // One top-level section of a shader (Poiyomi: "Color & Normals", "Shading", "Outlines", ...).
    internal class SyncSection
    {
        public string Label;             // "Shading".
        public string SwitchProperty;    // The section's own on/off property (reference_property), or null.
        public readonly List<SyncProperty> Properties = new List<SyncProperty>();
    }

    // Read-only logic: split a Poiyomi shader into its sections through the hidden marker properties.
    // "m_*Category" starts a section (it runs to the next one). "m_start_X" / "m_end_X" mark sub-sections. All "m_*"
    // properties are foldout state and are never listed. The label is the text before "--" in the marker's display name.
    internal static class MaterialSyncSections
    {
        // The three sections of version 1, by label.
        internal static readonly string[] WantedLabels = { "Color & Normals", "Shading", "Outlines" };

        private static readonly Regex ReferenceRegex = new Regex(@"reference_property\s*:\s*([A-Za-z0-9_]+)", RegexOptions.Compiled);
        // A texture lists its own companion values (UV, pan, border, ...) in its display name: "reference_properties:[_A, _B]".
        private static readonly Regex ReferenceListRegex = new Regex(@"reference_properties\s*:\s*\[([^\]]*)\]", RegexOptions.Compiled);
        // Names of mask / AO values. Bare words (UV, Pan, AO, Channel, Mask) are NOT used: they also name look values
        // (_MatcapUVMode, _CubeMapRotationPan, _MatcapLightMask "Hide in shadow").
        private static readonly Regex ProtectedNameRegex = new Regex(
            @"GlobalMask|MaskChannel|VertexMask|ML(Input|Output|Midpoint|Normalize|Bounds|Invert)|AOStrength|AOGlobalMask|AOMaps|RGBA\w*AO", RegexOptions.Compiled);
        // The textures that ARE the look (Poiyomi Matcap 0-3 and CubeMap). Every other texture stays off by default.
        private static readonly HashSet<string> LookTextureNames = new HashSet<string> { "_Matcap", "_Matcap2", "_Matcap3", "_Matcap4", "_CubeMap" };

        internal static List<SyncSection> ReadWanted(Shader shader)
        {
            var result = new List<SyncSection>();
            List<SyncSection> all = ReadAll(shader);
            foreach (string label in WantedLabels)
            {
                SyncSection found = all.Find(s => string.Equals(s.Label, label, StringComparison.OrdinalIgnoreCase));
                if (found != null) result.Add(found);
            }
            return result;
        }

        internal static List<SyncSection> ReadAll(Shader shader)
        {
            if (shader == null) return new List<SyncSection>();

            int count = shader.GetPropertyCount();
            HashSet<string> switches = ReadSwitchNames(shader, count);

            // Companions and protection come from each texture's own data (its reference list and drawers).
            var refLists = new Dictionary<string, List<string>>();   // texture -> its companion names
            var protectedNames = new HashSet<string>();
            ReadTextureRefs(shader, count, refLists, protectedNames);

            List<SyncSection> sections = ReadSectionProperties(shader, count, switches, protectedNames);
            foreach (SyncSection section in sections) MarkTextureCompanions(section, refLists);
            return sections;
        }

        // The on/off properties that the markers name (reference_property).
        private static HashSet<string> ReadSwitchNames(Shader shader, int count)
        {
            var switches = new HashSet<string>();
            for (int i = 0; i < count; i++)
            {
                string name = shader.GetPropertyName(i);
                if (!IsMarker(name)) continue;
                Match m = ReferenceRegex.Match(shader.GetPropertyDescription(i));
                if (m.Success) switches.Add(m.Groups[1].Value);
            }
            return switches;
        }

        // Each texture's companion list (refLists), and the mask / packed textures with their arguments and companions (protectedNames).
        private static void ReadTextureRefs(Shader shader, int count, Dictionary<string, List<string>> refLists, HashSet<string> protectedNames)
        {
            for (int i = 0; i < count; i++)
            {
                string name = shader.GetPropertyName(i);
                if (IsMarker(name) || shader.GetPropertyType(i) != ShaderPropertyType.Texture) continue;
                Match list = ReferenceListRegex.Match(shader.GetPropertyDescription(i) ?? "");
                if (list.Success)
                {
                    var names = new List<string>();
                    foreach (string part in list.Groups[1].Value.Split(','))
                        if (part.Trim().Length > 0) names.Add(part.Trim());
                    refLists[name] = names;
                }
                var arguments = new List<string>();
                if (!IsMaskLike(shader.GetPropertyAttributes(i), arguments)) continue;
                protectedNames.Add(name);
                foreach (string argument in arguments) protectedNames.Add(argument);
                List<string> companions;
                if (refLists.TryGetValue(name, out companions)) foreach (string c in companions) protectedNames.Add(c);
            }
        }

        // A ThryRGBAPacker or ThryMaskLayout drawer: a mask or packed map. The "_..." arguments of ThryMaskLayout go to arguments.
        private static bool IsMaskLike(string[] attributes, List<string> arguments)
        {
            bool maskLike = false;
            if (attributes != null)
            {
                foreach (string attribute in attributes)
                {
                    if (attribute == null) continue;
                    string a = attribute.Trim();
                    if (a.StartsWith("ThryRGBAPacker", StringComparison.Ordinal)) maskLike = true;
                    if (a.StartsWith("ThryMaskLayout", StringComparison.Ordinal))
                    {
                        maskLike = true;
                        int open = a.IndexOf('('), close = a.LastIndexOf(')');
                        if (open > 0 && close > open)
                            foreach (string part in a.Substring(open + 1, close - open - 1).Split(','))
                                if (part.Trim().StartsWith("_", StringComparison.Ordinal)) arguments.Add(part.Trim());
                    }
                }
            }
            return maskLike;
        }

        // Walks the properties in shader order: a Category marker starts a section, m_start_ / m_end_ track the sub-section,
        // every other property after the first section is added to the current one.
        private static List<SyncSection> ReadSectionProperties(Shader shader, int count, HashSet<string> switches, HashSet<string> protectedNames)
        {
            var sections = new List<SyncSection>();
            SyncSection current = null;
            var subStack = new List<string>();
            var switchStack = new List<string>();
            for (int i = 0; i < count; i++)
            {
                string name = shader.GetPropertyName(i);
                if (IsMarker(name))
                {
                    string description = shader.GetPropertyDescription(i);
                    if (name.EndsWith("Category", StringComparison.OrdinalIgnoreCase))
                    {
                        current = new SyncSection { Label = LabelOf(description) };
                        Match m = ReferenceRegex.Match(description);
                        if (m.Success) current.SwitchProperty = m.Groups[1].Value;
                        sections.Add(current);
                        subStack.Clear();
                        switchStack.Clear();
                    }
                    else if (name.StartsWith("m_start_", StringComparison.Ordinal))
                    {
                        subStack.Add(LabelOf(description));
                        Match sub = ReferenceRegex.Match(description);
                        switchStack.Add(sub.Success ? sub.Groups[1].Value : null);
                    }
                    else if (name.StartsWith("m_end_", StringComparison.Ordinal) && subStack.Count > 0)
                    {
                        subStack.RemoveAt(subStack.Count - 1);
                        switchStack.RemoveAt(switchStack.Count - 1);
                    }
                    continue;
                }

                if (current == null) continue;
                var property = new SyncProperty
                {
                    Name = name,
                    Label = LabelOf(shader.GetPropertyDescription(i)),
                    Type = shader.GetPropertyType(i),
                    SubSection = subStack.Count > 0 ? subStack[subStack.Count - 1] : "",
                    SubSwitch = switchStack.Count > 0 ? switchStack[switchStack.Count - 1] : null
                };
                property.Protected = protectedNames.Contains(name) || ProtectedNameRegex.IsMatch(name);
                property.LookTexture = property.Type == ShaderPropertyType.Texture && LookTextureNames.Contains(name);
                ReadDrawers(shader.GetPropertyAttributes(i), property);
                property.Group = property.Type == ShaderPropertyType.Texture ? SyncGroup.Texture
                               : switches.Contains(name) ? SyncGroup.Switch : SyncGroup.Values;
                current.Properties.Add(property);
            }
            return sections;
        }

        // A value that a texture lists in its reference_properties belongs to that texture (its UV, pan, channel, ...) and is not
        // ticked with the plain values. The companions of a look texture (Matcap border, rotation) are look values: they stay plain.
        // Only a texture WITHOUT a reference list falls back to the name rule (Poi Toon: _MainTexUV, _MainTexPan); the fallback is never
        // used for a look texture, because _Matcap / _CubeMap are prefixes of ordinary look values (_MatcapIntensity).
        private static void MarkTextureCompanions(SyncSection section, Dictionary<string, List<string>> refLists)
        {
            var owners = new HashSet<string>();   // companions of a non-look texture
            var withoutList = new List<string>();
            foreach (SyncProperty p in section.Properties)
            {
                if (p.Type != ShaderPropertyType.Texture || p.LookTexture) continue;
                List<string> companions;
                if (refLists.TryGetValue(p.Name, out companions))
                    foreach (string c in companions) owners.Add(c);
                else
                    withoutList.Add(p.Name);
            }

            foreach (SyncProperty p in section.Properties)
            {
                if (p.Group != SyncGroup.Values) continue;
                bool companion = owners.Contains(p.Name);
                if (!companion)
                    foreach (string texture in withoutList)
                        if (p.Name.Length > texture.Length && p.Name.StartsWith(texture, StringComparison.Ordinal)) { companion = true; break; }
                if (companion) p.Group = SyncGroup.Texture;
            }
        }

        private static bool IsMarker(string name)
        {
            return name.StartsWith("m_", StringComparison.Ordinal)
                || name.StartsWith("s_start_", StringComparison.Ordinal) || name.StartsWith("s_end_", StringComparison.Ordinal);
        }

        // "Shading--{reference_property:_X}" -> "Shading"; " Outlines" -> "Outlines".
        internal static string LabelOf(string description)
        {
            if (description == null) return "";
            int cut = description.IndexOf("--", StringComparison.Ordinal);
            return (cut >= 0 ? description.Substring(0, cut) : description).Trim();
        }

        // Toggle / ThryToggle(KEYWORD) or ThryToggle(KEYWORD, true): a keyword (only the first part; true / false is
        // not one). KeywordEnum(A, B C): one keyword per value, spaces become "_" as Unity does. Any other drawer
        // with "Keyword" in its name is something we cannot copy right, so it is left out.
        // The keyword drawers of one property in this shader. Sync writes the TARGET's keywords from its own drawer: a
        // KeywordEnum can list other values in another Poiyomi version (audit SYN-4).
        internal static SyncProperty KeywordsIn(Shader shader, string name)
        {
            var property = new SyncProperty { Name = name };
            int index = shader != null ? shader.FindPropertyIndex(name) : -1;
            if (index >= 0) ReadDrawers(shader.GetPropertyAttributes(index), property);
            return property;
        }

        internal static void ReadDrawers(string[] attributes, SyncProperty property)
        {
            if (attributes == null) return;
            foreach (string attribute in attributes)
            {
                if (string.IsNullOrEmpty(attribute)) continue;
                string drawer = attribute.Trim();
                string argument = null;
                int open = drawer.IndexOf('(');
                if (open > 0 && drawer.EndsWith(")", StringComparison.Ordinal))
                {
                    argument = drawer.Substring(open + 1, drawer.Length - open - 2).Trim();
                    drawer = drawer.Substring(0, open).Trim();
                }

                if (drawer == "Toggle" && argument == null)
                {
                    // Unity's plain [Toggle] uses the keyword <PROPERTY>_ON (audit SYN-2).
                    property.Keyword = property.Name.ToUpperInvariant() + "_ON";
                }
                else if (drawer == "Toggle" || drawer == "ThryToggle")
                {
                    // "_" (Poiyomi rim feather toggles use ThryToggle(_)) is a placeholder for "no keyword".
                    string keyword = (argument ?? "").Split(',')[0].Trim();
                    if (keyword.Trim('_').Length > 0 && keyword != "true" && keyword != "false")
                        property.Keyword = keyword;
                }
                else if (drawer == "KeywordEnum")
                {
                    string[] names = (argument ?? "").Split(',');
                    property.EnumKeywords = new string[names.Length];
                    for (int i = 0; i < names.Length; i++)
                        property.EnumKeywords[i] = (property.Name + "_" + names[i].Trim()).Replace(' ', '_').ToUpperInvariant();
                }
                else if (drawer.IndexOf("Keyword", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    property.KeywordUnsupported = true;
                }
            }
        }
    }
}
#endif

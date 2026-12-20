using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // A shader adapter that reads a shader template (ToggleTweakShaderProfile).
    // "Detect first": the shader's own editor code is asked by reflection when it exists (locked state,
    // rename suffix). The template only holds what cannot be detected (tag format, rename rule, ...).
    internal class ProfileShaderAdapter : IShaderAdapter
    {
        public readonly ToggleTweakShaderProfile profile;
        private MethodInfo isLockedMethod;
        private MethodInfo suffixMethod;
        // Thry's ShaderOptimizer.SetLockedForAllMaterials(IEnumerable<Material>, int lockState, ...), found on the same editor type.
        private MethodInfo setLockedMethod;
        private bool lookedUp;
        private readonly string[] common;

        public ProfileShaderAdapter(ToggleTweakShaderProfile profile)
        {
            this.profile = profile;
            common = profile.commonProperties.Where(p => !string.IsNullOrEmpty(p)).ToArray();
        }

        private Dictionary<string, string[]> info;

        public bool TryGetPropertyInfo(string name, out string label, out bool hasRange, out float min, out float max)
        {
            label = null;
            hasRange = false;
            min = 0f;
            max = 1f;
            if (info == null)
            {
                info = new Dictionary<string, string[]>();
                foreach (string line in profile.propertyInfo)
                {
                    if (string.IsNullOrEmpty(line))
                        continue;
                    string[] parts = line.Split('|');
                    if (parts.Length >= 2 && parts[0].Trim().Length > 0)
                        info[parts[0].Trim()] = parts;
                }
            }
            if (string.IsNullOrEmpty(name) || !info.TryGetValue(name, out string[] p))
                return false;
            label = p[1].Trim();
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            hasRange = p.Length >= 4 &&
                       float.TryParse(p[2].Trim(), System.Globalization.NumberStyles.Float, culture, out min) &&
                       float.TryParse(p[3].Trim(), System.Globalization.NumberStyles.Float, culture, out max);
            return true;
        }

        public string DisplayName => string.IsNullOrEmpty(profile.displayName) ? profile.name : profile.displayName;
        public bool NeedsAnimatedMark => profile.usesMarks;
        public string[] CommonProperties => common;

        // Matching is done by ShaderAdapters (name, version and priority).
        public bool Handles(Material material)
        {
            return material != null && ShaderAdapters.For(material) == this;
        }

        private void LookUp()
        {
            if (lookedUp)
                return;
            lookedUp = true;
            if (string.IsNullOrEmpty(profile.editorTypeName))
                return;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(profile.editorTypeName);
                if (type == null)
                    continue;
                if (!string.IsNullOrEmpty(profile.isLockedMethod))
                    isLockedMethod = type.GetMethod(profile.isLockedMethod, BindingFlags.Public | BindingFlags.Static,
                        null, new[] { typeof(Material) }, null);
                if (!string.IsNullOrEmpty(profile.renameSuffixMethod))
                    suffixMethod = type.GetMethod(profile.renameSuffixMethod, BindingFlags.Public | BindingFlags.Static,
                        null, new[] { typeof(Material) }, null);
                setLockedMethod = type.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m =>
                {
                    if (m.Name != "SetLockedForAllMaterials" || m.ReturnType != typeof(bool))
                        return false;
                    ParameterInfo[] ps = m.GetParameters();
                    return ps.Length >= 2 && ps[0].ParameterType.IsAssignableFrom(typeof(List<Material>)) && ps[1].ParameterType == typeof(int) &&
                           ps.Skip(2).All(p => p.HasDefaultValue);
                });
                break;
            }
        }

        public bool IsLocked(Material material)
        {
            if (material == null || material.shader == null)
                return false;

            LookUp();
            if (isLockedMethod != null)
            {
                try
                {
                    return (bool)isLockedMethod.Invoke(null, new object[] { material });
                }
                catch (Exception)
                {
                    // Fall back to the template rule below.
                }
            }
            return !string.IsNullOrEmpty(profile.lockedShaderPrefix) &&
                   material.shader.name.StartsWith(profile.lockedShaderPrefix, StringComparison.Ordinal);
        }

        public bool CanSetLocked
        {
            get
            {
                LookUp();
                return setLockedMethod != null;
            }
        }

        // Thry shows its own progress bar; no dialog, no cancel (a half-locked set of materials is worse).
        public bool SetLocked(IList<Material> materials, bool locked)
        {
            LookUp();
            if (setLockedMethod == null || materials == null || materials.Count == 0)
                return false;
            ParameterInfo[] ps = setLockedMethod.GetParameters();
            var args = new object[ps.Length];
            args[0] = new List<Material>(materials);
            args[1] = locked ? 1 : 0;
            for (int i = 2; i < ps.Length; i++)
            {
                if (ps[i].Name == "showProgressbar") args[i] = true;
                else if (ps[i].Name == "showDialog" || ps[i].Name == "allowCancel") args[i] = false;
                else args[i] = ps[i].DefaultValue;
            }
            try
            {
                return (bool)setLockedMethod.Invoke(null, args);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Toggle Tweak: " + (locked ? "locking" : "unlocking") + " the materials failed: " + (e.InnerException ?? e).Message);
                return false;
            }
        }

        public string GetAnimatedMark(Material material, string property)
        {
            if (!profile.usesMarks || material == null || string.IsNullOrEmpty(property))
                return "";
            string tag = material.GetTag(property + profile.markTagSuffix, false, "");
            // Some materials keep the tag under the locked (renamed) name, "<property>_<suffix>Animated".
            if (tag.Length == 0)
            {
                string renamed = GetRenamedName(material, property);
                if (renamed != null)
                    tag = material.GetTag(renamed + profile.markTagSuffix, false, "");
            }
            if (tag.Length == 0) return "";
            if (tag == profile.animatedValue) return "Animated";
            if (tag == profile.renamedValue) return "Renamed";
            return "";
        }

        public bool SetMark(Material material, string property, string mark)
        {
            if (!profile.usesMarks || material == null || string.IsNullOrEmpty(property) || IsLocked(material))
                return false;

            Undo.RecordObject(material, "Toggle Tweak: Mark property as " + mark);
            material.SetOverrideTag(property + profile.markTagSuffix, mark == "Renamed" ? profile.renamedValue : profile.animatedValue);
            EditorUtility.SetDirty(material);
            return true;
        }

        public string GetRenameSuffix(Material material)
        {
            if (material == null)
                return "";

            LookUp();
            if (suffixMethod != null)
            {
                try
                {
                    return (string)suffixMethod.Invoke(null, new object[] { material });
                }
                catch (Exception)
                {
                    // Fall back to the rule below.
                }
            }
            string source = string.IsNullOrEmpty(profile.renameSuffixTag)
                ? material.name
                : material.GetTag(profile.renameSuffixTag, false, material.name);
            return CleanForPropertyName(source);
        }

        // Spaces removed, letters and numbers kept, other bytes written as hex (the Poiyomi rule).
        private static string CleanForPropertyName(string s)
        {
            s = (s ?? "").Trim().Replace(" ", "");
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(s);
            var cleaned = new System.Text.StringBuilder();
            foreach (byte b in bytes)
            {
                bool word = b >= 65 && b <= 122 && b != 91 && b != 92 && b != 93 && b != 94 && b != 96;
                bool digit = b >= 48 && b <= 57;
                if (word || digit)
                    cleaned.Append((char)b);
                else
                    cleaned.Append(b.ToString("X2"));
            }
            return cleaned.ToString();
        }

        public string GetRenamedName(Material material, string property)
        {
            if (!profile.usesMarks || material == null || string.IsNullOrEmpty(property))
                return null;
            foreach (string ending in profile.neverRenamedEndings)
                if (!string.IsNullOrEmpty(ending) && property.EndsWith(ending, StringComparison.Ordinal))
                    return null;
            return property + profile.renameSeparator + GetRenameSuffix(material);
        }

        public Dictionary<string, string> GetMarkedProperties(Material material)
        {
            var result = new Dictionary<string, string>();
            if (!profile.usesMarks || material == null)
                return result;

            string suffix = profile.markTagSuffix;
            var so = new SerializedObject(material);
            SerializedProperty tags = so.FindProperty("stringTagMap");
            if (tags == null || !tags.isArray)
                return result;

            for (int i = 0; i < tags.arraySize; i++)
            {
                SerializedProperty entry = tags.GetArrayElementAtIndex(i);
                string key = entry.FindPropertyRelative("first").stringValue;
                string value = entry.FindPropertyRelative("second").stringValue;
                if (string.IsNullOrEmpty(key) || !key.EndsWith(suffix, StringComparison.Ordinal) || key.Length <= suffix.Length)
                    continue;
                string property = key.Substring(0, key.Length - suffix.Length);
                if (value == profile.animatedValue)
                    result[property] = "Animated";
                else if (value == profile.renamedValue)
                    result[property] = "Renamed";
            }
            return result;
        }
    }
}

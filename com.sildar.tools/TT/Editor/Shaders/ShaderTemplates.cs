using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Shader templates: loading, matching and the default templates that come with Toggle Tweak.
    internal static class ShaderTemplates
    {
        // Generated data, not tool code: next to the projects in Assets/Sildar/TT (dcain, Nov 9).
        public const string Folder = ToggleAssetManager.TtRoot + "/Templates";

        private static List<ProfileShaderAdapter> adapters;
        private static readonly Dictionary<Shader, ProfileShaderAdapter> byShader = new Dictionary<Shader, ProfileShaderAdapter>();
        private static bool hooked;
        private static readonly System.Text.RegularExpressions.Regex VersionRegex =
            new System.Text.RegularExpressions.Regex(@"(\d+)\.(\d+)");

        public static List<ProfileShaderAdapter> All
        {
            get
            {
                if (!hooked)
                {
                    hooked = true;
                    // Edited, added or removed templates are read again.
                    EditorApplication.projectChanged += Reset;
                }
                if (adapters == null)
                    Load();
                return adapters;
            }
        }

        public static void Reset()
        {
            adapters = null;
            byShader.Clear();
        }

        private static void Load()
        {
            var profiles = new List<ToggleTweakShaderProfile>();
            foreach (string guid in AssetDatabase.FindAssets("t:ToggleTweakShaderProfile"))
            {
                var profile = AssetDatabase.LoadAssetAtPath<ToggleTweakShaderProfile>(AssetDatabase.GUIDToAssetPath(guid));
                if (profile != null)
                    profiles.Add(profile);
            }
            adapters = profiles
                .OrderByDescending(p => p.priority)
                .Select(p => new ProfileShaderAdapter(p))
                .ToList();
        }

        // Major version read from the shader (for example 11 from "Poiyomi 11.0.35"), or -1.
        public static int MajorVersion(Shader shader, string versionProperty)
        {
            if (shader == null || string.IsNullOrEmpty(versionProperty))
                return -1;
            int index = shader.FindPropertyIndex(versionProperty);
            if (index < 0)
                return -1;
            var match = VersionRegex.Match(shader.GetPropertyDescription(index) ?? "");
            return match.Success && int.TryParse(match.Groups[1].Value, out int major) ? major : -1;
        }

        private static bool Matches(ToggleTweakShaderProfile profile, Shader shader)
        {
            string name = shader.name;
            if (!profile.shaderNameContains.Any(text => !string.IsNullOrEmpty(text) &&
                                                        name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0))
                return false;

            if (string.IsNullOrEmpty(profile.versionProperty))
                return true;
            int major = MajorVersion(shader, profile.versionProperty);
            if (major < 0)
                return false;
            if (profile.minMajorVersion > 0 && major < profile.minMajorVersion)
                return false;
            if (profile.maxMajorVersion > 0 && major > profile.maxMajorVersion)
                return false;
            return true;
        }

        public static ProfileShaderAdapter Find(Shader shader)
        {
            if (shader == null)
                return null;
            List<ProfileShaderAdapter> all = All;
            if (byShader.TryGetValue(shader, out ProfileShaderAdapter cached))
                return cached;
            ProfileShaderAdapter found = all.FirstOrDefault(a => Matches(a.profile, shader));
            byShader[shader] = found;
            return found;
        }

        // Creates the default templates that are missing. Existing templates are never changed.
        public static int CreateDefaults()
        {
            ToggleAssetManager.EnsureFolder(Folder);
            int created = 0;

            created += Create("Poiyomi 11.x", p =>
            {
                SetPoiyomi(p);
                p.verified = true;
                p.priority = 20;
                p.minMajorVersion = 11;
                p.maxMajorVersion = 11;
                p.notes = "Tested with Poiyomi 11.0.35 (Toon and Pro). Locked state and rename suffix come from Poiyomi's own " +
                          "editor code (ShaderOptimizer) when it is in the project.";
            });
            created += Create("Poiyomi 8.x - 10.x", p =>
            {
                SetPoiyomi(p);
                p.priority = 10;
                p.minMajorVersion = 8;
                p.maxMajorVersion = 10;
                p.notes = "Not tested. Same rules as 11.x. Check the common property names if you use these versions.";
            });
            created += Create("Poiyomi (other versions)", p =>
            {
                SetPoiyomi(p);
                p.priority = 0;
                p.versionProperty = "";
                p.notes = "Fallback for Poiyomi versions without their own template (for example a newer version). Not tested. " +
                          "Copy a template and set its version range when a new version needs other rules.";
            });
            created += Create("lilToon", SetLilToon);

            if (created > 0)
            {
                AssetDatabase.SaveAssets();
                Reset();
            }
            return created;
        }

        // lilToon (checked with lilToon 45 = 1.x in this project): no locking and no marks. Its display names are
        // translation keys ("sHSVGs"), so the template gives readable labels; ranges come from lilToon's HSVG drawer.
        public static void SetLilToon(ToggleTweakShaderProfile p)
        {
            p.displayName = "lilToon";
            p.verified = true;
            p.priority = 10;
            p.shaderNameContains = new List<string> { "lilToon" };
            p.versionProperty = "";
            p.usesMarks = false;
            p.lockedShaderPrefix = "";
            p.editorTypeName = "";
            p.isLockedMethod = "";
            p.renameSuffixMethod = "";
            p.notes = "Checked with lilToon (_lilToonVersion 45). lilToon has no locking and no Animated marks. " +
                      "Hue/Saturation/Value/Gamma are the parts .x .y .z .w of _MainTexHSVG (outline: _OutlineTexHSVG). " +
                      "When lilToon optimizes the shader for upload, it keeps the color correction if an animation uses " +
                      "'_MainTexHSVG'. In the editor the color correction may only show when the material's HSVG is not the " +
                      "default (0, 1, 1, 1).";
            p.commonProperties = new List<string>
            {
                "_MainTexHSVG.x", "_MainTexHSVG.y", "_MainTexHSVG.z", "_MainTexHSVG.w",
                "_Invisible", "_Cutoff", "_EmissionBlend", "_Emission2ndBlend", "_AlphaMaskValue",
                "_OutlineTexHSVG*|Outline color"
            };
            p.propertyInfo = new List<string>
            {
                "_MainTexHSVG.x|Hue|-0.5|0.5",
                "_MainTexHSVG.y|Saturation|0|2",
                "_MainTexHSVG.z|Value|0|2",
                "_MainTexHSVG.w|Gamma|0.01|2",
                "_OutlineTexHSVG.x|Outline Hue|-0.5|0.5",
                "_OutlineTexHSVG.y|Outline Saturation|0|2",
                "_OutlineTexHSVG.z|Outline Value|0|2",
                "_OutlineTexHSVG.w|Outline Gamma|0.01|2",
                "_Invisible|Invisible|0|1",
                "_Cutoff|Alpha Cutoff|0|1",
                "_EmissionBlend|Emission Blend|0|1",
                "_Emission2ndBlend|Emission 2nd Blend|0|1",
                "_AlphaMaskValue|Alpha Mask Offset"
            };
        }

        private static void SetPoiyomi(ToggleTweakShaderProfile p)
        {
            p.shaderNameContains = new List<string> { "poiyomi" };
            p.versionProperty = "shader_master_label";
            p.usesMarks = true;
            p.markTagSuffix = "Animated";
            p.animatedValue = "1";
            p.renamedValue = "2";
            p.renameSeparator = "_";
            p.renameSuffixTag = "thry_rename_suffix";
            p.neverRenamedEndings = new List<string> { "UV", "Pan" };
            p.lockedShaderPrefix = "Hidden/Locked/";
            p.editorTypeName = "Thry.ThryEditor.ShaderOptimizer";
            p.isLockedMethod = "IsMaterialLocked";
            p.renameSuffixMethod = "GetRenamedPropertySuffix";
            p.commonProperties = new List<string>
            {
                "_MainHueShift", "_Saturation", "_MainBrightness", "_AlphaMod", "_Cutoff",
                "_EmissionStrength", "_EmissionStrength1", "_EmissionStrength2", "_EmissionStrength3",
                "_DissolveAlpha", "_UDIMDiscardRow*|UDIM Discard"
            };
        }

        private static int Create(string displayName, Action<ToggleTweakShaderProfile> setup)
        {
            string path = Folder + "/" + displayName + ".asset";
            if (AssetDatabase.LoadAssetAtPath<ToggleTweakShaderProfile>(path) != null)
                return 0;
            var profile = ScriptableObject.CreateInstance<ToggleTweakShaderProfile>();
            profile.displayName = displayName;
            setup(profile);
            AssetDatabase.CreateAsset(profile, path);
            return 1;
        }

        [MenuItem("Tools/Sildar/Shader Templates [TT]")]
        private static void ShowTemplates()
        {
            int created = CreateDefaults();
            UnityEngine.Object folder = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(Folder);
            AssetShow.Show(folder);
            if (created > 0)
                Debug.Log("Toggle Tweak: created " + created + (created == 1 ? " default shader template in " : " default shader templates in ") + Folder + ".");
        }
    }
}

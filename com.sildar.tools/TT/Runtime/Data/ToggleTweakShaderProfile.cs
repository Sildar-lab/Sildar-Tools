using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ToggleTweak
{
    // A shader template: what Toggle Tweak cannot read from the shader itself.
    // Everything else (property names, display names, ranges, hidden properties, "show only when"
    // conditions) is read from the shader, and the shader's own editor code is used when it exists.
    // Edit a template in the Inspector when a shader update changes something; no code change is needed.
    // This class must stay in a file with the same name (ToggleTweakShaderProfile.cs).
    [CreateAssetMenu(fileName = "Shader Template", menuName = "Sildar/Toggle Tweak/Shader Template", order = 3)]
    public class ToggleTweakShaderProfile : ScriptableObject
    {
        [Tooltip("Name shown in Toggle Tweak, for example 'Poiyomi 11.x'.")]
        public string displayName = "Shader";

        [Tooltip("Checked when this template was tested with the real shader.")]
        public bool verified;

        [TextArea(2, 6)]
        public string notes = "";

        [Tooltip("When several templates match a shader, the highest priority wins.")]
        public int priority;

        [Header("Detection")]
        [Tooltip("The shader name must contain one of these texts (not case sensitive).")]
        public List<string> shaderNameContains = new List<string>();

        [Tooltip("Hidden shader property whose display name holds the version, for example 'Poiyomi 11.0.35'. Empty = any version.")]
        public string versionProperty = "";

        [Tooltip("Lowest and highest major version (0 = no limit).")]
        public int minMajorVersion;
        public int maxMajorVersion;

        [Header("Animated / Renamed marks")]
        [Tooltip("The shader bakes properties when a material is locked, and needs them marked to animate them.")]
        public bool usesMarks;
        [Tooltip("Material tag name = <property> + this suffix.")]
        public string markTagSuffix = "Animated";
        public string animatedValue = "1";
        public string renamedValue = "2";
        [Tooltip("Renamed name = <property> + separator + suffix.")]
        public string renameSeparator = "_";
        [Tooltip("Material tag with a custom rename suffix (the material name is used when it is empty).")]
        public string renameSuffixTag = "thry_rename_suffix";
        [Tooltip("Properties whose name ends with one of these are never renamed.")]
        public List<string> neverRenamedEndings = new List<string>();

        [Header("Locked shaders")]
        [Tooltip("Used only when the shader's editor code is missing: a locked shader name starts with this text.")]
        public string lockedShaderPrefix = "Hidden/Locked/";

        [Header("Shader editor code (read by reflection when it exists)")]
        public string editorTypeName = "";
        [Tooltip("static bool Method(Material)")]
        public string isLockedMethod = "";
        [Tooltip("static string Method(Material)")]
        public string renameSuffixMethod = "";

        [Header("Property picker")]
        [Tooltip("Float properties shown first. '*' at the end = every property that starts with the text. " +
                 "'|Name' at the end = put the matches in a sub-menu with that name.")]
        public List<string> commonProperties = new List<string>();

        [Tooltip("Readable label and range for a property or a Vector part, for shaders whose display names are not " +
                 "readable. Format: 'name|Label' or 'name|Label|min|max', for example '_MainTexHSVG.x|Hue|-0.5|0.5'.")]
        public List<string> propertyInfo = new List<string>();
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // A material property name can point at one part of a Vector property: "_MainTexHSVG.x"
    // (.x .y .z .w). Unity animates that part alone. These helpers read and write such names.
    internal static class MaterialPropertyName
    {
        private static readonly string[] Parts = { ".x", ".y", ".z", ".w" };

        // The property name without the part, and the part (0-3), or -1 for a normal property.
        public static string Base(string name, out int part)
        {
            part = -1;
            if (string.IsNullOrEmpty(name) || name.Length < 3)
                return name;
            for (int i = 0; i < Parts.Length; i++)
            {
                if (name.EndsWith(Parts[i], System.StringComparison.Ordinal))
                {
                    part = i;
                    return name.Substring(0, name.Length - 2);
                }
            }
            return name;
        }

        public static string Base(string name)
        {
            return Base(name, out int _);
        }

        public static string Part(int part)
        {
            return part >= 0 && part < Parts.Length ? Parts[part] : "";
        }

        // Sort key that keeps Vector parts in the order x, y, z, w (".w" would come first alphabetically).
        public static string SortKey(string name)
        {
            string baseName = Base(name, out int part);
            return part >= 0 ? baseName + "#" + part : name;
        }

        public static bool Has(Material material, string name)
        {
            return material != null && material.HasProperty(Base(name));
        }

        public static float Get(Material material, string name)
        {
            string baseName = Base(name, out int part);
            if (part >= 0)
                return material.GetVector(baseName)[part];
            // A shader Int property keeps its value as an integer (GetFloat would not read it).
            int index = material.shader != null ? material.shader.FindPropertyIndex(baseName) : -1;
            if (index >= 0 && material.shader.GetPropertyType(index) == UnityEngine.Rendering.ShaderPropertyType.Int)
                return material.GetInteger(baseName);
            return material.GetFloat(baseName);
        }

        // Sets the value in a property block (for the live preview). A Vector part keeps the other parts.
        public static void SetInBlock(MaterialPropertyBlock block, Material material, string name, float value)
        {
            string baseName = Base(name, out int part);
            if (part < 0)
            {
                block.SetFloat(baseName, value);
                return;
            }
            Vector4 vector = block.HasVector(baseName) ? block.GetVector(baseName)
                : material != null && material.HasProperty(baseName) ? material.GetVector(baseName) : Vector4.zero;
            vector[part] = value;
            block.SetVector(baseName, vector);
        }
    }

    // Helpers for the MaterialProperty action: renderer detection, name check and warnings.
    internal static partial class GameObjectToggleBuilder
    {
        // The renderer on the target object (SkinnedMeshRenderer or MeshRenderer), or null.
        public static Renderer GetMaterialRenderer(GameObject avatar, string targetPath)
        {
            GameObject target = ResolveTarget(avatar, targetPath);
            if (target == null)
                return null;

            Renderer skinned = target.GetComponent<SkinnedMeshRenderer>();
            if (skinned != null)
                return skinned;

            // A missing component is a fake-null object in the editor (it passes `is MeshRenderer`): give a real null.
            MeshRenderer mesh = target.GetComponent<MeshRenderer>();
            return mesh != null ? mesh : null;
        }

        // Describes an action for the plan. For a material action the real renderer type is shown,
        // because the stored type is only refreshed when the toggle is applied.
        public static string DescribeAction(ToggleAction action, GameObject avatar)
        {
            string text = DescribeAction(action);
            if (action.actionType == ToggleActionType.MaterialProperty)
            {
                string detected = GetRendererTypeName(GetMaterialRenderer(avatar, action.targetPath));
                if (detected != null && detected != action.BindingTypeName)
                    text = text.Replace("(" + action.BindingTypeName + ")", "(" + detected + ")");
            }

            return text;
        }

        // The animation binding type for a renderer. Null for renderer types that are not supported.
        public static string GetRendererTypeName(Renderer renderer)
        {
            if (renderer == null) return null; // Unity null: also a destroyed or fake-null renderer
            if (renderer is SkinnedMeshRenderer) return "SkinnedMeshRenderer";
            if (renderer is MeshRenderer) return "MeshRenderer";
            return null;
        }

        // Returns a problem text, or null if the shader property name is fine.
        public static string ValidateMaterialPropertyName(string propertyName)
        {
            if (string.IsNullOrEmpty(propertyName))
                return "enter the shader property name (for example _UDIMDiscardRow0_1).";

            if (propertyName.Any(char.IsWhiteSpace))
                return "the property name must not contain spaces. Use the shader property name " +
                       "(for example _UDIMDiscardRow0_1), not the text shown in the Animation window.";

            return null;
        }

        // Warnings (not errors) for material property actions. A locked or optimized shader can
        // rename its properties, so a property that is not found is only a warning.
        public static List<string> GetActionWarnings(ToggleConfiguration toggle, GameObject avatar)
        {
            var warnings = new List<string>();
            if (toggle.actions == null || avatar == null)
                return warnings;

            for (int i = 0; i < toggle.actions.Count; i++)
            {
                ToggleAction action = toggle.actions[i];
                if (action == null || action.actionType != ToggleActionType.MaterialProperty)
                    continue;

                if (ValidateMaterialPropertyName(action.materialProperty) != null)
                    continue;

                Renderer renderer = GetMaterialRenderer(avatar, action.targetPath);
                if (renderer == null)
                    continue;

                string label = "Action " + (i + 1);
                Material[] materials = renderer.sharedMaterials;
                bool inAny = materials.Any(m => MaterialPropertyName.Has(m, action.materialProperty)) ||
                             ShaderAdapters.IsRenamedNameOf(renderer, action.materialProperty);

                if (!inAny)
                {
                    warnings.Add(label + ": the property '" + action.materialProperty + "' was not found in the materials of '" +
                                 action.targetPath + "'. Locked or optimized shaders can rename properties. " +
                                 "The animation is still created, but it only works if the name is correct in the final avatar.");
                    continue;
                }

                // An animated material property changes EVERY material of the renderer that has this name.
                List<Material> affected = ShaderAdapters.AffectedMaterials(renderer, action.materialProperty);
                if (affected.Count > 1)
                    warnings.Add(label + ": '" + action.materialProperty + "' changes " + affected.Count + " materials of '" +
                                 action.targetPath + "' (" + string.Join(", ", affected.Select(m => m.name).ToArray()) +
                                 "). To change only one, mark the property as Renamed in that material (Poiyomi) and use the renamed name.");
            }

            // Shaders that need a property to be marked before it can be animated (Poiyomi).
            foreach (AnimatedMarkIssue issue in ShaderAdapters.FindAnimatedIssues(toggle, avatar))
                warnings.Add("Action " + (toggle.actions.IndexOf(issue.action) + 1) + ": " + issue.text);

            return warnings;
        }

        // The renderer type is detected again on apply, because the binding type depends on it.
        private static void RefreshRendererTypes(ToggleConfiguration toggle, GameObject avatar)
        {
            foreach (ToggleAction action in toggle.actions)
            {
                if (action == null || (action.actionType != ToggleActionType.MaterialProperty && action.actionType != ToggleActionType.MaterialSwap))
                    continue;

                string detected = GetRendererTypeName(GetMaterialRenderer(avatar, action.targetPath));
                if (detected != null)
                    action.rendererTypeName = detected;
            }
        }
    }
}

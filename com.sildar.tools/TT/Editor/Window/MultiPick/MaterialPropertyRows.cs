using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // One MaterialProperty row that "Materials (property)" will add: the renderer path and the FINAL (animated) property name.
    internal class MaterialPropertyRow
    {
        public Renderer renderer;
        public string targetPath;
        public string rendererTypeName;
        // The final name to animate (the renamed name when the material marks the property as Renamed).
        public string property;
        public Material material;
        public PropertyPick pick;
    }

    // Finds the rows for some materials and one property: every Skinned/MeshRenderer of the avatar that uses the material,
    // with the final property name of that material. It mirrors the renderer loop of ColorRadialBuilder.Plan but reads NO
    // material value, so it is safe for Color properties (GetFloat on a color logs an error).
    internal static class MaterialPropertyRows
    {
        public static List<MaterialPropertyRow> Resolve(GameObject avatar, IList<Material> materials, string baseName, List<string> notes)
        {
            var rows = new List<MaterialPropertyRow>();
            if (avatar == null || materials == null || string.IsNullOrEmpty(baseName))
                return rows;

            List<Renderer> renderers = avatar.GetComponentsInChildren<Renderer>(true)
                .Where(r => GameObjectToggleBuilder.GetRendererTypeName(r) != null).ToList();
            var done = new HashSet<string>();
            foreach (Material material in materials)
            {
                if (material == null)
                    continue;
                string final = ColorRadialBuilder.AnimatedName(material, baseName);
                if (!MaterialHas(material, baseName, final))
                {
                    if (notes != null)
                        notes.Add("'" + material.name + "' does not have '" + baseName + "'.");
                    continue;
                }
                foreach (Renderer renderer in renderers)
                {
                    if (!renderer.sharedMaterials.Contains(material))
                        continue;
                    string path = AvatarDescriptorUtility.PathOf(renderer.transform, avatar.transform);
                    if (!done.Add(path + "|" + final))
                        continue;
                    rows.Add(new MaterialPropertyRow
                    {
                        renderer = renderer,
                        targetPath = path,
                        rendererTypeName = GameObjectToggleBuilder.GetRendererTypeName(renderer),
                        property = final,
                        material = material
                    });
                }
            }
            return rows;
        }

        // The Animated/Renamed problem of a row (text), or null.
        public static string WarningOf(MaterialPropertyRow row, ToggleAction action)
        {
            if (row == null || row.renderer == null || action == null)
                return null;
            AnimatedMarkIssue issue = ShaderAdapters.CheckActionOnRenderer(action, row.renderer);
            return issue != null && !string.IsNullOrEmpty(issue.text) ? issue.text : null;
        }

        // True when the material has this property now, or will have it after locking (same test as the Radial planner).
        private static bool MaterialHas(Material material, string baseName, string animatedName)
        {
            if (MaterialPropertyName.Has(material, baseName) || MaterialPropertyName.Has(material, animatedName))
                return true;
            IShaderAdapter adapter = ShaderAdapters.For(material);
            return adapter != null && adapter.GetAnimatedMark(material, MaterialPropertyName.Base(baseName)).Length > 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Scene preview of a Bool toggle: builds a temporary clip IN MEMORY (never an asset) with the same rules as the
    // On/Off clip of Apply (ActionCurves, GetValue, GetMaterial). TogglePreview plays it with AnimationMode.
    internal static partial class GameObjectToggleBuilder
    {
        // Null when the toggle can be previewed, otherwise the reason. Actions that are left out are added to skipped.
        public static string AnalyzeBoolPreview(ToggleConfiguration toggle, GameObject avatar, bool showOn, List<string> skipped)
        {
            int usable = 0;
            foreach (ToggleAction action in toggle.actions)
            {
                if (action == null)
                    continue;
                if (ClassifyPreviewAction(action, avatar, showOn, out string blocking, out string skip))
                    usable++;
                else if (blocking != null)
                    return blocking;
                else if (skip != null && skipped != null)
                    skipped.Add(skip);
            }
            return usable == 0 ? "No action of this toggle can be previewed." : null;
        }

        private static bool ClassifyPreviewAction(ToggleAction action, GameObject avatar, bool showOn, out string blocking, out string skip)
        {
            blocking = null;
            skip = null;
            string where = string.IsNullOrEmpty(action.targetPath) ? "(avatar root)" : action.targetPath;
            GameObject target = ResolveTarget(avatar, action.targetPath);
            if (target == null)
            {
                blocking = "A target object is missing (" + where + ").";
                return false;
            }

            switch (action.actionType)
            {
                case ToggleActionType.GameObject:
                    return true;

                case ToggleActionType.BlendShape:
                {
                    SkinnedMeshRenderer smr = target.GetComponent<SkinnedMeshRenderer>();
                    if (smr == null || smr.sharedMesh == null)
                    {
                        blocking = "A target renderer is missing (" + where + ").";
                        return false;
                    }
                    if (smr.sharedMesh.GetBlendShapeIndex(action.blendShapeName) < 0)
                    {
                        blocking = "The blend shape '" + action.blendShapeName + "' was not found.";
                        return false;
                    }
                    return true;
                }

                case ToggleActionType.MaterialProperty:
                {
                    Renderer renderer = GetMaterialRenderer(avatar, action.targetPath);
                    if (renderer == null)
                    {
                        blocking = "A target renderer is missing (" + where + ").";
                        return false;
                    }
                    if (string.IsNullOrEmpty(MaterialPropertyName.Base(action.materialProperty)) ||
                        ShaderAdapters.AffectedMaterials(renderer, action.materialProperty).Count == 0)
                    {
                        skip = "Material property '" + action.materialProperty + "' was not found";
                        return false;
                    }
                    return true;
                }

                case ToggleActionType.MaterialSwap:
                {
                    Renderer renderer = GetMaterialRenderer(avatar, action.targetPath);
                    if (renderer == null)
                    {
                        blocking = "A target renderer is missing (" + where + ").";
                        return false;
                    }
                    if (action.materialSlot < 0 || action.materialSlot >= renderer.sharedMaterials.Length)
                    {
                        blocking = "Material slot " + action.materialSlot + " does not exist on " + where + ".";
                        return false;
                    }
                    if (action.GetMaterial(showOn) == null)
                    {
                        skip = "Material swap without a material";
                        return false;
                    }
                    return true;
                }

                case ToggleActionType.Transform:
                    // The scene preview writes values and puts them back; a transform is shown by the clip preview instead.
                    skip = "Transform is shown by the clip preview only";
                    return false;

                case ToggleActionType.Component:
                {
                    Type type = FindComponentType(action.componentType);
                    if (type == null || target.GetComponent(type) == null)
                    {
                        skip = "Component '" + ComponentLabel(action.componentType) + "' not found";
                        return false;
                    }
                    if (type == typeof(ParticleSystem))
                    {
                        skip = "Particle System is not previewed";
                        return false;
                    }
                    return true;
                }
            }
            return false;
        }

        // The clip of the shown state (On or Off) for the preview. Not an asset: hidden and not saved. Null if empty.
        // The actions the preview can show become items of BuildItemsClip (GameObjectToggleBuilderPreviewStates.cs), the
        // one clip writer of every preview.
        public static AnimationClip BuildPreviewClip(ToggleConfiguration toggle, GameObject avatar, bool showOn)
        {
            var items = new List<PreviewItem>();
            foreach (ToggleAction action in toggle.actions)
                if (action != null && ClassifyPreviewAction(action, avatar, showOn, out string blocking, out string skip))
                    items.Add(new PreviewItem { action = action, on = showOn });
            return BuildItemsClip(items, avatar);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // "TT Vector Defaults": when an animation writes only one part of a Vector material property
    // (for example lilToon _MainTexHSVG.x = Hue), Unity sets the parts that nothing writes to 0.
    // This layer writes all four parts of every Vector that a toggle uses, with the material's values.
    // It is placed before all Toggle Tweak layers, so each toggle layer writes its own part on top.
    internal static partial class GameObjectToggleBuilder
    {
        public const string VectorDefaultsLayerName = "TT Vector Defaults";
        private const string VectorDefaultsStateName = "Defaults";
        private const string VectorDefaultsClipName = "TT_Vector_Defaults";

        // The Vector defaults clip when it already exists (for the Undo record of Apply), else null. Makes no folder.
        internal static AnimationClip ExistingVectorDefaultsClip(ToggleTweakProjectData project)
        {
            if (project == null || string.IsNullOrEmpty(project.assetRoot)) return null;
            return AssetDatabase.LoadAssetAtPath<AnimationClip>(project.assetRoot.TrimEnd('/') + "/Animations/GameObject/" + VectorDefaultsClipName + ".anim");
        }

        internal class VectorTarget
        {
            public string path;
            public string typeName;
            public string property;   // the Vector property name (no part), as animated
            public Vector4 value;     // the material's current value
            public string materialName;
        }

        // True when the toggle animates a part (.x .y .z .w) of a Vector property.
        public static bool UsesVectorParts(ToggleConfiguration toggle)
        {
            return toggle != null && toggle.actions != null && toggle.actions.Any(a =>
                a != null && a.actionType == ToggleActionType.MaterialProperty &&
                MaterialPropertyName.Base(a.materialProperty, out int part) != a.materialProperty && part >= 0);
        }

        // Every (renderer, Vector property) that toggles with a layer on the avatar animate by part.
        public static List<VectorTarget> CollectVectorTargets(ToggleTweakProjectData project, GameObject avatar, AnimatorController controller)
        {
            var result = new List<VectorTarget>();
            var keys = new HashSet<string>();
            if (project == null || avatar == null || controller == null)
                return result;

            foreach (ToggleConfiguration toggle in project.toggles)
            {
                if (!UsesVectorParts(toggle) || string.IsNullOrEmpty(toggle.layerName) || FindLayerIndex(controller, toggle.layerName) < 0)
                    continue;

                foreach (ToggleAction action in toggle.actions)
                {
                    if (action == null || action.actionType != ToggleActionType.MaterialProperty)
                        continue;
                    string property = MaterialPropertyName.Base(action.materialProperty, out int part);
                    if (part < 0)
                        continue;

                    Renderer renderer = GetMaterialRenderer(avatar, action.targetPath);
                    string typeName = GetRendererTypeName(renderer) ?? action.BindingTypeName;
                    if (!keys.Add(action.targetPath + "|" + typeName + "|" + property))
                        continue;

                    var target = new VectorTarget { path = action.targetPath, typeName = typeName, property = property };
                    Material material = renderer != null ? renderer.sharedMaterials.FirstOrDefault(m => m != null && m.HasProperty(property)) : null;
                    if (material != null)
                    {
                        target.value = material.GetVector(property);
                        target.materialName = material.name;
                    }
                    else
                    {
                        // Not on the renderer now (for example a renamed property before locking): keep it neutral.
                        target.value = Vector4.zero;
                        target.materialName = "";
                    }
                    result.Add(target);
                }
            }
            return result;
        }

        // Creates, updates or removes the layer. Call after a toggle layer is added or removed.
        public static void EnsureVectorDefaultsLayer(ToggleTweakProjectData project, GameObject avatar, AnimatorController controller, bool writeDefaults)
        {
            if (controller == null)
                return;

            List<VectorTarget> targets = CollectVectorTargets(project, avatar, controller);
            int index = FindLayerIndex(controller, VectorDefaultsLayerName);

            if (targets.Count == 0)
            {
                if (index >= 0)
                {
                    RemoveLayerWithTrees(controller, index);
                    EditorUtility.SetDirty(controller);
                }
                return;
            }

            // The clip: all four parts of every Vector, constant.
            string folder = ToggleAssetManager.EnsureFolder(project.assetRoot.TrimEnd('/') + "/Animations/GameObject");
            string clipPath = folder + "/" + VectorDefaultsClipName + ".anim";
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null)
            {
                clip = new AnimationClip { name = VectorDefaultsClipName };
                AssetDatabase.CreateAsset(clip, clipPath);
            }
            else
            {
                clip.ClearCurves();
            }
            foreach (VectorTarget target in targets)
            {
                for (int part = 0; part < 4; part++)
                {
                    EditorCurveBinding binding = ToEditorBinding(target.path, target.typeName,
                        "material." + target.property + MaterialPropertyName.Part(part));
                    float value = target.value[part];
                    AnimationUtility.SetEditorCurve(clip, binding, ConstantCurve(value));
                }
            }
            EditorUtility.SetDirty(clip);

            // The layer with one state.
            if (index < 0)
                index = AddLayerFullWeight(controller, VectorDefaultsLayerName);

            AnimatorStateMachine machine = controller.layers[index].stateMachine;
            AnimatorState state = FindState(machine, VectorDefaultsStateName);
            if (state == null)
            {
                state = AddStateForUndo(machine, VectorDefaultsStateName, new Vector3(300f, 0f, 0f));
                state.writeDefaultValues = writeDefaults;
            }
            SetMotion(state, clip);
            SetDefaultState(machine, state);
            EditorUtility.SetDirty(machine);

            // Before every Toggle Tweak layer: right after the base layer.
            // Layers 1..n shift up one place, so every VRChat Animator Layer Control that points at them by number follows
            // (MoveLayerKeepControls), like the Blink setup does.
            MoveLayerKeepControls(controller, index, Mathf.Min(1, controller.layers.Length - 1));
            EditorUtility.SetDirty(controller);
        }

        // Moves a layer and keeps synced layers pointing at the right layers.
        private static void MoveLayer(AnimatorController controller, int from, int to)
        {
            AnimatorControllerLayer[] layers = controller.layers;
            if (from == to || from < 0 || to < 0 || from >= layers.Length || to >= layers.Length)
                return;

            var order = Enumerable.Range(0, layers.Length).ToList();
            order.RemoveAt(from);
            order.Insert(to, from);

            var newIndexOf = new int[layers.Length];
            for (int i = 0; i < order.Count; i++)
                newIndexOf[order[i]] = i;

            var moved = new AnimatorControllerLayer[layers.Length];
            for (int i = 0; i < order.Count; i++)
            {
                AnimatorControllerLayer layer = layers[order[i]];
                if (layer.syncedLayerIndex >= 0 && layer.syncedLayerIndex < layers.Length)
                    layer.syncedLayerIndex = newIndexOf[layer.syncedLayerIndex];
                moved[i] = layer;
            }
            controller.layers = moved;
        }

        // lilToon only shows its color correction (HSVG) in the editor when the material's value is not the
        // default (0, 1, 1, 1). In VRChat it works, because lilToon keeps the feature when an animation uses
        // "_MainTexHSVG". True when the material would show no change in the editor preview.
        public static bool IsLilToonHsvgPreviewHidden(Material material, string property)
        {
            string baseName = MaterialPropertyName.Base(property, out int part);
            if (material == null || material.shader == null || part < 0 || !baseName.EndsWith("TexHSVG", System.StringComparison.Ordinal))
                return false;
            if (material.shader.name.IndexOf("lilToon", System.StringComparison.OrdinalIgnoreCase) < 0 || !material.HasProperty(baseName))
                return false;
            return material.GetVector(baseName) == new Vector4(0f, 1f, 1f, 1f);
        }

        public const string LilToonPreviewNote =
            "lilToon only shows Hue/Saturation/Value/Gamma in the editor when the material's value is not the default " +
            "(0, 1, 1, 1), so the preview may show no change. In VRChat it works: lilToon keeps the feature when an " +
            "animation uses it. To see it in the editor, move Hue a little in the material (for example 0.001).";

        // Vectors whose saved default no longer matches the material (the material was edited after Apply).
        public static List<string> FindOutdatedVectorDefaults(ToggleTweakProjectData project, GameObject avatar, AnimatorController controller)
        {
            var problems = new List<string>();
            if (controller == null)
                return problems;
            int index = FindLayerIndex(controller, VectorDefaultsLayerName);
            List<VectorTarget> targets = CollectVectorTargets(project, avatar, controller);
            if (targets.Count == 0)
                return problems;
            if (index < 0)
            {
                problems.Add("The layer '" + VectorDefaultsLayerName + "' is missing. Apply a toggle that uses a Vector part.");
                return problems;
            }

            AnimatorState state = FindState(controller.layers[index].stateMachine, VectorDefaultsStateName);
            var clip = state != null ? state.motion as AnimationClip : null;
            foreach (VectorTarget target in targets)
            {
                for (int part = 0; part < 4; part++)
                {
                    EditorCurveBinding binding = ToEditorBinding(target.path, target.typeName,
                        "material." + target.property + MaterialPropertyName.Part(part));
                    AnimationCurve curve = clip != null ? AnimationUtility.GetEditorCurve(clip, binding) : null;
                    if (curve == null || curve.length == 0 || !Mathf.Approximately(curve.keys[0].value, target.value[part]))
                    {
                        problems.Add("'" + target.property + "' on '" + target.path + "' changed in the material " +
                                     (target.materialName.Length > 0 ? "'" + target.materialName + "' " : "") +
                                     "after Apply. Apply one of its toggles again to update the defaults.");
                        break;
                    }
                }
            }
            return problems;
        }
    }
}

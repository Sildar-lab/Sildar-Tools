using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Apply naming helpers: clip file names and folders (ClipBaseName, ClipFolderFor), parameter and FX layer names
    // (ResolveParameterName, ResolveLayerName) and curve bindings of action rows (ToEditorBinding).
    internal static partial class GameObjectToggleBuilder
    {
        // The clip file name. Two toggles can have the same name (for example "Hue" in two color
        // sub-menus). When another toggle already uses the file, a short ID is added, so one toggle
        // never overwrites the clips of another.
        private static string ClipBaseName(ToggleTweakProjectData project, ToggleConfiguration toggle, string folder)
        {
            string baseName = Sanitize(toggle.toggleName);
            if (project == null)
                return baseName;

            string[] candidates = { baseName, baseName + "_" + Short(toggle.Id, 4), baseName + "_" + Short(toggle.Id, 8) };
            foreach (string candidate in candidates)
            {
                string onPath = folder + "/" + candidate + "_On.anim";
                string offPath = folder + "/" + candidate + "_Off.anim";
                bool usedByOther = project.toggles.Any(t => t != null && t != toggle &&
                    (IsClipAt(t.onClip, onPath, offPath) || IsClipAt(t.offClip, onPath, offPath)));
                if (!usedByOther)
                    return candidate;
            }
            return baseName + "_" + toggle.Id;
        }

        // The folder for the clips of a toggle: new clips go to <assetRoot>/Animations. A toggle that already has
        // a clip keeps using the folder of that clip for the clips it still needs (nothing is moved or copied).
        private static string ClipFolderFor(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            foreach (AnimationClip clip in ClipsOf(toggle))
            {
                string path = AssetDatabase.GetAssetPath(clip);
                if (string.IsNullOrEmpty(path))
                    continue;
                string directory = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                    return directory.Replace('\\', '/');
            }
            return project.assetRoot.TrimEnd('/') + "/Animations";
        }

        private static bool IsClipAt(AnimationClip clip, string pathA, string pathB)
        {
            if (clip == null)
                return false;
            string path = AssetDatabase.GetAssetPath(clip);
            return path == pathA || path == pathB;
        }

        private static string ResolveParameterName(
            ToggleTweakProjectData project, ToggleConfiguration toggle, Context c)
        {
            if (IsPuppet(toggle))
                return ResolvePuppetNames(project, toggle, c)[0];
            if (!string.IsNullOrWhiteSpace(toggle.parameterName))
                return toggle.parameterName.Trim();

            string baseName = ParameterPrefix + Sanitize(toggle.toggleName);
            string[] candidates =
            {
                baseName,
                baseName + "_" + Short(toggle.Id, 4),
                baseName + "_" + Short(toggle.Id, 8)
            };

            foreach (string candidate in candidates)
                if (!ParameterNameInUse(project, toggle, c, candidate))
                    return candidate;

            return baseName + "_" + toggle.Id;
        }

        // True if the toggle has content made by Apply on the avatar. Its parameter name is locked then.
        public static bool IsOnAvatar(ToggleConfiguration toggle)
        {
            return toggle != null && (toggle.applied || !string.IsNullOrEmpty(toggle.layerName) || toggle.inDbt);
        }

        // True when the parameter is not made by Toggle Tweak: Apply must not change it and Remove must not delete it.
        // A toggle already on the avatar keeps the saved answer. A new toggle: a parameter that exists already is external,
        // except for a card imported from the FX whose creator driver this Apply takes over: the card owns that parameter.
        private static bool DecideParameterExternal(ToggleConfiguration toggle, Context c, string name)
        {
            if (IsOnAvatar(toggle))
                return toggle.parameterIsExternal;
            if (WillTakeOver(toggle, c.controller))
                return false;
            if (IsPuppet(toggle))
                return PuppetParameterNames(toggle).Any(n => c.controller.parameters.Any(p => p.name == n) ||
                                                             c.parameters.parameters.Any(p => p != null && p.name == n));
            return c.controller.parameters.Any(p => p.name == name) ||
                   c.parameters.parameters.Any(p => p != null && p.name == name);
        }

        private static bool ParameterNameInUse(
            ToggleTweakProjectData project, ToggleConfiguration toggle, Context c, string name)
        {
            if (c.controller.parameters.Any(p => p.name == name)) return true;
            if (c.parameters.parameters.Any(p => p != null && p.name == name)) return true;
            if (project.toggles.Any(t => t != null && t != toggle && (t.parameterName == name ||
                                                                      (t.puppetParameters != null && t.puppetParameters.Contains(name))))) return true;
            return false;
        }

        private static string ResolveLayerName(ToggleConfiguration toggle, Context c)
        {
            if (!string.IsNullOrEmpty(toggle.layerName) && FindLayerIndex(c.controller, toggle.layerName) >= 0)
                return toggle.layerName;

            // The layer's state machine gets the same name, and a dot is not allowed there (the same rule as CardStateName).
            string baseName = LayerPrefix + (toggle.toggleName ?? "").Replace('.', ' ').Trim();
            string[] candidates =
            {
                baseName,
                baseName + " " + Short(toggle.Id, 4),
                baseName + " " + Short(toggle.Id, 8)
            };

            foreach (string candidate in candidates)
                if (FindLayerIndex(c.controller, candidate) < 0)
                    return candidate;

            return baseName + " " + toggle.Id;
        }

        private static string Sanitize(string value)
        {
            var sb = new StringBuilder();
            bool lastUnderscore = false;
            foreach (char ch in value ?? "")
            {
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(ch);
                    lastUnderscore = false;
                }
                else if (!lastUnderscore)
                {
                    sb.Append('_');
                    lastUnderscore = true;
                }
            }

            string result = sb.ToString().Trim('_');
            return result.Length == 0 ? "Toggle" : result;
        }

        private static string Short(string id, int length)
        {
            if (string.IsNullOrEmpty(id)) return "";
            return id.Length <= length ? id : id.Substring(0, length);
        }

        // ------------------------------------------------------------ operations

        private static EditorCurveBinding ToEditorBinding(string path, string typeName, string propertyName)
        {
            Type type = typeof(GameObject);
            if (typeName == "SkinnedMeshRenderer") type = typeof(SkinnedMeshRenderer);
            else if (typeName == "MeshRenderer") type = typeof(MeshRenderer);
            else if (typeName == "Transform") type = typeof(Transform);
            else if (!string.IsNullOrEmpty(typeName) && typeName != "GameObject")
                type = FindComponentType(typeName) ?? typeof(GameObject);
            return EditorCurveBinding.FloatCurve(path, type, propertyName);
        }

        // Material slots are object reference curves (PPtr), not float curves.
        private static bool IsMaterialSlotProperty(string propertyName)
        {
            return propertyName != null && propertyName.StartsWith("m_Materials.Array.data[", StringComparison.Ordinal);
        }

        private static EditorCurveBinding ToReferenceBinding(string path, string typeName, string propertyName)
        {
            Type type = typeName == "MeshRenderer" ? typeof(MeshRenderer) : typeof(SkinnedMeshRenderer);
            return EditorCurveBinding.PPtrCurve(path, type, propertyName);
        }

        private static bool IsSameBinding(AppliedBinding old, ToggleAction action)
        {
            return old.path == action.targetPath &&
                   old.typeName == action.BindingTypeName &&
                   ActionCurves(action, true).Any(curve => curve.Key == old.propertyName);
        }
    }
}

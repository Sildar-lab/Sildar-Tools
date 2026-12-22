using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Hints on Parameters tab rows (a parameter nothing drives, a type mismatch) and the animator-only parameters that a
    // playable layer uses but the Expression Parameters lack. Read only; ParameterEdit does the writing.
    internal enum ParameterHintKind
    {
        NeverDriven,
        TypeMismatch
    }

    // One hint on a Parameters tab row. Hints are yellow only: they can be wrong (OSC, contacts, PhysBones and the
    // VRCFury Full Controller use parameters that no layer or menu names).
    internal sealed class ParameterHint
    {
        public ParameterHintKind kind;
        public string text;
    }

    // A parameter that a playable layer controller uses but the Expression Parameters do not have (AV3 Manager's idea).
    internal sealed class AnimatorOnlyParameter
    {
        public string name;
        public VRCExpressionParameters.ValueType type;
        public int bits;            // sync cost when added synced
        public string usedIn = "";  // "Layer, Layer" (first three layers)
    }

    // Hints for the Parameters tab (read only; the writes are ParameterEdit). Pure functions of the rows, the controllers
    // and the menu, so the tests need no window.
    internal static class ParameterHints
    {
        // Hints by parameter name. Only rows that a Toggle Tweak card or nobody known owns get hints: the DBT rows (the
        // animator reads them as Float), presets, VRChat built-ins and VRCFury / MA build-time names are skipped.
        public static Dictionary<string, ParameterHint> Find(IEnumerable<ParameterRow> rows, IEnumerable<AnimatorController> controllers,
            VRCExpressionsMenu menu, GameObject avatar = null)
        {
            HashSet<string> unused;
            return Find(rows, controllers, menu, avatar, out unused);
        }

        // Same, and gives back the UnusedNames set it computed, so a caller needs no second scan of the avatar's PhysBones.
        public static Dictionary<string, ParameterHint> Find(IEnumerable<ParameterRow> rows, IEnumerable<AnimatorController> controllers,
            VRCExpressionsMenu menu, GameObject avatar, out HashSet<string> unusedNames)
        {
            var hints = new Dictionary<string, ParameterHint>();
            var list = controllers != null ? controllers.Where(c => c != null).ToList() : new List<AnimatorController>();
            HashSet<string> unused = UnusedNames(rows, list, menu, avatar);
            unusedNames = unused;

            foreach (ParameterRow row in rows)
            {
                if (row.pending || string.IsNullOrEmpty(row.name) || hints.ContainsKey(row.name))
                    continue;
                if (row.owner != ParameterOwner.TtCard && row.owner != ParameterOwner.Other)
                    continue;

                AnimatorControllerParameterType? declared = DeclaredType(list, row.type, row.name);
                if (declared.HasValue)
                {
                    hints[row.name] = new ParameterHint
                    {
                        kind = ParameterHintKind.TypeMismatch,
                        text = "The animator reads it as " + declared.Value + ", the Expression Parameters say " + row.type + "."
                    };
                    continue;
                }
                if (row.synced && unused.Contains(row.name))
                    hints[row.name] = new ParameterHint
                    {
                        kind = ParameterHintKind.NeverDriven,
                        text = "No layer or menu control uses it, so syncing costs " + row.bitsNow + (row.bitsNow == 1 ? " bit" : " bits")
                            + " for nothing. OSC, contacts and PhysBones may still use it."
                    };
            }
            return hints;
        }

        // The one definition of "unused": names of Toggle Tweak card and Other rows (not waiting for Apply) that no layer of any
        // controller reads or drives, no menu control (own or puppet sub-parameter) names, and no PhysBone / Contact Receiver
        // of the avatar uses (synced or not). DBT, preset, VRChat built-in and build-time rows are never listed, nor gesture /
        // face tracking names and TT_Weight while a DBT layer exists (CleanScanner.IsProtectedName), nor a name that a VRCFury
        // Full Controller's controller reads. VRCFaceBlendH / V are listed only with an own FX controller: VRChat's default
        // FX reads them. OSC and VRCFury may still use a listed name: the dialogs say so. Clean's list uses this too.
        public static HashSet<string> UnusedNames(IEnumerable<ParameterRow> rows, IEnumerable<AnimatorController> controllers,
            VRCExpressionsMenu menu, GameObject avatar = null)
        {
            var result = new HashSet<string>();
            var used = new HashSet<string>();
            if (controllers != null)
                foreach (AnimatorController controller in controllers.Where(c => c != null))
                    used.UnionWith(CleanScanner.CollectReferencedParameters(controller));
            foreach (AnimatorController controller in ExternalToggles.FullControllerAnimators(avatar))
                used.UnionWith(CleanScanner.CollectReferencedParameters(controller));
            used.UnionWith(ComponentParameterNames(avatar));
            bool defaultFx = AvatarDescriptorUtility.GetFxController(avatar, true) == null;
            bool dbtLayerExists = controllers != null && controllers.Any(c => c != null &&
                c.layers.Any(l => l.name == GameObjectToggleBuilder.DbtLayerName));
            Dictionary<string, ToggleTweakWindow.ParameterMenuPlace> places = ToggleTweakWindow.ParameterMenuPlaces(menu);
            foreach (ParameterRow row in rows ?? new List<ParameterRow>())
            {
                if (row.pending || string.IsNullOrEmpty(row.name))
                    continue;
                if (row.owner != ParameterOwner.TtCard && row.owner != ParameterOwner.Other)
                    continue;
                if (CleanScanner.IsProtectedName(row.name, dbtLayerExists) || (defaultFx && MenuParameterCheck.IsUnusedDefault(row.name)))
                    continue;
                if (!used.Contains(row.name) && !places.ContainsKey(row.name))
                    result.Add(row.name);
            }
            return result;
        }

        private static readonly string[] PhysBoneSuffixes = { "_IsGrabbed", "_IsPosed", "_Angle", "_Stretch", "_Squish" };

        // Parameter names that the PhysBones and Contact Receivers under the avatar use: a Contact Receiver writes the name
        // itself, a PhysBone writes "<name>_IsGrabbed", "_IsPosed", "_Angle", "_Stretch", "_Squish". The VRChat Dynamics types
        // are read by type name and SerializedObject, so this assembly needs no reference to them.
        public static HashSet<string> ComponentParameterNames(GameObject avatar)
        {
            var names = new HashSet<string>();
            if (avatar == null)
                return names;
            foreach (Component component in avatar.GetComponentsInChildren<Component>(true))
            {
                if (component == null)
                    continue;
                string typeName = component.GetType().Name;
                bool bone = typeName == "VRCPhysBone";
                if (!bone && typeName != "VRCContactReceiver")
                    continue;
                using (var serialized = new SerializedObject(component))
                {
                    SerializedProperty property = serialized.FindProperty("parameter");
                    if (property == null || property.propertyType != SerializedPropertyType.String || string.IsNullOrEmpty(property.stringValue))
                        continue;
                    names.Add(property.stringValue);
                    if (bone)
                        foreach (string suffix in PhysBoneSuffixes)
                            names.Add(property.stringValue + suffix);
                }
            }
            return names;
        }

        // The wrong type when no controller declares the name with the Expression Parameters' type but one declares it
        // with another (a Trigger is not a mismatch); null otherwise.
        private static AnimatorControllerParameterType? DeclaredType(List<AnimatorController> controllers, VRCExpressionParameters.ValueType type, string name)
        {
            AnimatorControllerParameterType expected = ToAnimatorType(type);
            AnimatorControllerParameterType? other = null;
            foreach (AnimatorController controller in controllers)
                foreach (AnimatorControllerParameter p in controller.parameters)
                {
                    if (p.name != name || p.type == AnimatorControllerParameterType.Trigger)
                        continue;
                    if (p.type == expected)
                        return null;
                    other = p.type;
                }
            return other;
        }

        private static AnimatorControllerParameterType ToAnimatorType(VRCExpressionParameters.ValueType type)
        {
            switch (type)
            {
                case VRCExpressionParameters.ValueType.Bool: return AnimatorControllerParameterType.Bool;
                case VRCExpressionParameters.ValueType.Int: return AnimatorControllerParameterType.Int;
                default: return AnimatorControllerParameterType.Float;
            }
        }

        // Parameters a playable layer controller declares and uses but the Expression Parameters lack, by name. Skipped:
        // VRChat built-ins, parameters the TT DBT layer reads (its Float drivers), names of Toggle Tweak cards and presets
        // (a card waiting for Apply gets its parameter then), VRCFury / MA build-time names, and names that a PhysBone or
        // Contact Receiver of the avatar sets (each player computes those, so they need no sync bits). Triggers have no type here.
        public static List<AnimatorOnlyParameter> FindAnimatorOnly(IEnumerable<AnimatorController> controllers, VRCExpressionParameters asset,
            ToggleTweakProjectData project, ISet<string> buildTimeNames, GameObject avatar = null)
        {
            var found = new Dictionary<string, AnimatorOnlyParameter>();
            if (controllers == null || asset == null)
                return new List<AnimatorOnlyParameter>();
            HashSet<string> skip = ComponentParameterNames(avatar);
            if (project != null)
            {
                if (project.toggles != null)
                    foreach (ToggleConfiguration t in project.toggles)
                        if (t != null && !string.IsNullOrEmpty(t.parameterName))
                            skip.Add(t.parameterName);
                if (project.presets != null)
                    foreach (PresetConfiguration p in project.presets)
                        if (p != null && !string.IsNullOrEmpty(p.parameterName))
                            skip.Add(p.parameterName);
            }

            foreach (AnimatorController controller in controllers.Where(c => c != null))
            {
                HashSet<string> dbt = CleanScanner.CollectReferencedParameters(controller, name => name == GameObjectToggleBuilder.DbtLayerName);
                HashSet<string> used = CleanScanner.CollectReferencedParameters(controller);
                foreach (AnimatorControllerParameter p in controller.parameters)
                {
                    if (string.IsNullOrEmpty(p.name) || p.type == AnimatorControllerParameterType.Trigger || found.ContainsKey(p.name))
                        continue;
                    if (!used.Contains(p.name) || dbt.Contains(p.name) || skip.Contains(p.name) || MenuParameterCheck.IsBuiltIn(p.name))
                        continue;
                    if (buildTimeNames != null && buildTimeNames.Contains(p.name))
                        continue;
                    if (asset.FindParameter(p.name) != null)
                        continue;
                    VRCExpressionParameters.ValueType type = p.type == AnimatorControllerParameterType.Bool ? VRCExpressionParameters.ValueType.Bool
                        : p.type == AnimatorControllerParameterType.Int ? VRCExpressionParameters.ValueType.Int : VRCExpressionParameters.ValueType.Float;
                    found[p.name] = new AnimatorOnlyParameter { name = p.name, type = type, bits = BitsOf(type), usedIn = LayersUsing(controller, p.name) };
                }
            }
            return found.Values.OrderBy(a => a.name, System.StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Sync cost of a parameter that ParameterEdit.AddParameters adds: 1 bit for a Bool, 8 for an Int or Float.
        public static int BitsOf(VRCExpressionParameters.ValueType type)
        {
            return type == VRCExpressionParameters.ValueType.Bool ? 1 : 8;
        }

        private static string LayersUsing(AnimatorController controller, string name)
        {
            var layers = new List<string>();
            foreach (AnimatorControllerLayer layer in controller.layers)
                if (CleanScanner.CollectLayerParameters(controller, layer).Contains(name))
                    layers.Add(layer.name);
            return string.Join(", ", layers.Take(3).ToArray()) + (layers.Count > 3 ? " and " + (layers.Count - 3) + " more" : "");
        }
    }
}

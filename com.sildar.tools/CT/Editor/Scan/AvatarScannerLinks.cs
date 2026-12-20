using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Links of a scan: which Toggle Tweak toggles touch a component, which components belong to
    // a Modular Avatar / VRCFury add-on, and which PhysBones Avatar Optimizer merges.
    // Everything is found by type NAME and read through SerializedObject, so Component Tweak needs no
    // reference to those packages and keeps working when their data changes. Nothing is ever written.
    internal static partial class AvatarScanner
    {
        private const string PhysBoneTypeName = "VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone";
        private const string PhysBoneColliderTypeName = "VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBoneCollider";

        private static void ApplyLinks(GameObject avatar, ScanResult result)
        {
            try { LinkToggleTweak(avatar, result); }
            catch (Exception e) { Debug.LogWarning("Component Tweak: could not read Toggle Tweak data: " + e.Message); }

            try { LinkAddons(avatar, result); }
            catch (Exception e) { Debug.LogWarning("Component Tweak: could not check add-ons: " + e.Message); }

            try { AddonFacts.Build(avatar, result); }
            catch (Exception e) { Debug.LogWarning("Component Tweak: could not read what the add-ons merge: " + e.Message); }

            try { CheckParameters(avatar, result); }
            catch (Exception e) { Debug.LogWarning("Component Tweak: could not check PhysBone parameters: " + e.Message); }
        }

        // ---------------------------------------------------------- PhysBone parameters

        // A PhysBone with Parameter "Tail" writes Tail_IsGrabbed, Tail_IsPosed, Tail_Angle, Tail_Stretch and Tail_Squish.
        internal static readonly string[] PhysBoneParameterSuffixes = { "_IsGrabbed", "_IsPosed", "_Angle", "_Stretch", "_Squish" };

        // Warns when two PhysBones share a parameter name, or when a Toggle Tweak toggle / preset or an expression parameter
        // uses a name a PhysBone writes. FX animator parameters with those names are fine: that is how animations read them.
        private static void CheckParameters(GameObject avatar, ScanResult result)
        {
            var written = new Dictionary<string, string>(); // parameter name -> PhysBone
            var prefixes = new Dictionary<string, string>();
            foreach (PhysBoneInfo pb in result.physBones)
            {
                string prefix = pb.component != null ? (pb.component.parameter ?? "").Trim() : "";
                if (prefix.Length == 0)
                    continue;
                string first;
                if (prefixes.TryGetValue(prefix, out first))
                    result.warnings.Add("PhysBones " + first + " and " + pb.DisplayName + " both use the parameter '" + prefix +
                        "'. Their values overwrite each other: give one a different name.");
                else
                    prefixes[prefix] = pb.DisplayName;
                foreach (string suffix in PhysBoneParameterSuffixes)
                    if (!written.ContainsKey(prefix + suffix))
                        written[prefix + suffix] = pb.DisplayName;
            }
            if (written.Count == 0)
                return;

            // Toggle Tweak toggles and presets of this avatar (read only, by field name).
            string avatarId = AvatarReference.ToId(avatar);
            if (!string.IsNullOrEmpty(avatarId))
                foreach (ScriptableObject asset in TtDataOf(result, avatar))
                {
                    using (var data = new SerializedObject(asset))
                    {
                        WarnTtParameters(data.FindProperty("toggles"), "toggleName", "Toggle Tweak toggle", written, result);
                        WarnTtParameters(data.FindProperty("presets"), "presetName", "Toggle Tweak preset", written, result);
                    }
                }

            // Expression parameters of the avatar.
            var descriptor = avatar.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
            if (descriptor != null && descriptor.expressionParameters != null && descriptor.expressionParameters.parameters != null)
                foreach (var p in descriptor.expressionParameters.parameters)
                {
                    string owner;
                    if (p != null && !string.IsNullOrEmpty(p.name) && written.TryGetValue(p.name, out owner))
                        result.warnings.Add("Expression parameter '" + p.name + "' has the same name as a value PhysBone " + owner +
                            " writes. Rename one of them.");
                }
        }

        private static void WarnTtParameters(SerializedProperty list, string nameField, string kind,
            Dictionary<string, string> written, ScanResult result)
        {
            if (list == null || !list.isArray)
                return;
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty item = list.GetArrayElementAtIndex(i);
                SerializedProperty parameter = item.FindPropertyRelative("parameterName");
                SerializedProperty name = item.FindPropertyRelative(nameField);
                string value = parameter != null ? (parameter.stringValue ?? "").Trim() : "";
                string owner;
                if (value.Length > 0 && written.TryGetValue(value, out owner))
                    result.warnings.Add(kind + " '" + (name != null ? name.stringValue : "?") + "' uses the parameter '" + value +
                        "', which PhysBone " + owner + " also writes. Rename one of them.");
            }
        }

        // ---------------------------------------------------------- Toggle Tweak

        // The Toggle Tweak data assets of this avatar (Toggle Tweak's own lookup by avatarGlobalId), found once per scan.
        private static List<ScriptableObject> TtDataOf(ScanResult result, GameObject avatar)
        {
            if (result.ttData == null)
                result.ttData = ToggleAssetManager.FindDataFor<Sildar.ToggleTweak.ToggleTweakProjectData>(avatar)
                    .ConvertAll(d => (ScriptableObject)d);
            return result.ttData;
        }

        private static void LinkToggleTweak(GameObject avatar, ScanResult result)
        {
            string avatarId = AvatarReference.ToId(avatar);
            if (string.IsNullOrEmpty(avatarId))
                return;

            var physByPath = new Dictionary<string, List<PhysBoneInfo>>();
            foreach (PhysBoneInfo pb in result.physBones)
            {
                List<PhysBoneInfo> list;
                if (!physByPath.TryGetValue(pb.objectPath, out list))
                    physByPath[pb.objectPath] = list = new List<PhysBoneInfo>();
                list.Add(pb);
            }
            var colByPath = new Dictionary<string, List<ColliderInfo>>();
            foreach (ColliderInfo c in result.colliders)
            {
                List<ColliderInfo> list;
                if (!colByPath.TryGetValue(c.objectPath, out list))
                    colByPath[c.objectPath] = list = new List<ColliderInfo>();
                list.Add(c);
            }

            foreach (ScriptableObject asset in TtDataOf(result, avatar))
            {
                using (var data = new SerializedObject(asset))
                {
                    SerializedProperty toggles = data.FindProperty("toggles");
                    if (toggles == null || !toggles.isArray)
                        continue;
                    for (int i = 0; i < toggles.arraySize; i++)
                    {
                        SerializedProperty toggle = toggles.GetArrayElementAtIndex(i);
                        SerializedProperty nameProp = toggle.FindPropertyRelative("toggleName");
                        SerializedProperty actions = toggle.FindPropertyRelative("actions");
                        if (nameProp == null || actions == null || !actions.isArray)
                            continue;
                        string toggleName = nameProp.stringValue;
                        for (int j = 0; j < actions.arraySize; j++)
                        {
                            SerializedProperty action = actions.GetArrayElementAtIndex(j);
                            SerializedProperty type = action.FindPropertyRelative("actionType");
                            SerializedProperty path = action.FindPropertyRelative("targetPath");
                            if (type == null || path == null)
                                continue;
                            // The enum's own value (not its place in the list), compared with Toggle Tweak's names.
                            int actionType = type.intValue;
                            string target = path.stringValue ?? "";

                            if (actionType == (int)Sildar.ToggleTweak.ToggleActionType.Component)
                            {
                                // Component action: a PhysBone or collider switched on and off.
                                SerializedProperty ct = action.FindPropertyRelative("componentType");
                                string componentType = ct != null ? ct.stringValue : "";
                                if (componentType == PhysBoneTypeName && physByPath.ContainsKey(target))
                                    foreach (PhysBoneInfo pb in physByPath[target])
                                        AddUnique(pb.ttUsers, toggleName);
                                else if (componentType == PhysBoneColliderTypeName && colByPath.ContainsKey(target))
                                    foreach (ColliderInfo c in colByPath[target])
                                        AddUnique(c.ttUsers, toggleName);
                            }
                            else if (actionType == (int)Sildar.ToggleTweak.ToggleActionType.GameObject && target.Length > 0)
                            {
                                // GameObject action on the object or one of its parents: the toggle hides it too.
                                string label = toggleName + " (hides object)";
                                foreach (PhysBoneInfo pb in result.physBones)
                                    if (IsSameOrChildPath(pb.objectPath, target))
                                        AddUnique(pb.ttUsers, label);
                                foreach (ColliderInfo c in result.colliders)
                                    if (IsSameOrChildPath(c.objectPath, target))
                                        AddUnique(c.ttUsers, label);
                            }
                        }
                    }
                }
            }
        }

        private static bool IsSameOrChildPath(string objectPath, string targetPath)
        {
            return objectPath == targetPath || objectPath.StartsWith(targetPath + "/", StringComparison.Ordinal);
        }

        private static void AddUnique(List<string> list, string text)
        {
            if (!list.Contains(text))
                list.Add(text);
        }

        // ----------------------------------------------------- add-ons and AAO

        private static void LinkAddons(GameObject avatar, ScanResult result)
        {
            // Transforms that hold an add-on component (any Modular Avatar component, or a VRCFury Armature Link).
            var addonAt = new Dictionary<Transform, string>();
            var mergeSets = new List<SerializedObject>();
            try
            {
                foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null)
                        continue;
                    string full = mb.GetType().FullName ?? "";

                    // A known add-on with its own script on its root (MangoJelly Butt): the whole object is the add-on.
                    string known = KnownAddonLabel(full);
                    if (known != null)
                    {
                        if (mb.transform != avatar.transform)
                            addonAt[mb.transform] = known;
                        continue;
                    }

                    // Any MA component below the root marks an MA prefab (Merge Armature, Bone Proxy, Merge Animator, ...):
                    // its PhysBones and colliders belong to the prefab and are shown but never changed.
                    if (full.StartsWith("nadena.dev.modular_avatar.", StringComparison.Ordinal))
                    {
                        if (mb.transform != avatar.transform)
                            addonAt[mb.transform] = "add-on (MA)";
                    }
                    else if (full == "VF.Model.VRCFury")
                    {
                        // Only an Armature Link makes a VRCFury prefab an add-on. Other features (Toggle, Move Menu Item...) do not.
                        if (mb.transform != avatar.transform && !addonAt.ContainsKey(mb.transform))
                        {
                            using (var so = new SerializedObject(mb))
                            {
                                SerializedProperty content = so.FindProperty("content");
                                if (content != null && content.propertyType == SerializedPropertyType.ManagedReference
                                    && (content.managedReferenceFullTypename ?? "").Contains("ArmatureLink"))
                                    addonAt[mb.transform] = "add-on (VRCFury)";
                            }
                        }
                    }
                    else if (full == "Anatawa12.AvatarOptimizer.MergePhysBone")
                    {
                        mergeSets.Add(new SerializedObject(mb));
                    }
                    else if (full == "Anatawa12.AvatarOptimizer.TraceAndOptimize")
                    {
                        using (var so = new SerializedObject(mb))
                        {
                            SerializedProperty optimize = so.FindProperty("optimizePhysBone");
                            if (optimize != null && optimize.propertyType == SerializedPropertyType.Boolean && optimize.boolValue)
                                result.aaoTrace = true;
                        }
                    }
                }

                if (addonAt.Count > 0)
                {
                    foreach (PhysBoneInfo pb in result.physBones)
                    {
                        string label = AddonAbove(pb.component.transform, avatar, addonAt);
                        if (label != null)
                        {
                            pb.isAddon = true;
                            pb.addonLabel = label;
                            pb.addonName = TopUnderAvatar(pb.component.transform, avatar);
                        }
                    }
                    foreach (ColliderInfo c in result.colliders)
                    {
                        string label = AddonAbove(c.component.transform, avatar, addonAt);
                        if (label != null)
                        {
                            c.isAddon = true;
                            c.addonLabel = label;
                            c.addonName = TopUnderAvatar(c.component.transform, avatar);
                        }
                    }
                }

                // AAO Merge PhysBone: the PhysBones in its "componentsSet". If the layout is unknown, label nothing.
                foreach (SerializedObject so in mergeSets)
                {
                    foreach (VRCPhysBoneBase merged in ReadMergeSet(so))
                        foreach (PhysBoneInfo pb in result.physBones)
                            if (pb.component == merged)
                            {
                                pb.aaoMerged = true;
                                if (pb.addonLabel == null)
                                    pb.addonLabel = "AAO: Merge PhysBone";
                            }
                }
            }
            finally
            {
                foreach (SerializedObject so in mergeSets)
                    so.Dispose();
            }
        }

        // Add-ons that hold their own script on their root instead of an MA / VRCFury marker there (type full name -> label).
        // MangoJelly Butt: its MA Merge Armature sits only on its "Armature" child, so its PhysBones under "Physbones" were
        // taken for the avatar's own (Sildar, 2026-11-28). Also read by SafetyChecks.ReadAddons.
        private static readonly Dictionary<string, string> KnownAddons = new Dictionary<string, string>
        {
            { "MangoJellyButt", "add-on (MangoJelly)" },
        };

        // The label of a known add-on script, or null.
        internal static string KnownAddonLabel(string fullTypeName)
        {
            string label;
            return fullTypeName != null && KnownAddons.TryGetValue(fullTypeName, out label) ? label : null;
        }

        // The name of the direct child of the avatar root that holds t (the prefab that was put on the avatar).
        internal static string TopUnderAvatar(Transform t, GameObject avatar)
        {
            while (t != null && t.parent != null && t.parent != avatar.transform)
                t = t.parent;
            return t != null ? t.name : null;
        }

        // The label of the closest add-on component on the object or a parent (the avatar root itself is not checked).
        private static string AddonAbove(Transform t, GameObject avatar, Dictionary<Transform, string> addonAt)
        {
            while (t != null && t != avatar.transform)
            {
                string label;
                if (addonAt.TryGetValue(t, out label))
                    return label;
                t = t.parent;
            }
            return null;
        }

        // Reads the PhysBones of an AAO Merge PhysBone component: componentsSet.mainSet plus the additions of the prefab layers.
        private static List<VRCPhysBoneBase> ReadMergeSet(SerializedObject so)
        {
            var list = new List<VRCPhysBoneBase>();
            try
            {
                SerializedProperty main = so.FindProperty("componentsSet.mainSet");
                if (main != null && main.isArray)
                    for (int i = 0; i < main.arraySize; i++)
                    {
                        var pb = main.GetArrayElementAtIndex(i).objectReferenceValue as VRCPhysBoneBase;
                        if (pb != null)
                            list.Add(pb);
                    }
                SerializedProperty layers = so.FindProperty("componentsSet.prefabLayers");
                if (layers != null && layers.isArray)
                    for (int i = 0; i < layers.arraySize; i++)
                    {
                        SerializedProperty additions = layers.GetArrayElementAtIndex(i).FindPropertyRelative("additions");
                        if (additions != null && additions.isArray)
                            for (int j = 0; j < additions.arraySize; j++)
                            {
                                var pb = additions.GetArrayElementAtIndex(j).objectReferenceValue as VRCPhysBoneBase;
                                if (pb != null)
                                    list.Add(pb);
                            }
                    }
            }
            catch (Exception)
            {
            }
            return list;
        }
    }
}

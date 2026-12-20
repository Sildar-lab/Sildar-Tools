using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Sildar.ToggleTweak.Editor.ExternalProps;

namespace Sildar.ToggleTweak.Editor
{
    // A toggle that VRCFury or Modular Avatar adds when the avatar is built. Toggle Tweak only reads it (never changes it).
    internal sealed class ExternalToggle
    {
        public string source;          // "VRCFury" or "MA"
        public Component component;    // the VRCFury / MA Menu Item component
        public string menuPath;        // "Lighting/Lighting Add" (VRCFury) or the Menu Item's name
        public bool slider;
        public string parameter = "";  // a fixed parameter name, or "" when the tool makes its own
        public string addOn;           // the add-on prefab it comes from (ExternalToggles.AddOnName), or null
        // Set for a VRCFury Full Controller menu (a whole menu with its own FX, not one toggle).
        public VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu fullMenu;
        // What it changes, as keys: "go|path", "bs|path|shape", "mat|path|property", "swap|path|slot" (path "*" = every renderer).
        public readonly List<string> targets = new List<string>();
        public readonly List<string> targetLabels = new List<string>();

        public string Name
        {
            get
            {
                if (string.IsNullOrEmpty(menuPath))
                    return component != null ? component.gameObject.name : "?";
                int slash = menuPath.LastIndexOf('/');
                return slash >= 0 ? menuPath.Substring(slash + 1) : menuPath;
            }
        }
    }

    // One overlap between a Toggle Tweak toggle and an external toggle.
    internal sealed class ExternalConflict
    {
        public ToggleConfiguration toggle;
        public ExternalToggle external;
        public string text;
    }

    // Finds the toggles that VRCFury and Modular Avatar add at build time, and where they overlap with Toggle Tweak.
    // Read only: the components are read by type name through SerializedObject, so there is no dependency on either tool.
    internal static class ExternalToggles
    {

        // The add-on a component belongs to: the name of the nearest prefab instance above it when that is a prefab dropped
        // onto the avatar (Lighting Sliders, Avatar Limb Scaling, GoGo Loco), not the avatar itself. Null for the avatar's own parts.
        // An add-on keeps working only through VRCFury / MA, so it should not be imported (dcain, 2026-11-10).
        public static string AddOnName(Component component, GameObject avatar)
        {
            if (component == null || avatar == null)
                return null;
            GameObject root = PrefabUtility.GetNearestPrefabInstanceRoot(component.gameObject);
            if (root == null || root == avatar || !root.transform.IsChildOf(avatar.transform))
                return null;
            return root.name;
        }

        public static List<ExternalToggle> Find(GameObject avatar)
        {
            var result = new List<ExternalToggle>();
            if (avatar == null)
                return result;
            foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null)
                    continue;
                string full = mb.GetType().FullName ?? "";
                try
                {
                    if (full == VrcFuryType)
                        ReadVrcFury(mb, avatar, result);
                    else if (full == MaPrefix + "ModularAvatarMenuItem")
                        ReadMaMenuItem(mb, avatar, result);
                    else if (full == MaPrefix + "ModularAvatarMenuInstaller")
                        ReadMaInstaller(mb, result);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Toggle Tweak: could not read " + full + " on '" + mb.gameObject.name + "': " + e.Message);
                }
            }
            foreach (ExternalToggle t in result)
                t.addOn = AddOnName(t.component, avatar);
            return result;
        }

        // The parameter names that MA Parameters components declare (for name clashes).
        public static List<KeyValuePair<string, Component>> MaParameterNames(GameObject avatar)
        {
            var names = new List<KeyValuePair<string, Component>>();
            if (avatar == null)
                return names;
            foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb.GetType().FullName != MaPrefix + "ModularAvatarParameters")
                    continue;
                using (var so = new SerializedObject(mb))
                {
                    SerializedProperty list = so.FindProperty("parameters");
                    if (list == null || !list.isArray)
                        continue;
                    for (int i = 0; i < list.arraySize; i++)
                    {
                        SerializedProperty p = list.GetArrayElementAtIndex(i);
                        if (Bool(p, "isPrefix") || Bool(p, "internalParameter"))
                            continue;
                        string remap = Str(p, "remapTo");
                        string name = remap.Length > 0 ? remap : Str(p, "nameOrPrefix");
                        if (name.Length > 0)
                            names.Add(new KeyValuePair<string, Component>(name, mb));
                    }
                }
            }
            return names;
        }

        // ------------------------------------------------------------ VRCFury

        // A VRCFury Full Controller (a prop, ...) merges its own FX and menu at build. One read-only entry per menu:
        // menuPath = the prefix it is added under (or the menu name), fullMenu = the menu asset. No targets (its FX is its own).
        private static void ReadFullControllerMenus(MonoBehaviour mb, SerializedProperty content, List<ExternalToggle> result)
        {
            SerializedProperty menus = content.FindPropertyRelative("menus");
            if (menus == null || !menus.isArray)
                return;
            for (int i = 0; i < menus.arraySize; i++)
            {
                SerializedProperty entry = menus.GetArrayElementAtIndex(i);
                SerializedProperty objRef = entry.FindPropertyRelative("menu.objRef");
                var menu = objRef != null && objRef.propertyType == SerializedPropertyType.ObjectReference
                    ? objRef.objectReferenceValue as VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu : null;
                if (menu == null)
                    continue;
                string prefix = Str(entry, "prefix").Trim('/');
                result.Add(new ExternalToggle
                {
                    source = "VRCFury",
                    component = mb,
                    menuPath = prefix.Length > 0 ? prefix : menu.name,
                    fullMenu = menu
                });
            }
        }

        private static void ReadVrcFury(MonoBehaviour mb, GameObject avatar, List<ExternalToggle> result)
        {
            using (var so = new SerializedObject(mb))
            {
                SerializedProperty content = so.FindProperty("content");
                if (content == null || content.propertyType != SerializedPropertyType.ManagedReference)
                    return;
                if ((content.managedReferenceFullTypename ?? "").EndsWith(".FullController", StringComparison.Ordinal))
                {
                    ReadFullControllerMenus(mb, content, result);
                    return;
                }
                if (!(content.managedReferenceFullTypename ?? "").EndsWith(".Toggle", StringComparison.Ordinal))
                    return;
                var t = new ExternalToggle
                {
                    source = "VRCFury",
                    component = mb,
                    menuPath = Str(content, "name"),
                    slider = Bool(content, "slider"),
                    parameter = Bool(content, "useGlobalParam") ? Str(content, "globalParam") : ""
                };
                foreach (string stateName in new[] { "state", "localState" })
                {
                    SerializedProperty actions = content.FindPropertyRelative(stateName + ".actions");
                    if (actions == null || !actions.isArray)
                        continue;
                    for (int i = 0; i < actions.arraySize; i++)
                        ReadVrcFuryAction(actions.GetArrayElementAtIndex(i), mb, avatar, t);
                }
                result.Add(t);
            }
        }

        private static void ReadVrcFuryAction(SerializedProperty a, MonoBehaviour owner, GameObject avatar, ExternalToggle t)
        {
            string type = a.managedReferenceFullTypename ?? "";
            type = type.Substring(type.LastIndexOf('.') + 1);
            switch (type)
            {
                case "ObjectToggleAction":
                {
                    var go = Obj(a, "obj") as GameObject;
                    if (go != null)
                        Add(t, "go|" + AvatarDescriptorUtility.PathOf(go.transform, avatar), go.name + " (on/off)");
                    break;
                }
                case "BlendShapeAction":
                {
                    string shape = Str(a, "blendShape");
                    var r = Obj(a, "renderer") as Renderer;
                    bool all = Bool(a, "allRenderers") || r == null;
                    if (shape.Length > 0)
                        Add(t, "bs|" + (all ? "*" : AvatarDescriptorUtility.PathOf(r.transform, avatar)) + "|" + shape, (all ? "every mesh" : r.name) + ": " + shape);
                    break;
                }
                case "MaterialPropertyAction":
                {
                    string prop = Str(a, "propertyName");
                    var r = Obj(a, "renderer") as Renderer;
                    bool all = Bool(a, "affectAllMeshes") || r == null;
                    if (prop.Length > 0)
                        Add(t, "mat|" + (all ? "*" : AvatarDescriptorUtility.PathOf(r.transform, avatar)) + "|" + prop, (all ? "every mesh" : r.name) + ": " + prop);
                    break;
                }
                case "MaterialAction":
                {
                    var r = Obj(a, "renderer") as Renderer;
                    if (r != null)
                        Add(t, "swap|" + AvatarDescriptorUtility.PathOf(r.transform, avatar) + "|" + Int(a, "materialIndex"), r.name + ": material slot " + Int(a, "materialIndex"));
                    break;
                }
                default:
                {
                    // An animation clip (AnimationClipAction and others): the bindings of every clip inside the action.
                    foreach (AnimationClip clip in ClipsIn(a))
                        foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
                            AddBinding(t, b.path, b.type, b.propertyName, owner, avatar);
                    break;
                }
            }
        }

        // ------------------------------------------------------------ Modular Avatar

        private static void ReadMaMenuItem(MonoBehaviour mb, GameObject avatar, List<ExternalToggle> result)
        {
            using (var so = new SerializedObject(mb))
            {
                SerializedProperty control = so.FindProperty("Control");
                if (control == null)
                    return;
                SerializedProperty typeProp = control.FindPropertyRelative("type");
                string type = typeProp != null && typeProp.propertyType == SerializedPropertyType.Enum ? typeProp.enumNames[typeProp.enumValueIndex] : "";
                if (type == "SubMenu")
                {
                    ReadMaSubMenu(mb, so, control, result);
                    return;
                }
                if (type != "Toggle" && type != "Button" && type != "RadialPuppet")
                    return;
                SerializedProperty labelProp = so.FindProperty("label");
                string name = labelProp != null && labelProp.propertyType == SerializedPropertyType.String && labelProp.stringValue.Length > 0
                    ? labelProp.stringValue : mb.gameObject.name;
                var t = new ExternalToggle
                {
                    source = "MA",
                    component = mb,
                    menuPath = name,
                    slider = type == "RadialPuppet",
                    parameter = Str(control, "parameter.name")
                };
                // The reactive components that follow this menu item: on its object and the objects below it.
                foreach (MonoBehaviour r in mb.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (r == null)
                        continue;
                    string full = r.GetType().FullName ?? "";
                    if (full == MaPrefix + "ModularAvatarObjectToggle")
                        ReadMaObjects(r, "m_objects", avatar, t, false);
                    else if (full == MaPrefix + "ModularAvatarShapeChanger")
                        ReadMaShapes(r, avatar, t);
                    else if (full == MaPrefix + "ModularAvatarMaterialSetter")
                        ReadMaObjects(r, "m_objects", avatar, t, true);
                }
                result.Add(t);
            }
        }

        // An MA Menu Installer adds a whole menu under another menu (null target = the root). One read-only entry, like a Full Controller.
        private static void ReadMaInstaller(MonoBehaviour mb, List<ExternalToggle> result)
        {
            using (var so = new SerializedObject(mb))
            {
                SerializedProperty menuProp = so.FindProperty("menuToAppend");
                var menu = menuProp != null && menuProp.propertyType == SerializedPropertyType.ObjectReference
                    ? menuProp.objectReferenceValue as VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu : null;
                if (menu == null)
                    return;
                SerializedProperty targetProp = so.FindProperty("installTargetMenu");
                var target = targetProp != null && targetProp.propertyType == SerializedPropertyType.ObjectReference
                    ? targetProp.objectReferenceValue as VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu : null;
                result.Add(new ExternalToggle { source = "MA", component = mb, menuPath = target != null ? target.name : "Root", fullMenu = menu });
            }
        }

        // An MA Menu Item of type SubMenu whose source is a menu asset (a Children source: its child items are read on their own).
        private static void ReadMaSubMenu(MonoBehaviour mb, SerializedObject so, SerializedProperty control, List<ExternalToggle> result)
        {
            SerializedProperty source = so.FindProperty("MenuSource");
            if (source == null || source.propertyType != SerializedPropertyType.Enum ||
                source.enumValueIndex < 0 || source.enumValueIndex >= source.enumNames.Length || source.enumNames[source.enumValueIndex] != "MenuAsset")
                return;
            var menu = Obj(control, "subMenu") as VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu;
            if (menu == null)
                return;
            SerializedProperty labelProp = so.FindProperty("label");
            string name = labelProp != null && labelProp.propertyType == SerializedPropertyType.String && labelProp.stringValue.Length > 0
                ? labelProp.stringValue : mb.gameObject.name;
            result.Add(new ExternalToggle { source = "MA", component = mb, menuPath = name, fullMenu = menu });
        }

        private static void ReadMaObjects(MonoBehaviour r, string listName, GameObject avatar, ExternalToggle t, bool materials)
        {
            using (var so = new SerializedObject(r))
            {
                SerializedProperty list = so.FindProperty(listName);
                if (list == null || !list.isArray)
                    return;
                for (int i = 0; i < list.arraySize; i++)
                {
                    SerializedProperty e = list.GetArrayElementAtIndex(i);
                    string path = MaPath(e.FindPropertyRelative("Object"), avatar);
                    if (path.Length == 0)
                        continue;
                    if (materials)
                        Add(t, "swap|" + path + "|" + Int(e, "MaterialIndex"), path + ": material slot " + Int(e, "MaterialIndex"));
                    else
                        Add(t, "go|" + path, path + " (on/off)");
                }
            }
        }

        private static void ReadMaShapes(MonoBehaviour r, GameObject avatar, ExternalToggle t)
        {
            using (var so = new SerializedObject(r))
            {
                SerializedProperty list = so.FindProperty("m_shapes");
                if (list == null || !list.isArray)
                    return;
                for (int i = 0; i < list.arraySize; i++)
                {
                    SerializedProperty e = list.GetArrayElementAtIndex(i);
                    string path = MaPath(e.FindPropertyRelative("Object"), avatar);
                    string shape = Str(e, "ShapeName");
                    if (path.Length > 0 && shape.Length > 0)
                        Add(t, "bs|" + path + "|" + shape, path + ": " + shape);
                }
            }
        }

        // An AvatarObjectReference: the target object if set, else its path (relative to the avatar root).
        private static string MaPath(SerializedProperty reference, GameObject avatar)
        {
            if (reference == null)
                return "";
            var target = Obj(reference, "targetObject") as GameObject;
            if (target != null)
                return AvatarDescriptorUtility.PathOf(target.transform, avatar);
            return Str(reference, "referencePath");
        }

        // ------------------------------------------------------------ conflicts

        // The Toggle Tweak toggles that change the same thing as an external toggle, or use the same parameter name.
        public static List<ExternalConflict> FindConflicts(ToggleTweakProjectData project, List<ExternalToggle> externals,
                                                            List<KeyValuePair<string, Component>> maParameters)
        {
            var conflicts = new List<ExternalConflict>();
            if (project == null || externals == null)
                return conflicts;
            foreach (ToggleConfiguration toggle in project.toggles)
            {
                if (toggle == null || toggle.actions == null)
                    continue;
                List<string> mine = toggle.actions.Where(a => a != null).Select(KeyOf).Where(k => k != null).Distinct().ToList();
                foreach (ExternalToggle ext in externals)
                {
                    var same = new List<string>();
                    for (int i = 0; i < ext.targets.Count; i++)
                        if (mine.Any(k => Overlaps(k, ext.targets[i])))
                            same.Add(ext.targetLabels[i]);
                    if (same.Count > 0)
                        conflicts.Add(new ExternalConflict
                        {
                            toggle = toggle,
                            external = ext,
                            text = "'" + toggle.toggleName + "' and " + ext.source + " '" + ext.Name + "' both change " +
                                   string.Join(", ", same.Distinct().Take(3).ToArray()) + (same.Distinct().Count() > 3 ? " ..." : "") +
                                   ". They fight: the layer that runs last wins."
                        });
                    if (!string.IsNullOrEmpty(toggle.parameterName) && ext.parameter == toggle.parameterName)
                        conflicts.Add(new ExternalConflict
                        {
                            toggle = toggle,
                            external = ext,
                            text = "'" + toggle.toggleName + "' and " + ext.source + " '" + ext.Name + "' use the same parameter '" + ext.parameter + "'."
                        });
                }
                if (maParameters != null && !string.IsNullOrEmpty(toggle.parameterName))
                    foreach (KeyValuePair<string, Component> p in maParameters)
                        if (p.Key == toggle.parameterName)
                            conflicts.Add(new ExternalConflict
                            {
                                toggle = toggle,
                                text = "'" + toggle.toggleName + "' uses the parameter '" + p.Key + "', which MA Parameters on '" + p.Value.gameObject.name + "' also adds."
                            });
            }
            return conflicts;
        }

        // The key of a Toggle Tweak action (same form as the external keys), or null for kinds that are not compared.
        private static string KeyOf(ToggleAction a)
        {
            switch (a.actionType)
            {
                case ToggleActionType.GameObject: return "go|" + a.targetPath;
                case ToggleActionType.BlendShape: return string.IsNullOrEmpty(a.blendShapeName) ? null : "bs|" + a.targetPath + "|" + a.blendShapeName;
                case ToggleActionType.MaterialProperty: return string.IsNullOrEmpty(a.materialProperty) ? null : "mat|" + a.targetPath + "|" + a.materialProperty;
                case ToggleActionType.MaterialSwap: return "swap|" + a.targetPath + "|" + a.materialSlot;
                default: return null;
            }
        }

        // Same kind, same path (or "every renderer") and same name. A Toggle Tweak material property may carry a rename suffix
        // ("_Color_Body") or a part (".x"): it still counts as the same property.
        private static bool Overlaps(string mine, string theirs)
        {
            string[] m = mine.Split('|');
            string[] t = theirs.Split('|');
            if (m.Length != t.Length || m[0] != t[0])
                return false;
            if (m.Length > 1 && t[1] != "*" && m[1] != t[1])
                return false;
            if (m.Length < 3)
                return true;
            if (m[0] != "mat")
                return m[2] == t[2];
            string mineBase = MaterialPropertyName.Base(m[2]);
            string theirBase = MaterialPropertyName.Base(t[2]);
            return mineBase == theirBase || mineBase.StartsWith(theirBase + "_", StringComparison.Ordinal);
        }

        // ------------------------------------------------------------ small helpers

        private static void AddBinding(ExternalToggle t, string path, Type type, string property, Component owner, GameObject avatar)
        {
            // VRCFury clips may be written relative to the avatar root or to the object that holds the component.
            string ownerPath = AvatarDescriptorUtility.PathOf(owner.transform, avatar);
            string full = path;
            if (avatar.transform.Find(path) == null && ownerPath.Length > 0 && owner.transform.Find(path) != null)
                full = ownerPath + "/" + path;
            if (type == typeof(GameObject) && property == "m_IsActive")
                Add(t, "go|" + full, full + " (on/off)");
            else if (property.StartsWith("blendShape.", StringComparison.Ordinal))
                Add(t, "bs|" + full + "|" + property.Substring("blendShape.".Length), full + ": " + property.Substring("blendShape.".Length));
            else if (property.StartsWith("material.", StringComparison.Ordinal))
                Add(t, "mat|" + full + "|" + property.Substring("material.".Length), full + ": " + property.Substring("material.".Length));
        }

        private static void Add(ExternalToggle t, string key, string label)
        {
            if (t.targets.Contains(key))
                return;
            t.targets.Add(key);
            t.targetLabels.Add(label);
        }
    }
}

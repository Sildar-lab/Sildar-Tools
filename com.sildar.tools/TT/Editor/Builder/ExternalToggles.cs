using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDKBase;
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

    // Finds the toggles that VRCFury and Modular Avatar add at build time, where they overlap with Toggle Tweak, and the
    // controllers and parameter names a VRCFury Full Controller brings. Read only: the components are read by type name
    // through SerializedObject, so there is no dependency on either tool.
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
        private static void ReadFullControllerMenus(MonoBehaviour mb, SerializedProperty full, List<ExternalToggle> result)
        {
            SerializedProperty menus = full.FindPropertyRelative("menus");
            for (int i = 0; menus != null && menus.isArray && i < menus.arraySize; i++)
            {
                SerializedProperty entry = menus.GetArrayElementAtIndex(i);
                AddFullControllerMenu(mb, entry.FindPropertyRelative("menu"), Str(entry, "prefix"), result);
            }
            // The oldest format: one menu, its place in "submenu".
            AddFullControllerMenu(mb, full.FindPropertyRelative("menu"), Str(full, "submenu"), result);
        }

        private static void AddFullControllerMenu(MonoBehaviour mb, SerializedProperty entry, string prefix, List<ExternalToggle> result)
        {
            var menu = entry != null ? FuryAsset(entry) as VRCExpressionsMenu : null;
            if (menu == null)
                return;
            prefix = prefix.Trim('/');
            result.Add(new ExternalToggle
            {
                source = "VRCFury",
                component = mb,
                menuPath = prefix.Length > 0 ? prefix : menu.name,
                fullMenu = menu
            });
        }

        // The controllers that the Full Controllers on the avatar merge at build (any playable layer). Read only.
        public static List<AnimatorController> FullControllerAnimators(GameObject avatar)
        {
            var result = new List<AnimatorController>();
            foreach (MonoBehaviour mb in avatar != null ? avatar.GetComponentsInChildren<MonoBehaviour>(true) : new MonoBehaviour[0])
            {
                if (mb == null || mb.GetType().FullName != VrcFuryType)
                    continue;
                foreach (UnityEngine.Object o in FullControllerAssets(mb, "controllers", "controller"))
                {
                    var over = o as AnimatorOverrideController;
                    var controller = (over != null ? over.runtimeAnimatorController : o) as AnimatorController;
                    if (controller != null && !result.Contains(controller))
                        result.Add(controller);
                }
            }
            return result;
        }

        // The parameter names a VRCFury Full Controller brings or writes: those in its parameter files and those in the
        // Parameter Drivers of its controllers (with the source of a Copy). Read only.
        public static HashSet<string> FullControllerParameterNames(GameObject avatar)
        {
            var names = new HashSet<string>();
            if (avatar == null)
                return names;
            foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb.GetType().FullName != VrcFuryType)
                    continue;
                foreach (var file in FullControllerAssets(mb, "prms", "parameters").OfType<VRCExpressionParameters>())
                    foreach (VRCExpressionParameters.Parameter p in file.parameters ?? new VRCExpressionParameters.Parameter[0])
                        if (p != null && !string.IsNullOrEmpty(p.name))
                            names.Add(p.name);
            }
            foreach (AnimatorController controller in FullControllerAnimators(avatar))
                foreach (var driver in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(controller)).OfType<VRC_AvatarParameterDriver>())
                    foreach (VRC_AvatarParameterDriver.Parameter p in driver.parameters)
                    {
                        if (!string.IsNullOrEmpty(p.name))
                            names.Add(p.name);
                        if (p.type == VRC_AvatarParameterDriver.ChangeType.Copy && !string.IsNullOrEmpty(p.source))
                            names.Add(p.source);
                    }
            return names;
        }

        // A VRCFury component whose content can not be told (another version), or a Full Controller entry that names an asset
        // which is not there: what it adds at build is unknown.
        public static bool HasUnreadableFury(GameObject avatar)
        {
            foreach (MonoBehaviour mb in avatar != null ? avatar.GetComponentsInChildren<MonoBehaviour>(true) : new MonoBehaviour[0])
            {
                if (mb == null || mb.GetType().FullName != VrcFuryType)
                    continue;
                using (var so = new SerializedObject(mb))
                {
                    List<SerializedProperty> features = Features(so);
                    if (features.Count == 0 || features.Any(f => string.IsNullOrEmpty(f.managedReferenceFullTypename)))
                        return true;
                    foreach (SerializedProperty full in features.Where(IsFullController))
                        foreach (string[] pair in new[] { new[] { "controllers", "controller" }, new[] { "prms", "parameters" }, new[] { "menus", "menu" } })
                        {
                            foreach (SerializedProperty entry in Entries(full, pair[0], pair[1]))
                                if (Str(entry, "id").Length > 0 && FuryAsset(entry) == null)
                                    return true;
                        }
                }
            }
            return false;
        }

        // The features of a VRCFury component: the one in "content", or those in the "config.features" list of the old format.
        private static List<SerializedProperty> Features(SerializedObject so)
        {
            var result = new List<SerializedProperty>();
            SerializedProperty content = so.FindProperty("content");
            if (content != null && content.propertyType == SerializedPropertyType.ManagedReference &&
                !string.IsNullOrEmpty(content.managedReferenceFullTypename))
            {
                result.Add(content);
                return result;
            }
            SerializedProperty old = so.FindProperty("config.features");
            for (int i = 0; old != null && old.isArray && i < old.arraySize; i++)
                if (old.GetArrayElementAtIndex(i).propertyType == SerializedPropertyType.ManagedReference)
                    result.Add(old.GetArrayElementAtIndex(i));
            return result;
        }

        private static bool IsFullController(SerializedProperty feature)
        {
            return (feature.managedReferenceFullTypename ?? "").EndsWith(".FullController", StringComparison.Ordinal);
        }

        // The asset entries of a Full Controller: those in its list, and the single field of the oldest format.
        private static IEnumerable<SerializedProperty> Entries(SerializedProperty full, string listName, string reference)
        {
            SerializedProperty list = full.FindPropertyRelative(listName);
            for (int i = 0; list != null && list.isArray && i < list.arraySize; i++)
            {
                SerializedProperty entry = list.GetArrayElementAtIndex(i).FindPropertyRelative(reference);
                if (entry != null)
                    yield return entry;
            }
            SerializedProperty single = full.FindPropertyRelative(reference);
            if (single != null)
                yield return single;
        }

        // The asset of one entry: its object, else the one its id names ("guid|path"), as VRCFury reads it.
        private static UnityEngine.Object FuryAsset(SerializedProperty entry)
        {
            UnityEngine.Object asset = Obj(entry, "objRef");
            string id = Str(entry, "id");
            if (asset != null || id.Length == 0)
                return asset;
            int bar = id.IndexOf('|');
            string path = AssetDatabase.GUIDToAssetPath((bar < 0 ? id : id.Substring(0, bar)).Split(':')[0]);
            if (string.IsNullOrEmpty(path) && bar >= 0)
                path = id.Substring(bar + 1);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadMainAssetAtPath(path);
        }

        // The assets the Full Controllers of a component list under one of their lists; empty for any other VRCFury component.
        private static List<UnityEngine.Object> FullControllerAssets(MonoBehaviour mb, string listName, string reference)
        {
            var assets = new List<UnityEngine.Object>();
            using (var so = new SerializedObject(mb))
            {
                foreach (SerializedProperty full in Features(so).Where(IsFullController))
                    foreach (SerializedProperty entry in Entries(full, listName, reference))
                    {
                        UnityEngine.Object asset = FuryAsset(entry);
                        if (asset != null)
                            assets.Add(asset);
                    }
            }
            return assets;
        }

        private static void ReadVrcFury(MonoBehaviour mb, GameObject avatar, List<ExternalToggle> result)
        {
            using (var so = new SerializedObject(mb))
            {
                // One feature in the current format; old prefabs can hold several in one component.
                foreach (SerializedProperty feature in Features(so))
                {
                    if (IsFullController(feature))
                        ReadFullControllerMenus(mb, feature, result);
                    else if ((feature.managedReferenceFullTypename ?? "").EndsWith(".Toggle", StringComparison.Ordinal))
                        result.Add(ReadVrcFuryToggle(mb, feature, avatar));
                }
            }
        }

        private static ExternalToggle ReadVrcFuryToggle(MonoBehaviour mb, SerializedProperty feature, GameObject avatar)
        {
            var t = new ExternalToggle
            {
                source = "VRCFury",
                component = mb,
                menuPath = Str(feature, "name"),
                slider = Bool(feature, "slider"),
                parameter = Bool(feature, "useGlobalParam") ? Str(feature, "globalParam") : ""
            };
            foreach (string stateName in new[] { "state", "localState" })
            {
                SerializedProperty actions = feature.FindPropertyRelative(stateName + ".actions");
                if (actions == null || !actions.isArray)
                    continue;
                for (int i = 0; i < actions.arraySize; i++)
                    ReadVrcFuryAction(actions.GetArrayElementAtIndex(i), mb, avatar, t);
            }
            return t;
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

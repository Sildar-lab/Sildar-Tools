using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Sildar.ToggleTweak.Editor.ExternalProps;

namespace Sildar.ToggleTweak.Editor
{
    // A VRCFury Toggle or a Modular Avatar Menu Item, read as a Toggle Tweak card.
    internal class ExternalCard
    {
        public string source = "";          // "VRCFury" or "MA"
        public Component component;          // the VRCFury / MA Menu Item component
        public string name = "";
        public string[] menuPath = new string[0];   // VRCFury: the folders of its menu path ("Clothes/Hat" -> "Clothes")
        public bool slider;
        public string parameter = "";        // a fixed parameter name, or "" (Toggle Tweak makes its own)
        public string addOn;                 // the add-on prefab it comes from (ExternalToggles.AddOnName), or null
        public bool defaultOn;
        public float defaultSlider;
        public bool saved = true;
        public bool synced = true;
        public readonly List<ToggleAction> rows = new List<ToggleAction>();
        public readonly List<string> kept = new List<string>();     // in the clip, without a row
        // What a card can not do and no clip holds: it is gone when the component is removed (the question before Import says so).
        public readonly List<string> lost = new List<string>();
        // VRCFury clip actions: copied as the card's On clip (curves without a row keep working).
        public AnimationClip clip;
        // Removed after the import (VRCFury: the component; MA: the Menu Item and its reactive parts).
        public readonly List<Component> toRemove = new List<Component>();
    }

    // Reads VRCFury Toggles and Modular Avatar Menu Items into cards (by type and field name, no dependency on either tool),
    // and imports them: the cards are added to Toggle Tweak and the originals removed (one Undo step), so they do not add
    // a second toggle at upload. Neither tool skips a disabled component, so removing is the only way (dcain, 2026-11-10).
    internal static class ExternalImport
    {
        private const string MaGroupName = "Modular Avatar";

        public static List<ExternalCard> Read(GameObject avatar)
        {
            var cards = new List<ExternalCard>();
            if (avatar == null)
                return cards;
            foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null)
                    continue;
                string full = mb.GetType().FullName ?? "";
                try
                {
                    ExternalCard card = full == VrcFuryType ? ReadVrcFury(mb, avatar)
                        : full == MaPrefix + "ModularAvatarMenuItem" ? ReadMa(mb, avatar)
                        : null;
                    // Only toggles Toggle Tweak can rebuild (rows or a clip). Others (resets, SPS options, parameter-only actions)
                    // stay with VRCFury / MA untouched: removing them would break them.
                    if (card != null && (card.rows.Count > 0 || card.clip != null))
                    {
                        card.addOn = ExternalToggles.AddOnName(mb, avatar);
                        cards.Add(card);
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Toggle Tweak: could not read " + full + " on '" + mb.gameObject.name + "': " + e.Message);
                }
            }
            return cards;
        }

        // Adds the cards to the project and removes the originals. Call inside the caller's Undo group.
        // Toggles of add-on prefabs are never imported (dcain, 2026-11-10): the add-on's other parts (reset button, menu mover,
        // shared parameters) depend on them; Avatar Limb Scaling broke the VRCFury build with a parameter clash.
        public static bool CanImport(ExternalCard card) => card != null && card.component != null && string.IsNullOrEmpty(card.addOn);

        public static int Import(ToggleTweakProjectData project, GameObject avatar, List<ExternalCard> cards)
        {
            Undo.RecordObject(project, "Toggle Tweak: Import VRCFury / MA toggles");
            string folder = ToggleAssetManager.EnsureFolder(project.assetRoot.TrimEnd('/') + "/Animations");
            int count = 0;
            foreach (ExternalCard card in cards)
            {
                if (!CanImport(card))
                    continue;
                string groupId = card.source == "MA" ? EnsureGroupPath(project, new[] { MaGroupName }) : EnsureGroupPath(project, card.menuPath);
                var toggle = new ToggleConfiguration
                {
                    toggleName = UniqueName(project, groupId, card.name),
                    kind = card.slider ? ToggleKind.Slider : ToggleKind.Toggle,
                    groupId = groupId,
                    parameterName = card.parameter,
                    defaultEnabled = !card.slider && card.defaultOn,
                    defaultSlider = card.slider ? Mathf.Clamp01(card.defaultSlider) : 0f,
                    saved = card.saved,
                    synced = card.synced,
                    collapsed = true
                };
                toggle.EnsureId();
                toggle.actions = card.rows.ToList();
                if (card.clip != null)
                {
                    var copy = UnityEngine.Object.Instantiate(card.clip);
                    copy.name = card.name + "_On";
                    AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + Safe(card.name) + "_On.anim"));
                    toggle.onClip = copy;
                    // Write Defaults off: an Off clip with the scene values of every curve the On clip animates.
                    var off = new AnimationClip { name = card.name + "_Off" };
                    AssetDatabase.CreateAsset(off, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + Safe(card.name) + "_Off.anim"));
                    ClipImport.CompleteWith(off, copy, avatar);
                    toggle.offClip = off;
                }
                toggle.appliedBindings = toggle.actions.SelectMany(GameObjectToggleBuilder.AppliedBindingsOf).ToList();
                project.toggles.Add(toggle);
                count++;

                foreach (Component c in card.toRemove.Distinct())
                    if (c != null)
                        Undo.DestroyObjectImmediate(c);
            }
            project.EnsureIds();
            EditorUtility.SetDirty(project);
            AssetDatabase.SaveAssets();
            return count;
        }

        // ------------------------------------------------------------ VRCFury

        private static ExternalCard ReadVrcFury(MonoBehaviour mb, GameObject avatar)
        {
            using (var so = new SerializedObject(mb))
            {
                SerializedProperty content = so.FindProperty("content");
                if (content == null || content.propertyType != SerializedPropertyType.ManagedReference ||
                    !(content.managedReferenceFullTypename ?? "").EndsWith(".Toggle", StringComparison.Ordinal))
                    return null;
                string path = Str(content, "name");
                string[] parts = path.Split('/').Where(p => p.Length > 0).ToArray();
                var card = new ExternalCard
                {
                    source = "VRCFury",
                    component = mb,
                    name = parts.Length > 0 ? parts[parts.Length - 1] : mb.gameObject.name,
                    menuPath = parts.Take(Math.Max(0, parts.Length - 1)).ToArray(),
                    slider = Bool(content, "slider"),
                    parameter = Bool(content, "useGlobalParam") ? Str(content, "globalParam") : "",
                    defaultOn = Bool(content, "defaultOn"),
                    defaultSlider = Float(content, "defaultSliderValue"),
                    saved = Bool(content, "saved")
                };
                card.toRemove.Add(mb);
                SerializedProperty actions = content.FindPropertyRelative("state.actions");
                if (actions != null && actions.isArray)
                    for (int i = 0; i < actions.arraySize; i++)
                        ReadVrcFuryAction(actions.GetArrayElementAtIndex(i), avatar, card);
                return card;
            }
        }

        private static void ReadVrcFuryAction(SerializedProperty a, GameObject avatar, ExternalCard card)
        {
            string type = a.managedReferenceFullTypename ?? "";
            type = type.Substring(type.LastIndexOf('.') + 1);
            switch (type)
            {
                case "ObjectToggleAction":
                {
                    var go = Obj(a, "obj") as GameObject;
                    if (go == null)
                        return;
                    string mode = EnumName(a, "mode");
                    bool activeWhenOn = mode == "TurnOff" ? false : mode == "Toggle" ? !go.activeSelf : true;
                    AddRow(card, avatar, new ToggleAction { actionType = ToggleActionType.GameObject, targetPath = AvatarDescriptorUtility.PathOf(go.transform, avatar), activeWhenOn = activeWhenOn });
                    break;
                }
                case "BlendShapeAction":
                {
                    string shape = Str(a, "blendShape");
                    float value = Float(a, "blendShapeValue");
                    var r = Obj(a, "renderer") as SkinnedMeshRenderer;
                    bool all = Bool(a, "allRenderers") || r == null;
                    IEnumerable<SkinnedMeshRenderer> renderers = all
                        ? avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s => s.sharedMesh != null && s.sharedMesh.GetBlendShapeIndex(shape) >= 0)
                        : new[] { r };
                    foreach (SkinnedMeshRenderer smr in renderers)
                    {
                        int index = smr.sharedMesh != null ? smr.sharedMesh.GetBlendShapeIndex(shape) : -1;
                        AddRow(card, avatar, new ToggleAction
                        {
                            actionType = ToggleActionType.BlendShape, targetPath = AvatarDescriptorUtility.PathOf(smr.transform, avatar), blendShapeName = shape,
                            onValue = value, offValue = index >= 0 ? smr.GetBlendShapeWeight(index) : 0f
                        });
                    }
                    break;
                }
                case "MaterialPropertyAction":
                {
                    string prop = Str(a, "propertyName");
                    string propType = EnumName(a, "propertyType");
                    var target = Obj(a, "renderer2") as GameObject;
                    Renderer one = target != null ? target.GetComponent<Renderer>() : Obj(a, "renderer") as Renderer;
                    bool all = Bool(a, "affectAllMeshes") || one == null;
                    IEnumerable<Renderer> renderers = all
                        ? avatar.GetComponentsInChildren<Renderer>(true).Where(x => x.sharedMaterials.Any(m => m != null && m.HasProperty(prop)))
                        : new[] { one };
                    foreach (Renderer renderer in renderers)
                    {
                        if (!(renderer is SkinnedMeshRenderer) && !(renderer is MeshRenderer))
                            continue;
                        Material material = renderer.sharedMaterials.FirstOrDefault(m => m != null && m.HasProperty(prop));
                        var row = new ToggleAction
                        {
                            actionType = ToggleActionType.MaterialProperty, targetPath = AvatarDescriptorUtility.PathOf(renderer.transform, avatar),
                            rendererTypeName = renderer is MeshRenderer ? "MeshRenderer" : "SkinnedMeshRenderer", materialProperty = prop
                        };
                        if (propType == "Color")
                        {
                            row.isColor = true;
                            row.onColor = Color(a, "valueColor");
                            row.offColor = material != null ? material.GetColor(prop) : UnityEngine.Color.white;
                        }
                        else if (propType == "Float")
                        {
                            row.onValue = Float(a, "value");
                            row.offValue = material != null ? material.GetFloat(prop) : 0f;
                        }
                        else
                        {
                            card.lost.Add(renderer.name + ": " + prop + " (vector)");
                            continue;
                        }
                        AddRow(card, avatar, row);
                    }
                    break;
                }
                case "MaterialAction":
                {
                    var renderer = Obj(a, "renderer") as Renderer;
                    var material = Obj(a, "mat.objRef") as Material;
                    int slot = Int(a, "materialIndex");
                    if (renderer == null || material == null)
                        return;
                    Material[] current = renderer.sharedMaterials;
                    AddRow(card, avatar, new ToggleAction
                    {
                        actionType = ToggleActionType.MaterialSwap, targetPath = AvatarDescriptorUtility.PathOf(renderer.transform, avatar),
                        rendererTypeName = renderer is MeshRenderer ? "MeshRenderer" : "SkinnedMeshRenderer", materialSlot = slot,
                        onMaterial = material, offMaterial = slot >= 0 && slot < current.Length ? current[slot] : null
                    });
                    break;
                }
                default:
                {
                    // An animation clip (AnimationClipAction and others): read like an FX clip; every clip goes into the On clip
                    // (merged), because the component is removed after the import and a curve left out would be lost.
                    List<AnimationClip> clips = ClipsIn(a).ToList();
                    if (clips.Count == 0 && type.Length > 0)
                        card.lost.Add(ActionLabel(type));
                    foreach (AnimationClip clip in clips)
                    {
                        card.rows.AddRange(ClipImport.Rows(clip, null, avatar, card.kept, card.slider));
                        card.clip = MergeClips(card.clip, clip);
                    }
                    break;
                }
            }
        }

        // "PoiyomiUVTileAction" -> "Poiyomi UV Tile".
        internal static string ActionLabel(string type)
        {
            const string end = "Action";
            string name = type.Length > end.Length && type.EndsWith(end, StringComparison.Ordinal) ? type.Substring(0, type.Length - end.Length) : type;
            return ObjectNames.NicifyVariableName(name);
        }

        // "Tail: Scale" for each thing the picked cards lose, at most `max` and then "... and 3 more". Empty: nothing is lost.
        internal static string LostText(IEnumerable<ExternalCard> cards, int max = 8)
        {
            List<string> all = cards.Where(c => c != null).SelectMany(c => c.lost.Distinct().Select(l => c.name + ": " + l)).ToList();
            string text = string.Join("\n", all.Take(max).ToArray());
            return all.Count > max ? text + "\n... and " + (all.Count - max) + " more" : text;
        }

        // A VRCFury toggle with more than one clip action: one in-memory clip with the curves of both (the same binding: the
        // second clip wins, as the later action does in VRCFury). One of them null: the other one itself. The creator's clips
        // are not changed; Import copies the result into the card's On clip.
        internal static AnimationClip MergeClips(AnimationClip first, AnimationClip second)
        {
            if (first == null || second == null || first == second)
                return first ?? second;
            var merged = new AnimationClip { name = first.name, frameRate = first.frameRate };
            foreach (AnimationClip clip in new[] { first, second })
            {
                foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
                    AnimationUtility.SetEditorCurve(merged, b, AnimationUtility.GetEditorCurve(clip, b));
                foreach (EditorCurveBinding b in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                    AnimationUtility.SetObjectReferenceCurve(merged, b, AnimationUtility.GetObjectReferenceCurve(clip, b));
            }
            return merged;
        }

        // A reactive part (Object Toggle, Shape Changer, Material Setter) belongs to its nearest Menu Item: true when no other
        // Menu Item sits between part and menuItem (part's own object included), so a parent Menu Item leaves a child's parts alone.
        internal static bool BelongsToMenuItem(Transform part, Transform menuItem, Func<Transform, bool> isMenuItem)
        {
            for (Transform t = part; t != null; t = t.parent)
            {
                if (t == menuItem)
                    return true;
                if (isMenuItem(t))
                    return false;
            }
            return false;
        }

        private static bool HasMaMenuItem(Transform t)
        {
            return t.GetComponents<MonoBehaviour>().Any(c => c != null && c.GetType().FullName == MaPrefix + "ModularAvatarMenuItem");
        }

        // ------------------------------------------------------------ Modular Avatar

        private static ExternalCard ReadMa(MonoBehaviour mb, GameObject avatar)
        {
            using (var so = new SerializedObject(mb))
            {
                SerializedProperty control = so.FindProperty("Control");
                string type = control != null ? EnumName(control, "type") : "";
                if (type != "Toggle" && type != "RadialPuppet")
                    return null;
                SerializedProperty label = so.FindProperty("label");
                var card = new ExternalCard
                {
                    source = "MA",
                    component = mb,
                    name = label != null && label.propertyType == SerializedPropertyType.String && label.stringValue.Length > 0 ? label.stringValue : mb.gameObject.name,
                    slider = type == "RadialPuppet",
                    // A shared Int parameter (value other than 1) would need a Choice card: Toggle Tweak makes its own parameter.
                    parameter = Mathf.Approximately(Float(control, "value"), 1f) || type == "RadialPuppet" ? Str(control, "parameter.name") : "",
                    defaultOn = Bool(so, "isDefault"),
                    saved = Bool(so, "isSaved"),
                    synced = Bool(so, "isSynced")
                };
                card.toRemove.Add(mb);
                foreach (MonoBehaviour r in mb.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    string full = r != null ? r.GetType().FullName ?? "" : "";
                    if (full.StartsWith(MaPrefix, StringComparison.Ordinal) && !BelongsToMenuItem(r.transform, mb.transform, HasMaMenuItem))
                        continue;
                    if (full == MaPrefix + "ModularAvatarObjectToggle")
                        ReadMaList(r, avatar, card, "m_objects", (e, go) => new ToggleAction
                        {
                            actionType = ToggleActionType.GameObject, targetPath = AvatarDescriptorUtility.PathOf(go.transform, avatar), activeWhenOn = Bool(e, "Active")
                        });
                    else if (full == MaPrefix + "ModularAvatarShapeChanger")
                        ReadMaList(r, avatar, card, "m_shapes", (e, go) =>
                        {
                            var smr = go.GetComponent<SkinnedMeshRenderer>();
                            string shape = Str(e, "ShapeName");
                            if (smr == null || smr.sharedMesh == null || EnumName(e, "ChangeType") != "Set")
                            {
                                card.lost.Add(go.name + ": " + shape + " (delete or not a mesh)");
                                return null;
                            }
                            int index = smr.sharedMesh.GetBlendShapeIndex(shape);
                            return new ToggleAction
                            {
                                actionType = ToggleActionType.BlendShape, targetPath = AvatarDescriptorUtility.PathOf(go.transform, avatar), blendShapeName = shape,
                                onValue = Float(e, "Value"), offValue = index >= 0 ? smr.GetBlendShapeWeight(index) : 0f
                            };
                        });
                    else if (full == MaPrefix + "ModularAvatarMaterialSetter")
                        ReadMaList(r, avatar, card, "m_objects", (e, go) =>
                        {
                            var renderer = go.GetComponent<Renderer>();
                            int slot = Int(e, "MaterialIndex");
                            if (renderer == null)
                                return null;
                            Material[] current = renderer.sharedMaterials;
                            return new ToggleAction
                            {
                                actionType = ToggleActionType.MaterialSwap, targetPath = AvatarDescriptorUtility.PathOf(go.transform, avatar),
                                rendererTypeName = renderer is MeshRenderer ? "MeshRenderer" : "SkinnedMeshRenderer", materialSlot = slot,
                                onMaterial = Obj(e, "Material") as Material, offMaterial = slot >= 0 && slot < current.Length ? current[slot] : null
                            };
                        });
                    else
                        continue;
                    card.toRemove.Add(r);
                }
                return card;
            }
        }

        private static void ReadMaList(MonoBehaviour r, GameObject avatar, ExternalCard card, string listName,
            Func<SerializedProperty, GameObject, ToggleAction> make)
        {
            using (var so = new SerializedObject(r))
            {
                SerializedProperty list = so.FindProperty(listName);
                if (list == null || !list.isArray)
                    return;
                for (int i = 0; i < list.arraySize; i++)
                {
                    SerializedProperty e = list.GetArrayElementAtIndex(i);
                    GameObject go = MaObject(e.FindPropertyRelative("Object"), avatar);
                    if (go == null)
                        continue;
                    ToggleAction row = make(e, go);
                    if (row != null)
                        AddRow(card, avatar, row);
                }
            }
        }

        private static GameObject MaObject(SerializedProperty reference, GameObject avatar)
        {
            if (reference == null)
                return null;
            SerializedProperty target = reference.FindPropertyRelative("targetObject");
            if (target != null && target.objectReferenceValue is GameObject go)
                return go;
            SerializedProperty path = reference.FindPropertyRelative("referencePath");
            Transform found = path != null && path.stringValue.Length > 0 ? avatar.transform.Find(path.stringValue) : null;
            return found != null ? found.gameObject : null;
        }

        // ------------------------------------------------------------ helpers

        // A Radial only takes BlendShape and Material value rows (the same rule as ValidateActions).
        private static void AddRow(ExternalCard card, GameObject avatar, ToggleAction row)
        {
            if (card.slider && (row.actionType == ToggleActionType.GameObject || row.actionType == ToggleActionType.Component ||
                                row.actionType == ToggleActionType.MaterialSwap))
            {
                card.lost.Add(row.targetPath + " (a Radial has no row for it)");
                return;
            }
            card.rows.Add(row);
        }

        // The group for a menu path (folders by name, created when missing). "" = the main menu.
        private static string EnsureGroupPath(ToggleTweakProjectData project, string[] path)
        {
            string parent = "";
            foreach (string name in path)
            {
                ToggleGroup group = project.groups.FirstOrDefault(g => g != null && (g.parentGroupId ?? "") == parent && g.groupName == name);
                if (group == null)
                {
                    group = new ToggleGroup { groupName = name, parentGroupId = parent };
                    group.EnsureId();
                    project.groups.Add(group);
                }
                parent = group.Id;
            }
            return parent;
        }

        private static string UniqueName(ToggleTweakProjectData project, string groupId, string name)
        {
            string baseName = string.IsNullOrEmpty(name) ? "Toggle" : name;
            string result = baseName;
            for (int i = 2; project.toggles.Any(t => t != null && (t.groupId ?? "") == groupId && t.toggleName == result); i++)
                result = baseName + " " + i;
            return result;
        }

        private static string Safe(string name)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Trim().Length > 0 ? name.Trim() : "Toggle";
        }
    }
}

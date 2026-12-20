using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // The payload of a BlendShape row: the renderer's path (relative to the avatar) and the shape name.
    internal class BlendShapePick
    {
        public string targetPath;
        public string shapeName;
    }

    // The item trees of the '++' windows. One builder per kind (P3 Materials adds its own here).
    internal static class MultiPickSources
    {
        // Above this many groups the groups start folded (the lists stay short on big avatars).
        private const int AutoExpandLimit = 40;

        // The hierarchy of the avatar: every GameObject below the avatar root (the root itself is not listed).
        private static Func<bool> LiveShapeCheck(Func<string, string, bool> isAdded, string path, string shape)
        {
            return () => isAdded(path, shape);
        }

        private static Func<bool> LiveComponentCheck(Func<GameObject, string, bool> isAdded, GameObject go, string type)
        {
            return () => go != null && isAdded(go, type);
        }

        // isAdded tells which objects the target toggle already uses.
        public static List<MultiPickItem> BuildGameObjects(GameObject avatar, Func<GameObject, bool> isAdded)
        {
            var roots = new List<MultiPickItem>();
            if (avatar == null)
                return roots;
            foreach (Transform child in avatar.transform)
                AddGameObject(null, child, roots, isAdded);
            return roots;
        }

        private static void AddGameObject(MultiPickItem parent, Transform transform, List<MultiPickItem> roots, Func<GameObject, bool> isAdded)
        {
            GameObject go = transform.gameObject;
            if ((go.hideFlags & HideFlags.HideInHierarchy) != 0)
                return;
            var item = new MultiPickItem
            {
                key = go.GetInstanceID().ToString(),
                label = go.name,
                detail = go.activeSelf ? "" : "inactive",
                payload = go,
                alreadyAdded = isAdded != null && isAdded(go),
                addedNow = isAdded != null ? (Func<bool>)(() => go != null && isAdded(go)) : null
            };
            if (parent == null)
                roots.Add(item);
            else
                parent.AddChild(item);
            foreach (Transform child in transform)
                AddGameObject(item, child, roots, isAdded);
        }

        // One group per SkinnedMeshRenderer of the avatar that has blend shapes (the same list as the single "..." picker:
        // "vrc." viseme shapes are left out). The rows are the shapes; payload = BlendShapePick.
        // isAdded(rendererPath, shapeName) tells which shapes the target toggle already uses.
        public static List<MultiPickItem> BuildBlendShapes(GameObject avatar, Func<string, string, bool> isAdded)
        {
            var roots = new List<MultiPickItem>();
            if (avatar == null)
                return roots;
            foreach (SkinnedMeshRenderer renderer in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer == null || renderer.gameObject == avatar || (renderer.gameObject.hideFlags & HideFlags.HideInHierarchy) != 0)
                    continue;
                Mesh mesh = renderer.sharedMesh;
                if (!PropertyPicker.HasBlendShapes(mesh))
                    continue;
                string path = AvatarDescriptorUtility.PathOf(renderer.transform, avatar.transform);
                var group = new MultiPickItem
                {
                    key = "renderer:" + renderer.GetInstanceID(),
                    label = renderer.gameObject.name,
                    detail = path == renderer.gameObject.name ? "" : path,
                    payload = renderer,
                    isGroup = true
                };
                roots.Add(group);
                foreach (PickerItem shape in PropertyPicker.ForBlendShapes(mesh))
                {
                    int index = mesh.GetBlendShapeIndex(shape.name);
                    float weight = index >= 0 ? renderer.GetBlendShapeWeight(index) : 0f;
                    group.AddChild(new MultiPickItem
                    {
                        key = renderer.GetInstanceID() + "|" + shape.name,
                        label = shape.name,
                        detail = weight > 0.01f ? "now " + weight.ToString("0.##") : "",
                        payload = new BlendShapePick { targetPath = path, shapeName = shape.name },
                        alreadyAdded = isAdded != null && isAdded(path, shape.name),
                        addedNow = isAdded != null ? LiveShapeCheck(isAdded, path, shape.name) : null
                    });
                }
                if (group.children.Count == 0)
                    roots.Remove(group);
            }
            ExpandIfFew(roots);
            return roots;
        }

        // One group per GameObject of the avatar that has components which can be turned on and off, with one row per
        // component TYPE (several components of one type share a row: Unity changes the first one, like the single "+ Component").
        // payload = the (first) Component. isAdded(gameObject, componentType) tells which the target toggle already uses.
        public static List<MultiPickItem> BuildComponents(GameObject avatar, Func<GameObject, string, bool> isAdded)
        {
            var roots = new List<MultiPickItem>();
            if (avatar == null)
                return roots;
            // A Hierarchy-like tree: an object is a group row (its component types are its leaves, its child objects are
            // nested groups); an object with nothing toggleable below it is left out.
            foreach (Transform child in avatar.transform)
            {
                MultiPickItem node = BuildComponentNode(child, avatar, isAdded);
                if (node != null)
                    roots.Add(node);
            }
            ExpandIfFew(roots);
            return roots;
        }

        private static MultiPickItem BuildComponentNode(Transform transform, GameObject avatar, Func<GameObject, string, bool> isAdded)
        {
            GameObject go = transform.gameObject;
            var group = new MultiPickItem
            {
                key = "object:" + go.GetInstanceID(),
                label = go.name,
                payload = go,
                isGroup = true
            };
            if ((go.hideFlags & HideFlags.HideInHierarchy) == 0)
            {
                List<Component> components = GameObjectToggleBuilder.ToggleableComponents(go);
                foreach (string typeName in components.Select(c => c.GetType().FullName).Distinct())
                {
                    string type = typeName;
                    int count = components.Count(c => c.GetType().FullName == type);
                    group.AddChild(new MultiPickItem
                    {
                        key = go.GetInstanceID() + "|" + type,
                        label = GameObjectToggleBuilder.ComponentLabel(type),
                        detail = count > 1 ? "(" + count + ", the first one)" : "",
                        payload = components.First(c => c.GetType().FullName == type),
                        alreadyAdded = isAdded != null && isAdded(go, type),
                        addedNow = isAdded != null ? LiveComponentCheck(isAdded, go, type) : null
                    });
                }
            }
            foreach (Transform child in transform)
            {
                MultiPickItem node = BuildComponentNode(child, avatar, isAdded);
                if (node != null)
                    group.AddChild(node);
            }
            return group.children.Count > 0 ? group : null;
        }

        private static void ExpandIfFew(List<MultiPickItem> roots)
        {
            bool expand = roots.Count <= AutoExpandLimit;
            // Only the top level opens by itself: a real avatar's hierarchy is hundreds of rows deep.
            foreach (MultiPickItem group in roots)
                group.expanded = expand;
        }
    }
}

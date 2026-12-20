using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Makes an FX controller copy own its whole graph. "Make TT copies" copies the controller's file only: when the avatar was
    // built by NDMF / Modular Avatar (Assets/ZZZ_GeneratedAssets), the layers' state machines, states, transitions, blend trees
    // and behaviours live in OTHER files, so the copy still pointed at them and a take-over (removing a Direct Blend Tree child)
    // wrote into the creator's original files. Here every such object is cloned into the copy's file and the references are
    // re-pointed. Clips stay shared: Toggle Tweak does not write creator clips (GuardClipWrite). Run again later costs nothing.
    internal static class ControllerGraphCopy
    {
        // Controllers already checked in this editor session (a later Apply on the same copy does not scan again).
        private static readonly HashSet<int> done = new HashSet<int>();

        // The objects a controller graph owns. AnimationClips, AvatarMasks and the like are not part of it.
        internal static bool IsGraphObject(Object o)
        {
            return o is AnimatorStateMachine || o is AnimatorState || o is AnimatorTransitionBase || o is BlendTree || o is StateMachineBehaviour;
        }

        // An empty object of the same type. Object.Instantiate is not used on animator objects: it logs Unity assertions about strong references.
        private static Object NewLike(Object o)
        {
            if (o is AnimatorState) return new AnimatorState();
            if (o is AnimatorStateMachine) return new AnimatorStateMachine();
            if (o is AnimatorStateTransition) return new AnimatorStateTransition();
            if (o is AnimatorTransition) return new AnimatorTransition();
            if (o is BlendTree) return new BlendTree();
            if (o is StateMachineBehaviour) return ScriptableObject.CreateInstance(o.GetType());
            return null;
        }

        private static bool LayersOwned(AnimatorController copy, string path)
        {
            foreach (AnimatorControllerLayer layer in copy.layers)
                if (layer.stateMachine != null && AssetDatabase.GetAssetPath(layer.stateMachine) != path)
                    return false;
            return true;
        }

        // CopyAsset keeps the local file ids: each graph object of the source file maps to the object with the same id in the copy.
        private static void AddSourceObjects(Dictionary<Object, Object> map, AnimatorController source, string copyPath)
        {
            string sourcePath = source == null ? "" : AssetDatabase.GetAssetPath(source);
            if (string.IsNullOrEmpty(sourcePath) || sourcePath == copyPath)
                return;
            var inCopy = new Dictionary<long, Object>();
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(copyPath))
            {
                string guid;
                long id;
                if (o != null && IsGraphObject(o) && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out guid, out id))
                    inCopy[id] = o;
            }
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(sourcePath))
            {
                string guid;
                long id;
                Object twin;
                if (o != null && IsGraphObject(o) && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out guid, out id) && inCopy.TryGetValue(id, out twin))
                    map[o] = twin;
            }
        }

        // Clones into `copy`'s file every graph object that lives in another file. Returns how many were cloned (0 when the copy
        // already owns its graph, or when it is not a saved file).
        // `source` (when known: Make TT copies) lets an object in another file that points BACK into the source file reach the
        // copied object, not a second clone.
        internal static int MakeOwn(AnimatorController copy, AnimatorController source = null)
        {
            string path = copy == null ? "" : AssetDatabase.GetAssetPath(copy);
            if (string.IsNullOrEmpty(path))
                return 0;
            // Undo or a reimport can bring the old links back: the layers are checked each time (cheap), the whole graph only when needed.
            if (done.Contains(copy.GetInstanceID()))
            {
                if (LayersOwned(copy, path))
                    return 0;
                done.Remove(copy.GetInstanceID());
            }

            var map = new Dictionary<Object, Object>();
            AddSourceObjects(map, source, path);
            var queue = new Queue<Object>();
            queue.Enqueue(copy);
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o != null && IsGraphObject(o))
                    queue.Enqueue(o);

            int cloned = 0;
            while (queue.Count > 0)
            {
                Object o = queue.Dequeue();
                var serialized = new SerializedObject(o);
                SerializedProperty it = serialized.GetIterator();
                bool changed = false;
                bool enter = true;
                while (it.Next(enter))
                {
                    enter = true;
                    if (it.propertyType != SerializedPropertyType.ObjectReference)
                        continue;
                    Object target = it.objectReferenceValue;
                    if (target == null || !IsGraphObject(target) || AssetDatabase.GetAssetPath(target) == path)
                        continue;
                    Object clone;
                    if (!map.TryGetValue(target, out clone))
                    {
                        clone = NewLike(target);
                        if (clone == null)
                            continue;
                        EditorUtility.CopySerialized(target, clone);
                        clone.name = target.name;
                        clone.hideFlags = target.hideFlags;
                        AssetDatabase.AddObjectToAsset(clone, copy);
                        map[target] = clone;
                        queue.Enqueue(clone);
                        cloned++;
                    }
                    it.objectReferenceValue = clone;
                    changed = true;
                }
                if (changed)
                    serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            if (cloned > 0)
                EditorUtility.SetDirty(copy);
            done.Add(copy.GetInstanceID());
            return cloned;
        }
    }
}

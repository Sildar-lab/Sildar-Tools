using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Copy tab, after a paste: every object reference of the new component that points
    // into the SOURCE avatar is pointed at the object with the same path (and the same n-th component of that type) in the
    // TARGET avatar. References to assets and to objects outside the source avatar are kept. A reference whose partner is
    // missing on the target is cleared, so the copy never keeps a link to the other avatar.
    internal static class CopyReferences
    {
        // Returns how many references were changed. Missing partners are named in `notes`.
        // pairs (optional): (source add-on root, its new copy). A link into a source add-on goes to the same path inside its copy,
        // not to the target avatar's path (the copy may sit under another parent).
        internal static int Fix(Component dest, Transform sourceRoot, Transform targetRoot, List<string> notes, List<Transform[]> pairs = null)
        {
            int changed = 0;
            var so = new SerializedObject(dest);
            SerializedProperty it = so.GetIterator();
            bool enter = true;
            while (it.Next(enter))
            {
                enter = true;
                if (it.propertyType != SerializedPropertyType.ObjectReference || it.propertyPath == "m_Script")
                    continue;
                Object value = it.objectReferenceValue;
                if (value == null)
                    continue;
                Transform from = TransformOf(value);
                if (from == null || EditorUtility.IsPersistent(value) || !from.IsChildOf(sourceRoot))
                    continue;

                Transform mapFrom = sourceRoot, mapTo = targetRoot;
                if (pairs != null)
                    foreach (Transform[] pair in pairs)
                        if (pair[0] != null && from.IsChildOf(pair[0]))
                        {
                            mapFrom = pair[0];
                            mapTo = pair[1];
                            break;
                        }
                Object mapped = Map(value, from, mapFrom, mapTo);
                it.objectReferenceValue = mapped;
                changed++;
                if (mapped == null && notes != null)
                    notes.Add("'" + value.name + "' is not on the target avatar, the link was cleared (" + it.propertyPath + ")");
            }
            if (changed > 0)
                so.ApplyModifiedProperties(); // records Undo
            return changed;
        }

        private static Transform TransformOf(Object o)
        {
            var c = o as Component;
            if (c != null)
                return c.transform;
            var go = o as GameObject;
            return go != null ? go.transform : null;
        }

        private static Object Map(Object value, Transform from, Transform sourceRoot, Transform targetRoot)
        {
            Transform to = FindSamePath(from, sourceRoot, targetRoot);
            if (to == null)
                return null;
            if (value is GameObject)
                return to.gameObject;
            var comp = (Component)value;
            if (comp is Transform)
                return to;
            Component[] on = from.GetComponents(comp.GetType());
            int index = System.Array.IndexOf(on, comp);
            Component[] there = to.GetComponents(comp.GetType());
            return index >= 0 && index < there.Length ? there[index] : null;
        }

        private static Transform FindSamePath(Transform t, Transform sourceRoot, Transform targetRoot)
        {
            if (t == sourceRoot)
                return targetRoot;
            var names = new List<string>();
            for (Transform x = t; x != null && x != sourceRoot; x = x.parent)
                names.Insert(0, x.name);
            return targetRoot.Find(string.Join("/", names));
        }
    }
}

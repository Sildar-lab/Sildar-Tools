using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Shared by the two readers of VRCFury / Modular Avatar components (ExternalToggles: Tree Menu and Console, ExternalImport:
    // Import Menu). The components are read by type name and field name through SerializedProperty, so there is no dependency
    // on either tool. Every reader is null-safe: a null parent or a field of another type gives "" / false / 0 / white / null.
    internal static class ExternalProps
    {
        internal const string VrcFuryType = "VF.Model.VRCFury";
        internal const string MaPrefix = "nadena.dev.modular_avatar.core.";

        internal static SerializedProperty Find(SerializedProperty parent, string name) =>
            parent != null ? parent.FindPropertyRelative(name) : null;

        internal static string Str(SerializedProperty parent, string name)
        {
            SerializedProperty p = Find(parent, name);
            return p != null && p.propertyType == SerializedPropertyType.String ? p.stringValue ?? "" : "";
        }

        internal static bool Bool(SerializedProperty parent, string name)
        {
            SerializedProperty p = Find(parent, name);
            return p != null && p.propertyType == SerializedPropertyType.Boolean && p.boolValue;
        }

        internal static bool Bool(SerializedObject so, string name)
        {
            SerializedProperty p = so != null ? so.FindProperty(name) : null;
            return p != null && p.propertyType == SerializedPropertyType.Boolean && p.boolValue;
        }

        internal static int Int(SerializedProperty parent, string name)
        {
            SerializedProperty p = Find(parent, name);
            return p != null && p.propertyType == SerializedPropertyType.Integer ? p.intValue : 0;
        }

        internal static float Float(SerializedProperty parent, string name)
        {
            SerializedProperty p = Find(parent, name);
            return p != null && p.propertyType == SerializedPropertyType.Float ? p.floatValue : 0f;
        }

        internal static Color Color(SerializedProperty parent, string name)
        {
            SerializedProperty p = Find(parent, name);
            return p != null && p.propertyType == SerializedPropertyType.Color ? p.colorValue : UnityEngine.Color.white;
        }

        internal static Object Obj(SerializedProperty parent, string name)
        {
            SerializedProperty p = Find(parent, name);
            return p != null && p.propertyType == SerializedPropertyType.ObjectReference ? p.objectReferenceValue : null;
        }

        internal static string EnumName(SerializedProperty parent, string name)
        {
            SerializedProperty p = Find(parent, name);
            return p != null && p.propertyType == SerializedPropertyType.Enum && p.enumValueIndex >= 0 && p.enumValueIndex < p.enumNames.Length
                ? p.enumNames[p.enumValueIndex]
                : "";
        }

        // Every animation clip referenced inside one action (each clip once).
        internal static IEnumerable<AnimationClip> ClipsIn(SerializedProperty action)
        {
            var clips = new List<AnimationClip>();
            SerializedProperty it = action.Copy();
            SerializedProperty end = action.GetEndProperty();
            if (!it.Next(true))
                return clips;
            while (!SerializedProperty.EqualContents(it, end))
            {
                if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue is AnimationClip clip && !clips.Contains(clip))
                    clips.Add(clip);
                if (!it.Next(true))
                    break;
            }
            return clips;
        }
    }
}

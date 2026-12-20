using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Builds the "settings key" of a PhysBone or a collider: one text that is equal for two components
    // when all their settings are equal. It is used by the Same settings selector.
    // Read only: the components are only read through a SerializedObject, nothing is applied or saved.
    internal static class SettingsKeys
    {
        // Fields that do not count as "settings": which bone, which colliders, the parameter name, the component itself
        // and the Inspector display state (foldout_* sections, gizmo options).
        private static readonly HashSet<string> PhysBoneSkip = new HashSet<string>
        {
            "rootTransform", "ignoreTransforms", "colliders", "parameter", "m_Enabled", "m_Script",
            "showGizmos", "boneOpacity", "limitOpacity"
        };

        // The key of a PhysBone, built once and kept in the scan result.
        internal static string ForPhysBone(PhysBoneInfo info)
        {
            if (info.settingsKey != null)
                return info.settingsKey;

            string key;
            try
            {
                using (var so = new SerializedObject(info.component))
                {
                    var sb = new StringBuilder();
                    SerializedProperty p = so.GetIterator();
                    bool enter = true;
                    while (p.NextVisible(enter))
                    {
                        enter = true;
                        // A skipped top-level field is skipped with everything inside it.
                        if (p.depth == 0 && (PhysBoneSkip.Contains(p.name) || p.name.StartsWith("foldout_", StringComparison.Ordinal)))
                        {
                            enter = false;
                            continue;
                        }
                        // Groups and arrays have no value of their own: their children come next.
                        if (p.propertyType == SerializedPropertyType.Generic)
                            continue;
                        sb.Append(p.propertyPath).Append('=').Append(ValueText(p)).Append(';');
                    }
                    key = sb.ToString();
                }
            }
            catch (Exception ex)
            {
                // Unique text: a component that cannot be read never equals another one.
                key = "error:" + info.component.GetInstanceID() + ":" + ex.GetType().Name;
            }
            info.settingsKey = key;
            return key;
        }

        // The key of a collider: shape, radius, height and Inside Bounds.
        internal static string ForCollider(ColliderInfo info)
        {
            return info.shape + "|" + Num(info.radius) + "|" + Num(info.height) + "|" + info.insideBounds;
        }

        private static string Num(float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static string ValueText(SerializedProperty p)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer:
                case SerializedPropertyType.LayerMask:
                case SerializedPropertyType.ArraySize:
                    return p.longValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Boolean:
                    return p.boolValue ? "1" : "0";
                case SerializedPropertyType.Float:
                    return Num(p.floatValue);
                case SerializedPropertyType.String:
                    return p.stringValue;
                case SerializedPropertyType.Enum:
                    return p.enumValueIndex.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Vector2:
                    return p.vector2Value.ToString("R");
                case SerializedPropertyType.Vector3:
                    return p.vector3Value.ToString("R");
                case SerializedPropertyType.Vector4:
                    return p.vector4Value.ToString("R");
                case SerializedPropertyType.Quaternion:
                    return p.quaternionValue.ToString("R");
                case SerializedPropertyType.Color:
                    return p.colorValue.ToString("R");
                case SerializedPropertyType.ObjectReference:
                    return p.objectReferenceValue != null ? p.objectReferenceValue.name : "null";
                case SerializedPropertyType.AnimationCurve:
                    return CurveText(p.animationCurveValue);
                default:
                    return p.propertyType.ToString();
            }
        }

        private static string CurveText(AnimationCurve curve)
        {
            if (curve == null)
                return "null";
            var sb = new StringBuilder();
            foreach (Keyframe k in curve.keys)
                sb.Append(Num(k.time)).Append(',').Append(Num(k.value)).Append(',')
                  .Append(Num(k.inTangent)).Append(',').Append(Num(k.outTangent)).Append('/');
            return sb.ToString();
        }
    }
}

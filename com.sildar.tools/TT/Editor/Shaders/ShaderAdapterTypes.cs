using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Data types of the shader adapters (lilToon, Poiyomi...): shader properties and animated-mark issues / fixes.

    // A float property of a shader, for the property picker.
    internal class ShaderFloatProperty
    {
        // The name to animate. For a Renamed property this is the name after locking.
        public string name;
        public string label; // cleaned display name
        public bool isRange;
        // A Color property (animated with four curves). Its value is shown as hex text.
        public bool isColor;
        public string colorText = "";
        public float min;
        public float max;
        public bool common;
        public int commonOrder;
        // Sub-menu for this common property ("" = none).
        public string commonGroup = "";
        // Template that lists this property as common, and whether that template uses marks.
        // Templates without marks (lilToon) get their own section at the top of the picker.
        public string commonTemplate = "";
        public bool commonTemplateMarks;
        // "" = not marked, "Animated" or "Renamed".
        public string mark = "";
        // Materials of the renderer that this name changes (for marked properties).
        public string materials = "";
        // Current value in each material that has this property (same order).
        public readonly List<string> valueMaterials = new List<string>();
        public readonly List<float> values = new List<float>();

        public void AddValue(string materialName, float value)
        {
            valueMaterials.Add(materialName);
            values.Add(value);
        }

        // "= 0.5" when all materials have the same value, else "Tube Top = 0, Bra = 1".
        public string ValueText
        {
            get
            {
                if (isColor)
                    return colorText;
                if (values.Count == 0)
                    return "";
                if (values.All(v => Mathf.Approximately(v, values[0])))
                    return "= " + Format(values[0]);
                var parts = new List<string>();
                for (int i = 0; i < values.Count; i++)
                    parts.Add(valueMaterials[i] + " = " + Format(values[i]));
                return string.Join(", ", parts.ToArray());
            }
        }

        private static string Format(float value)
        {
            return value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    internal enum AnimatedFix
    {
        None,
        MarkAnimated,     // unlocked materials, property not marked
        MarkRenamed,      // the action uses the renamed name, but the property is not marked Renamed
        UseRenamedName,   // the property is Renamed, so the action must use the renamed name
        UnlockMarkAnimated, // locked materials, property not marked: unlock, mark as Animated, lock again
        UnlockMarkRenamed   // locked materials, the action uses the renamed name: unlock, mark as Renamed, lock again
    }

    // One problem with the Animated/Renamed mark of a material property action.
    internal class AnimatedMarkIssue
    {
        public ToggleAction action;
        public string property;
        public string adapterName = "";
        public AnimatedFix fix = AnimatedFix.None;
        // The property name to mark (without suffix).
        public string baseProperty = "";
        // UseRenamedName: the new name for the action.
        public string renamedName = "";
        // Materials that the mark fix changes.
        public readonly List<Material> fixable = new List<Material>();
        public string text = "";
        // The only problem is a locked material whose property is not marked Animated (no rename problem).
        public bool lockedOnly;

        public bool CanFix => fix != AnimatedFix.None;

        // The fix unlocks the locked materials, sets the mark, and locks them again.
        public bool NeedsUnlock => fix == AnimatedFix.UnlockMarkAnimated || fix == AnimatedFix.UnlockMarkRenamed;
        public string UnlockMark => fix == AnimatedFix.UnlockMarkRenamed ? "Renamed" : "Animated";

        public string FixLabel
        {
            get
            {
                switch (fix)
                {
                    case AnimatedFix.MarkAnimated: return "Mark as Animated";
                    case AnimatedFix.MarkRenamed: return "Mark as Renamed";
                    case AnimatedFix.UseRenamedName: return "Use " + renamedName;
                    case AnimatedFix.UnlockMarkAnimated:
                    case AnimatedFix.UnlockMarkRenamed: return "Unlock, mark, lock";
                    default: return "";
                }
            }
        }
    }
}

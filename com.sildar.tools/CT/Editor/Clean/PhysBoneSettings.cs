using System.Collections.Generic;
using UnityEditor;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // The Avatar tab's Set menu: Allow Grabbing, Allow Posing or Reset When Disabled on or off for many PhysBones at once,
    // as ONE Undo step. Only the setting changes, nothing else. The caller leaves add-on PhysBones (MA / VRCFury) out of the list.
    internal enum PhysBoneSetting { AllowGrabbing, AllowPosing, ResetWhenDisabled }

    internal static class PhysBoneSettings
    {
        internal const string UndoName = "Component Tweak: Set PhysBone Setting";

        internal static string Title(PhysBoneSetting setting)
        {
            switch (setting)
            {
                case PhysBoneSetting.AllowGrabbing: return "Allow Grabbing";
                case PhysBoneSetting.AllowPosing: return "Allow Posing";
                default: return "Reset When Disabled";
            }
        }

        // True when the PhysBone already has this value (Allow Grabbing / Posing: True = on, False = off; Other = neither).
        internal static bool Has(VRCPhysBoneBase pb, PhysBoneSetting setting, bool on)
        {
            switch (setting)
            {
                case PhysBoneSetting.AllowGrabbing: return pb.allowGrabbing == (on ? VRCPhysBoneBase.AdvancedBool.True : VRCPhysBoneBase.AdvancedBool.False);
                case PhysBoneSetting.AllowPosing: return pb.allowPosing == (on ? VRCPhysBoneBase.AdvancedBool.True : VRCPhysBoneBase.AdvancedBool.False);
                default: return pb.resetWhenDisabled == on;
            }
        }

        // Sets the value on every PhysBone that does not have it yet. Returns how many changed.
        internal static int Apply(IEnumerable<VRCPhysBoneBase> physBones, PhysBoneSetting setting, bool on)
        {
            var changed = new List<VRCPhysBoneBase>();
            foreach (VRCPhysBoneBase pb in physBones)
                if (pb != null && !Has(pb, setting, on) && !changed.Contains(pb))
                    changed.Add(pb);
            if (changed.Count == 0)
                return 0;

            int group = Sildar.ToggleTweak.Editor.UndoGroup.Begin(UndoName);
            foreach (VRCPhysBoneBase pb in changed)
            {
                Undo.RecordObject(pb, UndoName);
                VRCPhysBoneBase.AdvancedBool value = on ? VRCPhysBoneBase.AdvancedBool.True : VRCPhysBoneBase.AdvancedBool.False;
                if (setting == PhysBoneSetting.AllowGrabbing)
                    pb.allowGrabbing = value;
                else if (setting == PhysBoneSetting.AllowPosing)
                    pb.allowPosing = value;
                else
                    pb.resetWhenDisabled = on;
                EditorUtility.SetDirty(pb);
                PrefabUtility.RecordPrefabInstancePropertyModifications(pb);
            }
            Undo.CollapseUndoOperations(group);
            return changed.Count;
        }
    }
}

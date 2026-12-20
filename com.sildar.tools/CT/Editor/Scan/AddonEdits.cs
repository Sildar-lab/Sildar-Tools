using UnityEditor;

namespace Sildar.ComponentTweak.Editor
{
    // "Edit this add-on": the add-ons listed in ComponentTweakProjectData.editedAddons are
    // treated like the avatar's own parts after a scan, so Clean, Set, Body colliders and the collider helper may change
    // their PhysBones and colliders. Changes go on the scene instance (prefab overrides), never the source prefab.
    // Organize still never moves them (OrganizePlanner). Default: no add-on listed, every add-on read only.
    internal static class AddonEdits
    {
        internal const string UndoName = "Component Tweak: Edit add-on";

        internal static bool IsEdited(ComponentTweakProjectData data, string addonName)
        {
            return data != null && data.editedAddons != null && !string.IsNullOrEmpty(addonName) && data.editedAddons.Contains(addonName);
        }

        // Unlocks the listed add-ons in a fresh scan: isAddon off, addonEdit on, addonName kept (its section and body map
        // place stay). The AAO Merge PhysBone label is kept, so that blocker still holds.
        internal static void Apply(ScanResult scan, ComponentTweakProjectData data)
        {
            if (scan == null || data == null || data.editedAddons == null || data.editedAddons.Count == 0)
                return;
            foreach (PhysBoneInfo pb in scan.physBones)
            {
                if (!pb.isAddon || !IsEdited(data, pb.addonName))
                    continue;
                pb.isAddon = false;
                pb.addonEdit = true;
                pb.addonLabel = pb.aaoMerged ? "AAO: Merge PhysBone" : null;
            }
            foreach (ColliderInfo c in scan.colliders)
            {
                if (!c.isAddon || !IsEdited(data, c.addonName))
                    continue;
                c.isAddon = false;
                c.addonEdit = true;
                c.addonLabel = null;
            }
        }

        // Turns "Edit this add-on" on or off for one add-on, as one Undo step. The caller rescans.
        internal static void Set(ComponentTweakProjectData data, string addonName, bool on)
        {
            if (data == null || string.IsNullOrEmpty(addonName) || IsEdited(data, addonName) == on)
                return;
            Undo.RecordObject(data, UndoName);
            if (data.editedAddons == null)
                data.editedAddons = new System.Collections.Generic.List<string>();
            if (on)
                data.editedAddons.Add(addonName);
            else
                data.editedAddons.RemoveAll(n => n == addonName);
            EditorUtility.SetDirty(data);
            if (AssetDatabase.Contains(data))
                AssetDatabase.SaveAssetIfDirty(data);
        }
    }
}

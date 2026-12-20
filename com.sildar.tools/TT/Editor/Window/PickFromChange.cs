using System;
using System.Collections.Generic;
using System.Linq;

namespace Sildar.ToggleTweak.Editor
{
    // Eyedropper name mapping: turns a change found by the MaterialChangeWatcher into the entry of the property picker.
    internal static class PickFromChange
    {
        // The picker entry for the changed property, or null (a property the picker does not list).
        // forRenderer: the list is named by the animated name (a Renamed property has its final name, per material).
        // Otherwise (Materials window) the list is named by the base name.
        public static PickerItem Find(IEnumerable<PickerItem> items, MaterialChange change, bool forRenderer)
        {
            if (items == null || change.material == null || string.IsNullOrEmpty(change.property))
                return null;
            string baseName = change.property + MaterialPropertyName.Part(change.part);
            List<PickerItem> list = items.ToList();
            if (!forRenderer)
                return list.FirstOrDefault(i => i.name == baseName);

            PickerItem item = Match(list, ColorRadialBuilder.AnimatedName(change.material, baseName), change.material);
            // A locked material already has the final name as its shader property: the name above would get the suffix twice.
            return item ?? Match(list, baseName, change.material);
        }

        // An entry with this name; a Renamed entry also has to belong to this material.
        private static PickerItem Match(List<PickerItem> list, string name, UnityEngine.Material material)
        {
            return list.FirstOrDefault(i => i.name == name
                && (string.IsNullOrEmpty(i.renamedMaterial)
                    || i.renamedMaterial.Split(new[] { ", " }, StringSplitOptions.None).Contains(material.name)));
        }
    }
}

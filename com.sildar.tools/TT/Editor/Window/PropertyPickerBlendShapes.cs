using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // The groups of the BlendShape mode of the picker. The group is the first word of the name: the part before
    // the first separator (_ space . -), or the first word of a CamelCase name. A word used once, and names with
    // no word, go to "Other".
    internal static class BlendShapeGroups
    {
        public const string OtherName = "Other";
        private static readonly char[] Separators = { '_', ' ', '.', '-' };
        private static readonly Regex CamelWord = new Regex("^[A-Z]?[a-z]+(?=[A-Z])");

        public static string Of(string name)
        {
            name = (name ?? "").Trim();
            int cut = name.IndexOfAny(Separators);
            string word = cut > 0 ? name.Substring(0, cut) : CamelWord.Match(name).Value;
            return word.Length > 0 ? char.ToUpperInvariant(word[0]) + word.Substring(1) : OtherName;
        }

        // The groups in alphabetical order, "Other" last.
        public static List<PickerGroup> Split(List<PickerItem> items)
        {
            var groups = new List<PickerGroup>();
            var other = new List<PickerItem>();
            foreach (IGrouping<string, PickerItem> g in items.GroupBy(i => Of(i.name), StringComparer.OrdinalIgnoreCase)
                         .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (g.Count() > 1 && !g.Key.Equals(OtherName, StringComparison.OrdinalIgnoreCase))
                    groups.Add(new PickerGroup { name = g.Key, items = g.ToList() });
                else
                    other.AddRange(g);
            }
            if (other.Count > 0)
                groups.Add(new PickerGroup { name = OtherName, items = other });
            return groups;
        }
    }

    // The data and the window call of the BlendShape picker (the window is PropertyPickerPopup).
    internal static partial class PropertyPicker
    {
        // Viseme shapes ("vrc.") are driven by VRChat, so they are not listed.
        private static bool IsListed(string shapeName)
        {
            return !shapeName.StartsWith("vrc.", StringComparison.OrdinalIgnoreCase);
        }

        public static bool HasBlendShapes(Mesh mesh)
        {
            for (int i = 0; mesh != null && i < mesh.blendShapeCount; i++)
                if (IsListed(mesh.GetBlendShapeName(i)))
                    return true;
            return false;
        }

        public static List<PickerItem> ForBlendShapes(Mesh mesh)
        {
            var items = new List<PickerItem>();
            for (int i = 0; mesh != null && i < mesh.blendShapeCount; i++)
            {
                string shapeName = mesh.GetBlendShapeName(i);
                if (IsListed(shapeName))
                    items.Add(new PickerItem { name = shapeName, display = shapeName, label = shapeName });
            }
            return items;
        }

        // One "BlendShapes" section; entries with a section name (Eyes setup: the face mesh, then other meshes) are listed
        // in their own sections instead, in the order the names first come, the first one open at start.
        public static List<PickerSection> BlendShapeSections(List<PickerItem> items)
        {
            var sections = new List<PickerSection>();
            foreach (PickerItem item in items)
            {
                string title = string.IsNullOrEmpty(item.section) ? "BlendShapes" : item.section;
                PickerSection section = sections.FirstOrDefault(s => s.title == title);
                if (section == null)
                    sections.Add(section = new PickerSection { title = title, openAtStart = sections.Count == 0 && !string.IsNullOrEmpty(item.section) });
                section.items.Add(item);
            }
            return sections;
        }

        public static void ShowBlendShapes(Rect rect, List<PickerItem> items, string filter, string current, Action<PickerItem> onPick)
        {
            PropertyPickerPopup.Show(rect, items, filter, false, false, current, onPick, true, true);
        }
    }
}

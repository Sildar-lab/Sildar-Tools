using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Material list data for the material pickers: entries, filter / search and their texts (MaterialListModel).

    // Text of one entry of a material list (label, info and search), used by MaterialListModel.
    internal static class MaterialListText
    {
        // "(Poiyomi 11.x, unlocked - H - Bangs)": shader, lock state and the renderers that use the material.
        public static string Info(Material material, string rendererNames)
        {
            IShaderAdapter adapter = ShaderAdapters.For(material);
            string state = adapter == null ? "" : adapter.DisplayName + ", " + (adapter.IsLocked(material) ? "locked" : "unlocked");
            return "(" + (state.Length > 0 ? state + " - " : "") + rendererNames + ")";
        }

        public static string Label(Material material, string rendererNames)
        {
            return material.name + "   " + Info(material, rendererNames);
        }

        // The search matches the material name or the renderer names.
        public static bool Matches(Material material, string rendererNames, string search)
        {
            return search.Length == 0 ||
                   material.name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   rendererNames.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    // The data of the material list: the entries, the search text and the checked rows. The UI Toolkit view draws from it.
    internal class MaterialListModel
    {
        public class Entry
        {
            public Material material;
            public string names;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly HashSet<Material> selected = new HashSet<Material>();

        public string search = "";

        public int SelectedCount { get { return selected.Count; } }
        public List<Material> Selected { get { return entries.Where(e => e.material != null && selected.Contains(e.material)).Select(e => e.material).ToList(); } }

        public MaterialListModel(GameObject avatar, IEnumerable<Material> materials)
        {
            foreach (Material material in materials.Where(m => m != null))
                entries.Add(new Entry { material = material, names = ColorRadialBuilder.RendererNames(avatar, material) });
        }

        // The check box of a row.
        public bool IsOn(Material material)
        {
            return selected.Contains(material);
        }

        // Replaces the checked rows. Materials that are not in the list are ignored.
        public void SetSelected(IEnumerable<Material> materials)
        {
            selected.Clear();
            foreach (Material material in materials)
                if (entries.Any(e => e.material == material))
                    selected.Add(material);
        }

        public void SetSelected(Material material, bool value)
        {
            if (value) selected.Add(material); else selected.Remove(material);
        }

        public void ClearSelection()
        {
            selected.Clear();
        }

        // Checks the rows that match the search (the hidden rows are not changed).
        public void SelectVisible()
        {
            foreach (Entry entry in Visible())
                selected.Add(entry.material);
        }

        // The rows that match the search, the checked rows first.
        public List<Entry> Visible()
        {
            string text = (search ?? "").Trim();
            // A material deleted while the window is open is skipped (it threw MissingReferenceException; audit POP-7).
            return entries.Where(e => e.material != null && MaterialListText.Matches(e.material, e.names, text))
                .OrderBy(e => selected.Contains(e.material) ? 0 : 1).ToList();
        }

        public string EmptyText()
        {
            return (search ?? "").Trim().Length > 0 ? "No material matches the search." : "No materials found on this avatar.";
        }
    }
}

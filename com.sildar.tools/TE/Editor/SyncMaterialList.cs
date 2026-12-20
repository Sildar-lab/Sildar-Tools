#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // One group of the Sync targets: the materials of one renderer, or "Other materials" (Renderer null) for materials no
    // renderer of the list holds (added as a material or a folder). A material on two renderers is in both groups.
    internal class SyncTargetGroup
    {
        public string Key;        // SyncMaterialList.GroupKey: the fold state is kept by it
        public string Name;
        public Renderer Renderer; // null = "Other materials"
        public readonly List<Material> Materials = new List<Material>();
    }

    // The list model of the Sync tab: search text, checked targets, one source, targets grouped by renderer. Not a copy of
    // Toggle Tweak's MaterialListModel (that one holds a selection and a search, not groups by renderer); TE's assembly needs Core only. One tick per material (Checked), so a material shown in two groups is ticked in both.
    internal class SyncMaterialList
    {
        internal const string OtherGroupName = "Other materials";
        internal const string OtherGroupKey = "other";

        public Material Source;
        public string Search = "";
        public readonly HashSet<Material> Checked = new HashSet<Material>();
        public readonly HashSet<string> Folded = new HashSet<string>();   // GroupKey of each folded group

        // A locked (optimized) Poiyomi material: Sync skips it, so it is never ticked.
        internal static bool IsLocked(Material m)
        {
            return m != null && PoiVersion.IsPoiyomi(m) && ShaderLock.IsLocked(m);
        }

        // The key of a group (kept through a compile): the renderer's GlobalObjectId, or OtherGroupKey. A renderer not saved
        // yet has no file id (every such id would be equal), so it gets its instance id instead.
        internal static string GroupKey(Renderer renderer)
        {
            if (renderer == null) return OtherGroupKey;
            UnityEditor.GlobalObjectId id = UnityEditor.GlobalObjectId.GetGlobalObjectIdSlow(renderer);
            return id.targetObjectId != 0 ? id.ToString() : "i" + renderer.GetInstanceID();
        }

        // Targets grouped by renderer, in the order of the list; "Other materials" last. The source, deleted materials and
        // renderers, and renderers that no longer hold the material are left out. Search hides materials, and a group with
        // none left.
        public List<SyncTargetGroup> Groups(IEnumerable<MaterialEntry> entries)
        {
            var groups = new List<SyncTargetGroup>();
            var byRenderer = new Dictionary<Renderer, SyncTargetGroup>();
            var other = new SyncTargetGroup { Key = OtherGroupKey, Name = OtherGroupName };
            var seen = new HashSet<Material>();
            string needle = (Search ?? "").Trim();
            foreach (MaterialEntry e in entries)
            {
                Material m = e != null ? e.Material : null;
                if (m == null || m == Source || !seen.Add(m)) continue;
                if (needle.Length > 0 && m.name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool placed = false;
                foreach (Renderer r in e.Renderers)
                {
                    if (r == null || Array.IndexOf(r.sharedMaterials, m) < 0) continue;
                    SyncTargetGroup g;
                    if (!byRenderer.TryGetValue(r, out g))
                    {
                        g = new SyncTargetGroup { Key = GroupKey(r), Name = r.name, Renderer = r };
                        byRenderer[r] = g;
                        groups.Add(g);
                    }
                    if (!g.Materials.Contains(m)) g.Materials.Add(m);
                    placed = true;
                }
                if (!placed) other.Materials.Add(m);
            }
            if (other.Materials.Count > 0) groups.Add(other);
            return groups;
        }

        // Every material of the groups, once each.
        public static List<Material> MaterialsOf(IEnumerable<SyncTargetGroup> groups)
        {
            var result = new List<Material>();
            var seen = new HashSet<Material>();
            foreach (SyncTargetGroup g in groups)
                foreach (Material m in g.Materials)
                    if (seen.Add(m)) result.Add(m);
            return result;
        }

        // The counts behind a group box (a group, or Select all): ticked of tickable, locked and deleted ones left out.
        // ToggleTweakUi.SetGroupBox turns them into [x] / [ ] / [-]; total 0 (all locked) greys the box.
        public void TickCounts(IEnumerable<Material> materials, out int ticked, out int tickable)
        {
            ticked = 0;
            tickable = 0;
            foreach (Material m in materials)
            {
                if (m == null || IsLocked(m)) continue;
                tickable++;
                if (Checked.Contains(m)) ticked++;
            }
        }

        // Ticks or unticks the materials (a group, or Select all over every group); locked ones are skipped.
        public void SetTicked(IEnumerable<Material> materials, bool on)
        {
            foreach (Material m in materials)
            {
                if (m == null || m == Source) continue;
                if (!on) Checked.Remove(m);
                else if (!IsLocked(m)) Checked.Add(m);
            }
        }

        public bool IsFolded(SyncTargetGroup group) { return group != null && Folded.Contains(group.Key); }

        public void SetFolded(SyncTargetGroup group, bool folded)
        {
            if (group == null) return;
            if (folded) Folded.Add(group.Key); else Folded.Remove(group.Key);
        }

        // Collapse all / Expand all.
        public void SetAllFolded(IEnumerable<SyncTargetGroup> groups, bool folded) { foreach (SyncTargetGroup g in groups) SetFolded(g, folded); }

        // Checked targets that still exist and are not the source (the search text does not hide a ticked row from the count).
        public List<Material> CheckedTargets(IEnumerable<Material> all)
        {
            var result = new List<Material>();
            var seen = new HashSet<Material>();
            foreach (Material m in all)
                if (m != null && m != Source && Checked.Contains(m) && seen.Add(m)) result.Add(m);
            return result;
        }
    }

    // Poiyomi facts about a material, from its shader. Copied and cut down from Toggle Tweak's Poiyomi template
    // (ShaderTemplates.SetPoiyomi): a material is Poiyomi when the shader name contains "poiyomi"; the version is the number in
    // the description of the property shader_master_label ("Poiyomi 11.0.35" -> major 11).
    internal static class PoiVersion
    {
        private static readonly Regex Number = new Regex(@"(\d+)\.\d+");

        internal static bool IsPoiyomi(Material material)
        {
            return material != null && material.shader != null
                && material.shader.name.IndexOf("poiyomi", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Major version, 0 when it cannot be read (locked shaders, other shaders).
        internal static int Major(Material material)
        {
            if (material == null || material.shader == null) return 0;
            Shader shader = material.shader;
            int index = shader.FindPropertyIndex("shader_master_label");
            if (index < 0) return 0;
            Match match = Number.Match(shader.GetPropertyDescription(index) ?? "");
            int major;
            return match.Success && int.TryParse(match.Groups[1].Value, out major) ? major : 0;
        }

        // "Poiyomi 11", "Poiyomi" (version unknown) or the plain shader name for other shaders.
        internal static string Family(Material material)
        {
            if (material == null || material.shader == null) return "";
            if (!IsPoiyomi(material)) return material.shader.name;
            int major = Major(material);
            return major > 0 ? "Poiyomi " + major : "Poiyomi";
        }
    }
}
#endif

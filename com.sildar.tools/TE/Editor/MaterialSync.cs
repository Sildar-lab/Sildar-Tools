#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sildar.TextureExtractor
{
    // Write logic of the Sync tab: build a plan (what changes, what is skipped and why) and apply it with one Undo step;
    // keywords follow the copied value. The plan's data classes come first, MaterialSync itself is further down.

    // One value that will change in one material.
    internal class SyncChange
    {
        public Material Target;
        public SyncProperty Property;
        public object Value;          // float, int, Color, Vector4 or Texture (null = no texture)
        public Vector4 ScaleOffset;   // textures only: x, y = tiling, z, w = offset
        public string OldText;
        public string NewText;
        public string SourceMark = "";   // the source's Poiyomi mark of this property: "", "Animated" or "Renamed" (copied to the target)
        public bool MarkOnly;            // the value is already the same: only the mark changes
    }

    // What a Sync would do, and what it skips and why. Built by MaterialSync.BuildPlan, run by MaterialSync.Apply.
    internal class SyncPlan
    {
        public bool SourceLocked;                                           // a locked source cannot be read: nothing is planned
        public readonly List<SyncChange> Changes = new List<SyncChange>();
        public readonly List<Material> SkippedLocked = new List<Material>();
        public readonly List<Material> SkippedReadOnly = new List<Material>();
        public readonly List<Material> SkippedNoLilToon = new List<Material>(); // Multi targets: lilToon's setup is not in the project, so their keywords could not be set
        public readonly List<Material> KeywordFailed = new List<Material>();    // Multi targets whose keyword setup failed in Apply (values are still copied)
        public readonly List<string> SkippedMissing = new List<string>();    // "Material: _Property (reason)"
        public readonly List<string> NotCopied = new List<string>();         // properties with a keyword drawer we do not understand

        public readonly List<string> OffGroups = new List<string>();        // "Matcap 0 (3 materials)": copied values the target does not show yet (its on/off switch is off)
        public readonly List<Material> MissingMaterials = new List<Material>(); // targets that lack at least one chosen property

        public int MaterialsChanged { get { return Changes.Select(c => c.Target).Distinct().Count(); } }

        // The one-line summary of the preview: "Will change 23 values in 5 materials. Skipped: 1 locked, 2 without all these properties."
        public string Summary()
        {
            if (SourceLocked) return "The source is locked (optimized): nothing can be read from it.";
            string text = Changes.Count == 0
                ? "Nothing to change."
                : "Will change " + Changes.Count + (Changes.Count == 1 ? " value" : " values") + " in " + MaterialsChanged + (MaterialsChanged == 1 ? " material." : " materials.");
            string skips = SkipText();
            if (skips.Length > 0) text += " " + skips;
            if (OffGroups.Count > 0 && Changes.Count > 0) text += " Switched off in the targets: " + string.Join(", ", OffGroups.ToArray()) + ".";
            return text;
        }

        // "Skipped: 1 locked, 2 without all these properties." or "" when nothing was skipped.
        public string SkipText()
        {
            var skipped = new List<string>();
            if (SkippedLocked.Count > 0) skipped.Add(SkippedLocked.Count + " locked");
            if (SkippedReadOnly.Count > 0) skipped.Add(SkippedReadOnly.Count + " read-only");
            if (SkippedNoLilToon.Count > 0) skipped.Add(SkippedNoLilToon.Count + " Multi without lilToon");
            if (MissingMaterials.Count > 0) skipped.Add(MissingMaterials.Count + " without all these properties");
            if (NotCopied.Count > 0) skipped.Add(NotCopied.Count + " not copyable");
            return skipped.Count > 0 ? "Skipped: " + string.Join(", ", skipped.ToArray()) + "." : "";
        }

        public bool HasWarnings { get { return OffGroups.Count > 0 && Changes.Count > 0; } }

        public bool HasSkips { get { return SkippedLocked.Count + SkippedReadOnly.Count + SkippedNoLilToon.Count + MissingMaterials.Count + NotCopied.Count > 0; } }

        // "" or the warning for Multi targets whose keywords could not be set after the copy.
        public string KeywordWarningText()
        {
            return KeywordFailed.Count == 0 ? "" : "Keywords not set on " + KeywordFailed.Count + (KeywordFailed.Count == 1 ? " Multi material" : " Multi materials") + " (lilToon's setup failed): open it in lilToon once.";
        }
    }

    // Write logic of the Sync tab: copy ticked shader properties from a source material to target materials.
    // No dialogs, no window state. A change keeps the material keywords in line with the copied value.
    internal static class MaterialSync
    {
        // Test seams: lilToon's keyword setup for a Multi target and whether it exists (reflection, so tests can fake both).
        internal static System.Func<Material, bool> SetupKeywords = LilToonMultiSetup.Run;
        internal static System.Func<bool> SetupAvailable = LilToonMultiSetup.IsAvailable;

        // Builds the plan. Nothing is changed. Targets that are the source, locked, read-only or lack a property are skipped.
        internal static SyncPlan BuildPlan(Material source, IEnumerable<Material> targets, IEnumerable<SyncProperty> chosen)
        {
            var plan = new SyncPlan();
            if (source == null || source.shader == null) return plan;
            if (ShaderLock.IsLocked(source)) { plan.SourceLocked = true; return plan; }

            var properties = new List<SyncProperty>();
            foreach (SyncProperty p in chosen)
            {
                if (p.KeywordUnsupported) { if (!plan.NotCopied.Contains(p.Name)) plan.NotCopied.Add(p.Name); }
                else properties.Add(p);
            }

            foreach (Material target in targets.Where(t => t != null).Distinct())
            {
                if (target == source || target.shader == null) continue;
                if (ShaderLock.IsLocked(target)) { plan.SkippedLocked.Add(target); continue; }
                if (!TextureTransfer.IsEditableMaterial(target)) { plan.SkippedReadOnly.Add(target); continue; }
                if (SyncShaders.FamilyOf(target) == SyncFamily.LilToonMulti && !SetupAvailable()) { plan.SkippedNoLilToon.Add(target); continue; }

                foreach (SyncProperty p in properties)
                {
                    string problem = Problem(source, target, p);
                    if (problem != null)
                    {
                        plan.SkippedMissing.Add(target.name + ": " + p.Name + " (" + problem + ")");
                        if (!plan.MissingMaterials.Contains(target)) plan.MissingMaterials.Add(target);
                        continue;
                    }

                    SyncChange change = ReadChange(source, target, p);
                    if (change != null) plan.Changes.Add(change);
                }
            }
            FindSwitchedOffGroups(plan, source, properties);
            return plan;
        }

        // A group (Matcap 0, CubeMap, ...) has its own on/off switch. Values copied into a target where that switch is off change
        // nothing you can see. Reported in the summary; the switch itself is a normal row the user can tick.
        private static void FindSwitchedOffGroups(SyncPlan plan, Material source, List<SyncProperty> chosen)
        {
            var chosenNames = new HashSet<string>(chosen.Select(c => c.Name));
            var changedGroups = plan.Changes.Where(c => c.Property.SubSwitch != null && !chosenNames.Contains(c.Property.SubSwitch))
                .Select(c => new { c.Target, Label = c.Property.SubSection, Switch = c.Property.SubSwitch }).Distinct();
            var counts = new Dictionary<string, int>();
            foreach (var g in changedGroups)
            {
                if (!g.Target.HasProperty(g.Switch) || !source.HasProperty(g.Switch)) continue;
                if (Mathf.Approximately(g.Target.GetFloat(g.Switch), 0f) && !Mathf.Approximately(source.GetFloat(g.Switch), 0f))
                {
                    int n;
                    counts.TryGetValue(g.Label, out n);
                    counts[g.Label] = n + 1;
                }
            }
            foreach (KeyValuePair<string, int> pair in counts)
                plan.OffGroups.Add(pair.Key + " (" + pair.Value + (pair.Value == 1 ? " material)" : " materials)"));
        }

        // Applies the plan: one Undo step for all materials, each changed material saved. Returns the number of values written.
        internal static int Apply(SyncPlan plan)
        {
            if (plan == null || plan.Changes.Count == 0) return 0;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Texture Extractor: sync");

            int written = 0;
            foreach (IGrouping<Material, SyncChange> byMaterial in plan.Changes.GroupBy(c => c.Target))
            {
                Material target = byMaterial.Key;
                if (target == null) continue; // destroyed since the plan was built: the others still get their values (review #16)
                Undo.RecordObject(target, "Texture Extractor: sync");
                foreach (SyncChange change in byMaterial) Write(target, change);
                EditorUtility.SetDirty(target);
                written += byMaterial.Count();
            }

            // Multi turns its features on with shader keywords: lilToon's own setup sets them, inside the same Undo step.
            foreach (Material target in plan.Changes.Select(c => c.Target).Distinct())
            {
                if (target == null || SyncShaders.FamilyOf(target) != SyncFamily.LilToonMulti) continue;
                Undo.RecordObject(target, "Texture Extractor: sync"); // before the setup, so Ctrl+Z restores the keywords
                if (!SetupKeywords(target)) plan.KeywordFailed.Add(target);
                EditorUtility.SetDirty(target);
            }

            Undo.CollapseUndoOperations(group);
            // Only the synced materials, not other unsaved work in the project (TE-7).
            foreach (Material target in plan.Changes.Select(c => c.Target).Distinct())
                if (target != null) AssetDatabase.SaveAssetIfDirty(target);
            return written; // below plan.Changes.Count when a target was destroyed
        }

        // null = the target can take this property; otherwise the reason it cannot.
        private static string Problem(Material source, Material target, SyncProperty p)
        {
            int sourceIndex = source.shader.FindPropertyIndex(p.Name);
            int targetIndex = target.shader.FindPropertyIndex(p.Name);
            if (sourceIndex < 0) return "not in the source";
            if (targetIndex < 0) return "not in this shader";
            if (Kind(source.shader.GetPropertyType(sourceIndex)) != Kind(target.shader.GetPropertyType(targetIndex)))
                return "other type";
            if (target.isVariant && target.IsPropertyLocked(p.Name)) return "locked by the parent material";
            if (MaterialSyncSections.KeywordsIn(target.shader, p.Name).KeywordUnsupported) return "keyword not copyable in this shader";
            return null;
        }

        // Float and Range are the same kind of value.
        private static ShaderPropertyType Kind(ShaderPropertyType type)
        {
            return type == ShaderPropertyType.Range ? ShaderPropertyType.Float : type;
        }

        // The change for one property (value and / or mark), or null when the target already has both.
        private static SyncChange ReadChange(Material source, Material target, SyncProperty p)
        {
            SyncChange change = ReadValueChange(source, target, p);
            string sourceMark = MarkOf(source, p.Name);
            string targetMark = MarkOf(target, p.Name);
            // The source's mark is copied; a target mark is never removed (audit SYN-5), but Animated <-> Renamed follows the source.
            if (sourceMark.Length == 0 || sourceMark == targetMark)
            {
                if (change != null) change.SourceMark = "";
                return change;
            }
            if (change == null)
            {
                change = new SyncChange { Target = target, Property = p, MarkOnly = true };
                change.OldText = "mark: " + (targetMark.Length == 0 ? "none" : targetMark);
                change.NewText = "mark: " + sourceMark;
            }
            change.SourceMark = sourceMark;
            return change;
        }

        // Poiyomi keeps a property's mark as a material tag "<property>Animated": "1" = Animated, "2" = Renamed. Some materials keep it under
        // the locked name "<property>_<suffix>Animated" (adapted from Toggle Tweak's ProfileShaderAdapter.GetAnimatedMark).
        internal static string MarkOf(Material material, string property)
        {
            if (material == null || string.IsNullOrEmpty(property)) return "";
            string tag = material.GetTag(property + AnimatedSuffix, false, "");
            if (tag.Length == 0)
                tag = material.GetTag(property + "_" + RenameSuffix(material) + AnimatedSuffix, false, "");
            if (tag == "1") return "Animated";
            if (tag == "2") return "Renamed";
            return "";
        }

        // The suffix Poiyomi adds to a Renamed property: the "thry_rename_suffix" tag or the material name, spaces removed, other bytes in hex.
        private static string RenameSuffix(Material material)
        {
            string s = material.GetTag("thry_rename_suffix", false, material.name) ?? "";
            s = s.Trim().Replace(" ", "");
            var cleaned = new System.Text.StringBuilder();
            foreach (byte b in System.Text.Encoding.UTF8.GetBytes(s))
            {
                bool word = b >= 65 && b <= 122 && b != 91 && b != 92 && b != 93 && b != 94 && b != 96;
                bool digit = b >= 48 && b <= 57;
                if (word || digit) cleaned.Append((char)b); else cleaned.Append(b.ToString("X2"));
            }
            return cleaned.ToString();
        }

        private static SyncChange ReadValueChange(Material source, Material target, SyncProperty p)
        {
            string name = p.Name;
            var change = new SyncChange { Target = target, Property = p };
            switch (Kind(p.Type))
            {
                case ShaderPropertyType.Float:
                {
                    float value = source.GetFloat(name), old = target.GetFloat(name);
                    // Same value but the keyword does not match it: still a change, so the keyword is put right (audit SYN-1).
                    bool same = Mathf.Approximately(value, old);
                    if (same && !KeywordsWrong(target, name, value)) return null;
                    change.Value = value;
                    change.OldText = Text(old) + (same ? " (keyword wrong)" : ""); change.NewText = Text(value);
                    return change;
                }
                case ShaderPropertyType.Int:
                {
                    int value = GetInt(source, name), old = GetInt(target, name);
                    bool same = value == old;
                    if (same && !KeywordsWrong(target, name, value)) return null;
                    change.Value = value;
                    change.OldText = old + (same ? " (keyword wrong)" : ""); change.NewText = value.ToString();
                    return change;
                }
                case ShaderPropertyType.Color:
                {
                    Color value = source.GetColor(name), old = target.GetColor(name);
                    if (value == old) return null;
                    change.Value = value;
                    change.OldText = Text(old); change.NewText = Text(value);
                    return change;
                }
                case ShaderPropertyType.Vector:
                {
                    Vector4 value = source.GetVector(name), old = target.GetVector(name);
                    if (value == old) return null;
                    change.Value = value;
                    change.OldText = Text(old); change.NewText = Text(value);
                    return change;
                }
                case ShaderPropertyType.Texture:
                {
                    Texture value = source.GetTexture(name), old = target.GetTexture(name);
                    Vector4 scaleOffset = ScaleOffset(source, name), oldScaleOffset = ScaleOffset(target, name);
                    if (value == old && scaleOffset == oldScaleOffset) return null;
                    change.Value = value;
                    change.ScaleOffset = scaleOffset;
                    change.OldText = TextureText(old, oldScaleOffset); change.NewText = TextureText(value, scaleOffset);
                    return change;
                }
            }
            return null;
        }

        private static void Write(Material target, SyncChange change)
        {
            string name = change.Property.Name;
            if (!change.MarkOnly) WriteValue(target, name, change);
            // The mark of the source is copied (a mark the target has but the source lacks is never removed, audit SYN-5).
            if (change.SourceMark.Length > 0)
                target.SetOverrideTag(name + AnimatedSuffix, change.SourceMark == "Renamed" ? "2" : "1");
        }

        private static void WriteValue(Material target, string name, SyncChange change)
        {
            switch (Kind(change.Property.Type))
            {
                case ShaderPropertyType.Float:
                    float number = (float)change.Value;
                    target.SetFloat(name, number);
                    SetKeywords(target, name, number);
                    break;
                case ShaderPropertyType.Int:
                    SetInt(target, name, (int)change.Value);
                    SetKeywords(target, name, (int)change.Value); // audit SYN-1: Int toggles have keywords too
                    break;
                case ShaderPropertyType.Color:
                    target.SetColor(name, (Color)change.Value);
                    break;
                case ShaderPropertyType.Vector:
                    target.SetVector(name, (Vector4)change.Value);
                    break;
                case ShaderPropertyType.Texture:
                    target.SetTexture(name, change.Value as Texture);
                    target.SetTextureScale(name, new Vector2(change.ScaleOffset.x, change.ScaleOffset.y));
                    target.SetTextureOffset(name, new Vector2(change.ScaleOffset.z, change.ScaleOffset.w));
                    break;
            }
        }

        private const string AnimatedSuffix = "Animated";

        // True when the target's keywords for this property do not match the value (its own drawer, audit SYN-4).
        private static bool KeywordsWrong(Material target, string name, float value)
        {
            SyncProperty k = MaterialSyncSections.KeywordsIn(target.shader, name);
            if (!string.IsNullOrEmpty(k.Keyword) && target.IsKeywordEnabled(k.Keyword) != (value != 0f)) return true;
            if (k.EnumKeywords != null)
            {
                int chosen = Mathf.RoundToInt(value);
                for (int i = 0; i < k.EnumKeywords.Length; i++)
                    if (target.IsKeywordEnabled(k.EnumKeywords[i]) != (i == chosen)) return true;
            }
            return false;
        }

        // Toggle: the keyword follows "value is not 0". KeywordEnum: only the keyword of the chosen value is on.
        private static void SetKeywords(Material target, string name, float value)
        {
            SyncProperty p = MaterialSyncSections.KeywordsIn(target.shader, name);
            if (!string.IsNullOrEmpty(p.Keyword))
            {
                if (value != 0f) target.EnableKeyword(p.Keyword); else target.DisableKeyword(p.Keyword);
            }
            if (p.EnumKeywords != null)
            {
                int chosen = Mathf.RoundToInt(value);
                for (int i = 0; i < p.EnumKeywords.Length; i++)
                {
                    if (i == chosen) target.EnableKeyword(p.EnumKeywords[i]); else target.DisableKeyword(p.EnumKeywords[i]);
                }
            }
        }

        // An Int shader property is stored as a real integer in some materials and as a float in others (the property
        // sheet decides), and the wrong accessor throws. So ask the material which one it holds.
        internal static int GetInt(Material m, string name)
        {
            return m.HasInteger(name) ? m.GetInteger(name) : Mathf.RoundToInt(m.GetFloat(name));
        }

        internal static void SetInt(Material m, string name, int value)
        {
            if (m.HasInteger(name)) m.SetInteger(name, value); else m.SetFloat(name, value);
        }

        private static Vector4 ScaleOffset(Material m, string name)
        {
            Vector2 scale = m.GetTextureScale(name), offset = m.GetTextureOffset(name);
            return new Vector4(scale.x, scale.y, offset.x, offset.y);
        }

        internal static string Text(float value) { return value.ToString("0.###"); }

        internal static string Text(Color value) { return "#" + ColorUtility.ToHtmlStringRGBA(value); }

        internal static string Text(Vector4 value)
        {
            return "(" + Text(value.x) + ", " + Text(value.y) + ", " + Text(value.z) + ", " + Text(value.w) + ")";
        }

        private static string TextureText(Texture texture, Vector4 scaleOffset)
        {
            return (texture != null ? texture.name : "None") + " " + Text(scaleOffset);
        }
    }
}
#endif

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Knowledge about one shader family (Poiyomi now, lilToon later).
    internal interface IShaderAdapter
    {
        // Short name shown in the window, for example "Poiyomi".
        string DisplayName { get; }

        bool Handles(Material material);

        // True when the material uses a locked (optimized) shader.
        bool IsLocked(Material material);

        // True when this shader needs a property to be marked before it can be animated.
        bool NeedsAnimatedMark { get; }

        // "" = not marked, "Animated", or "Renamed".
        string GetAnimatedMark(Material material, string property);

        // Sets the mark ("Animated" or "Renamed"). Returns false when the material is locked.
        bool SetMark(Material material, string property, string mark);

        // True when the shader's own editor code can lock and unlock materials (Thry's ShaderOptimizer for Poiyomi).
        bool CanSetLocked { get; }

        // Locks or unlocks the materials with the shader's own editor code. Returns false when that is not possible.
        bool SetLocked(IList<Material> materials, bool locked);

        // The name a "Renamed" property has after locking, or null if this property is never renamed.
        string GetRenamedName(Material material, string property);

        // The suffix that renamed properties of this material get (without the "_").
        string GetRenameSuffix(Material material);

        // Every property that is marked in this material: name -> "Animated" or "Renamed".
        Dictionary<string, string> GetMarkedProperties(Material material);

        // Float properties that are often used for toggles and sliders, in the order to show them.
        // A name that ends with "*" means "every property that starts with this text".
        // "|Name" at the end puts the matching properties in a sub-menu with that name.
        string[] CommonProperties { get; }

        // Readable label and optional range for a property or Vector part (from the template), or false.
        bool TryGetPropertyInfo(string name, out string label, out bool hasRange, out float min, out float max);
    }

    internal static class ShaderAdapters
    {
        // The adapter for the shader of this material, from the shader templates (null = unknown shader).
        // When no template exists at all, the default templates are created first.
        public static IShaderAdapter For(Material material)
        {
            if (material == null || material.shader == null)
                return null;
            if (ShaderTemplates.All.Count == 0 && ShaderTemplates.CreateDefaults() == 0)
                return null;
            return ShaderTemplates.Find(material.shader);
        }

        // Removes the editor markup that some shaders add to display names,
        // for example "Hue--{reference_property:_X}" becomes "Hue".
        public static string CleanLabel(string description, string fallback)
        {
            if (string.IsNullOrEmpty(description))
                return fallback;

            string text = description;
            int markup = text.IndexOf("--{", StringComparison.Ordinal);
            if (markup >= 0)
                text = text.Substring(0, markup);
            text = text.Replace("/", "-").Trim();
            return text.Length == 0 ? fallback : text;
        }

        private static int CommonIndex(IShaderAdapter adapter, string property)
        {
            if (adapter == null)
                return -1;

            string[] common = adapter.CommonProperties;
            for (int i = 0; i < common.Length; i++)
            {
                string entry = common[i];
                int bar = entry.IndexOf('|');
                if (bar >= 0)
                    entry = entry.Substring(0, bar);
                if (entry.EndsWith("*"))
                {
                    if (property.StartsWith(entry.Substring(0, entry.Length - 1), StringComparison.Ordinal))
                        return i;
                }
                else if (entry == property)
                {
                    return i;
                }
            }
            return -1;
        }

        private static bool IsFloatType(UnityEngine.Rendering.ShaderPropertyType type)
        {
            return type == UnityEngine.Rendering.ShaderPropertyType.Float ||
                   type == UnityEngine.Rendering.ShaderPropertyType.Range;
        }

        private static readonly string[] PartLetters = { "X", "Y", "Z", "W" };

        // The picker entries of one shader property: one for a Float/Range, four for a Vector (.x .y .z .w).
        // A template can give readable labels and ranges. 'name' is the name to animate (maybe renamed).
        private static List<ShaderFloatProperty> EntriesFor(Shader shader, int index, string name, IShaderAdapter adapter)
        {
            var list = new List<ShaderFloatProperty>();
            var type = shader.GetPropertyType(index);
            if (IsFloatType(type) || type == UnityEngine.Rendering.ShaderPropertyType.Color)
            {
                list.Add(Describe(shader, index, name));
            }
            else if (type == UnityEngine.Rendering.ShaderPropertyType.Vector)
            {
                string label = CleanLabel(shader.GetPropertyDescription(index), name);
                for (int part = 0; part < 4; part++)
                    list.Add(new ShaderFloatProperty
                    {
                        name = name + MaterialPropertyName.Part(part),
                        label = label + " " + PartLetters[part]
                    });
            }

            if (adapter != null)
            {
                foreach (ShaderFloatProperty entry in list)
                {
                    // The template knows the base name (without rename suffix): try both.
                    if (adapter.TryGetPropertyInfo(entry.name, out string label, out bool hasRange, out float min, out float max) ||
                        adapter.TryGetPropertyInfo(shader.GetPropertyName(index) + MaterialPropertyName.Part(MaterialPropertyName.Base(entry.name, out int part) == entry.name ? -1 : part),
                            out label, out hasRange, out min, out max))
                    {
                        if (!string.IsNullOrEmpty(label))
                            entry.label = label;
                        if (hasRange)
                        {
                            entry.isRange = true;
                            entry.min = min;
                            entry.max = max;
                        }
                    }
                }
            }
            return list;
        }

        private static bool IsPickable(UnityEngine.Rendering.ShaderPropertyType type)
        {
            return IsFloatType(type) || type == UnityEngine.Rendering.ShaderPropertyType.Vector ||
                   type == UnityEngine.Rendering.ShaderPropertyType.Color;
        }

        private static ShaderFloatProperty Describe(Shader shader, int index, string animatedName)
        {
            var type = shader.GetPropertyType(index);
            var entry = new ShaderFloatProperty
            {
                name = animatedName,
                label = CleanLabel(shader.GetPropertyDescription(index), animatedName),
                isRange = type == UnityEngine.Rendering.ShaderPropertyType.Range,
                isColor = type == UnityEngine.Rendering.ShaderPropertyType.Color
            };
            if (entry.isRange)
            {
                Vector2 limits = shader.GetPropertyRangeLimits(index);
                entry.min = limits.x;
                entry.max = limits.y;
            }
            return entry;
        }

        // Remembers the current value of the property in this material, for the text in the picker
        // (a color is shown as hex).
        private static void AddCurrentValue(ShaderFloatProperty entry, Material material, string name)
        {
            if (!entry.isColor)
                entry.AddValue(material.name, MaterialPropertyName.Get(material, name));
            else if (entry.colorText.Length == 0 && material.HasProperty(name))
                entry.colorText = "= " + ColorHex.Format(material.GetColor(name));
        }

        // Float properties that are marked Animated or Renamed in the materials of the renderer.
        // A Renamed property is listed with the name it has after locking.
        public static List<ShaderFloatProperty> GetMarkedFloatProperties(Renderer renderer)
        {
            var byName = new Dictionary<string, ShaderFloatProperty>();
            if (renderer == null)
                return new List<ShaderFloatProperty>();

            foreach (Material material in renderer.sharedMaterials.Distinct())
            {
                IShaderAdapter adapter = For(material);
                if (adapter == null)
                    continue;

                Shader shader = material.shader;
                string suffix = "_" + adapter.GetRenameSuffix(material);
                var seen = new HashSet<string>();
                foreach (KeyValuePair<string, string> marked in adapter.GetMarkedProperties(material))
                {
                    string baseName = marked.Key;
                    string animatedName = baseName;
                    // A tag kept under the locked name ("<base>_<suffix>"): the property is the base one, listed once.
                    if (suffix.Length > 1 && baseName.Length > suffix.Length && baseName.EndsWith(suffix, StringComparison.Ordinal))
                    {
                        string stripped = baseName.Substring(0, baseName.Length - suffix.Length);
                        if (adapter.GetRenamedName(material, stripped) == baseName)
                            baseName = stripped;
                    }
                    if (!seen.Add(baseName))
                        continue;
                    if (marked.Value == "Renamed")
                        animatedName = adapter.GetRenamedName(material, baseName) ?? baseName;

                    // Locked: the shader has the final name. Unlocked: it still has the base name.
                    int index = shader.FindPropertyIndex(animatedName);
                    if (index < 0)
                        index = shader.FindPropertyIndex(baseName);
                    if (index < 0 || !IsPickable(shader.GetPropertyType(index)))
                        continue;

                    foreach (ShaderFloatProperty described in EntriesFor(shader, index, animatedName, adapter))
                    {
                        if (!byName.TryGetValue(described.name, out ShaderFloatProperty entry))
                        {
                            entry = described;
                            entry.mark = marked.Value;
                            byName[entry.name] = entry;
                        }
                        entry.materials = entry.materials.Length == 0 ? material.name : entry.materials + ", " + material.name;

                        // Locked: the value is stored under the final name. Unlocked: under the base name.
                        string partName = MaterialPropertyName.Base(entry.name, out int part) == entry.name ? "" : MaterialPropertyName.Part(part);
                        if (material.HasProperty(animatedName))
                            AddCurrentValue(entry, material, animatedName + partName);
                        else if (material.HasProperty(baseName))
                            AddCurrentValue(entry, material, baseName + partName);
                    }
                }
            }

            return byName.Values
                .OrderBy(p => p.mark == "Animated" ? 0 : 1)
                .ThenBy(p => p.label, StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.name, StringComparer.Ordinal)
                .ToList();
        }

        // Float and Range properties of the shaders of a renderer, without hidden properties.
        // Common properties of a known shader come first.
        public static List<ShaderFloatProperty> GetFloatProperties(Renderer renderer, out IShaderAdapter adapter)
        {
            adapter = null;
            var result = new List<ShaderFloatProperty>();
            if (renderer == null)
                return result;

            var seen = new Dictionary<string, ShaderFloatProperty>();
            foreach (Material material in renderer.sharedMaterials.Distinct())
            {
                if (material == null || material.shader == null)
                    continue;

                IShaderAdapter materialAdapter = For(material);
                if (adapter == null)
                    adapter = materialAdapter;

                Shader shader = material.shader;
                int count = shader.GetPropertyCount();
                for (int i = 0; i < count; i++)
                {
                    if (!IsPickable(shader.GetPropertyType(i)))
                        continue;
                    if ((shader.GetPropertyFlags(i) & UnityEngine.Rendering.ShaderPropertyFlags.HideInInspector) != 0)
                        continue;

                    string propertyName = shader.GetPropertyName(i);
                    foreach (ShaderFloatProperty described in EntriesFor(shader, i, propertyName, materialAdapter))
                    {
                        string name = described.name;
                        if (seen.TryGetValue(name, out ShaderFloatProperty existing))
                        {
                            AddCurrentValue(existing, material, name);
                            continue;
                        }

                        ShaderFloatProperty entry = described;
                        AddCurrentValue(entry, material, name);
                        seen[name] = entry;
                        entry.commonOrder = CommonIndex(materialAdapter, name);
                        entry.common = entry.commonOrder >= 0;
                        if (entry.common)
                        {
                            entry.commonTemplate = materialAdapter.DisplayName;
                            entry.commonTemplateMarks = materialAdapter.NeedsAnimatedMark;
                            string rule = materialAdapter.CommonProperties[entry.commonOrder];
                            int bar = rule.IndexOf('|');
                            if (bar >= 0)
                                entry.commonGroup = rule.Substring(bar + 1);
                        }
                        result.Add(entry);
                    }
                }
            }

            return result
                .OrderBy(p => p.common ? 0 : 1)
                .ThenBy(p => p.common ? p.commonOrder : 0)
                .ThenBy(p => p.common ? MaterialPropertyName.SortKey(p.name) : p.label, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // How one material reacts to an action property name, after the material is locked.
        private class MaterialState
        {
            public Material material;
            public IShaderAdapter adapter;
            public bool locked;
            public string baseName;      // property name without the rename suffix
            public bool renamedForm;     // the action uses "<base>_<suffix>" of this material
            public string mark;          // mark of baseName
        }

        private static MaterialState ReadState(Material material, IShaderAdapter adapter, string property)
        {
            var state = new MaterialState { material = material, adapter = adapter, locked = adapter.IsLocked(material) };

            string suffix = "_" + adapter.GetRenameSuffix(material);
            if (suffix.Length > 1 && property.Length > suffix.Length && property.EndsWith(suffix, StringComparison.Ordinal))
            {
                string candidate = property.Substring(0, property.Length - suffix.Length);
                if (adapter.GetAnimatedMark(material, candidate) == "Renamed" || material.HasProperty(candidate))
                {
                    state.baseName = candidate;
                    state.renamedForm = true;
                }
            }
            if (state.baseName == null)
                state.baseName = property;

            state.mark = adapter.GetAnimatedMark(material, state.baseName);
            return state;
        }

        // True when the property name of the action belongs to this material (now or after locking).
        private static bool IsRelated(MaterialState s, string property)
        {
            return s.renamedForm || s.mark.Length > 0 || s.material.HasProperty(property);
        }

        // Materials of the renderer that an animation of this property changes after locking.
        public static List<Material> AffectedMaterials(Renderer renderer, string property)
        {
            // A Vector part behaves like its Vector property.
            property = MaterialPropertyName.Base(property);
            var result = new List<Material>();
            if (renderer == null || string.IsNullOrEmpty(property))
                return result;

            foreach (Material material in renderer.sharedMaterials.Distinct())
            {
                if (material == null)
                    continue;
                IShaderAdapter adapter = For(material);
                if (adapter == null || !adapter.NeedsAnimatedMark)
                {
                    if (material.HasProperty(property))
                        result.Add(material);
                    continue;
                }

                MaterialState s = ReadState(material, adapter, property);
                if (s.renamedForm ? s.mark == "Renamed" : s.mark == "Animated")
                    result.Add(material);
                else if (!s.renamedForm && s.mark.Length == 0 && !s.locked && material.HasProperty(property))
                    result.Add(material); // works now, but is baked when locked (reported as an issue)
            }
            return result;
        }

        // True when the name is a valid renamed name of a material of the renderer (also before locking).
        public static bool IsRenamedNameOf(Renderer renderer, string property)
        {
            property = MaterialPropertyName.Base(property);
            if (renderer == null || string.IsNullOrEmpty(property))
                return false;
            foreach (Material material in renderer.sharedMaterials.Distinct())
            {
                IShaderAdapter adapter = For(material);
                if (adapter != null && ReadState(material, adapter, property).renamedForm)
                    return true;
            }
            return false;
        }

        // Problems with the Animated/Renamed marks for the material actions of a toggle.
        public static List<AnimatedMarkIssue> FindAnimatedIssues(ToggleConfiguration toggle, GameObject avatar)
        {
            var issues = new List<AnimatedMarkIssue>();
            if (toggle == null || toggle.actions == null || avatar == null)
                return issues;

            foreach (ToggleAction action in toggle.actions)
            {
                if (action == null || action.actionType != ToggleActionType.MaterialProperty)
                    continue;
                if (GameObjectToggleBuilder.ValidateMaterialPropertyName(action.materialProperty) != null)
                    continue;

                Renderer renderer = GameObjectToggleBuilder.GetMaterialRenderer(avatar, action.targetPath);
                if (renderer == null)
                    continue;

                AnimatedMarkIssue issue = CheckAction(action, renderer);
                if (issue != null)
                    issues.Add(issue);
            }
            return issues;
        }

        // The Animated/Renamed problem of one material action on a renderer, or null.
        public static AnimatedMarkIssue CheckActionOnRenderer(ToggleAction action, Renderer renderer)
        {
            if (action == null || renderer == null || string.IsNullOrEmpty(action.materialProperty))
                return null;
            return CheckAction(action, renderer);
        }

        // The property name without rename suffix, seen from the materials of a renderer.
        public static string BaseNameOf(Renderer renderer, string property)
        {
            if (renderer == null || string.IsNullOrEmpty(property))
                return property;
            string withoutPart = MaterialPropertyName.Base(property, out int part);
            if (part >= 0)
                return BaseNameOf(renderer, withoutPart) + MaterialPropertyName.Part(part);
            foreach (Material material in renderer.sharedMaterials.Distinct())
            {
                IShaderAdapter adapter = For(material);
                if (adapter == null)
                    continue;
                MaterialState s = ReadState(material, adapter, property);
                if (s.renamedForm)
                    return s.baseName;
            }
            return property;
        }

        private static AnimatedMarkIssue CheckAction(ToggleAction action, Renderer renderer)
        {
            // A Vector part (".x") is marked and renamed as its Vector property.
            string property = MaterialPropertyName.Base(action.materialProperty, out int vectorPart);
            var notMarked = new List<Material>();      // unlocked, base name, no mark
            var baked = new List<Material>();          // locked, base name, no mark
            var renamedNotMarked = new List<Material>(); // renamed name used, base not marked Renamed
            var renamedNotMarkedLocked = new List<Material>();
            var excluded = new List<MaterialState>();  // base name used, but this material renames it
            int affected = 0;
            string adapterName = "";

            foreach (Material material in renderer.sharedMaterials.Distinct())
            {
                IShaderAdapter adapter = For(material);
                if (adapter == null || !adapter.NeedsAnimatedMark)
                    continue;

                MaterialState s = ReadState(material, adapter, property);
                if (!IsRelated(s, property))
                    continue;
                adapterName = adapter.DisplayName;

                if (s.renamedForm)
                {
                    if (s.mark == "Renamed") affected++;
                    else if (s.locked) renamedNotMarkedLocked.Add(material);
                    else renamedNotMarked.Add(material);
                }
                else if (s.mark == "Animated") affected++;
                else if (s.mark == "Renamed") excluded.Add(s);
                else if (s.locked) baked.Add(material);
                else notMarked.Add(material);
            }

            var issue = new AnimatedMarkIssue { action = action, property = property, adapterName = adapterName };
            var parts = new List<string>();

            if (notMarked.Count > 0)
            {
                parts.Add("'" + property + "' is not marked as Animated in " + adapterName + " (" + Names(notMarked) +
                          "). After the material is locked, the toggle does nothing.");
                issue.fix = AnimatedFix.MarkAnimated;
                issue.baseProperty = property;
                issue.fixable.AddRange(notMarked);
            }

            if (renamedNotMarked.Count > 0)
            {
                string baseName = ReadState(renamedNotMarked[0], For(renamedNotMarked[0]), property).baseName;
                parts.Add("'" + property + "' is the renamed name of '" + baseName + "', but '" + baseName +
                          "' is not marked as Renamed (" + Names(renamedNotMarked) + ").");
                if (issue.fix == AnimatedFix.None)
                {
                    issue.fix = AnimatedFix.MarkRenamed;
                    issue.baseProperty = baseName;
                    issue.fixable.AddRange(renamedNotMarked);
                }
            }

            if (renamedNotMarkedLocked.Count > 0)
            {
                IShaderAdapter lockedAdapter = For(renamedNotMarkedLocked[0]);
                bool canUnlock = lockedAdapter != null && lockedAdapter.CanSetLocked;
                parts.Add("'" + property + "' is a renamed name, but the locked material (" + Names(renamedNotMarkedLocked) +
                          ") does not rename it. " + (canUnlock
                              ? "'Unlock, mark, lock' unlocks it, marks the property as Renamed and locks it again."
                              : "Unlock the material and mark the property as Renamed."));
                if (canUnlock && issue.fix == AnimatedFix.None)
                {
                    issue.fix = AnimatedFix.UnlockMarkRenamed;
                    issue.baseProperty = ReadState(renamedNotMarkedLocked[0], lockedAdapter, property).baseName;
                    issue.fixable.AddRange(renamedNotMarkedLocked);
                }
            }

            if (baked.Count > 0)
            {
                IShaderAdapter bakedAdapter = For(baked[0]);
                bool canUnlock = bakedAdapter != null && bakedAdapter.CanSetLocked;
                parts.Add("'" + property + "' is not marked as Animated and the material is locked (" + Names(baked) + "). " +
                          "The upload may mark it by itself; if the toggle changes nothing in game, " + (canUnlock
                              ? "'Unlock, mark, lock' unlocks it, marks the property as Animated and locks it again."
                              : "unlock the material, then mark the property as Animated."));
                // One fix for both: the unlocked materials are only marked, the locked ones are unlocked first.
                if (canUnlock && (issue.fix == AnimatedFix.None || issue.fix == AnimatedFix.MarkAnimated))
                {
                    issue.fix = AnimatedFix.UnlockMarkAnimated;
                    issue.baseProperty = property;
                    issue.fixable.AddRange(baked);
                }
            }

            // The base name is used, every related material renames it: nothing changes after locking.
            if (affected == 0 && notMarked.Count == 0 && excluded.Count > 0)
            {
                List<string> renamedNames = excluded
                    .Select(s => s.adapter.GetRenamedName(s.material, s.baseName))
                    .Where(n => n != null)
                    .Distinct()
                    .ToList();
                parts.Add("'" + property + "' is marked as Renamed (" + string.Join(", ", excluded.Select(s => s.material.name).ToArray()) +
                          "), so after locking it is called " + string.Join(" or ", renamedNames.Select(n => "'" + n + "'").ToArray()) +
                          ". Use that name in this action.");
                if (issue.fix == AnimatedFix.None && renamedNames.Count == 1)
                {
                    issue.fix = AnimatedFix.UseRenamedName;
                    issue.renamedName = renamedNames[0] + MaterialPropertyName.Part(vectorPart);
                }
            }

            if (parts.Count == 0)
                return null;
            issue.lockedOnly = parts.Count == 1 && baked.Count > 0;
            issue.text = string.Join(" ", parts.ToArray());
            return issue;
        }

        // The material properties that clips of the FX controller animate, as "path|property" (a Vector part ".r" counts as its
        // property). Every clip counts, Toggle Tweak's own too: Make TT copies and Apply replace the creator's clips with its own.
        public static HashSet<string> AnimatedByClips(AnimatorController fx)
        {
            var set = new HashSet<string>();
            if (fx == null)
                return set;
            foreach (AnimationClip clip in fx.animationClips.Distinct())
            {
                if (clip == null)
                    continue;
                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
                {
                    if (!binding.propertyName.StartsWith("material.", StringComparison.Ordinal))
                        continue;
                    string name = binding.propertyName.Substring("material.".Length);
                    int dot = name.IndexOf('.');
                    if (dot >= 0)
                        name = name.Substring(0, dot);
                    set.Add(binding.path + "|" + name);
                }
            }
            return set;
        }

        // A locked material whose property is not marked, but a clip of the FX already animates it: it works in game
        // (seen in Play mode on the Clothes Hue slider of an avatar), so this is not a problem to fix.
        public static bool IsAnimatedByClips(AnimatedMarkIssue issue, HashSet<string> animated)
        {
            return issue != null && issue.lockedOnly && issue.action != null && animated != null &&
                   animated.Contains(issue.action.targetPath + "|" + MaterialPropertyName.Base(issue.action.materialProperty));
        }

        // Unlocks the locked materials of the issue (shader's own editor code), marks the property as Animated in every fixable
        // material, then locks the ones that were locked again. Animated (not Renamed) keeps the property name, so the rows still fit.
        private static int UnlockMarkLock(AnimatedMarkIssue issue)
        {
            return UnlockMarkLock(new[] { issue });
        }

        // Several issues at once: every material is unlocked once, gets all its properties marked, and is locked once
        // (each lock builds a new shader, so one cycle per material instead of one per property). Returns the marks set.
        public static int UnlockMarkLock(IEnumerable<AnimatedMarkIssue> issues)
        {
            // material -> property -> mark ("Animated" or "Renamed")
            var properties = new Dictionary<Material, Dictionary<string, string>>();
            foreach (AnimatedMarkIssue issue in issues)
            {
                if (issue == null || !issue.NeedsUnlock)
                    continue;
                foreach (Material material in issue.fixable.Where(m => m != null))
                {
                    if (!properties.TryGetValue(material, out Dictionary<string, string> set))
                        properties[material] = set = new Dictionary<string, string>();
                    set[issue.baseProperty] = issue.UnlockMark;
                }
            }

            int changed = 0;
            foreach (IGrouping<IShaderAdapter, Material> group in properties.Keys.GroupBy(For))
            {
                IShaderAdapter adapter = group.Key;
                if (adapter == null)
                    continue;
                List<Material> locked = group.Where(adapter.IsLocked).ToList();
                // Review #9: whatever happens after the unlock, the materials that were locked are locked again (finally), and an
                // unlock that failed halfway puts back the ones it already opened. Undo is cleared below, so nothing else would.
                try
                {
                    if (locked.Count > 0 && !adapter.SetLocked(locked, false))
                        continue;
                    foreach (Material material in group)
                        foreach (KeyValuePair<string, string> mark in properties[material])
                            if (adapter.SetMark(material, mark.Key, mark.Value))
                                changed++;
                }
                finally
                {
                    Relock(adapter, locked);
                }
                // Unlock and lock are not one Undo step: a later Ctrl+Z (or Unity's Undo after an editor test run) could
                // undo only part of it and leave the material unlocked and unmarked. The whole fix is kept instead.
                foreach (Material material in group)
                    Undo.ClearUndo(material);
            }
            if (changed > 0)
                AssetDatabase.SaveAssets();
            return changed;
        }

        // Locks again the materials of `wasLocked` that are open now. One more try when the shader's lock call fails; a material that
        // still stays open is named in an error (the user locks it in the shader's own inspector).
        private static void Relock(IShaderAdapter adapter, List<Material> wasLocked)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                List<Material> open = wasLocked.Where(m => m != null && !adapter.IsLocked(m)).ToList();
                if (open.Count == 0)
                    return;
                adapter.SetLocked(open, true);
            }
            List<Material> still = wasLocked.Where(m => m != null && !adapter.IsLocked(m)).ToList();
            if (still.Count > 0)
                Debug.LogError("Toggle Tweak: these materials are still unlocked and have to be locked again in the shader's own inspector: " +
                               Names(still) + ".");
        }

        private static string Names(List<Material> materials)
        {
            return string.Join(", ", materials.Select(m => m.name).ToArray());
        }

        // Sets the mark on every fixable material. Returns how many were changed.
        // UseRenamedName is not handled here (the window changes the action).
        public static int Fix(AnimatedMarkIssue issue)
        {
            if (issue.NeedsUnlock)
                return UnlockMarkLock(issue);
            if (issue.fix != AnimatedFix.MarkAnimated && issue.fix != AnimatedFix.MarkRenamed)
                return 0;

            string mark = issue.fix == AnimatedFix.MarkRenamed ? "Renamed" : "Animated";
            int changed = 0;
            foreach (Material material in issue.fixable)
            {
                IShaderAdapter adapter = For(material);
                if (adapter != null && adapter.SetMark(material, issue.baseProperty, mark))
                    changed++;
            }
            if (changed > 0)
                AssetDatabase.SaveAssets();
            return changed;
        }
    }
}

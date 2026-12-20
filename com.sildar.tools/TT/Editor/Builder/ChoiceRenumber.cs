using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Sildar.ToggleTweak.Editor
{
    // Close number gaps of a Choice card (tt-menu-polish P12, data only): the option values 0, 2, 3, 5 become 0, 1, 2, 3 in
    // numeric order (0 stays 0). Everything in the project data that holds one of the card's values follows: the options,
    // the default, every row's choiceValues and optionValues, the rows of presets that point at the card and the slotOptions
    // of rules that name the card.
    // The card is marked "not applied". One Undo step covers the data (it all lives in the project asset).
    // P12b: option clip files named <base>_V<old> are renamed to <base>_V<new> (AssetDatabase.RenameAsset: GUID and
    // references stay). Undo does NOT bring the file names back. Animator states and menu buttons are found again by
    // Apply from the option's clip and name (GameObjectToggleBuilderChoice / ChoiceDirect), never by the old number.
    internal static class ChoiceRenumber
    {
        // old value -> new value for every option of the card. Empty when there is no gap.
        public static Dictionary<int, int> BuildMap(ToggleConfiguration toggle)
        {
            var map = new Dictionary<int, int>();
            if (toggle == null || toggle.choiceOptions == null) return map;
            List<int> values = toggle.choiceOptions.Where(o => o != null && o.value > 0).Select(o => o.value).Distinct().OrderBy(v => v).ToList();
            bool gap = false;
            for (int i = 0; i < values.Count; i++)
            {
                map[values[i]] = i + 1;
                if (values[i] != i + 1) gap = true;
            }
            if (!gap) map.Clear();
            return map;
        }

        public static bool HasGaps(ToggleConfiguration toggle)
        {
            return BuildMap(toggle).Count > 0;
        }

        // Renames the clip file of every option whose value changes. Ascending old values: a new number is never above
        // its old one, so the target name is free (its old holder was renamed before). A file that is not named
        // <base>_V<old>, or whose target name already exists, is left alone. Returns the number of files renamed.
        public static int RenameClips(ToggleConfiguration toggle, Dictionary<int, int> map)
        {
            int renamed = 0;
            foreach (ChoiceOption option in toggle.choiceOptions.Where(o => o != null && o.clip != null && map.ContainsKey(o.value)).OrderBy(o => o.value))
            {
                string path = AssetDatabase.GetAssetPath(option.clip);
                if (string.IsNullOrEmpty(path)) continue;
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                string suffix = "_V" + option.value;
                if (!name.EndsWith(suffix, System.StringComparison.Ordinal)) continue;
                string newName = name.Substring(0, name.Length - suffix.Length) + "_V" + map[option.value];
                string folder = System.IO.Path.GetDirectoryName(path).Replace("\\", "/");
                string target = folder + "/" + newName + System.IO.Path.GetExtension(path);
                if (AssetDatabase.LoadMainAssetAtPath(target) != null) continue;
                if (string.IsNullOrEmpty(AssetDatabase.RenameAsset(path, newName))) renamed++;
            }
            return renamed;
        }

        // Renumbers the card. Returns the map that was used (empty = nothing to do, nothing recorded).
        // A value in a row or preset that matches no option of the card cannot be mapped; if it equals a new number it would
        // change meaning, so it is dropped from the row (choiceValues) or left on the preset row as a missing option.
        public static Dictionary<int, int> Apply(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            Dictionary<int, int> map = BuildMap(toggle);
            if (project == null || map.Count == 0) return map;

            Undo.RecordObject(project, "Toggle Tweak: Close number gaps");
            RenameClips(toggle, map);
            var newValues = new HashSet<int>(map.Values);
            newValues.Add(0);

            foreach (ChoiceOption option in toggle.choiceOptions)
                if (option != null && map.ContainsKey(option.value))
                    option.value = map[option.value];

            if (map.ContainsKey(toggle.defaultChoice))
                toggle.defaultChoice = map[toggle.defaultChoice];

            if (toggle.actions != null)
            {
                foreach (ToggleAction action in toggle.actions)
                {
                    if (action == null) continue;
                    if (action.choiceValues != null)
                    {
                        var mapped = new List<int>();
                        foreach (int v in action.choiceValues)
                        {
                            int target;
                            if (map.TryGetValue(v, out target)) mapped.Add(target);
                            else if (!newValues.Contains(v)) mapped.Add(v);
                            // else: an unknown value that now equals a real option; dropped
                        }
                        action.choiceValues = mapped.Distinct().OrderBy(v => v).ToList();
                    }
                    if (action.optionValues != null)
                    {
                        // Entries are renamed first, so an entry for a value that has no option cannot clash.
                        action.optionValues.RemoveAll(o => o != null && !map.ContainsKey(o.value) && o.value != 0 && newValues.Contains(o.value));
                        foreach (OptionValue entry in action.optionValues)
                            if (entry != null && map.ContainsKey(entry.value))
                                entry.value = map[entry.value];
                    }
                }
            }

            if (project.presets != null)
            {
                foreach (PresetConfiguration preset in project.presets)
                {
                    if (preset == null || preset.rows == null) continue;
                    foreach (PresetRow row in preset.rows)
                        if (row != null && row.targetToggleId == toggle.Id && map.ContainsKey(row.choiceValue) && map[row.choiceValue] != row.choiceValue)
                        {
                            row.choiceValue = map[row.choiceValue];
                            // The preset's driver on the FX still sets the old number: Apply All must build it again (audit MENU-2).
                            preset.applied = false;
                        }
                }
            }

            // Rules that name an option of this card (tt-multipick-choice-rules P2). The rule layers are not rebuilt here: the
            // Rules signature changes, so the Rules dot asks for Apply Rules. A value with no option that now equals a real
            // number would change meaning, so it becomes -1 (CheckRules then asks for an option).
            if (project.rules != null)
            {
                foreach (ToggleRule rule in project.rules)
                {
                    if (rule == null || rule.toggleIds == null || rule.slotOptions == null) continue;
                    for (int i = 0; i < rule.toggleIds.Count && i < rule.slotOptions.Count; i++)
                    {
                        if (rule.toggleIds[i] != toggle.Id || rule.slotOptions[i] < 0) continue;
                        int v = rule.slotOptions[i];
                        if (map.ContainsKey(v)) rule.slotOptions[i] = map[v];
                        else if (v != 0 && newValues.Contains(v)) rule.slotOptions[i] = -1;
                    }
                }
            }

            toggle.applied = false;
            EditorUtility.SetDirty(project);
            return map;
        }
    }
}

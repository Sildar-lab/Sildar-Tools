using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker target: what an icon belongs to (a toggle, a choice option or puppet label, a menu, a preset), the key
    // its recipe is kept under, the name its PNG gets, and its "toggle parts" (the objects the shot frames). A menu or
    // preset uses the parts of every toggle it holds; with no parts the maker frames the full body.
    internal enum IconTargetKind { Toggle, Option, Group, Preset }

    internal sealed class IconTarget
    {
        public IconTargetKind Kind { get; private set; }
        // Recipe key: a toggle, menu or preset Id; an option is "<toggle Id>/<value>".
        public string Key { get; private set; }
        // Shown in the window title and used for the PNG name.
        public string Name { get; private set; }
        // What the shot shows now: the maker's own pick (SetParts) or the default.
        public List<string> Parts { get; private set; }
        // What the target shows by itself (an option: the rows on in its column of the Choice card).
        public List<string> DefaultParts { get; private set; }
        // Every part the maker can tick (a choice option: all the card's rows; else the target's own parts).
        public List<string> Candidates { get; private set; }

        // The toggle (and choice option) a Setting or Range shot puts in its state; null for a menu or preset.
        public ToggleConfiguration Toggle { get; private set; }
        public ChoiceOption Option { get; private set; }

        IconTarget() { Parts = new List<string>(); DefaultParts = new List<string>(); Candidates = new List<string>(); }

        // The maker's pick of parts; null or Reset() goes back to the default.
        public void SetParts(IEnumerable<string> parts)
        {
            Parts = parts != null ? new List<string>(parts) : new List<string>(DefaultParts);
        }

        public void ResetParts() { SetParts(null); }

        public bool PartsChanged
        {
            get
            {
                if (Parts.Count != DefaultParts.Count) return true;
                foreach (string p in DefaultParts)
                    if (!Parts.Contains(p)) return true;
                return false;
            }
        }

        // Candidates and the default are the parts we were given, until a kind says otherwise.
        IconTarget Done(List<string> parts, List<string> candidates = null)
        {
            DefaultParts = new List<string>(parts);
            Parts = new List<string>(parts);
            Candidates = candidates != null ? candidates : new List<string>(parts);
            return this;
        }

        public static IconTarget For(ToggleConfiguration toggle)
        {
            if (toggle == null) return null;
            var t = new IconTarget { Kind = IconTargetKind.Toggle, Key = toggle.Id ?? "", Name = toggle.toggleName ?? "", Toggle = toggle };
            return t.Done(IconFocus.PartsOf(toggle));
        }

        // A choice option or a puppet label. A Choice option shows only the rows that are on in its column of the card
        // (OptionParts); a puppet label keeps the toggle's parts.
        public static IconTarget For(ToggleConfiguration toggle, ChoiceOption option)
        {
            if (toggle == null || option == null) return null;
            string label = string.IsNullOrWhiteSpace(option.optionName) ? "option " + option.value : option.optionName;
            var t = new IconTarget
            {
                Kind = IconTargetKind.Option,
                Key = (toggle.Id ?? "") + "/" + option.value,
                Name = (toggle.toggleName ?? "") + " " + label,
                Toggle = toggle,
                Option = option
            };
            List<string> all = IconFocus.PartsOf(toggle);
            return toggle.kind == ToggleKind.Choice ? t.Done(OptionParts(toggle, option), all) : t.Done(all);
        }

        // The rows of a Choice card that show something in this option: a row listing the option's value, or a per-option
        // row whose value for it differs from the row's default (a GameObject / Component row: on). Each path once.
        public static List<string> OptionParts(ToggleConfiguration toggle, ChoiceOption option)
        {
            var paths = new List<string>();
            if (toggle == null || option == null || toggle.actions == null)
                return paths;
            foreach (ToggleAction a in toggle.actions)
            {
                if (a == null || string.IsNullOrEmpty(a.targetPath) || paths.Contains(a.targetPath))
                    continue;
                if (ShownIn(a, option.value))
                    paths.Add(a.targetPath);
            }
            return paths;
        }

        static bool ShownIn(ToggleAction a, int value)
        {
            if (!a.HasOptionValues)
                return a.IsOnForChoice(value);
            OptionValue o = null;
            foreach (OptionValue v in a.optionValues)
                if (v != null && v.value == value) { o = v; break; }
            if (o == null)
                return false;
            if (a.IsTransformAction) return o.vector != a.offVector;
            if (a.IsColorAction) return o.color != a.offColor;
            if (a.actionType == ToggleActionType.GameObject || a.actionType == ToggleActionType.Component)
                return o.number > 0.5f;
            if (a.actionType == ToggleActionType.MaterialProperty || a.actionType == ToggleActionType.BlendShape)
                return !Mathf.Approximately(o.number, a.offValue);
            return o.material != null && o.material != a.offMaterial;
        }

        // A menu: the parts of its toggles, and of the menus inside it.
        public static IconTarget For(ToggleTweakProjectData project, ToggleGroup group)
        {
            if (group == null) return null;
            var t = new IconTarget { Kind = IconTargetKind.Group, Key = group.Id ?? "", Name = group.groupName ?? "" };
            var parts = new List<string>();
            if (project != null)
                AddGroupParts(project, group.Id, parts, new HashSet<string>());
            return t.Done(parts);
        }

        // A preset: the parts of the toggles its rows set.
        public static IconTarget For(ToggleTweakProjectData project, PresetConfiguration preset)
        {
            if (preset == null) return null;
            var t = new IconTarget { Kind = IconTargetKind.Preset, Key = preset.Id ?? "", Name = preset.presetName ?? "" };
            var parts = new List<string>();
            if (project != null && preset.rows != null)
                foreach (PresetRow row in preset.rows)
                    if (row != null)
                        AddToggleParts(project, row.targetToggleId, parts);
            return t.Done(parts);
        }

        static void AddGroupParts(ToggleTweakProjectData project, string groupId, List<string> into, HashSet<string> seen)
        {
            if (string.IsNullOrEmpty(groupId) || !seen.Add(groupId)) return;
            foreach (ToggleConfiguration toggle in project.toggles)
                if (toggle != null && toggle.groupId == groupId)
                    AddParts(toggle, into);
            foreach (ToggleGroup child in project.groups)
                if (child != null && child.parentGroupId == groupId)
                    AddGroupParts(project, child.Id, into, seen);
        }

        static void AddToggleParts(ToggleTweakProjectData project, string toggleId, List<string> into)
        {
            if (string.IsNullOrEmpty(toggleId)) return;
            foreach (ToggleConfiguration toggle in project.toggles)
                if (toggle != null && toggle.Id == toggleId)
                    AddParts(toggle, into);
        }

        static void AddParts(ToggleConfiguration toggle, List<string> into)
        {
            foreach (string p in IconFocus.PartsOf(toggle))
                if (!into.Contains(p)) into.Add(p);
        }
    }
}

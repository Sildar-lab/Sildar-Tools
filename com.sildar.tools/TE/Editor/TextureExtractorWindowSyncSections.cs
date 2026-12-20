#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The sections part of the Sync tab (UI Toolkit): Color & Normals, Shading, Outlines, read from the source material's shader.
    // Each section has a tick box, folds open to its sub-sections, and a sub-section folds open to its properties. Rows are built
    // only for the folds that are open (a Poiyomi section has up to ~1500 properties).
    // Everything starts unticked: the user chooses what to copy ("Plain values" per section, a checkbox per sub-section).
    public partial class TextureExtractorWindow
    {
        private Shader _syncSectionsShader;
        private Material _syncSectionsSource;
        private bool _syncSectionsLocked;
        private List<SyncSection> _syncSections = new List<SyncSection>();
        private readonly Dictionary<string, bool> _syncTicked = new Dictionary<string, bool>();  // property name -> user's choice
        private readonly HashSet<string> _syncOpen = new HashSet<string>();                      // open folds ("section|sub")
        private readonly Dictionary<string, Label> _syncSectionCounts = new Dictionary<string, Label>();
        // One status dot per value row: property name -> (dot, the section it is in). Set in UpdateSyncDots after every plan.
        private readonly Dictionary<string, KeyValuePair<VisualElement, string>> _syncDots = new Dictionary<string, KeyValuePair<VisualElement, string>>();
        private readonly List<KeyValuePair<VisualElement, List<SyncProperty>>> _syncGroupDots = new List<KeyValuePair<VisualElement, List<SyncProperty>>>(); // group and section dots
        // Group boxes and their "n of m checked" labels, updated when a value row is ticked (STYLE.md "Pick lists": the group box
        // follows its rows at once).
        private readonly List<KeyValuePair<KeyValuePair<Toggle, Label>, List<SyncProperty>>> _syncGroupTicks = new List<KeyValuePair<KeyValuePair<Toggle, Label>, List<SyncProperty>>>();
        // Section and group boxes: greyed while no target can get values ("Check a target first."). Box -> (its own enabled state, its tooltip).
        private readonly List<KeyValuePair<Toggle, KeyValuePair<bool, string>>> _syncNeedTarget = new List<KeyValuePair<Toggle, KeyValuePair<bool, string>>>();
        internal const string SyncNoTargetTip = "Check a target first.";
        private const float SyncCountWidth = 190f;   // section count label ("14 of 61 differ in the targets")
        private Dictionary<string, int> _syncDiff;   // property name -> number of targets where it differs (all values, cached)
        private string _syncDiffKey;

        private bool SyncIsTicked(SyncProperty p)
        {
            bool value;
            return _syncTicked.TryGetValue(p.Name, out value) && value;
        }

        // The properties that Apply would copy: every ticked property.
        private List<SyncProperty> SyncChosenProperties()
        {
            var list = new List<SyncProperty>();
            foreach (SyncSection section in _syncSections)
            {
                foreach (SyncProperty p in section.Properties)
                    if (SyncIsTicked(p)) list.Add(p);
            }
            return list;
        }

        private void ReadSyncSections()
        {
            Material source = _sync.Source;
            Shader shader = source != null ? source.shader : null;
            bool locked = source != null && ShaderLock.IsLocked(source);
            // The list depends on the material (its lock state), not only on the shader: two materials can share a shader.
            // A locked material has a generated shader with renamed properties: nothing to read by name.
            bool readable = shader != null && SyncShaders.FamilyOf(source) != SyncFamily.Other && !locked;
            // An empty list for a readable Poiyomi source is never trusted (the shader may still have been loading): read it again.
            if (shader == _syncSectionsShader && source == _syncSectionsSource && locked == _syncSectionsLocked
                && !(readable && _syncSections.Count == 0)) return;
            _syncSectionsShader = shader;
            _syncSectionsSource = source;
            _syncSectionsLocked = locked;
            _syncSections = readable ? SyncShaders.ReadWanted(source) : new List<SyncSection>();
            // A readable Poiyomi shader that gave nothing (still loading after a reload) is not remembered: the next build reads it again.
            if (readable && _syncSections.Count == 0) _syncSectionsSource = null;
        }

        private VisualElement MakeSyncSections()
        {
            ReadSyncSections();
            _syncSectionCounts.Clear();
            _syncDots.Clear();
            _syncGroupDots.Clear();
            _syncGroupTicks.Clear();
            _syncNeedTarget.Clear();

            var host = new ScrollView { name = "te-sync-sections" };
            host.style.flexGrow = 1;
            host.style.flexShrink = 1;
            host.style.minHeight = 120;
            TeUi.Margin(host, top: 6);

            VisualElement box = TeUi.MakeSection("Sections to copy", "Which groups of values are copied. Everything starts unchecked.");
            host.Add(box);

            foreach (string label in MaterialSyncSections.WantedLabels)
            {
                SyncSection section = _syncSections.Find(s => string.Equals(s.Label, label, System.StringComparison.OrdinalIgnoreCase));
                box.Add(MakeSyncSectionCard(label, section));
            }
            // No counts here: MakeSyncTab updates them (and builds the plan) once, after the footer.
            return host;
        }

        private VisualElement MakeSyncSectionCard(string label, SyncSection section)
        {
            var card = new VisualElement { name = "te-sync-section" };
            ToggleTweakStyle.StyleBox(card);
            ToggleTweakUi.StyleCardBoxSpacing(card);
            TeUi.Margin(card, top: 4);

            VisualElement header = ToggleTweakUi.MakeCardHeader(ToggleTweakUi.CardHeaderBg);
            string key = label + "|";
            bool open = section != null && _syncOpen.Contains(key);

            ToggleTweakUi.PickRow pick = ToggleTweakUi.MakePickRow(0, true);
            pick.Root.style.flexGrow = 1;
            Button fold = TeUi.MakeFoldButton(!open, () => { ToggleSyncFold(key); });
            fold.SetEnabled(section != null);
            pick.Fold.Add(fold);
            // Part box = group box over the section's copyable properties (STYLE.md "Pick lists"): it only shows its children
            // and is never saved on its own; a click on [ ] / [-] ticks all, on [x] unticks all.
            Toggle tick = pick.Box;
            // A locked source has the section too, but cannot be read (audit E1: "not in this shader" was wrong there).
            tick.tooltip = section != null ? "Check or uncheck every property of this section (the protected masks stay unchecked)."
                : _syncSectionsLocked ? "The source is locked: its sections cannot be read."
                : "The source's shader has no \"" + label + "\" section.";
            tick.SetEnabled(section != null);
            if (section != null)
            {
                List<SyncProperty> sectionList = section.Properties;
                List<SyncProperty> sectionCopyable = sectionList.Where(p => !p.Protected && !p.KeywordUnsupported).ToList();
                ToggleTweakUi.SetGroupBox(tick, sectionCopyable.Count(SyncIsTicked), sectionCopyable.Count);
                _syncNeedTarget.Add(new KeyValuePair<Toggle, KeyValuePair<bool, string>>(tick, new KeyValuePair<bool, string>(sectionCopyable.Count > 0, tick.tooltip)));
                ToggleTweakUi.OnGroupBox(tick, on => SetSyncTicked(sectionList, on));
                _syncGroupTicks.Add(new KeyValuePair<KeyValuePair<Toggle, Label>, List<SyncProperty>>(new KeyValuePair<Toggle, Label>(tick, new Label()), sectionList));
            }
            Label name = pick.Name;
            name.text = label;
            name.style.unityFontStyleAndWeight = FontStyle.Bold;
            if (section == null) name.style.color = TeStyle.Grey;
            Label count = ToggleTweakUi.MakeLabel(section != null ? "" : _syncSectionsLocked ? "source locked" : "not in this shader", ToggleTweakStyle.LightGrey, null, false, 0f, null, null, 4f);
            if (section != null) _syncSectionCounts[label] = count;
            // A fixed width, right aligned: the box after the name keeps its place when the count text changes ("off", "3 of 9 differ ...").
            count.style.minWidth = SyncCountWidth;
            count.style.unityTextAlign = TextAnchor.MiddleRight;
            if (section != null)
            {
                VisualElement sectionDot = ToggleTweakUi.MakeStatusDot(TeStyle.Grey, "");
                _syncGroupDots.Add(new KeyValuePair<VisualElement, List<SyncProperty>>(sectionDot, section.Properties));
                AddPickDot(pick, sectionDot);
            }
            // Buttons follow the name (ADR 2026-11-23); only the count column stays at the right edge. No "None": the part box
            // unticks the whole section (STYLE.md "Pick lists": no Check all / None next to a group box).
            name.style.flexGrow = 0;
            if (section != null)
            {
                Button plain = ToggleTweakUi.MakeSmallButton("Plain values", "Check the plain values of this section and its Matcap / CubeMap images.",
                    () => SetSyncTicked(section.Properties.Where(p => p.DefaultOn), true), 4f, 18f, 0f, true);
                pick.Rest.Add(plain);
                pick.Rest.Add(MakeFindButton(label));
            }
            header.Add(ToggleTweakUi.MakeRowMiddle(pick.Root));
            header.Add(ToggleTweakUi.MakeRowEnd(count));
            card.Add(header);

            if (open) AddSyncSectionBody(card, section);
            return card;
        }

        private void AddSyncSectionBody(VisualElement card, SyncSection section)
        {
            // Sub-sections in the order the shader lists them; textures and their companions go in one fold at the bottom.
            var groups = new List<string>();
            foreach (SyncProperty p in section.Properties)
                if (p.Group != SyncGroup.Texture && !groups.Contains(p.SubSection)) groups.Add(p.SubSection);

            foreach (string sub in groups)
            {
                string subName = sub;
                List<SyncProperty> list = section.Properties.Where(p => p.Group != SyncGroup.Texture && p.SubSection == subName).ToList();
                AddSyncFold(card, section, subName, string.IsNullOrEmpty(subName) ? "General" : subName, list);
            }

            List<SyncProperty> textures = section.Properties.Where(p => p.Group == SyncGroup.Texture).ToList();
            if (textures.Count > 0)
                AddSyncFold(card, section, SyncTexturesKey, "Textures", textures);
        }

        // Pick list (STYLE.md): the indent comes from the level. A group row (level 1) puts its box under the section's dot; a
        // value row (level 2, empty fold slot) puts its box under its group's dot. No hand-made indent constants.
        internal const int SyncGroupLevel = 1;
        internal const int SyncValueLevel = 2;

        // The status dot goes in its fixed slot between the box and the name of a pick row (same width as the other headers).
        private static void AddPickDot(ToggleTweakUi.PickRow pick, VisualElement dot)
        {
            pick.Root.Insert(pick.Root.IndexOf(pick.Name), ToggleTweakUi.MakeDotSlot(dot));
        }

        private void AddSyncFold(VisualElement card, SyncSection section, string sub, string title, List<SyncProperty> list)
        {
            // The group without a name ("General") gets its own key: "Color & Normals|" is the key of the section card itself.
            string key = section.Label + "|" + (sub.Length == 0 ? "#general" : sub);
            bool open = _syncOpen.Contains(key);

            ToggleTweakUi.PickRow groupPick = ToggleTweakUi.MakePickRow(SyncGroupLevel, true);
            VisualElement row = groupPick.Root;
            row.name = "te-sync-subgroup";
            TeUi.Margin(row, top: 3);
            // Hierarchy by colour: the group rows (Matcap 0, Light Data, ...) are a darker band than the value rows below them.
            row.style.backgroundColor = ToggleTweakStyle.Shade;
            row.style.paddingTop = 1;
            row.style.paddingBottom = 1;
            ToggleTweakStyle.Round(row, 3);
            groupPick.Fold.Add(TeUi.MakeFoldButton(!open, () => ToggleSyncFold(key)));
            // One checkbox left of the name ticks / unticks the whole group (it replaces the All / None buttons). Ticking skips the
            // protected masks and the properties that cannot be copied safely, so "all checked" means all of the others; some → mixed.
            List<SyncProperty> copyable = list.Where(p => !p.Protected && !p.KeywordUnsupported).ToList();
            int copyableTicked = copyable.Count(SyncIsTicked);
            Toggle groupTick = groupPick.Box;
            ToggleTweakUi.SetGroupBox(groupTick, copyableTicked, copyable.Count);
            groupTick.tooltip = "Check or uncheck every property in this group (the protected masks stay unchecked).";
            _syncNeedTarget.Add(new KeyValuePair<Toggle, KeyValuePair<bool, string>>(groupTick, new KeyValuePair<bool, string>(copyable.Count > 0, groupTick.tooltip)));
            ToggleTweakUi.OnGroupBox(groupTick, on => SetSyncTicked(list, on));
            VisualElement groupDot = ToggleTweakUi.MakeStatusDot(TeStyle.Grey, "");
            _syncGroupDots.Add(new KeyValuePair<VisualElement, List<SyncProperty>>(groupDot, list));
            AddPickDot(groupPick, groupDot); // Pick list (STYLE.md): fold, box, dot, name.
            groupPick.Name.text = title;
            groupPick.Name.style.color = ToggleTweakStyle.LightGrey;
            groupPick.Name.style.flexGrow = 0; // the "n of m checked" label and the find button follow the name (ADR 2026-11-23)
            Label tickedLabel = ToggleTweakUi.MakeLabel("", TeStyle.Grey, null, false, 0f, null, null, 6f);
            row.Insert(row.IndexOf(groupPick.Rest), tickedLabel);
            _syncGroupTicks.Add(new KeyValuePair<KeyValuePair<Toggle, Label>, List<SyncProperty>>(new KeyValuePair<Toggle, Label>(groupTick, tickedLabel), list));
            UpdateSyncGroupTick(groupTick, tickedLabel, list);
            // "General" and "Textures" are names of this tool, not Poiyomi sub-sections: its Search can not find them, so no find button.
            if (SyncShaders.FamilyOf(_sync.Source) == SyncFamily.Poiyomi && IsPoiyomiSubSection(sub)) groupPick.Rest.Add(MakeFindButton(title));
            card.Add(row);
            if (!open) return;

            int rowIndex = 0;
            foreach (SyncProperty prop in list)
            {
                SyncProperty p = prop;
                ToggleTweakUi.PickRow valuePick = ToggleTweakUi.MakePickRow(SyncValueLevel, true);
                VisualElement line = valuePick.Root;
                line.name = "te-sync-value";
                // A separator between the value rows: every second row a lighter grey.
                if (rowIndex++ % 2 == 1) line.style.backgroundColor = TeStyle.RowStripe;
                Toggle toggle = valuePick.Box;
                toggle.SetValueWithoutNotify(SyncIsTicked(p));
                toggle.tooltip = p.Name + (p.KeywordUnsupported ? " (cannot be copied safely: left out)" : "");
                toggle.SetEnabled(!p.KeywordUnsupported);
                toggle.RegisterValueChangedCallback(evt => { _syncTicked[p.Name] = evt.newValue; UpdateSyncSectionCounts(); });
                // The dot tells whether the value differs in the targets (orange), is the same (green) or cannot be compared (grey),
                // ticked or not. UpdateSyncDots sets it.
                VisualElement dot = ToggleTweakUi.MakeStatusDot(TeStyle.Grey, "");
                _syncDots[p.Name] = new KeyValuePair<VisualElement, string>(dot, section.Label);
                AddPickDot(valuePick, dot); // Pick list (STYLE.md): box, dot, name.
                Label text = valuePick.Name;
                text.text = string.IsNullOrEmpty(p.Label) ? p.Name : p.Label;
                if (p.Group == SyncGroup.Switch) text.style.color = TeStyle.NoteText;
                ToggleTweakUi.Ellipsis(text, true);
                text.style.flexGrow = 0; // the tags and the find button follow the name (ADR 2026-11-23)
                text.tooltip = p.Name + (p.Group == SyncGroup.Switch ? " (the on/off switch of a section: unchecked by default)" : "");
                if (p.Protected)
                {
                    Label tag = ToggleTweakUi.MakeLabel("protected", TeStyle.NoteText, null, false, 0f, null, 10f, 4f);
                    tag.tooltip = "A mask, AO or packed map value; check it by hand to copy.";
                    valuePick.Rest.Add(tag);
                }
                // The source's Poiyomi mark (Animated / Renamed) as a badge after the name; Apply copies it to the targets.
                string mark = _sync.Source != null ? MaterialSync.MarkOf(_sync.Source, p.Name) : "";
                if (mark.Length > 0) valuePick.Rest.Add(MakeMarkBadge(mark));
                valuePick.Rest.Add(MakeFindButton(string.IsNullOrEmpty(p.Label) ? p.Name : p.Label));
                card.Add(line);
            }
        }

        // Ticks or unticks a group of properties (never the ones that cannot be copied safely, and never the protected masks / AO), then draws the tab again.
        private void SetSyncTicked(IEnumerable<SyncProperty> properties, bool value)
        {
            foreach (SyncProperty p in properties)
                if (!(value && (p.KeywordUnsupported || p.Protected))) _syncTicked[p.Name] = value;
            RebuildSyncTab();
        }

        private void ToggleSyncFold(string key)
        {
            if (!_syncOpen.Remove(key)) _syncOpen.Add(key);
            RebuildSyncTab();
        }

        // The dots compare EVERY value of the source with the ticked targets, ticked or not (the ticks only decide what Apply copies):
        // orange = differs in at least one target, green = the same everywhere (applied, or nothing to change), grey = no target
        // ticked or the value is not in the targets' shaders. The group and section dots sum up their values.
        private void UpdateSyncDots()
        {
            if (_syncDots.Count == 0 && _syncGroupDots.Count == 0) return;
            List<Material> targetList = SyncTargets(_sync.Source, _sync.CheckedTargets(SyncAllMaterials()), new List<Material>());
            int targetCount = targetList.Count;
            // The key covers the materials, their shaders and their dirty counts (an edit in the Inspector or by another tool changes it).
            Func<Material, string> part = m => m == null ? "0" : m.GetInstanceID() + "." + (m.shader != null ? m.shader.GetInstanceID() : 0) + "." + EditorUtility.GetDirtyCount(m);
            string key = part(_sync.Source) + ":" + string.Join(",", targetList.Select(part).ToArray());
            if (_syncDiff == null || key != _syncDiffKey)
            {
                _syncDiff = new Dictionary<string, int>();
                _syncDiffKey = key;
                var differing = new Dictionary<string, HashSet<Material>>();
                if (targetCount > 0 && _sync.Source != null && _syncSections.Count > 0)
                {
                    SyncPlan all = MaterialSync.BuildPlan(_sync.Source, targetList, _syncSections.SelectMany(sec => sec.Properties).ToList());
                    foreach (SyncChange c in all.Changes)
                    {
                        HashSet<Material> set;
                        if (!differing.TryGetValue(c.Property.Name, out set)) differing[c.Property.Name] = set = new HashSet<Material>();
                        set.Add(c.Target); // distinct targets: a value and its mark are one difference
                    }
                    foreach (KeyValuePair<string, HashSet<Material>> d in differing) _syncDiff[d.Key] = d.Value.Count;
                }
            }
            var byName = new Dictionary<string, SyncProperty>();
            foreach (SyncSection sec in _syncSections) foreach (SyncProperty sp in sec.Properties) byName[sp.Name] = sp;
            foreach (KeyValuePair<string, KeyValuePair<VisualElement, string>> pair in _syncDots)
            {
                VisualElement dot = pair.Value.Key;
                SyncProperty prop;
                if (byName.TryGetValue(pair.Key, out prop) && SyncSwitchOff(new[] { prop }, false))
                {
                    SetSyncDot(dot, SyncOffDot, "Switched off in the source.");
                    continue;
                }
                int differs;
                _syncDiff.TryGetValue(pair.Key, out differs);
                int hasIt = targetList.Count(m => m.shader != null && m.shader.FindPropertyIndex(pair.Key) >= 0);
                if (targetCount == 0)
                {
                    SetSyncDot(dot, TeStyle.Grey, "Check a target material to compare.");
                }
                else if (hasIt == 0)
                {
                    SetSyncDot(dot, TeStyle.Grey, "Not in " + (targetCount == 1 ? "the target" : "any target") + "'s shader: nothing is copied.");
                }
                else if (differs > 0)
                {
                    SetSyncDot(dot, ToggleTweakStyle.Orange, "Differs in " + differs + " of " + targetCount + (targetCount == 1 ? " target." : " targets."));
                }
                else
                {
                    SetSyncDot(dot, ToggleTweakStyle.Green, "Already the same in " + (targetCount == 1 ? "the target" : "all " + targetCount + " targets") + " (applied, or nothing to change).");
                }
            }
            foreach (KeyValuePair<VisualElement, List<SyncProperty>> group in _syncGroupDots)
            {
                if (SyncSwitchOff(group.Value, true)) { SetSyncDot(group.Key, SyncOffDot, "Switched off in the source."); continue; }
                if (targetCount == 0) { SetSyncDot(group.Key, TeStyle.Grey, "Check a target material to compare."); continue; }
                int different = group.Value.Count(p => { int n; return _syncDiff.TryGetValue(p.Name, out n) && n > 0; });
                if (different > 0) SetSyncDot(group.Key, ToggleTweakStyle.Orange, different + " of " + group.Value.Count + " values differ in the targets.");
                else SetSyncDot(group.Key, ToggleTweakStyle.Green, "All " + group.Value.Count + " values are the same in the targets.");
            }
        }

        internal const string SyncTexturesKey = "#textures";

        // A group row is a real Poiyomi sub-section (one its Search can find) unless it is the unnamed "General" group or the "Textures" fold.
        internal static bool IsPoiyomiSubSection(string sub)
        {
            return !string.IsNullOrEmpty(sub) && sub != SyncTexturesKey;
        }

        internal const string FindButtonIcon = "d_TreeEditor.Duplicate";

        // The copy button of a row: selects the source material (the Inspector shows it) and copies the row's name, so it can be pasted into
        // Poiyomi's own Search box (Unity cannot scroll to one property of another inspector). A copy icon, not the ping's magnifier.
        private Button MakeFindButton(string text)
        {
            Button find = TeUi.MakePingButton(() => _sync.Source,
                "Copy \"" + text + "\" to paste into the Search box of Poiyomi's inspector.");
            TeUi.SetButtonIcon(find, FindButtonIcon);
            find.clicked += () =>
            {
                if (_sync.Source == null) return;
                Selection.activeObject = _sync.Source;
                GUIUtility.systemCopyBuffer = text;
                SetMessage("Copied \"" + text + "\". Paste it into Poiyomi's Search box.", ToggleTweakStyle.OkText);
            };
            return find;
        }

        // The mark as Poiyomi shows it in its own inspector: gold letters, "A" = Animated, "RA" = Renamed (a renamed property is animated too).
        private static VisualElement MakeMarkBadge(string mark)
        {
            bool renamed = mark == "Renamed";
            var badge = new Label(renamed ? "RA" : "A");
            badge.tooltip = "Marked as " + mark + " in the source; Apply copies the mark.";
            badge.style.unityFontStyleAndWeight = FontStyle.Bold;
            badge.style.color = TeStyle.PoiyomiGold;
            badge.style.minWidth = 16;
            badge.style.marginLeft = 4;
            badge.style.marginRight = 4;
            badge.style.flexShrink = 0;
            return badge;
        }

        // A dot is dark when the switch of its group (or the switch value itself) is off in the source: nothing there is shown.
        private static readonly Color SyncOffDot = TeStyle.OffDot;

        private bool SyncSwitchOff(IEnumerable<SyncProperty> properties, bool wholeGroup)
        {
            if (_sync.Source == null) return false;
            List<SyncProperty> switches = properties.Where(p => p.Group == SyncGroup.Switch).ToList();
            if (switches.Count == 0 || (wholeGroup && switches.Count != 1)) return false; // a section holds many switches: no single one decides
            SyncProperty sw = switches[0];
            return _sync.Source.HasProperty(sw.Name) && _sync.Source.GetFloat(sw.Name) == 0f;
        }

        private static void SetSyncDot(VisualElement dot, Color color, string tooltip)
        {
            dot.style.backgroundColor = color;
            dot.tooltip = tooltip;
        }

        // "14 of 61 differ in the targets": ticked properties of the section whose value is different in a ticked target.
        // A group box: checked when every copyable value is ticked, mixed when some are (the protected masks and the values that
        // cannot be copied do not count), and its "n of m checked" label.
        private void UpdateSyncGroupTick(Toggle groupTick, Label tickedLabel, List<SyncProperty> list)
        {
            List<SyncProperty> copyable = list.Where(p => !p.Protected && !p.KeywordUnsupported).ToList();
            int copyableTicked = copyable.Count(SyncIsTicked);
            ToggleTweakUi.SetGroupBox(groupTick, copyableTicked, copyable.Count);
            tickedLabel.text = list.Count(SyncIsTicked) + " of " + list.Count + " checked";
        }

        private void UpdateSyncSectionCounts()
        {
            foreach (KeyValuePair<KeyValuePair<Toggle, Label>, List<SyncProperty>> g in _syncGroupTicks)
                UpdateSyncGroupTick(g.Key.Key, g.Key.Value, g.Value);
            UpdateSyncPlan(); // the one plan of this change (TE-14: was one more plan per section)
            UpdateSyncDots();
            List<Material> targets = SyncTargets(_sync.Source, _sync.CheckedTargets(SyncAllMaterials()), new List<Material>()); // same targets as the plan
            UpdateSyncNeedTarget(targets);
            if (_syncSectionCounts.Count == 0) return;
            var changed = new HashSet<string>(_syncPlan != null ? _syncPlan.Changes.Select(c => c.Property.Name) : Enumerable.Empty<string>());
            foreach (SyncSection section in _syncSections)
            {
                Label label;
                if (!_syncSectionCounts.TryGetValue(section.Label, out label)) continue;
                List<SyncProperty> chosen = section.Properties.Where(SyncIsTicked).ToList();
                if (chosen.Count == 0) { label.text = "nothing checked"; continue; }
                if (targets.Count == 0) { label.text = chosen.Count + " checked"; continue; }
                int differ = chosen.Count(p => changed.Contains(p.Name));
                label.text = differ + " of " + chosen.Count + " differ in the targets";
            }
        }

        // True when at least one ticked target can get values (same shader family as the source, not locked): the section and group boxes work only then.
        internal static bool SyncHasUsableTarget(IEnumerable<Material> poiyomiTargets)
        {
            return poiyomiTargets.Any(m => m != null && !ShaderLock.IsLocked(m));
        }

        // Greys the section and group boxes while no target can get values, with the reason as tooltip.
        private void UpdateSyncNeedTarget(List<Material> poiyomiTargets)
        {
            bool usable = SyncHasUsableTarget(poiyomiTargets);
            foreach (KeyValuePair<Toggle, KeyValuePair<bool, string>> pair in _syncNeedTarget)
            {
                bool own = pair.Value.Key;
                pair.Key.SetEnabled(own && usable);
                pair.Key.tooltip = own && !usable ? SyncNoTargetTip : pair.Value.Value;
            }
        }
    }
}
#endif

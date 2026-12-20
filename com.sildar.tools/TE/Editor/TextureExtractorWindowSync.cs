#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The Sync tab (UI Toolkit): Source, Targets, Sections to copy and Preview, four sections of one look; Apply sits in the bottom bar.
    // Targets are a pick list grouped by renderer (SyncMaterialList.Groups): Collapse all / Expand all + search, Select all, group rows, material rows.
    // The material list is the Add section's list (_materials); this tab only picks from it.
    public partial class TextureExtractorWindow
    {
        internal readonly SyncMaterialList _sync = new SyncMaterialList();
        private VisualElement _syncRows;
        // The groups of the last rebuild (GlobalObjectId per renderer is slow: built once per rebuild, reused by the callbacks).
        internal List<SyncTargetGroup> _syncGroups = new List<SyncTargetGroup>();
        private Toggle _syncSelectAll;
        // Every box of the shown rows, to update them all after a tick (a material in two groups has two boxes).
        private readonly List<KeyValuePair<Toggle, Material>> _syncMaterialBoxes = new List<KeyValuePair<Toggle, Material>>();
        private readonly List<KeyValuePair<Toggle, SyncTargetGroup>> _syncGroupBoxes = new List<KeyValuePair<Toggle, SyncTargetGroup>>();

        internal const string SyncEmptyText = "Add a material.";
        internal const string SyncNoMatchText = "No match.";
        internal const string SyncLockedDotTip = "Locked shader.";
        internal const string SyncAllLockedGroupTip = "Every material here is locked, so none can be checked.";

        private List<Material> SyncAllMaterials()
        {
            var list = new List<Material>();
            foreach (MaterialEntry e in _materials)
                if (e != null && e.Material != null && !list.Contains(e.Material)) list.Add(e.Material);
            return list;
        }

        // Tooltip of a locked target's box (greyed: Sync skips locked materials).
        internal const string SyncLockedTargetTip = "Locked: unlock it in Poiyomi to sync it.";

        // A locked (optimized) Poiyomi material: Sync skips it, so its box is greyed and never ticked.
        internal static bool SyncTargetLocked(Material m)
        {
            return SyncMaterialList.IsLocked(m);
        }

        // The source Sync starts on: the first unlocked Poiyomi or lilToon material (a locked one cannot be read, audit E1), else the
        // first readable one (its box then says that all are locked), else the first material.
        internal static Material SyncStartSource(List<Material> all)
        {
            foreach (Material m in all)
                if (m != null && SyncShaders.FamilyOf(m) != SyncFamily.Other && !ShaderLock.IsLocked(m)) return m;
            foreach (Material m in all)
                if (m != null && SyncShaders.FamilyOf(m) != SyncFamily.Other) return m;
            return all.Count > 0 ? all[0] : null;
        }

        // The box under a locked source. When every Poiyomi material in the list is locked, Sync cannot run at all: it
        // says so (audit E1: creators often ship every material locked).
        internal static string SyncLockedSourceText(List<Material> all)
        {
            int poiyomi = 0, locked = 0;
            foreach (Material m in all)
            {
                if (m == null || !PoiVersion.IsPoiyomi(m)) continue;
                poiyomi++;
                if (ShaderLock.IsLocked(m)) locked++;
            }
            if (poiyomi > 0 && locked == poiyomi)
                return (poiyomi == 1 ? "The only Poiyomi material here is locked" : "All " + poiyomi + " Poiyomi materials here are locked") +
                       ". Unlock them in Poiyomi to use Sync; a locked material cannot be read.";
            return "The source is locked. Unlock it in Poiyomi first, or pick an unlocked source; a locked material cannot be read.";
        }

        // Sync reads the sections of the source's shader family, so a ticked target of another family is left out of the plan
        // (its dot says "nothing is copied") and only counted. Returns the targets the plan may write; the others are added to otherShader.
        internal static List<Material> SyncTargets(Material source, IEnumerable<Material> ticked, List<Material> otherShader)
        {
            var result = new List<Material>();
            foreach (Material m in ticked)
            {
                if (m == null) continue;
                if (SyncShaders.SameFamily(source, m)) result.Add(m); else otherShader.Add(m);
            }
            return result;
        }

        // The material list changed (add, clear, rescan): rebuild only this tab's content, not the Source box above it.
        private void RebuildSyncTab()
        {
            VisualElement old = rootVisualElement.Q<VisualElement>("te-sync");
            if (old == null || old.parent == null) return;
            VisualElement parent = old.parent;
            int index = parent.IndexOf(old);
            // Keep the place in every list of the tab (sections, targets, preview) when a fold opens, a section is ticked, ...
            string[] scrollNames = { "te-sync-sections", "te-sync-scroll", "te-sync-preview-scroll" };
            var offsets = new Vector2[scrollNames.Length];
            for (int i = 0; i < scrollNames.Length; i++)
            {
                ScrollView oldScroll = old.Q<ScrollView>(scrollNames[i]);
                offsets[i] = oldScroll != null ? oldScroll.scrollOffset : Vector2.zero;
            }
            parent.Remove(old);
            parent.Insert(index, MakeSyncTab(null));
            VisualElement fresh = parent[index];
            for (int i = 0; i < scrollNames.Length; i++)
                RestoreScroll(fresh.Q<ScrollView>(scrollNames[i]), offsets[i]);
        }

        // Puts a scroll view back where it was. Setting the offset right after a rebuild is clamped to 0 (the new content has no layout yet),
        // so it is set when the content has its size; the timer is the fallback when the size does not change (the callback then never fires).
        private static void RestoreScroll(ScrollView scroll, Vector2 offset)
        {
            if (scroll == null || offset == Vector2.zero) return;
            bool done = false;
            EventCallback<GeometryChangedEvent> onGeometry = null;
            Action apply = () =>
            {
                if (done) return;
                done = true;
                scroll.contentContainer.UnregisterCallback(onGeometry);
                scroll.scrollOffset = offset;
            };
            onGeometry = evt => apply();
            scroll.contentContainer.RegisterCallback(onGeometry);
            scroll.schedule.Execute(apply).StartingIn(50);
        }

        private VisualElement MakeSyncTab(VisualElement top)
        {
            var tab = new VisualElement { name = "te-sync" };
            tab.style.flexGrow = 1;
            tab.style.flexShrink = 1;

            List<Material> all = SyncAllMaterials();
            if (_sync.Source != null && !all.Contains(_sync.Source)) _sync.Source = null;
            if (_sync.Source == null && all.Count > 0) _sync.Source = SyncStartSource(all);
            _sync.Checked.RemoveWhere(m => m == null || !all.Contains(m));
            _syncRows = null;
            _syncSelectAll = null;
            _syncMaterialBoxes.Clear();
            _syncGroupBoxes.Clear();
            _syncSectionCounts.Clear();
            _syncSummary = null; _syncApply = null; _syncPreviewHost = null; _syncPreviewTitle = null;
            if (_barSlot != null) _barSlot.Clear(); // the slot only holds Apply on this tab; a rebuild makes a new one

            if (all.Count < 2)
            {
                // Empty state: Sync needs a source and a target.
                Label empty = TeUi.MakeEmptyState(SyncEmptyText);
                empty.name = "te-sync-empty";
                empty.tooltip = "Add materials in the Add section above: one source and one or more targets.";
                tab.Add(empty);
                UpdateBar();
                return tab;
            }

            // Four sections of one look (TeUi.MakeSection), top to bottom: Source, Targets, Sections to copy, Preview.
            // Source: the dropdown and the ping button, the warning about the source below them.
            VisualElement sourceBox = TeUi.MakeSection("Source", "The material whose values are copied to the targets.");
            sourceBox.name = "te-sync-source";
            var sourceRow = new VisualElement();
            ToggleTweakUi.Row(sourceRow);
            var dropdown = new DropdownField(SyncNames(all), all.IndexOf(_sync.Source)) { name = "te-sync-source-dropdown" };
            dropdown.tooltip = "The material whose values are copied to the targets.";
            ToggleTweakUi.Flex(dropdown, 1, 1);
            dropdown.RegisterValueChangedCallback(evt =>
            {
                int index = dropdown.index;
                if (index < 0 || index >= all.Count) return;
                _sync.Source = all[index];
                _sync.Checked.Remove(_sync.Source);
                _message = ""; // a Sync result line is about the old source (audit SH-3)
                rootVisualElement.schedule.Execute(RebuildSyncTab); // Deferred: the dropdown is replaced by the rebuild.
            });
            sourceRow.Add(dropdown);
            sourceRow.Add(TeUi.MakePingButton(() => _sync.Source, "Show the source material in the Project window."));
            sourceBox.Add(sourceRow);

            Material source = _sync.Source;
            if (SyncShaders.FamilyOf(source) == SyncFamily.Other)
                sourceBox.Add(new HelpBox("The source is not a Poiyomi or lilToon material. Sync reads the Poiyomi and lilToon sections.", HelpBoxMessageType.Warning));
            else if (ShaderLock.IsLocked(source))
                sourceBox.Add(new HelpBox(SyncLockedSourceText(all), HelpBoxMessageType.Warning));
            TeUi.Margin(sourceBox, bottom: 4);
            tab.Add(sourceBox);

            // Targets, grouped by renderer (STYLE.md "Pick lists"). Header row: Collapse all / Expand all, then the search.
            // Under it: the Select all box and a thin line, then the groups. The ticked count is in the bottom bar.
            VisualElement targets = TeUi.MakeSection("Targets", "The materials that get the values, grouped by mesh.");
            targets.name = "te-sync-targets";
            VisualElement bar = targets[0];
            bar.name = "te-sync-bar";
            ToggleTweakUi.Row(bar);
            // Collapse all / Expand all get no tooltip (STYLE.md: what they do is obvious).
            TeUi.MakeFoldAllButtons(bar, () => SetAllSyncFolds(true), () => SetAllSyncFolds(false), "te-sync");
            var search = new TextField { name = "te-sync-search", value = _sync.Search ?? "" };
            search.tooltip = "Show only materials whose name contains this text.";
            ToggleTweakUi.Flex(search, 1, 1);
            TeUi.Margin(search, right: 0, left: 6);
            search.RegisterValueChangedCallback(evt => { _sync.Search = evt.newValue; BuildSyncRows(); });
            bar.Add(search);

            ToggleTweakUi.PickRow selectAll = ToggleTweakUi.MakePickRow(0, true);
            selectAll.Root.name = "te-sync-select-all";
            selectAll.Name.text = "Select all";
            selectAll.Box.tooltip = "Check or uncheck every material in the list.";
            ToggleTweakUi.OnGroupBox(selectAll.Box, on => { _sync.SetTicked(SyncMaterialList.MaterialsOf(_syncGroups), on); OnSyncTicksChanged(); });
            _syncSelectAll = selectAll.Box;
            targets.Add(selectAll.Root);
            var line = new VisualElement();
            line.style.height = 1;
            line.style.backgroundColor = TeStyle.Grey;
            TeUi.Margin(line, top: 2, bottom: 2);
            targets.Add(line);

            var scroll = new ScrollView { name = "te-sync-scroll" };
            scroll.style.flexGrow = 0;
            scroll.style.flexShrink = 0;
            scroll.style.maxHeight = 280; // P9: 180 left empty room under the list
            _syncRows = scroll;
            targets.Add(scroll);
            tab.Add(targets);
            BuildSyncRows(false); // no counts yet: the sections and the footer do not exist
            tab.Add(MakeSyncSections());
            tab.Add(MakeSyncFooter());
            UpdateSyncCount(); // the bar, the counts and the one plan of the tab build (was four plans: rows, sections, footer, here)
            return tab;
        }

        // Names for the dropdown. Equal names get " (2)", " (3)" so each entry stays distinct.
        private static List<string> SyncNames(List<Material> all)
        {
            var result = new List<string>();
            var count = new Dictionary<string, int>();
            foreach (Material m in all)
            {
                int n;
                count.TryGetValue(m.name, out n);
                count[m.name] = ++n;
                result.Add(n == 1 ? m.name : m.name + " (" + n + ")");
            }
            return result;
        }

        private void UpdateSyncCount()
        {
            if (_syncRows == null) return;
            UpdateBar();
            UpdateSyncSectionCounts();
        }

        // The search or the material list changed: build the groups again (once), then draw the rows.
        // updateCounts false = the tab is being built: MakeSyncTab calls UpdateSyncCount once at its end.
        private void BuildSyncRows(bool updateCounts = true)
        {
            if (_syncRows == null) return;
            // A locked target never stays ticked (Select all, or a saved session, may have ticked it): Sync skips it anyway.
            _sync.Checked.RemoveWhere(SyncTargetLocked);
            _syncGroups = _sync.Groups(_materials);
            DrawSyncRows();
            if (updateCounts) UpdateSyncCount();
        }

        // Collapse all / Expand all: every group of the list. Internal for the window tests (SyncGroupTests).
        internal void SetAllSyncFolds(bool folded)
        {
            _sync.SetAllFolded(_syncGroups, folded);
            RedrawSyncRows();
        }

        // A fold changed: draw again from the cached groups, or build them again when a material or renderer was deleted since.
        private void RedrawSyncRows()
        {
            foreach (SyncTargetGroup g in _syncGroups)
            {
                bool stale = g.Key != SyncMaterialList.OtherGroupKey && g.Renderer == null;
                foreach (Material m in g.Materials) stale |= m == null;
                if (stale) { BuildSyncRows(); return; }
            }
            DrawSyncRows();
        }

        // Draws the rows from _syncGroups (a fold or Collapse all only draws again, it does not rebuild the groups).
        private void DrawSyncRows()
        {
            if (_syncRows == null) return;
            var rowsScroll = _syncRows as ScrollView;
            Vector2 keep = rowsScroll != null ? rowsScroll.scrollOffset : Vector2.zero; // a fold or the search redraws the rows: stay where the list was
            _syncRows.Clear();
            _syncMaterialBoxes.Clear();
            _syncGroupBoxes.Clear();
            RestoreScroll(rowsScroll, keep);

            if (_syncGroups.Count == 0)
            {
                _syncRows.Add(ToggleTweakUi.MakeLabel(SyncNoMatchText, TeStyle.Grey, null, true, null, null, null, null, null, 4f));
                RefreshSyncBoxes();
                return;
            }

            int sourceMajor = PoiVersion.Major(_sync.Source);
            foreach (SyncTargetGroup g in _syncGroups)
            {
                SyncTargetGroup group = g;
                bool folded = _sync.IsFolded(group);
                ToggleTweakUi.PickRow head = ToggleTweakUi.MakePickRow(0, true);
                head.Root.name = "te-sync-group";
                TeUi.Margin(head.Root, top: 2);
                head.Fold.Add(TeUi.MakeFoldButton(folded, () => { _sync.SetFolded(group, !_sync.IsFolded(group)); RedrawSyncRows(); }));
                head.Name.text = group.Name;
                head.Name.style.unityFontStyleAndWeight = FontStyle.Bold;
                head.Name.tooltip = group.Renderer != null ? "Materials of the mesh " + group.Name + "." : "Materials that no mesh of an added avatar holds.";
                int n = group.Materials.Count;
                head.Rest.Add(ToggleTweakUi.MakeLabel(n + (n == 1 ? " material" : " materials"), ToggleTweakStyle.LightGrey, null, false, 0f, null, null, 6f));
                ToggleTweakUi.OnGroupBox(head.Box, on => { _sync.SetTicked(group.Materials, on); OnSyncTicksChanged(); });
                _syncGroupBoxes.Add(new KeyValuePair<Toggle, SyncTargetGroup>(head.Box, group));
                _syncRows.Add(head.Root);
                if (folded) continue;

                foreach (Material m in group.Materials)
                    if (m != null) _syncRows.Add(MakeSyncMaterialRow(m, sourceMajor));
            }
            RefreshSyncBoxes();
        }

        // One material row under its group: box, dot, name (fixed width), ping, note (grows), shader family (right, light grey).
        private VisualElement MakeSyncMaterialRow(Material target, int sourceMajor)
        {
            bool poi = PoiVersion.IsPoiyomi(target);
            bool ready = SyncShaders.SameFamily(_sync.Source, target);
            bool locked = SyncTargetLocked(target);
            ToggleTweakUi.PickRow row = ToggleTweakUi.MakePickRow(1, true, ToggleTweakUi.DotSlotWidth);
            row.Root.name = "te-sync-row";
            TeUi.Margin(row.Root, top: 2);

            row.Box.tooltip = "Copy the values to this material.";
            row.Box.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue) _sync.Checked.Add(target); else _sync.Checked.Remove(target);
                OnSyncTicksChanged();
            });
            if (locked)
            {
                // A locked target is skipped by the plan: its box does nothing, so it is greyed with the reason.
                row.Box.SetEnabled(false);
                row.Box.tooltip = SyncLockedTargetTip;
            }
            _syncMaterialBoxes.Add(new KeyValuePair<Toggle, Material>(row.Box, target));

            int major = PoiVersion.Major(target);
            VisualElement dot;
            if (!ready)
                dot = ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Orange, "Another shader than the source: it has none of these sections, so nothing is copied.");
            else if (locked)
                dot = ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Orange, SyncLockedDotTip);
            else if (sourceMajor > 0 && major > 0 && major != sourceMajor)
                dot = ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Yellow, "Poiyomi " + major + " but the source is Poiyomi " + sourceMajor + ": the properties differ.");
            else
                dot = ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Green, "Ready.");
            row.Dot.Add(ToggleTweakUi.MakeDotSlot(dot));

            // Name: fixed width with an ellipsis (STYLE.md rows), the ping button right after it.
            row.Name.text = target.name;
            row.Name.tooltip = target.name;
            ToggleTweakUi.Flex(row.Name, 0, 1);
            row.Name.style.width = 160;
            row.Name.style.textOverflow = TextOverflow.Ellipsis;
            if (locked) row.Name.style.color = TeStyle.Grey;
            row.Root.Insert(row.Root.IndexOf(row.Rest), MakeSyncRowPing(target));

            Label note = ToggleTweakUi.MakeLabel(locked ? "locked" : poi ? "unlocked" : "", locked ? TeStyle.Grey : (Color?)null, null, false, 1f, 0f, null, 6f);
            ToggleTweakUi.Flex(note, 1, 1);
            ToggleTweakUi.Ellipsis(note, true);
            row.Root.Insert(row.Root.IndexOf(row.Rest), note);
            row.Rest.Add(ToggleTweakUi.MakeLabel(PoiVersion.Family(target), ToggleTweakStyle.LightGrey, null, false, 0f, null, null, 6f));
            return row.Root;
        }

        private static Button MakeSyncRowPing(Material target)
        {
            Button ping = TeUi.MakePingButton(() => target, "Show this material in the Project window.");
            ping.style.marginLeft = 4;
            ping.style.flexShrink = 0;
            return ping;
        }

        // A box was clicked: every box shows the ticks again (the same material in two groups, the groups, Select all).
        private void OnSyncTicksChanged()
        {
            _message = ""; // a Sync result line is about the old targets (audit SH-3)
            RefreshSyncBoxes();
            UpdateSyncCount();
        }

        // Sets every shown box from _sync.Checked without firing its callback.
        private void RefreshSyncBoxes()
        {
            foreach (KeyValuePair<Toggle, Material> pair in _syncMaterialBoxes)
                pair.Key.SetValueWithoutNotify(_sync.Checked.Contains(pair.Value));
            foreach (KeyValuePair<Toggle, SyncTargetGroup> pair in _syncGroupBoxes)
                SetSyncGroupBox(pair.Key, pair.Value.Materials, "Check or uncheck every material of this group.");
            if (_syncSelectAll != null)
                SetSyncGroupBox(_syncSelectAll, SyncMaterialList.MaterialsOf(_syncGroups), "Check or uncheck every material in the list.");
        }

        // A group box over some materials: locked ones do not count; all locked -> greyed with the reason.
        private void SetSyncGroupBox(Toggle box, List<Material> materials, string tooltip)
        {
            int on, total;
            _sync.TickCounts(materials, out on, out total);
            ToggleTweakUi.SetGroupBox(box, on, total);
            box.tooltip = materials.Count == 0 ? "Nothing to check: no material matches the search."
                : total == 0 ? SyncAllLockedGroupTip : tooltip;
        }
    }
}
#endif

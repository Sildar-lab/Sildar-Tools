using System;
using System.Collections.Generic;
using System.Linq;
using Sildar.ToggleTweak.Editor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Avatar tab: the body map, a filter and cost view. A click on a part (or an "off the map" chip) shows only its rows in
    // the list; a second click takes it out of the filter. Parts are coloured by collision checks, the numbers are PhysBones.
    // A row's right-click menu sets its body part by hand (saved in the data asset). Read only on the avatar.
    public partial class ComponentTweakWindow
    {
        [SerializeField] private bool bodyMapFolded;
        [SerializeField] private List<string> bodyMapHiddenExtras = new List<string>();
        // The parts (and "off the map" kinds) the list is filtered to. Window field only, not data.
        [SerializeField] private List<string> partFilter = new List<string>();

        [NonSerialized] private BodyMapData bodyMap;
        // The last zoom the map had, so a rebuilt section starts at it (no jump from small to big).
        [NonSerialized] private float bodyMapZoom = 1f;
        // BodyMapRoom: width kept free in the row so the map and the side panel never touch its edges.
        private const float BodyMapSideWidth = 130f, BodyMapSideGap = 10f, BodyMapRoom = 16f;

        private VisualElement BuildBodyMapSection()
        {
            var box = new VisualElement();
            box.style.marginTop = 6;

            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            ToggleTweakUi.StyleSectionBar(bar, ToggleTweakStyle.Blue);
            bar.Add(ToggleTweakUi.MakeFoldButton(bodyMapFolded, () =>
            {
                bodyMapFolded = !bodyMapFolded;
                FillScanBody();
            }));
            Label title = ToggleTweakUi.MakeLabel("Body map", null, FontStyle.Bold);
            title.style.flexGrow = 1;
            title.tooltip = "Click a part to filter the list. Colour = collision checks, number = PhysBones.";
            bar.Add(title);
            box.Add(bar);

            // bodyMap is built by FillScanBody, before the list.
            if (partFilter.Count > 0)
                box.Add(MakeFilterChip());
            if (bodyMapFolded)
                return box;

            if (!bodyMap.humanoid)
            {
                box.Add(ToggleTweakUi.MakeLabel("The body map needs a Humanoid rig.", ToggleTweakStyle.Grey, marginTop: 4));
                return box;
            }

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.FlexStart;
            // Map and side panel as one centered block; in a narrow window the panel wraps under the map.
            row.style.justifyContent = Justify.Center;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = 4;

            // Drawn at its real pixel size (240 x 174 at zoom 1), no scale transform: lines and badge text stay sharp.
            // It grows with the free width next to the side panel, up to BodyMapView.MaxZoom.
            var view = new BodyMapView(bodyMapZoom);
            row.RegisterCallback<GeometryChangedEvent>(e =>
            {
                bodyMapZoom = BodyMapZoomFor(e.newRect.width);
                view.SetZoom(bodyMapZoom);
            });

            var side = new VisualElement();
            side.style.width = BodyMapSideWidth;
            side.style.flexShrink = 0;
            side.style.marginLeft = BodyMapSideGap;

            // Off the map: one chip per kind that has PhysBones or colliders; a click filters the list to it.
            var kinds = BodyMapData.OffNames.Where(k => OffCount(k) > 0).ToList();
            if (kinds.Count > 0)
            {
                Label offTitle = ToggleTweakUi.MakeLabel("Off the map", null, FontStyle.Bold);
                offTitle.tooltip = "Clothes, accessories, add-ons and parts without a body bone.";
                side.Add(offTitle);
                foreach (string kind in kinds)
                    side.Add(MakePartChip(kind, OffCount(kind)));
            }

            // Extras: only the ones this avatar has. Off: their parts count in the body part under them.
            List<string> present = BodyZones.Extras.Where(e => bodyMap.extrasPresent.Contains(e)).ToList();
            if (present.Count > 0)
            {
                side.Add(ToggleTweakUi.MakeLabel("Extras", null, FontStyle.Bold, marginTop: 6));
                foreach (string extra in present)
                {
                    string captured = extra;
                    // Pick row (ADR 2026-11-24): box left of the name; no status dot, so its slot is hidden.
                    ToggleTweakUi.PickRow check = MakeNamedPickRow(0, !bodyMapHiddenExtras.Contains(extra), new VisualElement(),
                        ToggleTweakUi.MakeLabel(BodyZones.Label(extra)));
                    check.Dot.style.display = DisplayStyle.None;
                    check.Root.style.marginTop = 1;
                    check.Root.tooltip = "Show '" + BodyZones.Label(extra) + "' as its own part.";
                    check.Box.RegisterValueChangedCallback(evt =>
                    {
                        bodyMapHiddenExtras.Remove(captured);
                        if (!evt.newValue)
                            bodyMapHiddenExtras.Add(captured);
                        FillScanBody();
                    });
                    side.Add(check.Root);
                }
            }

            view.SetData(bodyMap, false, 0, bodyMapHiddenExtras);
            // The part's name and numbers show in a small tip next to the mouse (drawn by the map, not Unity's tooltip,
            // which always sits under the whole map).
            view.tipText = PartText;
            view.onClick = TogglePartFilter;
            view.isSelected = p => partFilter.Contains(p);

            row.Add(view);
            row.Add(side);
            box.Add(row);
            return box;
        }

        // The map's zoom for a row this wide: the width left next to the side panel (a little room kept), 1 when the
        // panel has to wrap under the map anyway.
        internal static float BodyMapZoomFor(float rowWidth)
        {
            float free = rowWidth - BodyMapSideWidth - BodyMapSideGap - BodyMapRoom;
            return free <= BodyMapView.Width ? 1f : BodyMapView.ClampZoom(free / BodyMapView.Width);
        }

        // "Filter: Chest, Hair  x": what the list is filtered to, and a button that shows every row again.
        private VisualElement MakeFilterChip()
        {
            var line = new VisualElement();
            line.style.flexDirection = FlexDirection.Row;
            line.style.alignItems = Align.Center;
            line.style.marginTop = 3;
            Label text = ToggleTweakUi.MakeLabel("Filter: " + string.Join(", ", partFilter.ToArray()), ToggleTweakStyle.Blue, FontStyle.Bold, wrap: true);
            text.style.flexShrink = 1;
            text.tooltip = "Click a part again to take it out.";
            line.Add(text);
            Button clear = ToggleTweakUi.MakeSmallButton("x", "Show every row again.", () =>
            {
                partFilter.Clear();
                FillScanBody();
            }, 6f);
            ToggleTweakUi.SetButtonIcon(clear, "d_winbtn_win_close");
            line.Add(clear);
            return line;
        }

        // One "off the map" kind: name and count, highlighted (blue, bold) while it is in the filter.
        private VisualElement MakePartChip(string kind, int count)
        {
            bool on = partFilter.Contains(kind);
            Button chip = ToggleTweakUi.MakeSmallButton(kind + "  " + count, (on ? "Take '" : "Show only '") + kind + "' rows" + (on ? " out of the filter." : "."),
                () => TogglePartFilter(kind), 0f);
            chip.style.marginTop = 2;
            chip.style.alignSelf = Align.FlexStart;
            if (on)
                ToggleTweakStyle.StyleColorBold(chip, ToggleTweakStyle.Blue, Color.white);
            return chip;
        }

        private string PartText(string part)
        {
            if (bodyMap == null)
                return part;
            int pbs = bodyMap.PhysBoneCount(part), checks = bodyMap.Checks(part), cols = bodyMap.ColliderCount(part);
            return BodyZones.Label(part) + "\n" + pbs + (pbs == 1 ? " PhysBone, " : " PhysBones, ") + checks + (checks == 1 ? " check" : " checks") +
                   (cols > 0 ? "\n" + cols + (cols == 1 ? " collider" : " colliders") : "");
        }

        private int OffCount(string kind)
        {
            List<PhysBoneInfo> pbs;
            List<ColliderInfo> cols;
            return (bodyMap.offPhysBones.TryGetValue(kind, out pbs) ? pbs.Count : 0) + (bodyMap.offColliders.TryGetValue(kind, out cols) ? cols.Count : 0);
        }

        private bool PartExists(string part)
        {
            return bodyMap != null && (bodyMap.physBones.ContainsKey(part) || bodyMap.colliders.ContainsKey(part)
                                       || bodyMap.offPhysBones.ContainsKey(part) || bodyMap.offColliders.ContainsKey(part));
        }

        // A click on a part or chip: add it to the filter, or take it out.
        private void TogglePartFilter(string part)
        {
            if (!partFilter.Remove(part))
                partFilter.Add(part);
            FillScanBody();
        }

        // ------------------------------------------------------------ the list filter

        private bool PartFilterOn { get { return partFilter.Count > 0 && bodyMap != null; } }

        private bool PartFilterPasses(PhysBoneInfo pb)
        {
            if (!PartFilterOn)
                return true;
            foreach (string part in partFilter)
            {
                List<PhysBoneInfo> list;
                if (bodyMap.physBones.TryGetValue(part, out list) && list.Contains(pb) || bodyMap.offPhysBones.TryGetValue(part, out list) && list.Contains(pb))
                    return true;
            }
            return false;
        }

        private bool PartFilterPasses(ColliderInfo c)
        {
            if (!PartFilterOn)
                return true;
            foreach (string part in partFilter)
            {
                List<ColliderInfo> list;
                if (bodyMap.colliders.TryGetValue(part, out list) && list.Contains(c) || bodyMap.offColliders.TryGetValue(part, out list) && list.Contains(c))
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------ body part picks (row right-click menu)

        // The right-click menu of a row: set the body part of the checked rows (this row when it is not checked).
        private void ShowSetPartMenu(List<Component> rowComponents)
        {
            if (projectData == null || scan == null || rowComponents == null || rowComponents.Count == 0)
                return;
            // A pair row is both sides.
            var targets = rowComponents.Any(c => ticked.Contains(c)) ? new HashSet<Component>(ticked) : new HashSet<Component>(rowComponents);
            var menu = new UnityEditor.GenericMenu();
            string label = targets.Count == 1 ? "Set body part/" : "Set body part (" + targets.Count + " checked rows)/";
            foreach (string part in BodyZones.AllParts)
            {
                string captured = part;
                menu.AddItem(new GUIContent(label + part), false, () => SetZonePick(captured, targets));
            }
            int picks = projectData.zonePicks != null ? projectData.zonePicks.Count : 0;
            menu.AddSeparator("");
            if (picks > 0)
                menu.AddItem(new GUIContent("Forget every body part pick (" + picks + ")"), false, ResetZonePicks);
            else
                menu.AddDisabledItem(new GUIContent("Forget every body part pick"));
            menu.ShowAsContext();
        }

        private void SetZonePick(string part, HashSet<Component> targets)
        {
            if (projectData == null || scan == null)
                return;
            var keys = new List<string>();
            foreach (PhysBoneInfo pb in scan.physBones)
                if (pb.component != null && targets.Contains(pb.component))
                    keys.Add(BodyZones.KeyOf(pb));
            foreach (ColliderInfo c in scan.colliders)
                if (c.component != null && targets.Contains(c.component))
                    keys.Add(BodyZones.KeyOf(c));
            if (keys.Count == 0)
                return;
            UnityEditor.Undo.RecordObject(projectData, "Component Tweak: Set Body Part");
            projectData.zonePicks.RemoveAll(z => z == null || keys.Contains(z.key));
            foreach (string key in keys)
                projectData.zonePicks.Add(new ZonePick { key = key, part = part });
            SaveData();
            ActionLog.Add("Set body part", keys.Count + " rows -> " + part, ActionLevel.Ok);
            FillScanBody();
        }

        private void ResetZonePicks()
        {
            if (projectData == null || projectData.zonePicks == null || projectData.zonePicks.Count == 0)
                return;
            int n = projectData.zonePicks.Count;
            UnityEditor.Undo.RecordObject(projectData, "Component Tweak: Reset Body Part Picks");
            projectData.zonePicks.Clear();
            SaveData();
            ActionLog.Add("Reset body part picks", n + " picks removed", ActionLevel.Ok);
            FillScanBody();
        }
    }
}

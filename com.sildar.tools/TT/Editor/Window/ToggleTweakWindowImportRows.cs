using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using static Sildar.ToggleTweak.Editor.ImportRowParts;

namespace Sildar.ToggleTweak.Editor
{
    // The Import Menu window: one row per menu item, include / exclude, filter matching, summary line.
    public partial class ToggleTweakWindow
    {
        // ---------------------------------------------------------------- list

        private static IEnumerable<ImportItem> Flatten(IEnumerable<ImportItem> items)
        {
            foreach (ImportItem item in items)
            {
                yield return item;
                foreach (ImportItem child in Flatten(item.children))
                    yield return child;
            }
        }

        private static bool IsImportCard(ImportItem item) =>
            item.type == ImportItemType.Toggle || item.type == ImportItemType.Slider || item.type == ImportItemType.ChoiceCard ||
            item.type == ImportItemType.Puppet;

        // One line: New · Warnings · No actions · In Toggle Tweak · Kept as is · Not imported (controls only, menus not counted).
        private VisualElement BuildImportSummary(ImportScan scan)
        {
            List<ImportItem> all = scan != null
                ? Flatten(scan.DisplayItems).Where(i => i.type != ImportItemType.Group).ToList()
                : new List<ImportItem>();
            int ready = all.Count(i => i.Importable);
            int warned = all.Count(i => i.Importable && (i.warnings.Count > 0 || i.missing.Count > 0));
            int noActions = all.Count(i => i.Importable && IsImportCard(i) && i.NoActions);
            int already = all.Count(i => i.status == ImportStatus.AlreadyInTool);
            int kept = all.Count(i => i.status == ImportStatus.Unsupported && i.keptAsIs);
            int unsupported = all.Count(i => i.status == ImportStatus.Unsupported && !i.keptAsIs);

            var summary = new Label("New " + ready + "  ·  Warnings " + warned + "  ·  No actions " + noActions +
                                    "  ·  In Toggle Tweak " + already + "  ·  Kept " + kept + "  ·  Not imported " + unsupported +
                                    (importExternalCards.Count > 0 ? "  ·  VRCFury / MA " + importExternalCards.Count : ""));
            summary.style.unityFontStyleAndWeight = FontStyle.Bold;
            summary.style.marginTop = 4;
            summary.style.marginBottom = 2;
            summary.style.flexShrink = 0;
            summary.style.whiteSpace = WhiteSpace.Normal;
            summary.tooltip = "Controls only (menus are not counted). Use Show to list one kind.";
            return summary;
        }

        private bool ImportFilterActive => importShow != 0 || !string.IsNullOrEmpty(importSearch);

        private bool ImportMatches(ImportItem item)
        {
            if (!string.IsNullOrEmpty(importSearch))
            {
                bool hit = (item.name ?? "").IndexOf(importSearch, System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                           (item.parameterName ?? "").IndexOf(importSearch, System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!hit)
                    return false;
            }
            bool problems = item.warnings.Count > 0 || item.missing.Count > 0;
            if (item.type == ImportItemType.Group)
                return importShow == 2 ? item.Importable && problems : importShow == 0 || importShow == 4 && !item.Importable;
            switch (importShow)
            {
                case 1: return item.Importable;
                case 2: return item.Importable && problems;
                case 3: return item.Importable && IsImportCard(item) && item.NoActions;
                case 4: return !item.Importable;
                default: return true;
            }
        }

        private bool ImportVisible(ImportItem item) =>
            !ImportFilterActive || ImportMatches(item) || item.children.Any(ImportVisible);

        // Adds the row of the item and (when unfolded) its children. Returns the number of rows added.
        private int AddImportRows(VisualElement parent, ImportItem item, int depth, bool parentIncluded)
        {
            if (!ImportVisible(item))
                return 0;

            // A card can be ticked inside an unticked menu: SetImportIncluded ticks the menus above it (dcain, 2026-11-10).
            bool enabled = item.Importable;
            bool included = enabled && parentIncluded && item.include;
            bool isGroup = item.type == ImportItemType.Group;
            bool folded = isGroup && !ImportFilterActive && item.children.Count > 0 &&
                          (importFold.TryGetValue(item, out bool f) ? f : depth >= 1);

            VisualElement box = MakeImportRowBox(depth, isGroup, out ToggleTweakUi.PickRow pick);
            VisualElement row = pick.Root;

            // Fold arrow (menus with content), or the slot stays empty.
            ImportItem capturedItem = item;
            AddImportFold(pick, isGroup && item.children.Count > 0 && !ImportFilterActive, folded, () =>
            {
                importFold[capturedItem] = !folded;
                FillImportList();
            });

            // The box sits left of the name (STYLE.md "Pick lists"). A menu's box shows its content: [x] all, [-] some, [ ] none;
            // a click ticks or unticks the whole content (it never folds the menu).
            if (isGroup)
            {
                CountImportPicks(item.children, included, out int on, out int total);
                ToggleTweakUi.SetGroupBox(pick.Box, on, total);
                if (!enabled)
                    pick.Box.SetEnabled(false);
                pick.Box.tooltip = enabled ? "Import this menu with its content, or none of it." : "This item cannot be imported.";
                ToggleTweakUi.OnGroupBox(pick.Box, value =>
                {
                    SetImportGroupIncluded(capturedItem, value);
                    ScheduleImportRebuild(null);
                });
            }
            else
            {
                SetImportBox(pick.Box, included, enabled,
                    enabled ? "Import this item. For a menu, its content is imported too." : "This item cannot be imported.",
                    value =>
                    {
                        SetImportIncluded(capturedItem, value);
                        ScheduleImportRebuild(null);
                    });
            }

            AddBeforeName(pick, MakeImportBadge(item));

            var icon = new Image { image = item.icon, scaleMode = ScaleMode.ScaleToFit };
            ToggleTweakUi.Size(icon, 18, 18);
            icon.style.minWidth = 18;
            icon.style.flexShrink = 0;
            icon.style.marginRight = 4;
            if (item.icon == null)
                icon.style.backgroundColor = new Color(1f, 1f, 1f, 0.08f);
            AddBeforeName(pick, icon);

            // Name + short type. Click: show or hide the details.
            bool hasDetails = HasImportDetails(item);
            bool open = hasDetails && importDetails.Contains(item);
            Label name = pick.Name;
            name.text = (hasDetails ? (open ? "▾ " : "▸ ") : "") + item.name;
            Label type = MakeImportType(ShortImportType(item));
            row.Add(type);
            if (hasDetails)
            {
                name.tooltip = type.tooltip = open ? "Click to hide the details." : "Click to show the details.";
                System.Action toggleDetails = () =>
                {
                    if (!importDetails.Remove(capturedItem))
                        importDetails.Add(capturedItem);
                    FillImportList();
                };
                name.RegisterCallback<ClickEvent>(evt => toggleDetails());
                type.RegisterCallback<ClickEvent>(evt => toggleDetails());
            }

            if (item.Importable && IsImportCard(item))
                row.Add(MakeImportActionsChip(item));
            row.Add(MakeImportStatusPill(item));

            // Always visible: why it is not imported, and what to check (missing parts, warnings).
            float textIndent = ImportTextIndent(depth);
            if (item.status == ImportStatus.Unsupported || item.status == ImportStatus.AlreadyInTool)
                box.Add(MakeImportLine(item.keptAsIs ? ImportSummary.KeptText(item, importDuplicate) : item.reason, ImportGrey, textIndent));
            if (item.Importable)
            {
                foreach (string line in item.missing)
                    box.Add(MakeImportLine("Missing: " + line, ImportOrange, textIndent));
                foreach (string warning in item.warnings)
                    box.Add(MakeImportLine("Warning: " + warning, ImportOrange, textIndent));
            }

            if (open)
            {
                string describe = DescribeImportItem(item);
                if (!string.IsNullOrEmpty(describe))
                    box.Add(MakeImportLine(describe, ImportGrey, textIndent));
                if (item.Importable && item.found.Count > 0 && !isGroup)
                    box.Add(MakeImportLine("Found: " + string.Join(", ", item.found.ToArray()), ToggleTweakStyle.OkText, textIndent));
                foreach (string note in item.notes)
                {
                    if (note.StartsWith("Kept in the copied clip", System.StringComparison.Ordinal))
                        continue;
                    box.Add(MakeImportLine("Note: " + note, ImportGrey, textIndent));
                }
                if (item.keptCurves.Count > 0)
                {
                    Label kept = MakeImportLine(CountText(item.keptCurves.Count, "curve stays", "curves stay") +
                                                " in the copied clip (no row for it; it keeps working). Hover for the list.", ImportGrey, textIndent);
                    kept.tooltip = string.Join("\n", item.keptCurves.Take(40).ToArray()) + (item.keptCurves.Count > 40 ? "\n..." : "");
                    box.Add(kept);
                }
            }

            parent.Add(box);
            int added = 1;
            if (!folded)
                foreach (ImportItem child in item.children)
                    added += AddImportRows(parent, child, depth + 1, included);
            return added;
        }

        // How many cards below a menu are ticked (on) of how many can be imported (total); feeds the menu's group box.
        // included = the menu itself is ticked: nothing under an unticked menu counts as ticked.
        internal static void CountImportPicks(IEnumerable<ImportItem> children, bool included, out int on, out int total)
        {
            on = 0;
            total = 0;
            foreach (ImportItem child in children)
            {
                bool childIncluded = included && child.Importable && child.include;
                if (child.type == ImportItemType.Group)
                {
                    CountImportPicks(child.children, childIncluded, out int subOn, out int subTotal);
                    on += subOn;
                    total += subTotal;
                }
                else if (child.Importable)
                {
                    total++;
                    if (childIncluded)
                        on++;
                }
            }
        }

        // The menu's group box: ticks (or unticks) the menu and everything that can be imported below it.
        // Ticking also ticks the menus above it, as ticking one card does.
        private void SetImportGroupIncluded(ImportItem menu, bool value)
        {
            SetImportIncluded(menu, value);
            foreach (ImportItem child in Flatten(menu.children))
                if (child.Importable)
                    child.include = value;
        }

        // Ticking an item ticks the menus above it. A menu that was unticked imports only this item then (its other content
        // is unticked), so ticking one card does not bring its siblings along. Unticking only changes the item itself.
        private void SetImportIncluded(ImportItem item, bool value)
        {
            item.include = value;
            if (!value || importScan == null)
                return;
            List<ImportItem> path = ImportPathTo(importScan.DisplayItems, item);
            if (path == null)
                return;
            for (int i = 0; i < path.Count - 1; i++)
            {
                ImportItem menu = path[i];
                if (menu.include)
                    continue;
                menu.include = true;
                foreach (ImportItem child in Flatten(menu.children))
                    if (!path.Contains(child))
                        child.include = false;
            }
        }

        // The items from the top down to `target` (both included), or null.
        private static List<ImportItem> ImportPathTo(IEnumerable<ImportItem> items, ImportItem target)
        {
            foreach (ImportItem item in items)
            {
                if (item == target)
                    return new List<ImportItem> { item };
                List<ImportItem> below = ImportPathTo(item.children, target);
                if (below != null)
                {
                    below.Insert(0, item);
                    return below;
                }
            }
            return null;
        }
    }
}

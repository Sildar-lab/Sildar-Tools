using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;
using static Sildar.ToggleTweak.Editor.ImportRowParts;

namespace Sildar.ToggleTweak.Editor
{
    // The VRCFury / Modular Avatar section of the Import Menu window (last in the list): one row per toggle, picked toggles become cards.
    public partial class ToggleTweakWindow
    {
        // ---------------------------------------------------------------- VRCFury / MA section (last in the list)

        private List<ExternalCard> PickedExternalCards() =>
            importExternalCards.Where(c => ExternalImport.CanImport(c) && importExternalPicked.Contains(c.component)).ToList();

        private bool ExternalVisible(ExternalCard card)
        {
            if (importShow != 0 && importShow != 1)
                return false;
            return string.IsNullOrEmpty(importSearch) ||
                   (card.name ?? "").IndexOf(importSearch, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // A menu-like row 'VRCFury / Modular Avatar' with one row per toggle. Nothing is picked when the window opens,
        // because the import removes their components. Returns the number of rows added.
        private int AddExternalImportRows(VisualElement parent)
        {
            List<ExternalCard> visible = importExternalCards.Where(ExternalVisible).ToList();
            if (visible.Count == 0)
                return 0;

            int picked = PickedExternalCards().Count;
            int importable = importExternalCards.Count(ExternalImport.CanImport);
            int addOns = importExternalCards.Count - importable;
            bool folded = importExternalFolded && !ImportFilterActive;
            VisualElement header = MakeImportRowBox(0, true, out ToggleTweakUi.PickRow pick);
            header.style.marginTop = 8;
            AddImportFold(pick, !ImportFilterActive, folded, () =>
            {
                importExternalFolded = !folded;
                FillImportList();
            });
            // Group box (STYLE.md "Pick lists"): [x] all picked, [-] some, [ ] none; a click picks all or none.
            ToggleTweakUi.SetGroupBox(pick.Box, picked, importable);
            pick.Box.tooltip = importable > 0
                ? "Pick all or none (add-on toggles stay in their add-on). Picked toggles become cards; their VRCFury / MA components are removed."
                : "Every toggle here belongs to an add-on: they stay in VRCFury / MA.";
            ToggleTweakUi.OnGroupBox(pick.Box, value =>
            {
                importExternalPicked.Clear();
                if (value)
                    foreach (ExternalCard card in importExternalCards.Where(ExternalImport.CanImport))
                        importExternalPicked.Add(card.component);
                ScheduleImportRebuild(null);
            });
            AddBeforeName(pick, MakeImportChip("VF", ToggleTweakStyle.ImportVfChip, 20, Color.white, "VRCFury / Modular Avatar"));
            pick.Name.text = "VRCFury / Modular Avatar";
            Label type = MakeImportType(CountText(importExternalCards.Count, "toggle", "toggles") +
                                        (addOns > 0 ? ", " + addOns + " in add-ons" : "") + (importable > 0 ? ", " + picked + " picked" : ""));
            type.tooltip = "Picked toggles become cards and their components are removed. Undo brings them back.";
            pick.Root.Add(type);
            pick.Root.Add(MakeImportPill(importable > 0 ? "Optional" : "Read only", ImportGrey, type.tooltip));
            parent.Add(header);

            int added = 1;
            if (!folded)
                foreach (ExternalCard card in visible)
                {
                    parent.Add(BuildExternalImportRow(card));
                    added++;
                }
            return added;
        }

        private VisualElement BuildExternalImportRow(ExternalCard card)
        {
            VisualElement box = MakeImportRowBox(1, false, out ToggleTweakUi.PickRow pick);
            VisualElement row = pick.Root;

            bool importable = ExternalImport.CanImport(card);
            bool picked = importable && importExternalPicked.Contains(card.component);
            ExternalCard captured = card;
            SetImportBox(pick.Box, picked, importable,
                importable ? "Import this toggle as a card and remove its component." : AddOnTip(card.addOn), value =>
            {
                if (captured.component == null)
                    return;
                if (value)
                    importExternalPicked.Add(captured.component);
                else
                    importExternalPicked.Remove(captured.component);
                ScheduleImportRebuild(null);
            });

            bool fury = card.source == "VRCFury";
            AddBeforeName(pick, MakeImportChip(card.slider ? "F" : "B", card.slider ? FloatBadgeColor : BoolBadgeColor, 20, Color.white, card.slider ? "Radial (Float)" : "Toggle (Bool)"));
            if (!string.IsNullOrEmpty(card.addOn))
                AddBeforeName(pick, MakeImportChip("Add-on", ImportOrange, 52, ToggleTweakStyle.DarkText, AddOnTip(card.addOn)));
            pick.Name.text = card.name;
            string what = (!string.IsNullOrEmpty(card.addOn) ? card.addOn + "  ·  " : "") + (fury ? "VRCFury" : "MA") + "  ·  " + CountText(card.rows.Count, "row", "rows") + (card.clip != null ? "  ·  clip" : "") +
                          (card.menuPath.Length > 0 ? "  ·  menu " + string.Join("/", card.menuPath) : "");
            Label type = MakeImportType(what);
            type.tooltip = (fury ? "VRCFury Toggle" : "Modular Avatar Menu Item") + "\n" + what +
                           (card.kept.Count > 0 ? "\nKept in the clip: " + string.Join(", ", card.kept.Take(20).ToArray()) : "");
            row.Add(type);
            if (!importable)
                row.Add(MakeImportPill("Keep in add-on", ImportGrey, AddOnTip(card.addOn)));
            else
                row.Add(MakeImportPill(picked ? "New" : "Not picked", picked ? ImportGreen : ImportGrey,
                    picked ? "Becomes a card; its component is removed." : "Check it to import it."));

            if (picked)
            {
                string removed = string.Join(", ", card.toRemove.Where(c => c != null)
                    .Select(c => c.gameObject.name + " (" + c.GetType().Name + ")").Distinct().Take(4).ToArray());
                box.Add(MakeImportLine("Removes: " + removed, ImportOrange, ImportTextIndent(1)));
            }
            return box;
        }

        private static string AddOnTip(string addOn) =>
            "From the add-on '" + addOn + "' (a prefab dropped onto the avatar). It works through VRCFury / Modular Avatar and is not imported: " +
            "its parts depend on each other (reset button, menu, parameters), so taking one toggle out breaks the add-on and the VRCFury build.";
    }
}

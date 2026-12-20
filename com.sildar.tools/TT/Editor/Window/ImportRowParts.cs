using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static Sildar.ToggleTweak.Editor.ToggleTweakWindow;

namespace Sildar.ToggleTweak.Editor
{
    // Row widgets of the Import Menu window (chips, pills, check boxes, fold arrows, item texts).
    // Static and pure: they take everything as parameters and never reach window state.
    internal static class ImportRowParts
    {
        internal static readonly Color ImportGreen = ToggleTweakStyle.Green;
        internal static readonly Color ImportOrange = ToggleTweakStyle.Orange;
        internal static readonly Color ImportGrey = ToggleTweakStyle.PillGrey;

        internal static Label MakeImportLine(string text, Color color, float indent)
        {
            var label = new Label(text);
            label.style.color = color;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginLeft = indent;
            label.style.fontSize = 11;
            return label;
        }

        // Menus have no details (their fold arrow is the only arrow; missing parts show always).
        internal static bool HasImportDetails(ImportItem item) =>
            item.type != ImportItemType.Group &&
            (item.found.Count > 0 || item.notes.Count > 0 || item.keptCurves.Count > 0 ||
             item.type == ImportItemType.ChoiceCard || item.overflowPages.Count > 0);

        // The type part of the one-line row.
        internal static string ShortImportType(ImportItem item)
        {
            string rows = item.Importable && item.importRows.Count > 0 ? "  ·  " + CountText(item.importRows.Count, "row", "rows") : "";
            switch (item.type)
            {
                case ImportItemType.Group:
                    return CountText(item.children.Count, "item", "items") +
                           (item.overflowPages.Count > 0 ? ", " + CountText(item.overflowPages.Count, "extra page", "extra pages") : "");
                case ImportItemType.ChoiceCard:
                    return "Choice  ·  " + CountText(item.options.Count, "option", "options") + rows + "  ·  " + item.parameterName;
                case ImportItemType.Preset:
                    return "Preset  ·  " + item.parameterName;
                case ImportItemType.Puppet:
                    return "Puppet (" + item.puppetAxes + " axes)" + rows + "  ·  " + string.Join(", ", item.puppetParameters.ToArray());
                case ImportItemType.Slider:
                    return "Radial" + rows + "  ·  " + item.parameterName;
                case ImportItemType.ChoiceOption:
                    return "Option " + item.choiceValue + "  ·  " + item.parameterName;
                default:
                    return string.IsNullOrEmpty(item.parameterName) ? item.vrcType : "Toggle" + rows + "  ·  " + item.parameterName;
            }
        }

        internal static string DescribeImportItem(ImportItem item)
        {
            switch (item.type)
            {
                case ImportItemType.Group:
                    int count = item.children.Count;
                    string text = "Sub-menu with " + count + (count == 1 ? " control" : " controls");
                    if (item.overflowPages.Count > 0)
                        text += ", " + CountText(item.overflowPages.Count, "extra page", "extra pages");
                    return text;
                case ImportItemType.ChoiceCard:
                    string optionText = string.Join(", ", item.options.Select(o => o.value + " '" + o.name + "'").ToArray());
                    return "Choice card (Int) - " + item.parameterName + ". Options: " + optionText +
                           (item.overflowPages.Count > 0 ? ", " + CountText(item.overflowPages.Count, "extra page", "extra pages") : "") +
                           (item.createSubMenu ? "" : ". No sub-menu: the option buttons stay in this menu");
                case ImportItemType.Preset:
                    return "Button -> Preset - " + item.parameterName;
                case ImportItemType.Puppet:
                    return "Puppet (" + item.puppetAxes + " axes, Float) - " + string.Join(", ", item.puppetParameters.ToArray());
                case ImportItemType.Slider:
                    return "Radial (Float) - " + item.parameterName;
                case ImportItemType.ChoiceOption:
                    return "Choice option " + item.choiceValue + " (Int) - " + item.parameterName;
                default:
                    return string.IsNullOrEmpty(item.parameterName) ? "" : "Toggle (Bool) - " + item.parameterName;
            }
        }

        internal static VisualElement MakeImportBadge(ImportItem item)
        {
            string text;
            Color color;
            switch (item.type)
            {
                case ImportItemType.Group:
                    text = "G";
                    color = ToggleTweakStyle.ImportGroupChip;
                    break;
                case ImportItemType.ChoiceCard:
                    text = "C";
                    color = ToggleTweakStyle.ImportChoiceChip;
                    break;
                case ImportItemType.Preset:
                    text = "P";
                    color = ToggleTweakStyle.ImportPresetChip;
                    break;
                case ImportItemType.Puppet:
                    text = "F";
                    color = FloatBadgeColor;
                    break;
                case ImportItemType.Slider:
                    text = "F";
                    color = FloatBadgeColor;
                    break;
                case ImportItemType.ChoiceOption:
                    text = "I";
                    color = IntBadgeColor;
                    break;
                default:
                    text = "B";
                    color = BoolBadgeColor;
                    break;
            }
            return MakeImportChip(text, color, 20, Color.white, null);
        }

        internal static Label MakeImportChip(string text, Color background, float width, Color textColor, string tooltip)
        {
            var chip = new Label(text);
            ToggleTweakUi.Size(chip, width, 16);
            chip.style.minWidth = width;
            chip.style.flexShrink = 0;
            chip.style.marginRight = 4;
            chip.style.unityTextAlign = TextAnchor.MiddleCenter;
            chip.style.unityFontStyleAndWeight = FontStyle.Bold;
            chip.style.fontSize = 11;
            chip.style.color = textColor;
            chip.style.backgroundColor = background;
            if (tooltip != null)
                chip.tooltip = tooltip;
            ToggleTweakStyle.Round(chip, 3);
            return chip;
        }

        // Actions read from the FX: Actions = every curve became a row, Partial = some curves stay in the copied clip only,
        // No actions = no driver found, or its clips change nothing from the scene (the card is imported empty).
        internal static VisualElement MakeImportActionsChip(ImportItem item)
        {
            Color dark = ToggleTweakStyle.DarkText;
            if (item.driver == null)
                return MakeImportChip("No actions", ToggleTweakStyle.Grey, 72, dark, "No actions found in the FX: imported without actions.");
            if (item.NoActions)
                return MakeImportChip("No actions", ToggleTweakStyle.Grey, 72, dark,
                    "Found in the FX, but its clips set what the scene already shows: imported without actions.");
            if (item.importRows.Count == 0)
                return MakeImportChip("Clip only", ToggleTweakStyle.Yellow, 72, dark,
                    "Found in the FX, but no curve became a row: the copied clip does the work (it keeps working, but you cannot edit it as rows).");
            if (item.keptCurves.Count > 0)
                return MakeImportChip("Partial", ToggleTweakStyle.Yellow, 72, dark,
                    CountText(item.importRows.Count, "action row", "action rows") + "; " +
                    CountText(item.keptCurves.Count, "curve stays", "curves stay") + " in the copied clip only.");
            return MakeImportChip("Actions", ToggleTweakStyle.Green, 72, dark, CountText(item.importRows.Count, "action row", "action rows") + " from the FX.");
        }

        internal static VisualElement MakeImportStatusPill(ImportItem item)
        {
            string text;
            Color color;
            string tip;
            switch (item.status)
            {
                case ImportStatus.Complete:
                    text = "New";
                    color = ImportGreen;
                    tip = "Not in Toggle Tweak yet: Import adds it.";
                    break;
                case ImportStatus.Missing:
                    bool notInMenu = item.missing.Any(m => m.StartsWith("This menu is not in the avatar menu", System.StringComparison.Ordinal));
                    text = notInMenu ? "Not in avatar menu" : "Needs a TT menu";
                    color = ImportOrange;
                    tip = "Import adds it; Apply adds what is missing: " + string.Join(" ", item.missing.ToArray());
                    break;
                case ImportStatus.AlreadyInTool:
                    text = "In Toggle Tweak";
                    color = ImportGrey;
                    tip = "Already a card or menu in Toggle Tweak.";
                    break;
                default:
                    text = item.keptAsIs ? "Kept as is" : "Not imported";
                    color = ImportGrey;
                    tip = item.reason;
                    break;
            }

            return MakeImportPill(text, color, tip);
        }

        // ---------------------------------------------------------------- shared row parts (menu rows and VRCFury / MA rows)

        // One list row on the shared pick row (STYLE.md "Pick lists": indent, fold slot, box, then the row's own parts).
        // The caller fills pick.Name, adds the fold button (AddImportFold), badge / icon (AddBeforeName) and the rest to pick.Root.
        internal static VisualElement MakeImportRowBox(int level, bool isGroup, out ToggleTweakUi.PickRow pick)
        {
            var box = new VisualElement();
            box.style.marginTop = 1;
            ToggleTweakUi.Pad(box, 2, 4, 2, 2);
            box.style.backgroundColor = isGroup ? ToggleTweakStyle.Shade : ToggleTweakStyle.Tint;
            ToggleTweakStyle.Round(box, 3);
            if (isGroup)
                ToggleTweakUi.StyleChecksOnBar(box); // dark group row: the unticked box needs a brighter border

            pick = ToggleTweakUi.MakePickRow(level, true);
            pick.Name.style.unityFontStyleAndWeight = FontStyle.Bold;
            pick.Name.style.flexGrow = 0;
            pick.Name.style.flexShrink = 0;
            pick.Name.style.maxWidth = Length.Percent(55);
            ToggleTweakUi.Ellipsis(pick.Name);
            box.Add(pick.Root);
            return box;
        }

        // The fold arrow in the row's fold slot; no arrow leaves the slot empty (every row lines up).
        internal static void AddImportFold(ToggleTweakUi.PickRow pick, bool show, bool folded, System.Action onClick)
        {
            if (show)
                pick.Fold.Add(ToggleTweakUi.MakeFoldButton(folded, onClick));
        }

        // A part between the box and the name (badge, icon).
        internal static void AddBeforeName(ToggleTweakUi.PickRow pick, VisualElement part) =>
            pick.Root.Insert(pick.Root.IndexOf(pick.Name), part);

        // Left margin of the detail lines under a row: the name's x for a row with a 24 px badge and an 22 px icon.
        internal static float ImportTextIndent(int level) =>
            ToggleTweakUi.PickBoxX(level, true) + ToggleTweakUi.PickStep + 46f;

        // The box of a card row: ticked, greyed when it cannot be imported.
        internal static void SetImportBox(UnityEngine.UIElements.Toggle box, bool value, bool enabled, string tooltip, System.Action<bool> onChange)
        {
            box.SetValueWithoutNotify(value);
            box.SetEnabled(enabled);
            box.tooltip = tooltip;
            box.RegisterValueChangedCallback(evt => onChange(evt.newValue));
        }

        internal static Label MakeImportType(string text)
        {
            var type = new Label(text);
            type.style.opacity = 0.6f;
            type.style.marginLeft = 6;
            ToggleTweakUi.Flex(type, 1, 1);
            type.style.minWidth = 0;
            ToggleTweakUi.Ellipsis(type, true);
            return type;
        }

        internal static Label MakeImportPill(string text, Color color, string tip)
        {
            var pill = new Label(text);
            pill.tooltip = tip;
            pill.style.flexShrink = 0;
            pill.style.width = 116;
            pill.style.fontSize = 11;
            pill.style.unityTextAlign = TextAnchor.MiddleCenter;
            pill.style.unityFontStyleAndWeight = FontStyle.Bold;
            pill.style.color = ToggleTweakStyle.DarkText;
            pill.style.backgroundColor = color;
            ToggleTweakStyle.Round(pill, 8);
            return pill;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Data of an Import Menu scan: ImportItem (one control or sub-menu), its type and status, ImportScan (the dropped
    // menu) and ImportSummary (Imported / Already in Toggle Tweak / kept as is / Not imported).

    internal enum ImportItemType
    {
        Toggle,
        Slider,
        ChoiceOption,
        Group,
        // One Int parameter with its option buttons in one menu: imported as ONE Choice card.
        ChoiceCard,
        // A VRC Button control: imported as a Toggle Tweak preset (empty rows).
        Preset,
        // A TwoAxisPuppet or FourAxisPuppet control: imported as ONE Puppet card (tt-axis-puppets P8 reads it, P9 imports it).
        Puppet
    }

    // One option button of a Choice card that is imported: its value, name and icon.
    internal class ImportChoiceOption
    {
        public int value;
        public string name = "";
        public Texture2D icon;
    }

    internal enum ImportStatus
    {
        // Everything exists on the avatar.
        Complete,
        // The item can be imported, but some parts are missing or cannot be read.
        Missing,
        // The item cannot be imported (the reason is shown).
        Unsupported,
        // The item is already a toggle or group in Toggle Tweak.
        AlreadyInTool
    }

    // One control (or sub-menu) of a menu that was made before, with what was found for it.
    internal class ImportItem
    {
        public ImportItemType type = ImportItemType.Toggle;
        public ImportStatus status = ImportStatus.Missing;
        public string name = "";
        public Texture2D icon;
        public bool include = true;
        // The menu control this item was read from (null for the dropped menu itself).
        public VRCExpressionsMenu.Control source;
        public string reason = "";
        // The VRC control type (Toggle, Button, SubMenu, ...) and what the importer does with it (for the summary).
        public string vrcType = "";
        public string result = "";
        // True for a control that is not imported but must stay untouched in the menu copy.
        public bool keepInCopy;
        // True for a control that is not imported but is not a skip either (face tracking, a creator's layer Toggle Tweak can't read).
        public bool keptAsIs;
        // The parameter already exists in the avatar: the imported toggle is marked external.
        public bool parameterExternal;
        // Button only: the value of the VRC control.
        public float buttonValue;
        public ToggleParameterKind kind = ToggleParameterKind.Toggle;

        // Group: the menu asset of the group and the extra ("More") pages that were found.
        public VRCExpressionsMenu subMenu;
        public List<VRCExpressionsMenu> overflowPages = new List<VRCExpressionsMenu>();

        // ChoiceCard: the option buttons (value, name, icon).
        public List<ImportChoiceOption> options = new List<ImportChoiceOption>();
        public List<ImportItem> optionItems = new List<ImportItem>();
        // ChoiceCard: false = no sub-menu, the option buttons stay in the menu that holds them (a mixed menu or the main menu).
        public bool createSubMenu = true;

        public string parameterName = "";
        // Puppet: 2 or 4, the parameters in control order (TwoAxis: X, Y; FourAxis: Up, Right, Down, Left) and the control's
        // 4 labels (value 1-4 = Up, Right, Down, Left; name and icon).
        public int puppetAxes;
        public readonly List<string> puppetParameters = new List<string>();
        public readonly List<ImportChoiceOption> puppetLabels = new List<ImportChoiceOption>();
        public int choiceValue;
        public bool saved = true;
        public bool synced = true;
        public float defaultValue;
        // Sync settings read from the Expression Parameter (0 = parameter not found).
        public int bitWidth;
        public float lerpDuration;

        // Import with actions: what drives the parameter in the FX (null = not found), the rows read from its clips and the
        // curves that have no row (they stay in the copied clips). driverInAvatarFx = the driver is in the avatar's own FX
        // (Apply takes it over there); false = read from another FX (for example the original FX before Duplicate).
        public FxDriver driver;
        public bool driverInAvatarFx;
        public readonly List<ToggleAction> importRows = new List<ToggleAction>();
        public readonly List<string> keptCurves = new List<string>();
        // No driver, or one whose clips change nothing from the scene (no row, no kept curve): the card is imported empty.
        public bool NoActions => driver == null || (importRows.Count == 0 && keptCurves.Count == 0);

        // Warnings (orange): the parameter or an FX layer already exists, so Apply could create a second layer.
        public readonly List<string> warnings = new List<string>();
        public readonly List<string> found = new List<string>();
        public readonly List<string> missing = new List<string>();
        public readonly List<string> notes = new List<string>();
        public readonly List<ImportItem> children = new List<ImportItem>();

        public bool Importable => status == ImportStatus.Complete || status == ImportStatus.Missing;
    }

    // The scan list grouped for the summary: Imported / Already in Toggle Tweak / Not imported.
    internal static class ImportSummary
    {
        public class Groups
        {
            public readonly List<string> imported = new List<string>();
            public readonly List<string> already = new List<string>();
            public readonly List<string> keptAsIs = new List<string>();
            public readonly List<string> notImported = new List<string>();
        }

        public static Groups Build(IEnumerable<ImportItem> roots, bool duplicate)
        {
            var groups = new Groups();
            Walk(roots, true, groups, duplicate);
            return groups;
        }

        // Text for a control that stays as it is. With "Duplicate the menu assets" OFF there is no menu copy.
        public static string KeptText(ImportItem item, bool duplicate)
        {
            return item.vrcType + (duplicate
                ? ": kept as is in the menu copy"
                : ": kept as is: not part of Toggle Tweak");
        }

        private static void Walk(IEnumerable<ImportItem> items, bool parentIncluded, Groups groups, bool duplicate)
        {
            foreach (ImportItem item in items)
            {
                bool included = parentIncluded && item.include && item.Importable;
                string head = item.name + "  [" + (string.IsNullOrEmpty(item.vrcType) ? "?" : item.vrcType) + "]: ";

                if (item.status == ImportStatus.AlreadyInTool)
                    groups.already.Add(head + item.reason);
                else if (item.status == ImportStatus.Unsupported && item.keptAsIs)
                    groups.keptAsIs.Add(head + KeptText(item, duplicate));
                else if (item.status == ImportStatus.Unsupported)
                    groups.notImported.Add(head + item.reason);
                else if (!included)
                    groups.notImported.Add(head + "Not selected.");
                else
                    groups.imported.Add(head + item.result);

                Walk(item.children, included, groups, duplicate);
            }
        }

        public static string ToText(Groups groups)
        {
            var text = new System.Text.StringBuilder();
            Append(text, "Imported", groups.imported);
            Append(text, "Already in Toggle Tweak", groups.already);
            Append(text, "Kept as is", groups.keptAsIs);
            Append(text, "Not imported", groups.notImported);
            return text.ToString().TrimEnd();
        }

        private static void Append(System.Text.StringBuilder text, string title, List<string> lines)
        {
            text.AppendLine(title + " (" + lines.Count + "):");
            foreach (string line in lines)
                text.AppendLine("  - " + line);
        }
    }

    internal class ImportScan
    {
        // The dropped menu. If it is the main menu of the avatar, only its children are imported.
        public ImportItem container;
        public bool isAvatarRoot;
        public readonly List<string> problems = new List<string>();

        public List<ImportItem> DisplayItems =>
            isAvatarRoot ? container.children : new List<ImportItem> { container };
    }
}

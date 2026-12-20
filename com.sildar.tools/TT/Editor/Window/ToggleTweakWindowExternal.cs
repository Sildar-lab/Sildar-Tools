using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Toggles that VRCFury and Modular Avatar add when the avatar is built (ExternalToggles). Read only:
    // the Tree Menu lists them, the Console tab warns where they change the same thing as a Toggle Tweak toggle.
    public partial class ToggleTweakWindow
    {
        private static readonly Color VrcFuryChip = new Color(0.55f, 0.35f, 0.80f);
        private static readonly Color MaChip = new Color(0.20f, 0.55f, 0.60f);

        // Console tab: null when the avatar has no VRCFury / MA toggles and no MA Parameters.
        private CheckSection CheckExternalToggles()
        {
            List<ExternalToggle> externals = ExternalToggles.Find(avatarRoot);
            List<KeyValuePair<string, Component>> maParameters = ExternalToggles.MaParameterNames(avatarRoot);
            if (externals.Count == 0 && maParameters.Count == 0)
                return null;
            int vf = externals.Count(e => e.source == "VRCFury" && e.fullMenu == null);
            int ma = externals.Count(e => e.source == "MA" && e.fullMenu == null);
            var section = new CheckSection { title = "Added at build (VRCFury / Modular Avatar)" };
            List<ExternalConflict> conflicts = ExternalToggles.FindConflicts(projectData, externals, maParameters);
            foreach (ExternalConflict c in conflicts)
                section.lines.Add(Line(CheckLevel.Warning, c.text, c.toggle));
            section.lines.Add(Line(CheckLevel.Info, "Toggles added at build: VRCFury " + vf + ", Modular Avatar " + ma +
                ". Toggle Tweak does not change them; they are listed in the Tree Menu tab." +
                (conflicts.Count == 0 ? " No overlap with Toggle Tweak toggles." : "")));
            return section;
        }

        // Tree Menu: one read-only section after the menus (null when there is nothing to show).
        private VisualElement BuildExternalTreeSection()
        {
            List<ExternalToggle> all = ExternalToggles.Find(avatarRoot);
            // Only toggles whose menu is in the tree (first folder of the VRCFury menu path = a Toggle Tweak menu name);
            // the others only with 'Show Hidden', like the controls that are not in Toggle Tweak (dcain, 2026-11-10).
            var menuNames = new HashSet<string>(projectData.groups.Where(g => g != null && !string.IsNullOrEmpty(g.groupName))
                .Select(g => g.groupName.Trim()), System.StringComparer.OrdinalIgnoreCase);
            List<ExternalToggle> externals = showOutsideItems ? all : all.Where(e => ExternalInTreeMenu(e, menuNames)).ToList();
            if (externals.Count == 0)
                return null;
            List<ExternalConflict> conflicts = ExternalToggles.FindConflicts(projectData, externals, null);

            var box = new VisualElement();
            box.style.marginTop = 10;
            var bar = new VisualElement();
            StyleMainMenuBar(bar);
            var title = new Label("Added at build (VRCFury / Modular Avatar)");
            StyleMainMenuTitle(title);
            title.tooltip = "Toggles added by VRCFury or Modular Avatar at build. Read only.";
            bar.Add(title);
            bar.Add(MakeRowSpacer());
            Label count = ToggleTweakUi.MakeLabel(externals.Count.ToString(), ToggleTweakStyle.LightGrey, null, false, 0f, null, null, 6f, 6f);
            count.tooltip = "VRCFury " + externals.Count(e => e.source == "VRCFury") + ", Modular Avatar " + externals.Count(e => e.source == "MA");
            bar.Add(count);
            // Import link (dcain, 2026-11-10): the Import Menu lists them in its 'VRCFury / Modular Avatar' section.
            int importable = ExternalImport.Read(avatarRoot).Count(ExternalImport.CanImport);
            if (importable > 0)
            {
                Button import = MakeSmallButton("Import...",
                    "Open Import Menu: " + CountText(importable, "of these toggles can", "of these toggles can") +
                    " become Toggle Tweak cards.", () =>
                    {
                        if (importWindow != null)
                            RescanImportLater();
                        OpenImportWindow();
                    });
                import.style.marginRight = 6;
                bar.Add(import);
            }
            box.Add(bar);

            var list = new VisualElement();
            list.style.marginLeft = TreeIndent;
            foreach (ExternalToggle ext in externals.OrderBy(e => e.menuPath, System.StringComparer.OrdinalIgnoreCase))
                list.Add(BuildExternalRow(ext, conflicts.Where(c => c.external == ext).ToList()));
            box.Add(list);
            return box;
        }

        private static bool ExternalInTreeMenu(ExternalToggle ext, HashSet<string> menuNames)
        {
            if (ext.source == "MA" && ext.fullMenu != null)
                return true;   // an MA Menu Installer / sub menu adds a whole menu: always shown
            string path = ext.menuPath ?? "";
            int slash = path.IndexOf('/');
            return slash > 0 && menuNames.Contains(path.Substring(0, slash).Trim());
        }

        private VisualElement BuildExternalRow(ExternalToggle ext, List<ExternalConflict> conflicts)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.marginTop = 1;
            ToggleTweakUi.Pad(row, 1, 3, 1, 3);
            row.style.backgroundColor = ToggleTweakStyle.BoxTint;
            ToggleTweakStyle.Round(row, 3);

            bool vf = ext.source == "VRCFury";
            var chip = new Label(vf ? "VF" : "MA");
            chip.tooltip = (vf ? "VRCFury" : "Modular Avatar") + " adds this toggle when the avatar is built. Read only.";
            chip.style.fontSize = 10;
            chip.style.unityFontStyleAndWeight = FontStyle.Bold;
            chip.style.color = Color.white;
            chip.style.backgroundColor = vf ? VrcFuryChip : MaChip;
            ToggleTweakUi.Pad(chip, 1, 4, 1, 4);
            chip.style.marginRight = 4;
            chip.style.flexShrink = 0;
            ToggleTweakStyle.Round(chip, 3);
            row.Add(chip);

            // Add-on prefab (Lighting Sliders, Avatar Limb Scaling, ...): works through VRCFury / MA, usually not imported.
            if (!string.IsNullOrEmpty(ext.addOn))
            {
                var addOn = new Label("Add-on");
                addOn.tooltip = "From the add-on '" + ext.addOn + "' (" +
                                (vf ? "VRCFury" : "Modular Avatar") + "). Usually keep it there instead of importing.";
                addOn.style.fontSize = 10;
                addOn.style.unityFontStyleAndWeight = FontStyle.Bold;
                addOn.style.color = ToggleTweakStyle.DarkText;
                addOn.style.backgroundColor = ToggleTweakStyle.Orange;
                ToggleTweakUi.Pad(addOn, 1, 4, 1, 4);
                addOn.style.marginRight = 4;
                addOn.style.flexShrink = 0;
                ToggleTweakStyle.Round(addOn, 3);
                row.Add(addOn);
            }

            string tip = "Menu: " + (string.IsNullOrEmpty(ext.menuPath) ? "(no name)" : ext.menuPath) + (ext.slider ? " (Radial)" : " (Toggle)") +
                         (ext.parameter.Length > 0 ? "\nParameter: " + ext.parameter : "") +
                         (ext.targetLabels.Count > 0 ? "\nChanges: " + string.Join(", ", ext.targetLabels.Take(6).ToArray()) + (ext.targetLabels.Count > 6 ? " ..." : "") : "");
            string shown = string.IsNullOrEmpty(ext.menuPath) ? ext.Name : ext.menuPath;
            if (ext.fullMenu != null)
            {
                // A whole menu with its own FX (VRCFury Full Controller).
                int controls = ext.fullMenu.controls != null ? ext.fullMenu.controls.Count : 0;
                shown += "  (menu, " + CountText(controls, "control", "controls") + ")";
                tip = "VRCFury Full Controller: adds the menu '" + ext.fullMenu.name + "' as '" + ext.menuPath + "' and its own FX controller " +
                      "when the avatar is built. Read only; Import does not take it (it is not one toggle).";
                if (!vf)
                {
                    // MA Menu Installer (menuPath = the menu it goes under) or MA Menu Item of type SubMenu (menuPath = its name).
                    bool installer = ext.component != null && ext.component.GetType().Name == "ModularAvatarMenuInstaller";
                    shown = installer ? ext.fullMenu.name + "  ->  " + ext.menuPath + "  (menu, " + CountText(controls, "control", "controls") + ")"
                                      : shown;
                    tip = installer
                        ? "Modular Avatar Menu Installer: adds the menu '" + ext.fullMenu.name + "' under '" + ext.menuPath + "' when the avatar is built. Read only."
                        : "Modular Avatar sub menu: the menu '" + ext.fullMenu.name + "' under '" + ext.menuPath + "'. Read only.";
                }
            }
            // The name does not grow; the spacer after it pushes the status dot and the magnifier to the right edge, like the
            // toggle rows of the list above (Sildar, 2026-12-04).
            Label name = ToggleTweakUi.MakeLabel(shown, null);
            ToggleTweakUi.Flex(name, 0, 1);
            name.style.minWidth = 0;
            ToggleTweakUi.Ellipsis(name);
            name.tooltip = tip;
            row.Add(name);

            // Right side, left to right: status dot, magnifier (the dots line up from row to row, ADR 2026-11-23).
            row.Add(MakeRowSpacer());
            if (conflicts.Count > 0)
                row.Add(MakeStatusDot(ToggleTweakStyle.Orange, string.Join("\n", conflicts.Select(c => c.text).ToArray())));
            else
                row.Add(MakeStatusDot(ToggleTweakStyle.Grey, "No overlap with Toggle Tweak toggles."));

            Component component = ext.component;
            Button ping = ToggleTweakUi.MakePingButton(() => component != null ? component.gameObject : null,
                "Show the " + (vf ? "VRCFury" : "Modular Avatar") + " component's object in the Hierarchy");
            ping.style.marginLeft = 4;
            row.Add(ping);
            return row;
        }
    }
}

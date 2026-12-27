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
    // The Import Menu window: the run part (counts, Import button, Duplicate toggle, Fill actions from FX, Import with its question).
    public partial class ToggleTweakWindow
    {
        // ---------------------------------------------------------------- import

        private static void CountIncluded(IEnumerable<ImportItem> items, bool parentIncluded, ref int toggles, ref int groups, ref int presets)
        {
            foreach (ImportItem item in items)
            {
                bool included = parentIncluded && item.include && item.Importable;
                if (!included)
                    continue;

                if (item.type == ImportItemType.Group) groups++;
                else if (item.type == ImportItemType.Preset) presets++;
                else toggles++;

                CountIncluded(item.children, true, ref toggles, ref groups, ref presets);
            }
        }

        private void CountMenuImport(out int toggles, out int groups, out int presets)
        {
            toggles = 0;
            groups = 0;
            presets = 0;
            if (importScan == null)
                return;
            CountIncluded(importScan.isAvatarRoot ? importScan.container.children : new List<ImportItem> { importScan.container },
                true, ref toggles, ref groups, ref presets);
        }

        // Names everything the import does, from both tabs.
        private VisualElement BuildImportButton()
        {
            CountMenuImport(out int toggles, out int groups, out int presets);
            int external = PickedExternalCards().Count;

            var parts = new List<string>();
            if (toggles + groups + presets > 0)
                parts.Add(CountText(toggles, "toggle", "toggles") + ", " + CountText(presets, "preset", "presets") + ", " + CountText(groups, "menu", "menus"));
            if (external > 0)
                parts.Add(CountText(external, "VRCFury / MA toggle", "VRCFury / MA toggles") + " (components removed)");

            var button = MakeSmallButton(parts.Count > 0 ? "Import " + string.Join(" + ", parts.ToArray()) : "Nothing picked to import",
                parts.Count > 0 ? null : "Check items above to import them.", DoImport);
            button.SetEnabled(parts.Count > 0);
            button.style.marginTop = 4;
            button.style.height = 24;
            return button;
        }

        private VisualElement BuildImportDuplicateToggle()
        {
            var toggle = new UnityEngine.UIElements.Toggle("Duplicate the menu assets") { value = importDuplicate };
            toggle.tooltip = "Import copies the menu assets into the Toggle Tweak Menus folder. The originals stay untouched.";
            toggle.style.flexShrink = 0;
            toggle.style.marginTop = 4;
            toggle.RegisterValueChangedCallback(evt =>
            {
                importDuplicate = evt.newValue;
                ScheduleImportRebuild(null);
            });
            return toggle;
        }

        // Says why nothing is copied: menus that are already in the avatar menu or in a Toggle Tweak group are used as they are.
        private VisualElement BuildImportDuplicateNote(VRCExpressionsMenu avatarMenu)
        {
            var holder = new VisualElement();
            if (!importDuplicate || importScan == null || projectData == null)
                return holder;
            if (MenuImporter.PlanDuplicates(projectData, importScan, avatarMenu).Count > 0)
                return holder;

            var note = new HelpBox(
                "No menu will be copied: the selected menus are already used as they are.",
                HelpBoxMessageType.Info);
            note.style.marginTop = 3;
            note.style.flexShrink = 0;
            holder.Add(note);
            return holder;
        }

        // The controls that are not imported (2D puppets, built-in parameters, ...) for the import message. Empty when there are none.
        private string SkippedControlsText()
        {
            if (importScan == null)
                return "";
            List<ImportItem> unsupported = Flatten(importScan.DisplayItems)
                .Where(i => i.status == ImportStatus.Unsupported && i.source != null).ToList();
            string text = "";
            foreach (bool kept in new[] { false, true })
            {
                List<string> names = unsupported.Where(i => i.keptAsIs == kept)
                    .Select(i => "'" + i.name + "' (" + i.vrcType + ")").ToList();
                if (names.Count == 0)
                    continue;
                string list = string.Join(", ", names.Take(8).ToArray()) + (names.Count > 8 ? ", ... (+" + (names.Count - 8) + ")" : "");
                text += (kept ? " Kept as is (" : " Not imported (") + names.Count + "): " + list + ".";
            }
            return text;
        }

        // "Fill actions from FX": cards with a parameter but no rows get their rows from the FX (see ImportFill).
        private void FillActionsFromFx()
        {
            if (projectData == null || avatarRoot == null)
            {
                RequireAvatar(AvatarSetMessage);
                return;
            }
            ImportFill.Plan plan = ImportFill.Build(projectData, avatarRoot);
            List<ImportFill.Entry> filled = plan.Filled.ToList();
            if (plan.entries.Count == 0)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Nothing to fill: every card already has actions.", "OK");
                return;
            }
            if (filled.Count == 0)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Nothing to fill: none of the " + CountText(plan.entries.Count, "card", "cards") + " without actions was found in the FX.", "OK");
                return;
            }

            int rows = filled.Sum(e => e.rows.Count);
            int partial = filled.Count(e => e.kept.Count > 0);
            int takeOver = filled.Count(e => e.inAvatarFx);
            int notFound = plan.entries.Count - filled.Count;
            string text = "Fill " + filled.Count + " of " + CountText(plan.entries.Count, "card", "cards") + " without actions? " +
                          CountText(rows, "action row", "action rows") + " from the FX.\n\n" +
                          "The creator's clips are copied to " + projectData.assetRoot.TrimEnd('/') + "/Animations (new files; Undo restores the cards, not the files).\n" +
                          (partial > 0 ? CountText(partial, "card keeps", "cards keep") + " some curves in the copied clip only (they keep working).\n" : "") +
                          (takeOver > 0 ? CountText(takeOver, "driver is", "drivers are") + " in the avatar's FX: Apply removes them from a TT_ copy.\n" : "") +
                          (notFound > 0 ? CountText(notFound, "card was", "cards were") + " not found in the FX and stay empty.\n" : "") +
                          "\nNothing is applied yet: the cards show as Apply again.";
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Fill", "Cancel"))
                return;

            int done = ImportFill.Run(projectData, plan, avatarRoot);
            ActionLog.Add("Fill actions from FX", CountText(done, "card", "cards") + ", " + CountText(rows, "row", "rows"), ActionLevel.Ok);
            RebuildContent();
        }

        // True when the scan or the picked VRCFury / MA toggles belong to another avatar or Avatar Data (the window was
        // open while the avatar changed): scan again, never import them.
        private bool ImportIsStale()
        {
            bool staleScan = importScan != null && (importScanAvatar != avatarRoot || importScanData != projectData);
            bool staleExternal = importExternalPicked.Any(c => c == null || !c.transform.IsChildOf(avatarRoot.transform));
            return staleScan || staleExternal;
        }

        // The text of the Import question. Pure (no window state), so it is tested with fixed numbers.
        // menuPart: the menu tab imports something; copies: menu assets that Duplicate would copy; warnCount: included
        // controls with a warning; skipped: SkippedControlsText(); external: picked VRCFury / MA toggles; lost: ExternalImport.LostText of them.
        internal static string BuildImportConfirmText(bool menuPart, int toggles, int groups, int presets, bool duplicate,
            int copies, string assetRoot, int warnCount, string skipped, int external, string lost = "")
        {
            string text = "";
            if (menuPart)
            {
                string menuText = duplicate
                    ? (copies > 0
                        ? CountText(copies, "menu asset", "menu assets") + " will be copied to " + assetRoot.TrimEnd('/') + "/Menus. The original menus are not changed. " +
                          "A copy with the same name is overwritten. Menu assets cannot be restored with Undo.\n\n"
                        : "No menu asset needs a copy.\n\n")
                    : "The menus will use the original menu assets.\n\n";

                string warnText = warnCount > 0
                    ? CountText(warnCount, "control has a warning: the parameter or FX layer already exists. Apply may make a second layer. Check it before Apply.", "controls have a warning: the parameter or FX layer already exists. Apply may make a second layer. Check them before Apply.") + "\n\n"
                    : "";
                text += "Import " + CountText(toggles, "toggle", "toggles") + ", " + CountText(presets, "preset", "presets") + " and " + CountText(groups, "menu", "menus") + " into Toggle Tweak?\n\n" +
                        menuText +
                        "Name, icon, type, parameter and default are imported, and the action rows found in the FX " +
                        "(the creator's clips are copied into the project). " +
                        (skipped.Length > 0 ? skipped.Trim() + "\n\n" : "\n\n") +
                        warnText;
            }
            if (external > 0)
            {
                text += CountText(external, "VRCFury / MA toggle becomes a card", "VRCFury / MA toggles become cards") +
                        "; their components are removed (Undo brings them back).\n\n";
                if (lost.Length > 0)
                    text += "A card can not do this part, so the avatar loses it:\n" + lost + "\n\n";
            }
            text += "The FX controller and the parameters are not changed. The new cards show as Apply again (orange); " +
                    "cards marked No actions need their actions by hand. Then click Apply.";
            return text;
        }

        private void DoImport()
        {
            if (projectData == null || avatarRoot == null)
                return;

            if (ImportIsStale())
            {
                importScan = null;
                importExternalPicked.Clear();
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Nothing was imported: the avatar or the Toggle Tweak data changed after the scan. The list was read again: check it, then click Import.", "OK");
                RescanImportLater();
                return;
            }

            CountMenuImport(out int toggles, out int groups, out int presets);
            bool menuPart = importScan != null && toggles + groups + presets > 0;
            List<ExternalCard> external = PickedExternalCards();
            if (!menuPart && external.Count == 0)
                return;

            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            VRCExpressionsMenu avatarMenu = descriptor != null ? descriptor.expressionsMenu : null;

            int copies = 0;
            int warnCount = 0;
            if (menuPart)
            {
                copies = importDuplicate ? MenuImporter.PlanDuplicates(projectData, importScan, avatarMenu).Count : 0;
                warnCount = Flatten(importScan.isAvatarRoot ? importScan.container.children : new List<ImportItem> { importScan.container })
                    .Count(i => i.include && i.Importable && i.type != ImportItemType.Group && i.warnings.Count > 0);
            }
            string text = BuildImportConfirmText(menuPart, toggles, groups, presets, importDuplicate, copies,
                projectData.assetRoot, warnCount, menuPart ? SkippedControlsText() : "", external.Count, ExternalImport.LostText(external));
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Import", "Cancel"))
                return;

            RunImport(menuPart, avatarMenu, external);
        }

        // The Undo / import / log step of DoImport (after the user said Import).
        private void RunImport(bool menuPart, VRCExpressionsMenu avatarMenu, List<ExternalCard> external)
        {
            string summaryText = menuPart ? ImportSummary.ToText(ImportSummary.Build(importScan.DisplayItems, importDuplicate)) : "";
            ImportScan scan = importScan;
            bool ok = RunImportSteps(
                () => menuPart ? MenuImporter.Import(projectData, scan, avatarMenu, importDuplicate, avatarRoot) : null,
                () => external.Count > 0 ? ExternalImport.Import(projectData, avatarRoot, external) : 0,
                out MenuImporter.Result result, out int externalCount, out string error);
            if (!ok)
            {
                // The scan may point at what the undo just took back: a second click needs a new scan.
                importScan = null;
                importExternalPicked.Clear();
                ActionLog.Add("Import Menu", "Import failed; nothing was imported.", ActionLevel.Error);
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot import.\n\n" + error, "OK");
                if (importWindow != null)
                    importWindow.Close();
                RebuildContent();
                return;
            }
            if (externalCount > 0)
                ActionLog.Add("Import Menu", CountText(externalCount, "VRCFury / MA toggle", "VRCFury / MA toggles") + " imported; their components were removed.", ActionLevel.Ok);
            MarkDirty();

            if (result != null)
            {
                Debug.Log("Toggle Tweak: imported " + CountText(result.toggles, "toggle", "toggles") + ", " + CountText(result.presets, "preset", "presets") + " and " + CountText(result.groups, "menu", "menus") +
                          " from the menu '" + (importMenu != null ? importMenu.name : "") + "'. Menu assets copied: " + result.duplicated + ". Nothing was applied." +
                          SkippedControlsText() + "\n" + summaryText);
                ActionLog.Add("Import Menu", "Imported " + CountText(result.toggles, "toggle", "toggles") + ", " + CountText(result.presets, "preset", "presets") + ", " + CountText(result.groups, "menu", "menus") + ".", ActionLevel.Ok);
            }
            importScan = null;
            importExternalPicked.Clear();

            // Show the Console check right away, so you see what the import left to do (for example "Needs apply").
            SelectTab("check");
            if (importWindow != null)
                importWindow.Close();
            RebuildContent();
        }

        // The menu import and the optional VRCFury / MA part (cards + removed components) as one Undo step.
        // A step that throws: what was imported so far is undone and error says so (review wave 2, TT 5).
        internal static bool RunImportSteps(System.Func<MenuImporter.Result> menuStep,
            System.Func<int> externalStep, out MenuImporter.Result result, out int externalCount, out string error)
        {
            result = null;
            externalCount = 0;
            error = "";
            int importUndoGroup = UndoGroup.Begin("Toggle Tweak: Import Menu");
            bool reverted = false;
            try
            {
                result = menuStep();
                externalCount = externalStep();
                return true;
            }
            catch (System.Exception exception)
            {
                Undo.CollapseUndoOperations(importUndoGroup);
                Undo.RevertAllDownToGroup(importUndoGroup);
                reverted = true;
                AssetDatabase.SaveAssets();
                result = null;
                externalCount = 0;
                error = UndoGroup.FailedReverted("Import", exception);
                return false;
            }
            finally
            {
                if (!reverted)
                    Undo.CollapseUndoOperations(importUndoGroup);
            }
        }
    }
}

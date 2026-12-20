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
    // The Import Menu window: tab layout (setup hint, menu field, filter bar, drop target, content areas).
    public partial class ToggleTweakWindow
    {
        internal VisualElement BuildImportTab()
        {
            var area = new VisualElement();
            ToggleTweakUi.Flex(area, 1, 1);

            var intro = new Label(
                "Pick a menu, or drop one anywhere on this window. Import adds cards and menus to Toggle Tweak; " +
                "the avatar changes when you click Apply.");
            intro.style.whiteSpace = WhiteSpace.Normal;
            intro.style.opacity = 0.8f;
            intro.style.marginBottom = 4;
            area.Add(intro);

            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null)
            {
                area.Add(MakeEmptyState("Select an avatar with a VRC Avatar Descriptor first. The scan needs its parameters and FX controller."));
                return area;
            }

            // A menu picked for another avatar is not kept (it would be scanned and imported into this avatar's data).
            DropImportMenuOfOtherAvatar();

            // Menu field with buttons.
            var top = new VisualElement();
            ToggleTweakUi.Row(top);
            top.style.flexShrink = 0;

            var field = new ObjectField("Menu")
            {
                objectType = typeof(VRCExpressionsMenu),
                allowSceneObjects = false,
                value = importMenu
            };
            ToggleTweakUi.Flex(field, 1, 1);
            field.style.minWidth = 0;
            RelaxMinWidth(field);
            field.RegisterValueChangedCallback(evt =>
            {
                SetImportMenu(evt.newValue as VRCExpressionsMenu);
                RescanImportLater();
            });
            top.Add(field);

            top.Add(MakeSmallButton("Avatar menu", "Use the main Expressions Menu of the avatar (the creator's menu when the avatar uses a TT_ copy).", () =>
            {
                SetImportMenu(AvatarCopies.ImportSource(descriptor.expressionsMenu));
                RescanImportLater();
            }));

            Button rescan = MakeSmallButton("Rescan", "Read the menu, the avatar and its VRCFury / MA toggles again.", RescanImportLater);
            ToggleTweakUi.SetLucideButtonIcon(rescan, "refresh-cw", "d_Refresh");
            top.Add(rescan);
            area.Add(top);

            MakeImportDropTarget(area);

            importField = field;
            importContent = new VisualElement();
            ToggleTweakUi.Flex(importContent, 1, 1);
            area.Add(importContent);
            FillImportContent(importContent, descriptor);
            return area;
        }

        // Everything under the Menu field: setup hint, source tabs, then the tab's list and the Import button.
        private void FillImportContent(VisualElement area, VRCAvatarDescriptor descriptor)
        {
            // Read every time: the avatar can change while the window is open (the count stayed 0 before).
            importExternalCards = ExternalImport.Read(avatarRoot);
            importExternalPicked.RemoveWhere(c => c == null || !importExternalCards.Any(e => e.component == c));

            if (importMenu != null && importScan == null)
                ScanImportMenu();

            VisualElement hint = BuildImportSetupHint(descriptor);
            if (hint != null)
                area.Add(hint);

            FillImportMenu(area, descriptor);
            area.Add(BuildImportButton());
        }

        private void FillImportMenu(VisualElement area, VRCAvatarDescriptor descriptor)
        {
            importList = null;
            if (importMenu == null)
                area.Add(MakeImportInfo("Pick or drop a menu to see what can be imported."));
            else if (importScan == null)
                area.Add(new HelpBox("Cannot scan this menu.", HelpBoxMessageType.Warning));
            if (importScan == null && importExternalCards.Count == 0)
                return;

            if (importScan != null)
                foreach (string problem in importScan.problems)
                {
                    var box = new HelpBox(problem, HelpBoxMessageType.Warning);
                    box.style.marginTop = 3;
                    box.style.flexShrink = 0;
                    area.Add(box);
                }

            area.Add(BuildImportFilterBar());
            area.Add(BuildImportSummary(importScan));

            importList = new ScrollView(ScrollViewMode.Vertical);
            importList.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            ToggleTweakUi.Flex(importList, 1, 1);
            area.Add(importList);
            FillImportList();

            if (importScan != null)
            {
                area.Add(BuildImportDuplicateToggle());
                area.Add(BuildImportDuplicateNote(descriptor.expressionsMenu));
            }
        }

        // Only the rows (search, filter and fold do not rebuild the window).
        private void FillImportList()
        {
            if (importList == null)
                return;
            // A full rebuild (a tick) makes a new list: it gets the scroll position of the old one (importScrollKeep).
            Vector2 scroll = importList.scrollOffset;
            if (scroll == Vector2.zero && importScrollKeep != Vector2.zero)
                scroll = importScrollKeep;
            importScrollKeep = Vector2.zero;
            importList.Clear();
            int shown = 0;
            if (importScan != null)
                foreach (ImportItem item in importScan.DisplayItems)
                    shown += AddImportRows(importList, item, 0, true);
            shown += AddExternalImportRows(importList);
            if (shown == 0)
                importList.Add(MakeImportInfo("Nothing matches the search or the filter."));
            // Set the offset once the new rows have their size (earlier it is clamped to 0).
            ScrollView list = importList;
            EventCallback<GeometryChangedEvent> restore = null;
            restore = evt =>
            {
                list.contentContainer.UnregisterCallback(restore);
                list.scrollOffset = scroll;
            };
            list.contentContainer.RegisterCallback(restore);
            list.schedule.Execute(() =>
            {
                list.contentContainer.UnregisterCallback(restore);
                list.scrollOffset = scroll;
            });
        }

        private static Label MakeImportInfo(string text)
        {
            var label = new Label(text);
            label.style.opacity = 0.7f;
            label.style.marginTop = 6;
            label.style.marginLeft = 4;
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }

        // Step hint before the import: Apply only takes over the creator's toggles in a TT_ copy of the FX.
        private VisualElement BuildImportSetupHint(VRCAvatarDescriptor descriptor)
        {
            AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, true);
            if (fx == null || GameObjectToggleBuilder.IsTtCopy(fx))
                return null;

            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.flexShrink = 0;
            row.style.marginTop = 3;
            var box = new HelpBox("The FX is not a TT_ copy yet. Make TT copies first; " +
                                  "Apply only replaces creator toggles in a copy.", HelpBoxMessageType.Warning);
            ToggleTweakUi.Flex(box, 1, 1);
            row.Add(box);
            row.Add(MakeSmallButton("Make TT copies", "Make TT_ copies of the FX, Parameters and Menu (the originals are not changed).", MakeTtCopies));
            return row;
        }

        // Collapse / Expand all (left of Search, TT ADR 2026-11-23), Search, Show filter. No All / None: the list has group boxes
        // (STYLE "Pick lists"), and a row's own box picks it.
        private VisualElement BuildImportFilterBar()
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.flexShrink = 0;
            row.style.marginTop = 4;

            var search = new ToolbarSearchField { value = importSearch };
            search.tooltip = "Search by name or parameter.";
            ToggleTweakUi.Flex(search, 1, 1);
            search.style.width = StyleKeyword.Auto;
            search.style.minWidth = 80;
            search.RegisterValueChangedCallback(evt =>
            {
                importSearch = evt.newValue ?? "";
                FillImportList();
            });
            row.Add(search);

            var show = new DropdownField(ImportShowNames, Mathf.Clamp(importShow, 0, ImportShowNames.Count - 1));
            show.tooltip = "Rows to show: New, Warnings, No actions or Not imported.";
            show.style.width = 110;
            show.style.flexShrink = 0;
            show.RegisterValueChangedCallback(evt =>
            {
                importShow = Mathf.Max(0, ImportShowNames.IndexOf(evt.newValue));
                FillImportList();
            });
            row.Add(show);

            InsertFoldAllButtons(row, 0, () => SetAllImportFolds(true), () => SetAllImportFolds(false));
            return row;
        }

        private void SetAllImportFolds(bool folded)
        {
            importExternalFolded = folded;
            if (importScan != null)
                foreach (ImportItem item in Flatten(importScan.DisplayItems))
                    if (item.type == ImportItemType.Group)
                        importFold[item] = folded;
            FillImportList();
        }

        private static VRCExpressionsMenu FindDraggedMenu()
        {
            return DragAndDrop.objectReferences.OfType<VRCExpressionsMenu>().FirstOrDefault();
        }

        // A menu asset dropped anywhere on the window is scanned.
        private void MakeImportDropTarget(VisualElement target)
        {
            target.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                if (FindDraggedMenu() == null)
                    return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Generic;
                evt.StopPropagation();
            });
            target.RegisterCallback<DragPerformEvent>(evt =>
            {
                VRCExpressionsMenu dropped = FindDraggedMenu();
                if (dropped == null)
                    return;

                DragAndDrop.AcceptDrag();
                evt.StopPropagation();
                SetImportMenu(dropped);
                RescanImportLater();
                FocusImportWindowLater();
            });
        }
    }
}

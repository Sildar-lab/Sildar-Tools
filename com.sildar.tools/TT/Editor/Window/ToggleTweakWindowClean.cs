using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The Clean up content (cleaning), shown in the Clean up window. It lists things that nothing uses. You choose what to remove, then confirm.
    // Files are moved to <project folder>/Trash. Nothing is deleted. Checked Trash folders go to the Recycle Bin.
    public partial class ToggleTweakWindow
    {
        private CleanScan cleanScan;
        private string cleanMessage = "";

        private VisualElement BuildCleanTab()
        {
            VisualElement top;
            var area = MakeTabArea(out top);
            // The Clean up page has no tab of its own: a short bold title, the buttons right after it.
            var trashTitle = new Label("Clean up");
            trashTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            trashTitle.style.marginRight = 6;
            top.Add(trashTitle);
            cleanButton = null;
            cleanGroupRefreshers.Clear();

            // One list, no tabs: the Trash folder group first, then the scan result. Check boxes are kept in memory only.
            trashEntries = ListTrashFolders();
            trashChecked.RemoveWhere(p => !trashEntries.Any(e => e.path == p));

            var scanButton = MakeSmallButton(cleanScan == null ? "Scan" : "Scan again", null, () =>
            {
                cleanScan = CleanScanner.Scan(projectData, avatarRoot);
                cleanFolds.Clear();
                cleanMessage = "";
                RefreshCleanView();
            });
            top.Add(scanButton);

            string trashPath = AssetDatabase.IsValidFolder(ToggleAssetManager.TrashFolder(projectData))
                ? ToggleAssetManager.TrashFolder(projectData)
                : ToggleAssetManager.LegacyTrash;
            if (AssetDatabase.IsValidFolder(trashPath))
            {
                top.Add(MakeSmallButton("Show Trash folder", trashPath, () =>
                {
                    Object folder = AssetDatabase.LoadAssetAtPath<Object>(trashPath);
                    AssetShow.Show(folder);
                }));
            }

            // These buttons only check boxes. They never clean.
            var selectOld = MakeSmallButton("Select old backups",
                "Check the backup folders older than the latest " + KeepBackups + " of each kind.", () =>
                {
                    foreach (TrashFolderEntry e in OldBackups(trashEntries))
                        trashChecked.Add(e.path);
                    RefreshCleanView();
                });
            selectOld.SetEnabled(OldBackups(trashEntries).Any(e => !trashChecked.Contains(e.path)));
            top.Add(selectOld);

            // Fold state of the list only (memory). Nothing is checked or changed by it.
            // Collapse / Expand All right after the "Clean up" title (index 1), before Scan.
            InsertFoldAllButtons(top, 1,
                () => SetAllCleanFolded(true), () => SetAllCleanFolded(false));
            area.Add(top);

            if (!string.IsNullOrEmpty(cleanMessage))
                area.Add(new HelpBox(cleanMessage, HelpBoxMessageType.Info));

            var scroll = new ScrollView();
            ToggleTweakUi.Flex(scroll, 1, 1);
            scroll.Add(BuildTrashFolderGroup(trashEntries));

            if (cleanScan == null)
            {
                scroll.Add(new HelpBox(
                    "Lists files, parameters and layers nothing uses. Nothing changes until you check items and click 'Clean selected'.\n" +
                    "Files go to " + ToggleAssetManager.TrashFolder(projectData) + "; they are not deleted.",
                    HelpBoxMessageType.Info));
            }
            else
            {
                foreach (string note in cleanScan.notes)
                    scroll.Add(new HelpBox(note, HelpBoxMessageType.Warning));

                if (cleanScan.items.Count == 0)
                    scroll.Add(MakeEmptyState("Nothing to clean was found."));

                // Two groups: what belongs to the current avatar, and the rest (starts folded).
                foreach (bool thisAvatar in new[] { true, false })
                {
                    List<CleanItem> groupItems = cleanScan.items.Where(i => i.thisAvatar == thisAvatar).ToList();
                    if (groupItems.Count > 0)
                        scroll.Add(BuildCleanGroup(thisAvatar, groupItems));
                }
            }
            area.Add(scroll);

            if (trashEntries.Count > 0 || cleanScan != null)
                area.Add(BuildCleanFooter());
            return area;
        }

        // Fold state of the list (memory only, no data field). Keys: "g:trash" = the Trash folder group, "g:this" / "g:other" = a group, "c:this:<category>" = a sub-group.
        // "Other or unknown" starts folded. A new scan starts again from these defaults.
        private readonly Dictionary<string, bool> cleanFolds = new Dictionary<string, bool>();

        private static string CleanGroupKey(bool thisAvatar)
        {
            return thisAvatar ? "g:this" : "g:other";
        }

        private static string CleanCategoryKey(bool thisAvatar, CleanCategory category)
        {
            return "c:" + (thisAvatar ? "this:" : "other:") + category;
        }

        private bool IsCleanFolded(string key)
        {
            bool folded;
            if (cleanFolds.TryGetValue(key, out folded))
                return folded;
            return key == "g:other";
        }

        private void SetAllCleanFolded(bool folded)
        {
            cleanFolds["g:trash"] = folded;
            foreach (bool thisAvatar in new[] { true, false })
            {
                cleanFolds[CleanGroupKey(thisAvatar)] = folded;
                foreach (CleanCategory category in System.Enum.GetValues(typeof(CleanCategory)))
                    cleanFolds[CleanCategoryKey(thisAvatar, category)] = folded;
            }
            RefreshCleanView();
        }

        // A fold arrow that folds the content in place (the list is not built again, so the scroll position stays).
        private Button MakeCleanFoldButton(string key, VisualElement content)
        {
            Button button = null;
            button = MakeFoldButton(IsCleanFolded(key), () =>
            {
                bool folded = !IsCleanFolded(key);
                cleanFolds[key] = folded;
                SetFoldState(button, folded);
                content.style.display = folded ? DisplayStyle.None : DisplayStyle.Flex;
                RefreshCleanGroupBoxes(); // the group boxes count what is visible
            });
            content.style.display = IsCleanFolded(key) ? DisplayStyle.None : DisplayStyle.Flex;
            return button;
        }

        // The items you can see: not in a folded group or sub-group. All and None work on these only.
        // Items that are only reported have no check box and are never checked.
        private IEnumerable<CleanItem> VisibleCleanItems(bool thisAvatar, IEnumerable<CleanItem> items)
        {
            if (IsCleanFolded(CleanGroupKey(thisAvatar)))
                return new List<CleanItem>();
            return items.Where(i => !i.reportOnly && !IsCleanFolded(CleanCategoryKey(thisAvatar, i.category))).ToList();
        }

        // The group box of a list header (STYLE.md "Pick lists"): [x] all, [ ] none, [-] some of the items you can see.
        // A click on [ ] or [-] checks all of them, on [x] unchecks them. It only checks boxes, it never cleans.
        // The count callback says how many checkable items are visible (total) and how many are checked (on).
        private readonly List<System.Action> cleanGroupRefreshers = new List<System.Action>();

        private void WireCleanGroupBox(Toggle box, System.Func<(int on, int total)> count, System.Action<bool> setChecked, string tip)
        {
            box.tooltip = tip;
            System.Action refresh = () =>
            {
                var c = count();
                ToggleTweakUi.SetGroupBox(box, c.on, c.total);
            };
            refresh();
            ToggleTweakUi.OnGroupBox(box, check => { setChecked(check); RefreshCleanView(); });
            cleanGroupRefreshers.Add(refresh);
        }

        // The group boxes follow the row boxes (called when a row box changes).
        private void RefreshCleanGroupBoxes()
        {
            foreach (System.Action refresh in cleanGroupRefreshers)
                refresh();
        }

        // The header row of a Clean / Trash list: fold arrow, group box (only when count is given; else an empty slot as
        // wide, so the titles line up), bold title. level: 0 group, 1 sub-group (indent and band colour).
        // Used by the Clean groups, sub-groups and the Trash folder group.
        private VisualElement BuildCleanHeader(string key, int level, VisualElement content, string titleText, string titleTip,
            System.Func<(int on, int total)> count, System.Action<bool> setAll, string boxTip)
        {
            ToggleTweakUi.PickRow header = MakeCleanRow(level);
            header.Fold.Add(MakeCleanFoldButton(key, content));
            if (count != null)
                WireCleanGroupBox(header.Box, count, setAll, boxTip);
            else
                header.Box.style.visibility = Visibility.Hidden;

            header.Name.text = titleText;
            header.Name.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.Name.style.whiteSpace = WhiteSpace.Normal;
            if (!string.IsNullOrEmpty(titleTip))
                header.Name.tooltip = titleTip;
            return header.Root;
        }

        // One row of the Clean / Trash list (STYLE.md "Pick lists"): the shared pick row with a fold column (empty for
        // items), on the grey band of its level. Each level steps one pick box, so a row's box sits under its header's name.
        internal static ToggleTweakUi.PickRow MakeCleanRow(int level)
        {
            ToggleTweakUi.PickRow row = ToggleTweakUi.MakePickRow(level, true);
            StyleCleanBand(row.Root, level);
            return row;
        }

        private VisualElement BuildCleanGroup(bool thisAvatar, List<CleanItem> groupItems)
        {
            var box = new VisualElement();
            box.style.marginTop = 4;

            var content = new VisualElement();

            long bytes = groupItems.Sum(i => i.bytes);
            box.Add(BuildCleanHeader(CleanGroupKey(thisAvatar), 0, content,
                (thisAvatar ? "This avatar" : "Other or unknown") + " (" + groupItems.Count +
                (bytes > 0 ? ", " + CleanScanner.FormatSize(bytes) : "") + ")",
                thisAvatar
                    ? "Things on the avatar that is selected in Toggle Tweak, and files that are linked to it."
                    : "Files in the Toggle Tweak folder that nothing links to this avatar. They may belong to another avatar. Check them carefully.",
                () => { var v = VisibleCleanItems(thisAvatar, groupItems).ToList(); return (v.Count(i => i.include), v.Count); },
                check => { foreach (CleanItem i in VisibleCleanItems(thisAvatar, groupItems)) i.include = check; },
                "Check or uncheck all items in the expanded sub-groups of this group. Nothing is cleaned."));

            foreach (CleanCategory category in System.Enum.GetValues(typeof(CleanCategory)))
            {
                List<CleanItem> items = groupItems.Where(i => i.category == category).ToList();
                if (items.Count > 0)
                    content.Add(BuildCleanCategory(thisAvatar, category, items));
            }
            box.Add(content);
            return box;
        }

        private VisualElement BuildCleanCategory(bool thisAvatar, CleanCategory category, List<CleanItem> items)
        {
            var box = new VisualElement();
            box.style.marginTop = 0;

            var content = new VisualElement();
            content.style.backgroundColor = PickerLevelStyle.StrongLevelColor(0);

            long bytes = items.Sum(i => i.bytes);
            box.Add(BuildCleanHeader(CleanCategoryKey(thisAvatar, category), 1, content,
                CleanScanner.CategoryTitle(category) + " (" + items.Count +
                (bytes > 0 ? ", " + CleanScanner.FormatSize(bytes) : "") + ")",
                null,
                () => { var v = VisibleCleanItems(thisAvatar, items).ToList(); return (v.Count(i => i.include), v.Count); },
                check => { foreach (CleanItem i in VisibleCleanItems(thisAvatar, items)) i.include = check; },
                "Check or uncheck all items of this sub-group. Nothing is cleaned."));

            var help = new Label(CleanScanner.CategoryHelp(category));
            help.style.whiteSpace = WhiteSpace.Normal;
            help.style.unityFontStyleAndWeight = FontStyle.Italic;
            StyleCleanBand(help, 1);
            // Text under a fold bar without a box lines up under the bar's title (STYLE.md "Pick lists").
            help.style.paddingLeft = CleanBandLeft + ToggleTweakUi.PickBoxX(2, true);
            help.style.marginBottom = 0;
            content.Add(help);

            // The name column is as wide as the longest name of this sub-group (capped), so short names leave no gap.
            float nameWidth = CleanNameColumnWidth(items);

            foreach (CleanItem item in items)
            {
                ToggleTweakUi.PickRow row = MakeCleanRow(2);
                row.Root.style.marginTop = 1;

                CleanItem captured = item;
                // The name in a fixed column, then "Show" (a hidden one as wide when there is no file), so the details line up.
                row.Name.text = item.label;
                row.Name.style.flexGrow = 0;
                row.Name.style.flexShrink = 0;
                row.Name.style.width = nameWidth;
                ToggleTweakUi.Ellipsis(row.Name, true);
                row.Name.tooltip = item.label;

                if (item.reportOnly)
                {
                    // Only reported: a greyed box that says why (STYLE.md "Pick lists").
                    row.Box.SetValueWithoutNotify(false);
                    row.Box.SetEnabled(false);
                    row.Box.tooltip = "Only reported: Clean does not remove this. Fix it by hand if you want it gone.";
                }
                else
                {
                    row.Box.SetValueWithoutNotify(item.include);
                    row.Box.RegisterValueChangedCallback(evt => { captured.include = evt.newValue; UpdateCleanFooter(); });
                }

                // The slot takes the button's own width (icon + text), so the details never run under it.
                row.Rest.style.flexGrow = 0;
                row.Rest.style.flexShrink = 0;
                row.Rest.style.marginRight = 6;
                Button show = ToggleTweakUi.WithLucide(MakeSmallButton("Show", null, () =>
                {
                    AssetShow.Show(AssetDatabase.LoadAssetAtPath<Object>(captured.path), false);
                }), "eye", "Show");
                if (string.IsNullOrEmpty(item.path))
                {
                    show.style.visibility = Visibility.Hidden;
                    show.SetEnabled(false);
                }
                row.Rest.Add(show);

                var detail = new Label(item.detail + (item.bytes > 0 ? "  (" + CleanScanner.FormatSize(item.bytes) + ")" : ""));
                ToggleTweakUi.Flex(detail, 1, 1);
                detail.style.minWidth = 0;
                detail.style.color = ToggleTweakStyle.DimText;
                ToggleTweakUi.Ellipsis(detail);
                detail.tooltip = string.IsNullOrEmpty(item.path) ? item.detail : item.path + "\n" + item.detail;
                row.Root.Add(detail);

                content.Add(row.Root);
            }
            box.Add(content);
            return box;
        }

        // Left padding of every band; the level indent comes from MakePickRow, not from the padding.
        internal const float CleanBandLeft = 4f;
        // Name column of the item rows: the longest name of the sub-group, between these bounds.
        private const float CleanNameMinWidth = 80f;
        private const float CleanNameMaxWidth = 260f;

        private static float CleanNameColumnWidth(IEnumerable<CleanItem> items)
        {
            float widest = 0f;
            foreach (CleanItem item in items)
                widest = Mathf.Max(widest, EditorStyles.label.CalcSize(new GUIContent(item.label)).x);
            return Mathf.Clamp(widest + 8f, CleanNameMinWidth, CleanNameMaxWidth);
        }

        // Full-width grey band by hierarchy level (0 = group, 1 = sub-group, 2 = item), like the pickers. Light text so it stays readable.
        private static void StyleCleanBand(VisualElement element, int level)
        {
            PickerLevelStyle.StyleLevelBand(element, level, true);
            element.style.paddingLeft = CleanBandLeft;
            element.style.color = ToggleTweakStyle.BandText;
            ToggleTweakUi.Margin(element, 0f);
        }

        private Button cleanButton;

        private VisualElement BuildCleanFooter()
        {
            var footer = new VisualElement();
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.flexShrink = 0;
            footer.style.marginTop = 6;
            // Left-aligned under the list it acts on, as wide as its text (TT ADR 2026-11-23).
            footer.style.justifyContent = Justify.FlexStart;

            cleanButton = new Button(ConfirmClean);
            cleanButton.style.height = 24;
            StyleCleanRed(cleanButton);
            footer.Add(cleanButton);
            UpdateCleanFooter();
            return footer;
        }

        // Checked unused items plus checked Trash folders.
        private int CleanSelectedCount()
        {
            int count = cleanScan != null ? cleanScan.items.Count(i => i.include) : 0;
            return count + trashEntries.Count(e => trashChecked.Contains(e.path));
        }

        private void UpdateCleanFooter()
        {
            RefreshCleanGroupBoxes();
            if (cleanButton == null)
                return;
            int count = CleanSelectedCount();
            cleanButton.text = "Clean selected (" + count + ")";
            cleanButton.SetEnabled(count > 0);
        }

        private void ConfirmClean()
        {
            // Scan again at the click (audit POP-2, as TE-6 did for TE): a card applied, an Undo or another avatar since the
            // last scan can make a ticked item used again. Only the ticked items the new scan still finds are cleaned.
            int dropped = 0;
            bool rescanned = false;
            if (cleanScan != null && cleanScan.items.Any(i => i.include && !i.reportOnly))
            {
                var ticked = new HashSet<string>(cleanScan.items.Where(i => i.include && !i.reportOnly).Select(CleanItemKey));
                cleanScan = CleanScanner.Scan(projectData, avatarRoot);
                rescanned = true;
                foreach (CleanItem item in cleanScan.items)
                    item.include = !item.reportOnly && ticked.Contains(CleanItemKey(item));
                dropped = System.Math.Max(0, ticked.Count - cleanScan.items.Where(i => i.include).Select(CleanItemKey).Distinct().Count());
            }

            List<CleanItem> selected = cleanScan != null
                ? cleanScan.items.Where(i => i.include && !i.reportOnly).ToList()
                : new List<CleanItem>();
            List<TrashFolderEntry> folders = trashEntries.Where(e => trashChecked.Contains(e.path)).ToList();
            // A file in the Trash folder can be used again (Ctrl+Z after a removal): its folder never goes to the Recycle Bin.
            List<string> freeFolders = folders.Select(e => e.path).ToList();
            string keptTrash = KeepUsedTrashFolders(projectData, freeFolders);
            folders.RemoveAll(e => !freeFolders.Contains(e.path));
            if (selected.Count == 0 && folders.Count == 0)
            {
                if (keptTrash.Length > 0)
                {
                    cleanMessage = keptTrash + " Nothing was cleaned.";
                    RefreshCleanView();
                }
                else if (rescanned)
                {
                    cleanMessage = CountText(dropped, "checked item is", "checked items are") + " no longer unused (the avatar changed since the scan). Nothing was cleaned.";
                    RefreshCleanView();
                }
                return;
            }

            int moves = selected.Count(i => i.action == CleanAction.MoveToTrash);
            int leftovers = selected.Count(i => i.action == CleanAction.RemoveLeftover);
            int exprParams = selected.Count(i => i.action == CleanAction.RemoveExpressionParameter);
            int fxParams = selected.Count(i => i.action == CleanAction.RemoveFxParameter);
            int fxLayers = selected.Count(i => i.action == CleanAction.RemoveFxLayer);
            int unusedObjects = selected.Count(i => i.action == CleanAction.RemoveUnusedControllerObjects);
            long bytes = selected.Where(i => i.action == CleanAction.MoveToTrash).Sum(i => i.bytes);

            var lines = new List<string>();
            if (dropped > 0)
                lines.Add(CountText(dropped, "checked item is", "checked items are") + " no longer unused (the avatar changed since the scan) and will be left alone.");
            if (leftovers > 0)
                lines.Add("- Remove " + CountText(leftovers, "leftover", "leftovers") + " from the avatar (FX layer, parameter, menu control). Ctrl+Z undoes it. Clips go to " + ToggleAssetManager.TrashFolder(projectData) + ".");
            if (moves > 0)
                lines.Add("- Move " + CountText(moves, "file or folder", "files or folders") + " (" + CleanScanner.FormatSize(bytes) + ") to " +
                          ToggleAssetManager.TrashFolder(projectData) + ". This cannot be undone with Ctrl+Z, but you can move them back.");
            if (exprParams > 0)
                lines.Add("- Remove " + CountText(exprParams, "Expression Parameter", "Expression Parameters") + " from " + cleanScan.parametersPath + ".");
            if (fxParams > 0)
                lines.Add("- Remove " + CountText(fxParams, "parameter", "parameters") + " from the FX controller " + cleanScan.fxPath + ".");
            if (fxLayers > 0)
                lines.Add("- Remove " + CountText(fxLayers, "empty layer", "empty layers") + " from the FX controller.");
            if (unusedObjects > 0)
                lines.Add("- Remove the unused objects inside the FX controller " + cleanScan.fxPath + ". A copy of the controller is saved in " +
                          ToggleAssetManager.TrashFolder(projectData) + " first. Ctrl+Z does not undo this: move the copy back instead. Clip files are not touched.");
            if (exprParams + fxParams + fxLayers > 0)
                lines.Add("Parameter and layer changes can be undone with Ctrl+Z.");
            if (folders.Count > 0)
            {
                lines.Add("- Move " + CountText(folders.Count, "Trash folder", "Trash folders") + " (" + CleanScanner.FormatSize(folders.Sum(e => e.bytes)) + ", " +
                          CountText(folders.Sum(e => e.files), "file", "files") + ") to the Recycle Bin.");
                if (selected.Count > 0)
                    lines.Add("Unused files go to the Trash folder and can be restored. Trash folders go to the Recycle Bin.");
            }
            if (keptTrash.Length > 0)
                lines.Add("- " + keptTrash);
            if (cleanScan != null)
                foreach (string note in cleanScan.notes.Where(n => n.StartsWith("Careful")))
                    lines.Add(note);

            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Clean the selected items?\n\n" + string.Join("\n", lines.ToArray()), "Clean", "Cancel"))
            {
                if (rescanned)
                    RefreshCleanView(); // the check boxes must point at the items of the new scan
                return;
            }

            // First the unused items, then the checked Trash folders.
            string message = "Done.";
            // One Undo step for the clean and its follow-up rounds (review wave 2 TT #1): each Execute collapses its own
            // group, this collapse joins them. Moved files stay in the Trash folder, as before.
            int cleanGroup = UndoGroup.Begin(CleanScanner.UndoName);
            if (selected.Count > 0)
            {
                CleanScanner.Result result = CleanScanner.Execute(projectData, cleanScan.items, avatarRoot);
                message = "Done. Moved: " + result.moved + ". Removed parameters/layers: " + result.removed + "." +
                          (result.objectsRemoved > 0 ? " Unused controller objects removed: " + result.objectsRemoved + ". Copy of the FX controller: " + result.backup + "." : "") +
                          (string.IsNullOrEmpty(result.trashFolder) ? "" : "\nTrash folder: " + result.trashFolder) +
                          (result.errors.Count > 0 ? "\nProblems:\n" + string.Join("\n", result.errors.ToArray()) : "");
            }
            if (folders.Count > 0)
            {
                int done = MoveTrashFoldersToRecycleBin(folders);
                message += (selected.Count > 0 ? "\n" : " ") + "Trash folders moved to the Recycle Bin: " + done + " of " + folders.Count + ".";
            }
            if (keptTrash.Length > 0)
                message += "\n" + keptTrash;
            cleanMessage = message;
            trashChecked.Clear();
            Debug.Log("Toggle Tweak Clean: " + cleanMessage);
            ActionLog.Add("Clean selected", cleanMessage, cleanMessage.Contains("Problems:") ? ActionLevel.Warning : ActionLevel.Ok);

            // Scan again, so the list shows what is left.
            if (selected.Count > 0)
            {
                CleanScan before = cleanScan;
                cleanScan = CleanScanner.Scan(projectData, avatarRoot);
                // Cleaning frees more: a removed layer leaves its parameters, clips and menus unused. Offer those at once,
                // round by round, instead of one more scan each (dcain, 2026-11-10: "took me several scans").
                ToggleTweakProjectData data = projectData;
                GameObject root = avatarRoot;
                cleanMessage += CleanFreedRounds(before, ref cleanScan, () => CleanScanner.Scan(data, root),
                    items => CleanScanner.Execute(data, items, root),
                    text => EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Clean them too", "Not now"), cleanGroup);
                UpdateValidation();
            }
            Undo.SetCurrentGroupName(CleanScanner.UndoName);
            Undo.CollapseUndoOperations(cleanGroup);
            RefreshCleanView();
        }

        internal static string CleanItemKey(CleanItem i) => i.category + "|" + i.action + "|" + i.path + "|" + i.name + "|" + i.layerName;

        // The freed items of a scan (not report-only, not in `known`). Ticks only the ones of this avatar: a file of the
        // "Other or unknown" group may belong to another avatar and stays unticked (review wave 2 TT #1).
        internal static List<CleanItem> TickFreed(List<CleanItem> items, HashSet<string> known)
        {
            List<CleanItem> freed = items.Where(i => !i.reportOnly && !known.Contains(CleanItemKey(i))).ToList();
            foreach (CleanItem item in items)
                item.include = item.thisAvatar && freed.Contains(item);
            return freed;
        }

        // The follow-up question: the ticked items counted per category, the unticked ones (other avatar) named.
        internal static string FreedDialogText(List<CleanItem> freed)
        {
            List<CleanItem> mine = freed.FindAll(i => i.thisAvatar);
            var text = new System.Text.StringBuilder();
            text.Append("Cleaning made ").Append(CountText(mine.Count, "more item", "more items")).Append(" unused:\n");
            foreach (IGrouping<CleanCategory, CleanItem> g in mine.GroupBy(i => i.category))
                text.Append("- ").Append(CleanScanner.CategoryTitle(g.Key)).Append(": ").Append(g.Count()).Append('\n');
            text.Append(OthersText(freed));
            text.Append("\nClean them too? Files go to the Trash folder and can be restored.");
            return text.ToString();
        }

        // Freed items that may belong to another avatar, by name (first 10): they are never cleaned by a follow-up round.
        private static string OthersText(List<CleanItem> freed)
        {
            List<CleanItem> others = freed.FindAll(i => !i.thisAvatar);
            if (others.Count == 0)
                return "";
            var text = new System.Text.StringBuilder();
            text.Append("\nNot checked, ").Append(others.Count == 1 ? "it" : "they").Append(" may belong to another avatar (look in the list):\n");
            for (int i = 0; i < others.Count && i < 10; i++)
                text.Append("- ").Append(string.IsNullOrEmpty(others[i].label) ? others[i].path : others[i].label).Append('\n');
            if (others.Count > 10)
                text.Append("+").Append(others.Count - 10).Append(" more\n");
            return text.ToString();
        }

        // Items of the new scan that the previous scan did not have: they became unused because of the clean just done.
        // Asks once per round (max 5); nothing is removed without a yes. Every round joins `undoGroup` (one Undo step for
        // the whole Clean). Returns a line for the message.
        internal static string CleanFreedRounds(CleanScan before, ref CleanScan scan, System.Func<CleanScan> rescan,
            System.Func<List<CleanItem>, CleanScanner.Result> execute, System.Func<string, bool> ask, int undoGroup)
        {
            var known = new HashSet<string>(before.items.Select(CleanItemKey));
            int rounds = 0, total = 0;
            string others = "";
            while (rounds < 5)
            {
                List<CleanItem> freed = TickFreed(scan.items, known);
                if (freed.Count == 0)
                    break;
                foreach (CleanItem item in scan.items)
                    known.Add(CleanItemKey(item));
                if (!freed.Any(i => i.thisAvatar))
                {
                    others = "\n" + OthersText(freed).TrimStart('\n').TrimEnd('\n');
                    break;
                }
                if (!ask(FreedDialogText(freed)))
                    break;
                CleanScanner.Result result = execute(scan.items);
                Undo.CollapseUndoOperations(undoGroup);
                total += result.moved + result.removed;
                scan = rescan();
                rounds++;
            }
            foreach (CleanItem item in scan.items)
                item.include = false;
            return (total > 0 ? "\nAlso cleaned what that freed: " + total + " (" + CountText(rounds, "round", "rounds") + ")." : "") + others;
        }
    }
}

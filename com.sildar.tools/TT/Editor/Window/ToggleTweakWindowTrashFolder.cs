using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The "Trash folder" group of the Clean up window: the folders inside <project folder>/Trash, with a check box, Show and Restore (moved files only).
    // Checked folders go to the OS Recycle Bin with "Clean selected". Nothing here runs by itself: every change needs a click.
    public partial class ToggleTweakWindow
    {
        private const int KeepBackups = 5;

        // BackupOther: any other "<date>_before_<what>" backup (take over, upgrade, swap clips, merge, remove layer, Write Defaults...).
        private enum TrashFolderKind { Moved, BackupMigrate, BackupClean, BackupOther, Other }

        private class TrashFolderEntry
        {
            public string name;
            public string path;
            public TrashFolderKind kind;
            public string backupOf = ""; // BackupOther: the <what> of "_before_<what>"
            public long bytes;
            public int files;
        }

        // Check box state of the Trash folder rows (memory only). Paths that no longer exist are dropped when the list is built.
        private readonly HashSet<string> trashChecked = new HashSet<string>();
        private List<TrashFolderEntry> trashEntries = new List<TrashFolderEntry>();

        private static TrashFolderKind KindOfTrashFolder(string name)
        {
            if (name.EndsWith("_before_migrate", System.StringComparison.Ordinal))
                return TrashFolderKind.BackupMigrate;
            if (name.EndsWith("_before_clean", System.StringComparison.Ordinal))
                return TrashFolderKind.BackupClean;
            if (Regex.IsMatch(name, @"^\d{4}-\d{2}-\d{2}_\d{6}$"))
                return TrashFolderKind.Moved;
            if (BackupOf(name).Length > 0)
                return TrashFolderKind.BackupOther;
            return TrashFolderKind.Other;
        }

        // "<date>_<time>_before_<what>" -> "<what>" ("" for other names). Audit CLEAN-1: newer backup kinds were "Other".
        private static string BackupOf(string name)
        {
            Match m = Regex.Match(name ?? "", @"^\d{4}-\d{2}-\d{2}_\d{6}_before_(.+)$");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static string TrashKindText(TrashFolderKind kind)
        {
            switch (kind)
            {
                case TrashFolderKind.Moved: return "Moved files";
                case TrashFolderKind.BackupMigrate: return "Backup: before Sync/Move";
                case TrashFolderKind.BackupClean: return "Backup: before Clean";
                case TrashFolderKind.BackupOther: return "Backup";
                default: return "Other";
            }
        }

        // Asset paths of all files below a folder (the .meta files are ignored).
        private static List<string> TrashFolderFiles(string folder)
        {
            var list = new List<string>();
            if (!Directory.Exists(folder))
                return list;
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                if (!file.EndsWith(".meta", System.StringComparison.OrdinalIgnoreCase))
                    list.Add(file.Replace('\\', '/'));
            return list;
        }

        // The direct subfolders of the trash folder, newest first (by name).
        private List<TrashFolderEntry> ListTrashFolders()
        {
            var list = new List<TrashFolderEntry>();
            string trash = ToggleAssetManager.TrashFolder(projectData);
            if (!AssetDatabase.IsValidFolder(trash))
                return list;
            foreach (string sub in AssetDatabase.GetSubFolders(trash))
            {
                List<string> files = TrashFolderFiles(sub);
                long bytes = 0;
                foreach (string file in files)
                {
                    try { bytes += new FileInfo(file).Length; }
                    catch (System.Exception e) { Debug.LogWarning("Toggle Tweak: could not read the size of " + file + ": " + e.Message); }
                }
                string name = Path.GetFileName(sub);
                list.Add(new TrashFolderEntry { name = name, path = sub, kind = KindOfTrashFolder(name), backupOf = BackupOf(name), bytes = bytes, files = files.Count });
            }
            return list.OrderByDescending(e => e.name, System.StringComparer.Ordinal).ToList();
        }

        // Backups beyond the latest KeepBackups of each backup kind.
        private static List<TrashFolderEntry> OldBackups(List<TrashFolderEntry> all)
        {
            var old = new List<TrashFolderEntry>();
            foreach (TrashFolderKind kind in new[] { TrashFolderKind.BackupMigrate, TrashFolderKind.BackupClean })
                old.AddRange(all.Where(e => e.kind == kind).OrderByDescending(e => e.name, System.StringComparer.Ordinal).Skip(KeepBackups));
            // The other backups: the latest KeepBackups of each "_before_<what>".
            foreach (IGrouping<string, TrashFolderEntry> g in all.Where(e => e.kind == TrashFolderKind.BackupOther).GroupBy(e => e.backupOf))
                old.AddRange(g.OrderByDescending(e => e.name, System.StringComparer.Ordinal).Skip(KeepBackups));
            return old;
        }

        // Red look for every "Clean" button of the Clean up window.
        private static void StyleCleanRed(Button button)
        {
            ToggleTweakStyle.StyleColorBold(button, ToggleTweakStyle.Red, Color.white);
        }

        private VisualElement BuildTrashFolderGroup(List<TrashFolderEntry> entries)
        {
            var box = new VisualElement();
            box.style.marginTop = 4;

            var content = new VisualElement();
            content.style.backgroundColor = PickerLevelStyle.StrongLevelColor(0);

            long bytes = entries.Sum(e => e.bytes);
            bool hasBox = entries.Count > 0;
            box.Add(BuildCleanHeader("g:trash", 0, content,
                "Trash folder" + (hasBox ? " (" + entries.Count + ", " + CleanScanner.FormatSize(bytes) + ")" : ""),
                "Backups and files Toggle Tweak moved. Check them to move them to the Recycle Bin.",
                hasBox ? (System.Func<(int on, int total)>)(() => IsCleanFolded("g:trash") ? (0, 0) : (entries.Count(e => trashChecked.Contains(e.path)), entries.Count)) : null,
                check =>
                {
                    if (IsCleanFolded("g:trash"))
                        return;
                    foreach (TrashFolderEntry entry in entries)
                    {
                        if (check)
                            trashChecked.Add(entry.path);
                        else
                            trashChecked.Remove(entry.path);
                    }
                },
                "Check or uncheck all folders of this group. Nothing is cleaned."));

            string trash = ToggleAssetManager.TrashFolder(projectData);
            if (!AssetDatabase.IsValidFolder(trash))
                content.Add(MakeEmptyState("There is no Trash folder yet: " + trash));
            else if (entries.Count == 0)
                content.Add(MakeEmptyState("The Trash folder is empty."));
            else
                foreach (TrashFolderEntry entry in entries)
                    content.Add(BuildTrashFolderRow(entry));
            box.Add(content);
            return box;
        }

        private VisualElement BuildTrashFolderRow(TrashFolderEntry entry)
        {
            // Pick list (STYLE.md): one level under the Trash folder header, box, then name.
            ToggleTweakUi.PickRow pick = MakeCleanRow(1);
            VisualElement row = pick.Root;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = 1;

            TrashFolderEntry captured = entry;
            pick.Box.SetValueWithoutNotify(trashChecked.Contains(entry.path));
            pick.Box.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue)
                    trashChecked.Add(captured.path);
                else
                    trashChecked.Remove(captured.path);
                UpdateCleanFooter();
            });

            Label name = pick.Name;
            name.text = entry.name;
            name.style.unityFontStyleAndWeight = FontStyle.Bold;
            name.style.minWidth = 120;
            ToggleTweakUi.Ellipsis(name, true);
            name.tooltip = entry.path;

            var info = new Label(TrashKindText(entry.kind) + (entry.kind == TrashFolderKind.BackupOther ? ": before " + entry.backupOf.Replace('_', ' ') : "") + "  -  " + CleanScanner.FormatSize(entry.bytes) + "  -  " +
                                 entry.files + (entry.files == 1 ? " file" : " files"));
            info.style.color = ToggleTweakStyle.DimText;
            info.style.flexShrink = 0;
            info.style.marginRight = 6;
            row.Add(info);

            row.Add(ToggleTweakUi.WithLucide(MakeSmallButton("Show", null, () =>
            {
                UnityEngine.Object folder = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(captured.path);
                AssetShow.Show(folder);
            }), "eye", "Show"));

            if (entry.kind == TrashFolderKind.Moved)
            {
                row.Add(MakeSmallButton("Restore", "Files whose place is taken are skipped.", () => RestoreTrashFolder(captured)));
            }

            return row;
        }

        // The question before Restore. AssetDatabase.MoveAsset is not undoable, so the text says Ctrl+Z does not undo it.
        internal static string RestoreQuestion(int files, string folderName)
        {
            return "Move " + files + (files == 1 ? " file" : " files") + " from '" + folderName + "' back to their old place? " +
                   "Files whose place is taken are skipped.\n\nCtrl+Z does not undo file moves; the files can be moved again by hand.";
        }

        // Moves every file of a "Moved files" folder back to Assets/<path in the folder>. Existing targets are skipped.
        private void RestoreTrashFolder(TrashFolderEntry entry)
        {
            if (entry == null || entry.kind != TrashFolderKind.Moved || !AssetDatabase.IsValidFolder(entry.path))
                return;
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, RestoreQuestion(TrashFolderFiles(entry.path).Count, entry.name), "Restore", "Cancel"))
                return;

            var skipped = new List<string>();
            var failed = new List<string>();
            int moved = 0;
            string prefix = entry.path + "/";
            foreach (string source in TrashFolderFiles(entry.path))
            {
                if (!source.StartsWith(prefix, System.StringComparison.Ordinal))
                    continue;
                string target = "Assets/" + source.Substring(prefix.Length);
                if (File.Exists(target) || Directory.Exists(target) || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(target)))
                {
                    skipped.Add(target);
                    continue;
                }
                ToggleAssetManager.EnsureFolder(Path.GetDirectoryName(target).Replace('\\', '/'));
                string error = AssetDatabase.MoveAsset(source, target);
                if (string.IsNullOrEmpty(error))
                    moved++;
                else
                    failed.Add(target + ": " + error);
            }

            // The date folder goes to the Recycle Bin only when no file is left in it.
            bool removedFolder = false;
            if (TrashFolderFiles(entry.path).Count == 0 && AssetDatabase.IsValidFolder(entry.path))
                removedFolder = AssetDatabase.MoveAssetToTrash(entry.path);

            cleanMessage = "Restored " + moved + (moved == 1 ? " file" : " files") + " from " + entry.name + "." +
                                 (skipped.Count > 0 ? " Skipped (already exist): " + skipped.Count + "." : "") +
                                 (failed.Count > 0 ? " Failed: " + failed.Count + "." : "") +
                                 (removedFolder ? " The empty folder was moved to the Recycle Bin." : "");
            Debug.Log("Toggle Tweak Trash: " + cleanMessage);

            if (skipped.Count + failed.Count > 0)
            {
                var lines = new List<string>();
                if (skipped.Count > 0)
                    lines.Add("Skipped (file already exists):\n" + string.Join("\n", skipped.ToArray()));
                if (failed.Count > 0)
                    lines.Add("Cannot move:\n" + string.Join("\n", failed.ToArray()));
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Restore skipped some files.\n\n" + string.Join("\n\n", lines.ToArray()), "OK");
            }
            RefreshCleanView();
        }

        // Takes the folders with a file that is still used out of `folders`. Returns the line that says so ("" = none).
        internal static string KeepUsedTrashFolders(ToggleTweakProjectData project, List<string> folders)
        {
            List<string> used = CleanScanner.UsedTrashFiles(project, folders.SelectMany(f => TrashFolderFiles(f)).ToList());
            int kept = folders.RemoveAll(f => used.Any(file => file.StartsWith(f + "/", System.StringComparison.Ordinal)));
            if (kept == 0)
                return "";
            return CountText(kept, "Trash folder stays", "Trash folders stay") + ": " + CountText(used.Count, "file in it is", "files in it are") +
                   " still used ('" + Path.GetFileName(used[0]) + "'), for example after Ctrl+Z. Press Restore on the folder to put the files back.";
        }

        // The folders go to the OS Recycle Bin (never deleted for good). Only folders inside the trash folder are accepted.
        private int MoveTrashFoldersToRecycleBin(List<TrashFolderEntry> folders)
        {
            string prefix = ToggleAssetManager.TrashFolder(projectData) + "/";
            int done = 0;
            foreach (TrashFolderEntry entry in folders)
            {
                if (entry.path.StartsWith(prefix, System.StringComparison.Ordinal) && AssetDatabase.MoveAssetToTrash(entry.path))
                    done++;
            }
            return done;
        }
    }
}

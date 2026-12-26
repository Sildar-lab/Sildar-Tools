using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

namespace Sildar.ToggleTweak.Editor
{
    // Clean scan of the menu icons in "<project folder>/Icons": pictures of cards that are gone, with their Icon Maker recipes.
    internal static partial class CleanScanner
    {
        // One Move to Trash item per picture that nothing uses. A picture the Icon Maker did not make (the user put it
        // there) says so and is listed under "Other or unknown", so checking "This avatar" never takes it along.
        private static void ScanIconFiles(ToggleTweakProjectData project, CleanScan scan)
        {
            string root = (project.assetRoot ?? "").TrimEnd('/');
            string folder = IconRecipes.IconsFolder(root);
            if (folder == null || !AssetDatabase.IsValidFolder(folder))
                return;
            List<string> pictures = AssetDatabase.FindAssets("t:Texture2D", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                .Distinct().Where(p => !IsSkippedFolderPath(p, root)).OrderBy(p => p, StringComparer.Ordinal).ToList();
            if (pictures.Count == 0)
                return;

            IconRecipes recipes = IconRecipes.Load(root, false);
            IconFiles.Use use = IconFiles.ReadUse(project);
            bool onlyOwner = use.DataOn(root) <= 1;
            foreach (string path in pictures)
            {
                bool made = IconFiles.IsMade(recipes, path);
                if (made ? !IconFiles.IsLeftover(recipes, path, use) : use.IsUsed(path))
                    continue;
                string reason = !made ? "not made by the Icon Maker" : onlyOwner ? "in this avatar's folder" : "";
                scan.items.Add(new CleanItem
                {
                    category = CleanCategory.ToggleTweakFiles,
                    action = CleanAction.MoveToTrash,
                    label = Path.GetFileName(path),
                    detail = (made ? "Icon" : "Picture") + " - " + ShortFolder(path, root) + (reason.Length > 0 ? "  (" + reason + ")" : ""),
                    path = path,
                    bytes = FileSize(path),
                    thisAvatar = made && onlyOwner,
                    include = true
                });
            }
        }

        // After the move: the recipes of the moved icons go too (Ctrl+Z brings the recipes back, not the files).
        private static void ReleaseIcons(ToggleTweakProjectData project, List<string> moved)
        {
            IconRecipes recipes = project != null ? IconRecipes.Load(project.assetRoot, false) : null;
            List<string> icons = moved.Where(p => IconFiles.IsMade(recipes, p)).ToList();
            if (icons.Count == 0)
                return;
            Undo.RegisterCompleteObjectUndo(recipes, UndoName);
            IconFiles.Use cards = IconFiles.ReadCards(project);
            foreach (string path in icons)
                IconFiles.Release(recipes, path, cards);
        }
    }
}

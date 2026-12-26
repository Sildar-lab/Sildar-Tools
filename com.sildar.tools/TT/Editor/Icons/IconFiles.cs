using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker files: which pictures are still in use, and the save that reuses the PNG of a card that is gone. A
    // recipe is kept under the Id of its card, so a card that was removed and made again has no recipe: without this
    // its icon got a new name ("Snow 2.png") each time.
    internal static class IconFiles
    {
        // What the icons of the project hang on, read once: the recipe keys whose card still exists, and the pictures
        // something points to. Avatar Data, menus and recipes count as they are in memory (also unsaved changes).
        internal sealed class Use
        {
            public readonly HashSet<string> LiveKeys = new HashSet<string>();
            public readonly HashSet<string> Pictures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // The project folder ("Assets/Sildar/TT/<avatar>") of each Avatar Data that was read (one line per data).
            public readonly List<string> Folders = new List<string>();
            bool filesRead;

            public bool IsLive(IconRecipe recipe) => recipe != null && LiveKeys.Contains(recipe.targetId ?? "");

            public int DataOn(string folder)
            {
                return Folders.Count(f => string.Equals(f, folder.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
            }

            // The scenes, prefabs and materials are only read for a picture no card, menu or recipe uses (it takes longer).
            public bool IsUsed(string path)
            {
                if (Pictures.Contains(path)) return true;
                if (filesRead) return false;
                filesRead = true;
                AddFiles(this);
                return Pictures.Contains(path);
            }

            public void Add(Texture picture)
            {
                string path = picture != null ? AssetDatabase.GetAssetPath(picture) : null;
                if (!string.IsNullOrEmpty(path)) Pictures.Add(path);
            }
        }

        // Only the cards of every Avatar Data (LiveKeys and their icons). open = the data in the window: it always counts,
        // also when its folder is named like a backup ("Backup Bunny").
        public static Use ReadCards(ToggleTweakProjectData open = null)
        {
            var use = new Use();
            List<ToggleTweakProjectData> all = LoadAll<ToggleTweakProjectData>("t:ToggleTweakProjectData").ToList();
            if (open != null && !all.Contains(open)) all.Add(open);
            foreach (ToggleTweakProjectData data in all)
                AddData(use, data);
            return use;
        }

        public static Use ReadUse(ToggleTweakProjectData open = null)
        {
            Use use = ReadCards(open);
            foreach (VRCExpressionsMenu menu in LoadAll<VRCExpressionsMenu>("t:VRCExpressionsMenu"))
                AddMenu(use, menu);
            foreach (IconRecipes recipes in LoadAll<IconRecipes>("t:IconRecipes"))
                AddRecipes(use, recipes);
            return use;
        }

        static void AddFiles(Use use)
        {
            // An icon dragged somewhere else: a Modular Avatar menu item in a scene or prefab, a material.
            foreach (string filter in new[] { "t:Scene", "t:Prefab", "t:Material" })
                foreach (string path in Paths(filter))
                    use.Pictures.UnionWith(AssetDatabase.GetDependencies(path, false));
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                var scene = EditorSceneManager.GetSceneAt(i);
                if (!scene.isLoaded || !scene.isDirty) continue;
                foreach (UnityEngine.Object o in EditorUtility.CollectDependencies(scene.GetRootGameObjects()))
                    use.Add(o as Texture);
            }
        }

        // IconSaver.Save for a card's icon. The first save of a card (own = null) takes over the PNG of the same name
        // when the Icon Maker made it for a card that is gone and nothing uses it; the old recipe then lets go of it.
        // saving = the recipe being saved: a picture it reads is never overwritten.
        public static Texture2D Save(string folder, string name, Color32[] pixels, int size, Texture2D own,
            IconRecipes recipes, IconRecipe saving)
        {
            Use use = null;
            Texture2D free = own == null ? FindFree(folder, name, recipes, saving, out use) : null;
            Texture2D saved = IconSaver.Save(folder, name, pixels, size, own != null ? own : free);
            if (free != null && saved != null)
                Release(recipes, AssetDatabase.GetAssetPath(saved), use);
            return saved;
        }

        // The first of "<name>.png", "<name> 2.png", ... that is a leftover of the Icon Maker, or null.
        static Texture2D FindFree(string folder, string name, IconRecipes recipes, IconRecipe saving, out Use use)
        {
            use = null;
            if (recipes == null || string.IsNullOrEmpty(folder)) return null;
            string start = folder.TrimEnd('/') + "/" + IconSaver.SafeName(name);
            string path = start + ".png";
            for (int n = 2; File.Exists(Path.GetFullPath(path)); n++)
            {
                if (IsMade(recipes, path))
                {
                    if (use == null)
                    {
                        use = ReadUse();
                        // No Avatar Data for this folder: nobody can say which card is gone.
                        if (use.DataOn(Path.GetDirectoryName(folder.TrimEnd('/')).Replace('\\', '/')) == 0) return null;
                        AddSources(use, saving);
                    }
                    if (IsLeftover(recipes, path, use))
                        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                }
                path = start + " " + n + ".png";
            }
            return null;
        }

        // True when the Icon Maker made this picture (its icon or its Off copy) and neither a card nor a file uses it.
        public static bool IsLeftover(IconRecipes recipes, string path, Use use)
        {
            return IsMade(recipes, path) && !recipes.recipes.Any(r => Made(r, path) && use.IsLive(r)) && !use.IsUsed(path);
        }

        // True when a recipe of this folder made the picture.
        public static bool IsMade(IconRecipes recipes, string path)
        {
            return recipes != null && recipes.recipes.Any(r => Made(r, path));
        }

        // The recipes of cards that are gone let go of the picture; one that holds no picture any more is removed.
        public static void Release(IconRecipes recipes, string path, Use use)
        {
            for (int i = recipes.recipes.Count - 1; i >= 0; i--)
            {
                IconRecipe r = recipes.recipes[i];
                if (!Made(r, path) || use.IsLive(r)) continue;
                if (IsAt(r.output, path)) r.output = null;
                if (IsAt(r.offOutput, path)) r.offOutput = null;
                if (r.output == null && r.offOutput == null) recipes.recipes.RemoveAt(i);
            }
            EditorUtility.SetDirty(recipes);
        }

        static bool Made(IconRecipe r, string path) => r != null && (IsAt(r.output, path) || IsAt(r.offOutput, path));

        static bool IsAt(Texture2D picture, string path)
        {
            return picture != null && string.Equals(AssetDatabase.GetAssetPath(picture), path, StringComparison.OrdinalIgnoreCase);
        }

        static void AddData(Use use, ToggleTweakProjectData data)
        {
            if (!string.IsNullOrEmpty(data.assetRoot)) use.Folders.Add(data.assetRoot.TrimEnd('/'));
            foreach (ToggleConfiguration t in data.toggles ?? new List<ToggleConfiguration>())
            {
                if (t == null) continue;
                AddKey(use, t.Id);
                use.Add(t.icon);
                foreach (ChoiceOption o in t.choiceOptions ?? new List<ChoiceOption>())
                {
                    if (o == null) continue;
                    AddKey(use, t.Id + "/" + o.value);
                    use.Add(o.icon);
                }
            }
            foreach (ToggleGroup g in data.groups ?? new List<ToggleGroup>())
            {
                if (g == null) continue;
                AddKey(use, g.Id);
                use.Add(g.icon);
            }
            foreach (PresetConfiguration p in data.presets ?? new List<PresetConfiguration>())
            {
                if (p == null) continue;
                AddKey(use, p.Id);
                use.Add(p.icon);
            }
        }

        static void AddKey(Use use, string key)
        {
            if (!string.IsNullOrEmpty(key)) use.LiveKeys.Add(key);
        }

        static void AddMenu(Use use, VRCExpressionsMenu menu)
        {
            foreach (VRCExpressionsMenu.Control c in menu.controls ?? new List<VRCExpressionsMenu.Control>())
            {
                if (c == null) continue;
                use.Add(c.icon);
                foreach (VRCExpressionsMenu.Control.Label label in c.labels ?? new VRCExpressionsMenu.Control.Label[0])
                    use.Add(label.icon);
            }
        }

        // The pictures the recipes of existing cards and the saved styles need. Call it after every AddData.
        static void AddRecipes(Use use, IconRecipes recipes)
        {
            foreach (IconRecipe r in recipes.recipes)
            {
                if (!use.IsLive(r)) continue;
                use.Add(r.output);
                use.Add(r.offOutput);
                AddSources(use, r);
            }
            foreach (IconStylePreset style in recipes.presets)
                if (style != null) AddSources(use, style.look);
        }

        static void AddSources(Use use, IconRecipe r)
        {
            if (r == null) return;
            use.Add(r.sourcePicture);
            foreach (IconLayer layer in r.layers ?? new List<IconLayer>())
                if (layer != null) use.Add(layer.picture);
        }

        // Files in a Trash or backup folder do not count: a menu that went to the Trash still names its icons.
        static IEnumerable<string> Paths(string filter)
        {
            return AssetDatabase.FindAssets(filter, new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).Distinct()
                .Where(p => !CleanScanner.IsBackupFolderPath(p));
        }

        static IEnumerable<T> LoadAll<T>(string filter) where T : UnityEngine.Object
        {
            return Paths(filter).Select(AssetDatabase.LoadAssetAtPath<T>).Where(a => a != null);
        }
    }
}

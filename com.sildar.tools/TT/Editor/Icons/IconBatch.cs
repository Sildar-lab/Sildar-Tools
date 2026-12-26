using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker batch: the shot of one recipe (Part, Setting, Range) and the avatar-wide runs. "Make missing" makes an icon
    // for every menu item that has none, from its saved recipe or a style preset. "Remake all" redoes only the icons the
    // Icon Maker made (the icon field still holds the recipe's own PNG), so a picture the creator put there is never touched.
    // "Restyle pictures" is the one run that uses such a picture: as the Source Picture of a new PNG, the picture unchanged.
    // One item is done per call; the window calls it once per editor frame (two shots in one frame can skin stale).

    // One menu item that can hold an icon: a toggle, a Choice option, a menu or a preset.
    internal sealed class IconBatchItem
    {
        public IconTarget Target;
        public string Kind;
        public Func<Texture2D> GetIcon;
        // What owns the icon field: a toggle (and its option), a menu or a preset.
        public ToggleGroup Group;
        public PresetConfiguration Preset;

        public string Name => Target.Name;
    }

    internal sealed class IconBatchResult
    {
        public IconBatchItem Item;
        public Texture2D Before;
        public Texture2D After;
        public string Note = "";
        public bool Ok;
    }

    internal static class IconBatch
    {
        // Every item that can hold an icon. A Choice toggle's first option (value 0) only when the card has a button for it.
        public static List<IconBatchItem> Items(ToggleTweakProjectData project)
        {
            var items = new List<IconBatchItem>();
            if (project == null) return items;
            foreach (ToggleConfiguration toggle in project.toggles)
            {
                if (toggle == null || string.IsNullOrEmpty(toggle.Id)) continue;
                ToggleConfiguration t = toggle;
                Add(items, IconTarget.For(t), "Toggle", () => t.icon);
                if (t.kind != ToggleKind.Choice || t.choiceOptions == null) continue;
                foreach (ChoiceOption option in t.choiceOptions)
                {
                    if (option == null || (option.value == 0 && !t.choiceZeroButton)) continue;
                    ChoiceOption o = option;
                    Add(items, IconTarget.For(t, o), "Option", () => o.icon);
                }
            }
            foreach (ToggleGroup group in project.groups)
            {
                if (group == null || string.IsNullOrEmpty(group.Id)) continue;
                ToggleGroup g = group;
                Add(items, IconTarget.For(project, g), "Menu", () => g.icon).Group = g;
            }
            foreach (PresetConfiguration preset in project.presets)
            {
                if (preset == null || string.IsNullOrEmpty(preset.Id)) continue;
                PresetConfiguration p = preset;
                Add(items, IconTarget.For(project, p), "Preset", () => p.icon).Preset = p;
            }
            return items;
        }

        static IconBatchItem Add(List<IconBatchItem> items, IconTarget target, string kind, Func<Texture2D> get)
        {
            var item = new IconBatchItem { Target = target, Kind = kind, GetIcon = get };
            if (target != null) items.Add(item);
            return item;
        }

        // Make missing: the items with an empty icon field.
        public static List<IconBatchItem> Missing(List<IconBatchItem> items)
        {
            return items.FindAll(i => i.GetIcon() == null);
        }

        // Remake all: the items whose icon field holds the PNG their saved recipe made.
        public static List<IconBatchItem> Remakable(List<IconBatchItem> items, IconRecipes recipes)
        {
            return items.FindAll(i => Owns(i, recipes));
        }

        // Restyle pictures: the items whose icon field holds a picture the Icon Maker did not make (the creator's or the
        // user's own). A PNG any recipe made (its output or Off copy) is never one of them.
        public static List<IconBatchItem> Restylable(List<IconBatchItem> items, IconRecipes recipes)
        {
            return items.FindAll(i => IsForeign(i, recipes));
        }

        public static bool IsForeign(IconBatchItem item, IconRecipes recipes)
        {
            Texture2D icon = item.GetIcon();
            if (icon == null) return false;
            if (recipes != null)
                foreach (IconRecipe r in recipes.recipes)
                    if (r != null && !IconMakerWindow.CanUseAsPicture(r, icon)) return false;
            return true;
        }

        public static bool Owns(IconBatchItem item, IconRecipes recipes)
        {
            IconRecipe r = recipes != null ? recipes.Find(item.Target.Key) : null;
            return r != null && r.output != null && item.GetIcon() == r.output;
        }

        // The photo pixels of a recipe at `size`: Source Picture gives that picture fitted in; else one shot (Part: as it
        // is; Setting: the toggle at its value), or for Range two shots cut into one picture. notes = what the shot could
        // not show (a locked material), or a missing picture.
        public static Color32[] Pixels(IconStudio studio, IconRecipe recipe, IconTarget target, int size, out List<string> notes)
        {
            notes = new List<string>();
            if (recipe.source == IconSource.Picture)
            {
                if (recipe.sourcePicture == null)
                    notes.Add("Pick a picture, or set Source to Shot.");
                return PicturePixels(recipe.sourcePicture, size);
            }
            if (target.Toggle == null || recipe.kind == IconKind.Part || recipe.kind == IconKind.Symbol)
                return Shoot(studio, recipe, target, null, size, notes);
            if (recipe.kind == IconKind.Setting)
                return Shoot(studio, recipe, target, new IconToggleState(target.Toggle, target.Option).At(recipe.settingValue), size, notes);
            Color32[] min = Shoot(studio, recipe, target, new IconToggleState(target.Toggle).At(recipe.rangeMin), size, notes);
            Color32[] max = Shoot(studio, recipe, target, new IconToggleState(target.Toggle).At(recipe.rangeMax), size, notes);
            return IconCompositor.Split(min, max, size, recipe.rangeStyle);
        }

        // A picture (any import settings, readable or not) fitted into a size x size square, centred, the rest
        // transparent. null gives an empty picture.
        public static Color32[] PicturePixels(Texture tex, int size)
        {
            var px = new Color32[size * size];
            if (tex == null || tex.width < 1 || tex.height < 1) return px;
            float fit = Mathf.Min((float)size / tex.width, (float)size / tex.height);
            int w = Mathf.Clamp(Mathf.RoundToInt(tex.width * fit), 1, size);
            int h = Mathf.Clamp(Mathf.RoundToInt(tex.height * fit), 1, size);
            var desc = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 0) { sRGB = true };
            RenderTexture rt = RenderTexture.GetTemporary(desc);
            RenderTexture before = RenderTexture.active;
            var read = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                read.Apply();
                Color32[] src = read.GetPixels32();
                int ox = (size - w) / 2, oy = (size - h) / 2;
                for (int y = 0; y < h; y++)
                    Array.Copy(src, y * w, px, (y + oy) * size + ox, w);
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(read);
            }
            return px;
        }

        static Color32[] Shoot(IconStudio studio, IconRecipe recipe, IconTarget target, IconToggleState state, int size, List<string> notes)
        {
            Texture2D photo = studio.Shot(recipe, target.Parts, size, state);
            try
            {
                if (state != null)
                    foreach (string w in state.Warnings)
                        if (!notes.Contains(w)) notes.Add(w);
                return photo.GetPixels32();
            }
            finally { UnityEngine.Object.DestroyImmediate(photo); }
        }

        // The live view of a recipe while the camera is dragged (IconStudio.ShotLive into rt, no layers). Source Picture
        // has no camera: false, and the caller keeps the normal picture. A Setting shot shows the toggle at its value; a
        // Range shot shows only its second value until the mouse rests and the split picture comes back.
        public static bool Live(IconStudio studio, IconRecipe recipe, IconTarget target, RenderTexture rt)
        {
            if (recipe.source == IconSource.Picture)
                return false;
            IconToggleState state = null;
            if (target.Toggle != null && recipe.kind == IconKind.Setting)
                state = new IconToggleState(target.Toggle, target.Option).At(recipe.settingValue);
            else if (target.Toggle != null && recipe.kind == IconKind.Range)
                state = new IconToggleState(target.Toggle).At(recipe.rangeMax);
            studio.ShotLive(recipe, target.Parts, rt, state);
            return true;
        }

        // The finished picture of a recipe: a fresh shot at the output size with the layers over it.
        public static Color32[] Final(IconStudio studio, IconRecipe recipe, IconTarget target, bool withOffSlash, out List<string> notes)
        {
            Color32[] px = Pixels(studio, recipe, target, IconStudio.DefaultSize, out notes);
            return Finish(px, recipe, withOffSlash);
        }

        // The layers over a shot (withOffSlash: the red slash on top).
        public static Color32[] Finish(Color32[] photo, IconRecipe recipe, bool withOffSlash)
        {
            List<IconLayer> layers = withOffSlash ? IconLayerEdit.WithOffSlash(recipe.layers) : recipe.layers;
            IconLayerEdit.Prepare(layers);
            return IconCompositor.Compose(photo, IconStudio.DefaultSize, layers, IconStudio.DefaultSize);
        }

        // The recipe a run starts from: the saved one; else a new one from the preset (or the plain default).
        public static IconRecipe StartRecipe(IconTarget target, IconRecipes recipes, IconStylePreset preset)
        {
            IconRecipe old = recipes != null ? recipes.Find(target.Key) : null;
            IconRecipe r;
            if (old != null)
                r = old.Clone();
            else
            {
                r = new IconRecipe
                {
                    targetId = target.Key,
                    focus = target.Parts.Count > 0 ? IconFocusKind.ToggleParts : IconFocusKind.FullBody
                };
                if (preset != null) preset.ApplyTo(r);
                if (r.focus == IconFocusKind.ToggleParts && target.Parts.Count == 0) r.focus = IconFocusKind.FullBody;
            }
            r.EnsurePhoto();
            // The kinds this target allows: a recipe from an older state of the toggle falls back to Part.
            IconKind[] allowed = IconMakerWindow.KindsFor(target, out string[] unused);
            if (Array.IndexOf(allowed, r.kind) < 0) r.kind = IconKind.Part;
            if (r.partsPicked) target.SetParts(r.parts);
            return r;
        }

        // Makes and saves one icon (the PNG and the recipe; the caller sets the icon field). Never throws.
        // restyle: the picture now in the icon field becomes the recipe's Source Picture and the preset's look goes over
        // it; the picture itself is only read, the icon is a new PNG.
        public static IconBatchResult MakeOne(IconStudio studio, string projectFolder, IconBatchItem item, IconRecipes recipes, IconStylePreset preset, bool restyle = false)
        {
            var result = new IconBatchResult { Item = item, Before = item.GetIcon() };
            try
            {
                if (restyle && !IsForeign(item, recipes))
                {
                    result.Note = "Not restyled: the icon field holds no picture, or one the Icon Maker made.";
                    return result;
                }
                IconRecipe recipe = StartRecipe(item.Target, recipes, preset);
                if (restyle)
                {
                    if (preset != null) preset.ApplyTo(recipe);
                    recipe.source = IconSource.Picture;
                    recipe.sourcePicture = result.Before;
                    recipe.EnsurePhoto();
                }
                // One shot makes both pictures (a second shot in the same frame could skin stale).
                Color32[] photo = Pixels(studio, recipe, item.Target, IconStudio.DefaultSize, out List<string> notes);
                string folder = IconRecipes.IconsFolder(projectFolder);
                IconRecipe own = recipes.Find(item.Target.Key);
                Texture2D saved = IconFiles.Save(folder, item.Name, Finish(photo, recipe, false), IconStudio.DefaultSize, own != null ? own.output : null, recipes, recipe);
                if (saved == null)
                {
                    result.Note = "Not saved.";
                    return result;
                }
                // The Off copy the maker made before is redone with it.
                if (recipe.offOutput != null)
                {
                    Texture2D off = IconSaver.Save(folder, item.Name + " Off", Finish(photo, recipe, true), IconStudio.DefaultSize, recipe.offOutput);
                    if (off != null) recipe.offOutput = off;
                }
                recipe.targetId = item.Target.Key;
                recipe.output = saved;
                recipes.Put(recipe);
                result.After = saved;
                result.Ok = true;
                result.Note = string.Join(" ", notes);
            }
            catch (Exception ex)
            {
                result.Note = "Failed: " + ex.Message;
            }
            return result;
        }
    }
}

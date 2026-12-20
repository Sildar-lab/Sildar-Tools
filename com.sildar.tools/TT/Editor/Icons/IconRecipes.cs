using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker recipes: how each icon was made (kind, focus, angle, light, isolate, orbit), kept so "Remake all" can
    // redo it. One IconRecipes asset per avatar, in "<project folder>/Icons/IconRecipes.asset", keyed by the Id of the
    // toggle, group or preset the icon belongs to. The file name matches the class (Unity needs that for a ScriptableObject).

    // New values are only added at the end, so saved recipes keep their meaning.
    public enum IconKind { Part, Setting, Range, Symbol }
    public enum IconFocusKind { ToggleParts, FullBody, Head, Face, Eyes, Chest, Hips, Hands, Feet }
    public enum IconAngle { Front, ThreeQuarter, Side, Back }
    public enum IconLight { SoftFront, Rim, Top, Flat }
    public enum IconIsolate { HideAll, DimBody, KeepAll }
    public enum IconPose { AsIs, TPose, APose, Idle }
    // A Range picture: two shots (min, max) cut in one picture.
    public enum IconSplit { Diagonal, SideBySide }
    // Where the photo layer's picture comes from: a studio shot of the avatar, or a picture (an existing icon) restyled.
    public enum IconSource { Shot, Picture }

    [Serializable]
    public class IconRecipe
    {
        // Id of the toggle, group or preset (ToggleConfiguration.Id / ToggleGroup.Id).
        public string targetId = "";
        public IconKind kind = IconKind.Part;
        public IconFocusKind focus = IconFocusKind.ToggleParts;
        public IconAngle angle = IconAngle.ThreeQuarter;
        public IconLight light = IconLight.SoftFront;
        public Color lightColor = Color.white;
        public float lightStrength = 1f;
        public IconIsolate isolate = IconIsolate.HideAll;
        // Drag in the preview: degrees added to the angle preset, and the zoom (1 = the part fills the picture).
        public float orbitYaw;
        public float orbitPitch;
        public float zoom = 1f;
        // Arm pose of the studio copy (humanoid only), and the camera's move in the picture plane (middle-drag), in
        // framing radii. A pan other than 0 means the Focus dropdown reads "Custom".
        // New recipes start in the Idle pose (a humanoid with an idle clip; otherwise it acts as "As is"); saved ones keep theirs.
        public IconPose pose = IconPose.Idle;
        public float panX;
        public float panY;
        // Setting: the toggle at this value (0 = Off, 1 = On; a slider anywhere between). Range: the two values of the
        // shot (min, max) and how the two pictures are cut.
        public float settingValue = 1f;
        public float rangeMin;
        public float rangeMax = 1f;
        public IconSplit rangeStyle = IconSplit.Diagonal;
        // The parts the maker's Parts tick list picked. partsPicked false = the target's own parts (the default).
        public bool partsPicked;
        public List<string> parts = new List<string>();
        // Source Picture: the layers go over this picture (kept, so Remake all redoes it from the original, never
        // from the maker's own PNG). A style preset never copies these two.
        public IconSource source = IconSource.Shot;
        public Texture2D sourcePicture;
        // The PNG this recipe last saved (null before the first save).
        public Texture2D output;
        // The "Off copy" PNG (the same picture with the red slash), kept so a new copy overwrites it.
        public Texture2D offOutput;
        // The layer stack, first at the bottom. It always holds one Photo layer (EnsurePhoto).
        public List<IconLayer> layers = new List<IconLayer> { new IconLayer() };

        public IconRecipe Clone()
        {
            var copy = (IconRecipe)MemberwiseClone();
            copy.parts = parts != null ? new List<string>(parts) : new List<string>();
            copy.layers = new List<IconLayer>();
            if (layers != null)
                foreach (IconLayer l in layers)
                    if (l != null) copy.layers.Add(l.Clone());
            copy.EnsurePhoto();
            return copy;
        }

        // A recipe saved before layers existed has none: give it the plain Photo layer at the bottom.
        public void EnsurePhoto()
        {
            if (layers == null) layers = new List<IconLayer>();
            layers.RemoveAll(l => l == null);
            if (!layers.Exists(l => l.kind == IconLayerKind.Photo))
                layers.Insert(0, new IconLayer());
        }
    }

    // A saved look: the camera, light and layers of a recipe under a name. Applying it keeps the recipe's target, kind,
    // state values, parts and saved picture.
    [Serializable]
    public class IconStylePreset
    {
        public string name = "";
        public IconRecipe look = new IconRecipe();

        public static IconStylePreset From(string name, IconRecipe recipe)
        {
            IconRecipe look = recipe.Clone();
            look.targetId = "";
            look.source = IconSource.Shot;
            look.sourcePicture = null;
            look.output = null;
            look.offOutput = null;
            look.partsPicked = false;
            look.parts = new List<string>();
            return new IconStylePreset { name = name, look = look };
        }

        public void ApplyTo(IconRecipe r)
        {
            IconRecipe l = look.Clone();
            r.focus = l.focus; r.angle = l.angle; r.light = l.light; r.lightColor = l.lightColor;
            r.lightStrength = l.lightStrength; r.isolate = l.isolate; r.orbitYaw = l.orbitYaw; r.orbitPitch = l.orbitPitch;
            r.zoom = l.zoom; r.pose = l.pose; r.panX = l.panX; r.panY = l.panY;
            r.layers = l.layers;
        }
    }

    public class IconRecipes : ScriptableObject
    {
        public const string FileName = "IconRecipes.asset";

        public List<IconRecipe> recipes = new List<IconRecipe>();
        public List<IconStylePreset> presets = new List<IconStylePreset>();

        public IconRecipe Find(string targetId)
        {
            if (string.IsNullOrEmpty(targetId))
                return null;
            foreach (IconRecipe r in recipes)
                if (r != null && r.targetId == targetId)
                    return r;
            return null;
        }

        // Stores the recipe: replaces the one with the same targetId in place, else adds it at the end
        // (used by IconMakerWindow's Save and IconBatch's Make).
        public void Put(IconRecipe recipe)
        {
            if (recipe == null)
                return;
            IconRecipe old = Find(recipe.targetId);
            int at = old != null ? recipes.IndexOf(old) : -1;  // IndexOf(null) would overwrite a null slot
            if (at >= 0) recipes[at] = recipe; else recipes.Add(recipe);
        }

        // "<project folder>/Icons", the folder of the avatar's icons and their recipes.
        public static string IconsFolder(string projectFolder)
        {
            return string.IsNullOrEmpty(projectFolder) ? null : projectFolder.TrimEnd('/') + "/Icons";
        }

        // The recipes asset in "<project folder>/Icons"; made (with the folder) when create is true and it is missing.
        public static IconRecipes Load(string projectFolder, bool create)
        {
            string folder = IconsFolder(projectFolder);
            if (folder == null)
                return null;
            string path = folder + "/" + FileName;
            var asset = AssetDatabase.LoadAssetAtPath<IconRecipes>(path);
            if (asset != null || !create)
                return asset;
            if (!AssetDatabase.IsValidFolder(projectFolder.TrimEnd('/')))
                return null;
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(projectFolder.TrimEnd('/'), "Icons");
            asset = CreateInstance<IconRecipes>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}

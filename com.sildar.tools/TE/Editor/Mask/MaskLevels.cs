#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // The values of the Levels part of the Mask tab. Black / White are the input range, Mid the input value that becomes 50% (inside
    // that range), OutMin / OutMax the output range. R / G / B / A say which channels the levels change.
    [Serializable]
    internal sealed class MaskLevelsSettings
    {
        public float Black = 0f, Mid = 0.5f, White = 1f, OutMin = 0f, OutMax = 1f;
        public bool Invert;
        public bool R = true, G = true, B = true, A;

        internal bool IsIdentity { get { return Black == 0f && Mid == 0.5f && White == 1f && OutMin == 0f && OutMax == 1f && !Invert; } }

        internal void ResetValues()
        {
            Black = 0f; Mid = 0.5f; White = 1f; OutMin = 0f; OutMax = 1f; Invert = false;
        }

        internal MaskLevelsSettings Copy() { return (MaskLevelsSettings)MemberwiseClone(); }

        internal void CopyFrom(MaskLevelsSettings o)
        {
            Black = o.Black; Mid = o.Mid; White = o.White; OutMin = o.OutMin; OutMax = o.OutMax;
            Invert = o.Invert; R = o.R; G = o.G; B = o.B; A = o.A;
        }

        internal bool Hits(int channel) { return channel == 0 ? R : channel == 1 ? G : channel == 2 ? B : A; }
    }

    // What a baked file remembers in its importer userData: the original texture (GUID) and the values.
    [Serializable]
    internal sealed class MaskRecipe
    {
        public string Source;
        public MaskLevelsSettings Levels;
    }

    // Logic of the Mask tab, part 2 (no dialogs, no window state): levels on the channels of a picture, and bake it into a new file
    // that keeps its recipe, so "Replace this file" starts from the original and not from the baked file.
    internal static class MaskLevels
    {
        internal const string RecipePrefix = "te-mask-levels:";

        // 256 entries: input byte -> output byte. Order: input range (Black..White), midpoint curve, output range, invert.
        // White <= Black does not divide: everything from White up is 1, the rest 0.
        internal static byte[] BuildLut(MaskLevelsSettings s)
        {
            float black = Mathf.Clamp01(s.Black), white = Mathf.Clamp01(s.White);
            float mid = Mathf.Clamp(s.Mid, 0.001f, 0.999f);
            float gamma = Mathf.Log(0.5f) / Mathf.Log(mid); // mid 0.5 gives exactly 1: no curve
            var lut = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                float x = i / 255f;
                float t = white <= black ? (x >= white ? 1f : 0f) : Mathf.Clamp01((x - black) / (white - black));
                if (Mathf.Abs(gamma - 1f) > 1e-6f) t = Mathf.Pow(t, gamma);
                float o = s.OutMin + t * (s.OutMax - s.OutMin);
                if (s.Invert) o = 1f - o;
                lut[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(o * 255f), 0, 255);
            }
            return lut;
        }

        // A new picture: the ticked channels go through the levels, the others stay as they are.
        internal static MaskPixels Apply(MaskPixels source, MaskLevelsSettings s)
        {
            byte[] lut = BuildLut(s);
            var result = new MaskPixels { Width = source.Width, Height = source.Height, Data = new Color32[source.Data.Length] };
            for (int i = 0; i < source.Data.Length; i++)
            {
                Color32 c = source.Data[i];
                result.Data[i] = new Color32(s.R ? lut[c.r] : c.r, s.G ? lut[c.g] : c.g, s.B ? lut[c.b] : c.b, s.A ? lut[c.a] : c.a);
            }
            return result;
        }

        internal static string MakeUserData(string sourceGuid, MaskLevelsSettings s)
        {
            return RecipePrefix + JsonUtility.ToJson(new MaskRecipe { Source = sourceGuid, Levels = s });
        }

        // The recipe of a baked file, or null (not a baked file, or the userData is not ours / broken).
        internal static MaskRecipe ReadRecipe(Texture2D baked)
        {
            string path = baked == null ? null : AssetDatabase.GetAssetPath(baked);
            var importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null || importer.userData == null || !importer.userData.StartsWith(RecipePrefix, StringComparison.Ordinal)) return null;
            try
            {
                MaskRecipe recipe = JsonUtility.FromJson<MaskRecipe>(importer.userData.Substring(RecipePrefix.Length));
                return recipe != null && recipe.Levels != null && !string.IsNullOrEmpty(recipe.Source) ? recipe : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        // The original of a baked file; null when the GUID points to nothing any more.
        internal static Texture2D LoadOriginal(MaskRecipe recipe)
        {
            string path = AssetDatabase.GUIDToAssetPath(recipe.Source);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // The texture the levels are applied to: the original when the picked file is a baked one and its original is still there,
        // else the picked file itself.
        internal static Texture2D BaseOf(Texture2D picked)
        {
            MaskRecipe recipe = ReadRecipe(picked);
            Texture2D original = recipe == null ? null : LoadOriginal(recipe);
            return original != null ? original : picked;
        }

        // Bakes the levels into a NEW file (never overwrites). Returns the asset path.
        internal static string Bake(Texture2D picked, MaskLevelsSettings s, string folder, string name)
        {
            Texture2D baseTex = BaseOf(picked);
            MaskPixels pixels = Apply(MaskChannels.Read(baseTex), s);
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(baseTex));
            return MaskChannels.Save(pixels, folder, name, true, MakeUserData(guid, s));
        }

        // Bakes again into the SAME baked file, from the original. Nothing is written when the file has no recipe, the original is gone
        // or confirm (given the file path) says no. message tells what happened either way.
        internal static bool BakeAgain(Texture2D baked, MaskLevelsSettings s, Func<string, bool> confirm, out string message)
        {
            MaskRecipe recipe = ReadRecipe(baked);
            if (recipe == null) { message = "This texture was not made by Bake, so there is no original to start from."; return false; }
            Texture2D original = LoadOriginal(recipe);
            if (original == null) { message = "The original texture of this file is gone (it was moved to another project or deleted)."; return false; }
            string path = AssetDatabase.GetAssetPath(baked);
            if (confirm != null && !confirm(path)) { message = "Cancelled: " + path + " was not changed."; return false; }
            MaskPixels pixels = Apply(MaskChannels.Read(original), s);
            MaskChannels.WriteAt(pixels, path, true, MakeUserData(recipe.Source, s));
            message = path + " baked again from " + original.name + ".";
            return true;
        }
    }
}
#endif

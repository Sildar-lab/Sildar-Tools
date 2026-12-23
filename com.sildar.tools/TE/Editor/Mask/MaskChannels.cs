#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Which channel of a source texture feeds an output channel. Max = the largest of R, G and B. None = nothing (0, alpha 255).
    internal enum MaskChannel { R, G, B, A, Max, None }

    // One row of the packing table: the texture, the channel taken from it and an invert switch.
    internal sealed class MaskRoute
    {
        internal Texture2D Texture;
        internal MaskChannel From = MaskChannel.R;
        internal bool Invert;
    }

    // Raw 8-bit pixels (bottom row first, like Unity), width x height.
    internal sealed class MaskPixels
    {
        internal int Width, Height;
        internal Color32[] Data;
    }

    // Logic of the Mask tab, part 1 (no dialogs, no window state): read a texture without touching it, split it into grayscale
    // channels, route / pack channels of several textures into one RGBA picture, and save a mask PNG as a new asset.
    internal static class MaskChannels
    {
        // Reads the raw values (what the file holds) through a temporary RenderTexture: the source texture and its import
        // settings are never changed. maxSize > 0 scales the picture down (thumbnails). The render texture is sRGB when the
        // texture is, so a Blit does not decode the colors.
        internal static MaskPixels Read(Texture2D tex, int maxSize = 0)
        {
            bool srgb = IsSrgb(tex);
            Texture2D fromFile = ReadFromFile && CanReadFile(tex) ? LoadFileCopy(tex, srgb) : null;
            try { return ReadTexture(fromFile != null ? fromFile : tex, srgb, maxSize); }
            finally { if (fromFile != null) UnityEngine.Object.DestroyImmediate(fromFile); }
        }

        // True: Read takes the pixels from the image file (PNG / JPG) instead of the imported GPU texture, so compression and
        // the normal map swizzle do not change the values. The importer and the .meta are never touched. Kept for the session.
        internal static bool ReadFromFile;

        // Compressed or normal-map import: the imported texture is not what the file holds. Null when it is fine.
        internal static string ImportChangesValues(Texture2D tex)
        {
            string path = AssetDatabase.GetAssetPath(tex);
            var importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return null;
            if (importer.textureType == TextureImporterType.NormalMap) return tex.name + " is a normal map: the import swizzles its channels.";
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) return tex.name + " is imported compressed: its values are approximate.";
            return null;
        }

        // The texture is a PNG / JPG asset file that can be read directly.
        internal static bool CanReadFile(Texture2D tex)
        {
            string path = AssetDatabase.GetAssetPath(tex);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg";
        }

        private static Texture2D LoadFileCopy(Texture2D tex, bool srgb)
        {
            var copy = new Texture2D(2, 2, TextureFormat.RGBA32, false, !srgb) { hideFlags = HideFlags.HideAndDontSave };
            if (copy.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(tex)), false)) return copy;
            UnityEngine.Object.DestroyImmediate(copy);
            return null;
        }

        private static MaskPixels ReadTexture(Texture2D tex, bool srgb, int maxSize)
        {
            int w = tex.width, h = tex.height;
            if (maxSize > 0 && Mathf.Max(w, h) > maxSize)
            {
                float k = maxSize / (float)Mathf.Max(w, h);
                w = Mathf.Max(1, Mathf.RoundToInt(w * k));
                h = Mathf.Max(1, Mathf.RoundToInt(h * k));
            }
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32,
                srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false, !srgb) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                return new MaskPixels { Width = w, Height = h, Data = copy.GetPixels32() };
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        private static bool IsSrgb(Texture2D tex)
        {
            string path = AssetDatabase.GetAssetPath(tex);
            var importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;
            return importer == null || importer.sRGBTexture;
        }

        // The picture Unity imported is smaller than the file (Max Size of the import): a split or pack then gives less detail.
        internal static bool ImportSmallerThanFile(Texture2D tex, out int fileWidth, out int fileHeight)
        {
            fileWidth = tex.width; fileHeight = tex.height;
            string path = AssetDatabase.GetAssetPath(tex);
            var importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return false;
            MethodInfo method = typeof(TextureImporter).GetMethod("GetSourceTextureWidthAndHeight",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { typeof(int).MakeByRefType(), typeof(int).MakeByRefType() }, null);
            if (method == null) return false;
            var args = new object[] { 0, 0 };
            method.Invoke(importer, args);
            fileWidth = (int)args[0]; fileHeight = (int)args[1];
            return fileWidth > tex.width || fileHeight > tex.height;
        }

        internal static byte Pick(Color32 c, MaskChannel channel)
        {
            switch (channel)
            {
                case MaskChannel.R: return c.r;
                case MaskChannel.G: return c.g;
                case MaskChannel.B: return c.b;
                case MaskChannel.A: return c.a;
                case MaskChannel.Max: return (byte)Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                default: return 0;
            }
        }

        // One channel as a grayscale picture (R = G = B, alpha 255).
        internal static MaskPixels Split(MaskPixels source, MaskChannel channel, bool invert)
        {
            var result = new MaskPixels { Width = source.Width, Height = source.Height, Data = new Color32[source.Data.Length] };
            for (int i = 0; i < source.Data.Length; i++)
            {
                byte v = Pick(source.Data[i], channel);
                if (invert) v = (byte)(255 - v);
                result.Data[i] = new Color32(v, v, v, 255);
            }
            return result;
        }

        // Packs four routes (output R, G, B, A) into one picture. The size is the largest used texture; a smaller one is
        // sampled with the nearest pixel. An output channel without a texture (or From = None) is 0, alpha is 255.
        // maxSize > 0 reads every texture scaled down (preview); problem is set (and null returned) when nothing is routed.
        internal static MaskPixels Pack(MaskRoute[] routes, int maxSize, out string problem)
        {
            problem = null;
            var read = new Dictionary<Texture2D, MaskPixels>();
            int width = 0, height = 0;
            foreach (MaskRoute route in routes)
            {
                if (route.Texture == null || route.From == MaskChannel.None) continue;
                if (!read.ContainsKey(route.Texture)) read[route.Texture] = Read(route.Texture, maxSize);
                MaskPixels p = read[route.Texture];
                width = Mathf.Max(width, p.Width); height = Mathf.Max(height, p.Height);
            }
            if (width == 0)
            {
                problem = "Pick a texture and a channel for at least one output channel.";
                return null;
            }
            var result = new MaskPixels { Width = width, Height = height, Data = new Color32[width * height] };
            var value = new byte[4];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        MaskRoute route = routes[k];
                        if (route.Texture == null || route.From == MaskChannel.None) { value[k] = (byte)(k == 3 ? 255 : 0); continue; }
                        MaskPixels p = read[route.Texture];
                        // Nearest pixel from the centre of the output pixel (not its left / bottom edge).
                        int sx = Mathf.Min(p.Width - 1, (2 * x + 1) * p.Width / (2 * width));
                        int sy = Mathf.Min(p.Height - 1, (2 * y + 1) * p.Height / (2 * height));
                        byte v = Pick(p.Data[sy * p.Width + sx], route.From);
                        value[k] = route.Invert ? (byte)(255 - v) : v;
                    }
                    result.Data[y * width + x] = new Color32(value[0], value[1], value[2], value[3]);
                }
            }
            return result;
        }

        // The folder a result goes to: the chosen folder, else the folder of the texture. Null with a reason when it is not
        // inside Assets (a package folder is read-only).
        internal static string ResolveFolder(string chosenFolder, Texture2D near, out string problem)
        {
            problem = null;
            string folder = chosenFolder;
            if (string.IsNullOrEmpty(folder) && near != null)
            {
                string path = AssetDatabase.GetAssetPath(near);
                folder = string.IsNullOrEmpty(path) ? "" : Path.GetDirectoryName(path).Replace('\\', '/');
            }
            // A folder made outside Unity (Explorer) is on the disk before the AssetDatabase knows it: import it first.
            if (!string.IsNullOrEmpty(folder) && !AssetDatabase.IsValidFolder(folder) && (folder == "Assets" || folder.StartsWith("Assets/")) && Directory.Exists(folder))
                AssetDatabase.Refresh();
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder) || (folder != "Assets" && !folder.StartsWith("Assets/")))
            {
                problem = "Pick an output folder inside Assets.";
                return null;
            }
            return folder;
        }

        // A file name from what the user typed: trimmed, without a ".png" ending, the fallback when it is blank, and no character
        // that could leave the folder ("/" or ":" become "_").
        internal static string CleanFileName(string typed, string fallback)
        {
            string name = (typed ?? "").Trim();
            if (name.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4).Trim();
            if (name.Length == 0 || name.Trim('.').Length == 0) name = fallback;   // blank or only dots
            return string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
        }

        // Saves a PNG as a NEW asset (a name that exists gets a number, nothing is overwritten) and sets the import for a mask:
        // linear, uncompressed, streaming mip-maps, Bilinear, Clamp, Max Size at least the picture size. Returns the asset path.
        // userData (optional) is stored in the importer: the Levels recipe of a baked file.
        internal static string Save(MaskPixels pixels, string folder, string name, bool hasAlpha, string userData = null)
        {
            name = CleanFileName(name, "mask");
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".png");
            WriteAt(pixels, path, hasAlpha, userData);
            return path;
        }

        // Writes the PNG at this exact path (a file that is there is replaced, its GUID stays) and sets the mask import.
        internal static void WriteAt(MaskPixels pixels, string path, bool hasAlpha, string userData)
        {
            // A file that is already there (Replace this file) keeps the import settings the user gave it: only the recipe and a Max Size
            // that is too small for the new picture change, and Streaming Mipmaps goes on when it has mip-maps (the VRChat SDK shows an error
            // without it). A new file gets the mask import below.
            bool madeHere = !File.Exists(path); // only a file this call creates is removed on a failure
            var existing = File.Exists(path) ? AssetImporter.GetAtPath(path) as TextureImporter : null;
            var tex = new Texture2D(pixels.Width, pixels.Height, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                tex.SetPixels32(pixels.Data);
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
            int needed = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(pixels.Width, pixels.Height)), 32, 16384);
            if (existing != null)
            {
                if (userData != null) existing.userData = userData;
                if (existing.maxTextureSize < needed) existing.maxTextureSize = needed;
                if (existing.mipmapEnabled) existing.streamingMipmaps = true;
                existing.SaveAndReimport(); // one import: the new pixels and the recipe
                return;
            }
            // A new file is first imported with the defaults (sRGB, compressed). If the mask settings below fail, that file would stay
            // and look like a mask but read wrong, so a file made here is removed again and the error goes on (review #16).
            bool done = false;
            try
            {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("The saved file is not imported as a texture: " + path);
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.alphaSource = hasAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                importer.alphaIsTransparency = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = true;
                importer.streamingMipmaps = true; // the VRChat SDK shows an error for mip-maps without it
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.npotScale = TextureImporterNPOTScale.None;
                if (userData != null) importer.userData = userData;
                importer.maxTextureSize = needed;
                importer.SaveAndReimport();
            }
            done = true;
            }
            finally
            {
                if (!done && madeHere) AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
#endif

using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker saver: writes a finished picture as a PNG into "<project folder>/Icons" and imports it as a VRChat menu
    // icon (alpha, no mipmaps, max 256, compressed). It only ever writes the maker's own files: a recipe that already
    // saved a PNG overwrites that one (IconFiles.Save also hands it the leftover PNG of a card that is gone); anything
    // else gets a free name ("Jacket.png", "Jacket 2.png", ...), so another toggle's icon, or the creator's own icon
    // file, is never overwritten.
    internal static class IconSaver
    {
        // File name without extension or folder: characters a file name can not hold become "_"; empty becomes "Icon".
        public static string SafeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Icon";
            var sb = new StringBuilder();
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in name.Trim())
                sb.Append(System.Array.IndexOf(bad, c) >= 0 ? '_' : c);
            return sb.ToString().Trim('.', ' ').Length == 0 ? "Icon" : sb.ToString().Trim('.', ' ');
        }

        // First free "<folder>/<name>.png", "<folder>/<name> 2.png", ... (folder is an asset path).
        public static string UniquePath(string folder, string name)
        {
            string safe = SafeName(name);
            string path = folder + "/" + safe + ".png";
            for (int n = 2; File.Exists(Path.GetFullPath(path)); n++)
                path = folder + "/" + safe + " " + n + ".png";
            return path;
        }

        // Saves the picture. `own` is the PNG this toggle's recipe saved before (null the first time): it is overwritten
        // in place if it lives in `folder`. Returns the imported texture, or null when the folder or picture is missing.
        public static Texture2D Save(string folder, string name, Color32[] pixels, int size, Texture2D own)
        {
            if (pixels == null || pixels.Length != size * size || string.IsNullOrEmpty(folder)) return null;
            if (!EnsureFolder(folder)) return null;
            string path = null;
            if (own != null)
            {
                string ownPath = AssetDatabase.GetAssetPath(own);
                if (!string.IsNullOrEmpty(ownPath) && ownPath.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)
                    && Path.GetDirectoryName(ownPath).Replace('\\', '/') == folder.TrimEnd('/'))
                    path = ownPath;
            }
            if (path == null) path = UniquePath(folder.TrimEnd('/'), name);
            File.WriteAllBytes(Path.GetFullPath(path), ToPng(pixels, size));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.maxTextureSize = 256;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.isReadable = false;
                importer.textureCompression = TextureImporterCompression.Compressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        public static byte[] ToPng(Color32[] pixels, int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            return png;
        }

        // Makes the folder and its parents under Assets when missing.
        static bool EnsureFolder(string folder)
        {
            folder = folder.TrimEnd('/');
            if (AssetDatabase.IsValidFolder(folder)) return true;
            if (!folder.StartsWith("Assets")) return false;
            string parent = "Assets";
            foreach (string part in folder.Substring("Assets".Length).Split(new[] { '/' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                string next = parent + "/" + part;
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(parent, part);
                parent = next;
            }
            return AssetDatabase.IsValidFolder(folder);
        }
    }
}

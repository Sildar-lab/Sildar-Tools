#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // What a mask made by the card Mask from Mesh remembers in its importer userData (plan te-mask-remake): every value of the card, the
    // picked vertices and the painted pixels, so the same file can be drawn again. Pure: no window state, no dialogs. The choices of the
    // dropdowns are kept as names, not numbers, so a new entry later does not shift the meaning of an old file.
    [Serializable]
    internal sealed class MaskMeshRecipe
    {
        internal const string Prefix = "te-mask-mesh:";
        internal const int CurrentVersion = 1;
        internal const int MaxHandWork = 500 * 1024;     // characters of Vertices + Pixels; more is left out of the file
        private const string PixelId = "mask";           // the fixed id for MaskPaintLayer.ToSession: the file itself says which mesh it is

        [Serializable]
        internal sealed class Bone
        {
            public string Path = "";                      // below the avatar
            public int Index;                             // in the renderer's bone list
        }

        public int Version = CurrentVersion;

        // Mesh block. The ids are GlobalObjectIds, "" when the object has no lasting one (a scene that was never saved).
        public string AvatarId = "", AvatarName = "";
        public string RendererId = "", RendererPath = "", RendererName = "";
        public string MeshId = "", MeshName = "";
        public int VertexCount;
        public string TriangleHash = "";
        public List<int> Materials = new List<int>();     // the ticked submesh numbers
        public int Uv;

        // White where block: the source and the values of every source.
        public string Source = "";
        public List<Bone> Bones = new List<Bone>();
        public bool IncludeChildren;
        public string BlendShape = "";
        public int ShapeThreshold;
        public string OtherId = "", OtherPath = "", OtherName = "";
        public float DistanceCm;
        public string Falloff = "";
        public string Axis = "", AxisSpace = "", AxisFalloff = "";
        public float AxisFromCm, AxisToCm;
        public string CurveKind = "";
        public float CurveStrength;

        // Shape and Save blocks.
        public string Edge = "";
        public int Blur, Soften;
        public bool Invert;
        public string Facing = "";
        public int FacingWhite, FacingBlack;
        public int Resolution, Padding;                   // pixels

        // Hand work, packed ("" = none).
        public string Vertices = "", Pixels = "";
        public bool VerticesLeftOut, PixelsLeftOut;       // the picture was made with them, but together they were over MaxHandWork
        internal bool HandWorkLeftOut { get { return VerticesLeftOut || PixelsLeftOut; } }

        // What the picture was made with, kept in the file or not.
        internal bool MadeWithVertices { get { return Vertices.Length > 0 || VerticesLeftOut; } }
        internal bool MadeWithPixels { get { return Pixels.Length > 0 || PixelsLeftOut; } }

        // ---- The mark in the file ----

        internal string ToUserData() { return Prefix + JsonUtility.ToJson(this); }

        // Null for text that is not ours or can not be read.
        internal static MaskMeshRecipe Parse(string userData)
        {
            if (string.IsNullOrEmpty(userData) || !userData.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            try
            {
                MaskMeshRecipe recipe = JsonUtility.FromJson<MaskMeshRecipe>(userData.Substring(Prefix.Length));
                return recipe != null && recipe.Version > 0 && !string.IsNullOrEmpty(recipe.Source) ? recipe : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        // The recipe of a mask, or null: no mark, a mark that can not be read, or not a PNG inside Assets.
        internal static MaskMeshRecipe Read(Texture2D mask)
        {
            string path = mask == null ? "" : AssetDatabase.GetAssetPath(mask);
            if (!InAssets(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            return importer == null ? null : Parse(importer.userData);
        }

        internal static bool InAssets(string path) { return !string.IsNullOrEmpty(path) && path.StartsWith("Assets/", StringComparison.Ordinal); }

        // Written by a later version: it may hold settings this one does not know, so it is neither loaded nor replaced.
        internal bool Newer { get { return Version > CurrentVersion; } }

        // ---- Which mesh ----

        // The GlobalObjectId, or "" when it would not find the object again (nothing saved: all zeros where the asset or scene id is).
        internal static string StableId(UnityEngine.Object o)
        {
            string id = TextureExtractorWindow.IdOf(o);
            return id.Contains("-00000000000000000000000000000000-") ? "" : id;
        }

        internal void SetMesh(Mesh mesh)
        {
            MeshId = StableId(mesh);
            MeshName = mesh.name;
            VertexCount = mesh.vertexCount;
            TriangleHash = HashTriangles(mesh);
        }

        // The same mesh asset, also when it was changed since; or a copy of it (same name, vertices and triangles, for example in another project).
        internal bool SameMesh(MaskMeshRecipe other)
        {
            if (MeshId.Length > 0 && MeshId == other.MeshId) return true;
            return MeshName == other.MeshName && VertexCount == other.VertexCount && TriangleHash == other.TriangleHash;
        }

        // The renderer of the recipe below this avatar, or null: the object itself, else the same path with the same mesh, else the same mesh
        // (the renderer was renamed or moved), else the same path (the mesh was swapped, or it is another avatar).
        internal Renderer FindRenderer(GameObject avatar)
        {
            var all = new List<Renderer>();
            foreach (Renderer r in avatar.GetComponentsInChildren<Renderer>(true))
                if (r is SkinnedMeshRenderer || r is MeshRenderer) all.Add(r);
            Renderer own = TextureExtractorWindow.FromId<Renderer>(RendererId);
            if (own != null && all.Contains(own)) return own;
            List<Renderer> atPath = all.FindAll(r => AnimationUtility.CalculateTransformPath(r.transform, avatar.transform) == RendererPath);
            return atPath.Find(HasMesh) ?? all.Find(HasMesh) ?? (atPath.Count > 0 ? atPath[0] : null);
        }

        private bool HasMesh(Renderer r)
        {
            Mesh mesh = TextureExtractorWindow.MaskSourceMesh(r);
            return mesh != null && (MeshId.Length > 0 ? StableId(mesh) == MeshId : mesh.name == MeshName && mesh.vertexCount == VertexCount);
        }

        // How a question names the mesh.
        internal string MeshText()
        {
            return RendererName + " (mesh " + MeshName + ", avatar " + AvatarName + ")";
        }

        // A hash of the triangles of all submeshes: another vertex order gives another hash.
        internal static string HashTriangles(Mesh mesh)
        {
            var all = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++) all.Add(s);
            int[] triangles = MaskWeightSource.Triangles(mesh, all);
            var bytes = new byte[triangles.Length * 4];
            Buffer.BlockCopy(triangles, 0, bytes, 0, bytes.Length);
            return HashBytes(bytes);
        }

        internal static string HashBytes(byte[] bytes)
        {
            using (MD5 md5 = MD5.Create()) return BitConverter.ToString(md5.ComputeHash(bytes)).Replace("-", "");
        }

        // ---- Hand work ----

        // Packs the picked vertices and the painted pixels (null = none). Returns the size in characters; over the limit nothing is kept.
        internal int SetHandWork(Dictionary<int, float> vertices, byte[] pixels, int limit = MaxHandWork)
        {
            Vertices = PackVertices(vertices);
            Pixels = MaskPaintLayer.ToSession(PixelId, Uv, pixels);
            int size = Vertices.Length + Pixels.Length;
            VerticesLeftOut = size > limit && Vertices.Length > 0;
            PixelsLeftOut = size > limit && Pixels.Length > 0;
            if (size > limit) { Vertices = ""; Pixels = ""; }
            return size;
        }

        // The kept vertices for this mesh (empty = none). They are numbers, so on a mesh with another vertex count they mean nothing and are left
        // out; the same count with other triangles is loaded, but has to be checked. note = the sentence about it ("" = all fine).
        internal Dictionary<int, float> VerticesFor(Mesh mesh, out string note)
        {
            note = "";
            var none = new Dictionary<int, float>();
            if (Vertices.Length == 0) return none;
            if (mesh.vertexCount != VertexCount)
            {
                note = "The mesh changed (it had " + VertexCount + " vertices, now " + mesh.vertexCount + "), so the picked vertices were left out.";
                return none;
            }
            Dictionary<int, float> kept = UnpackVertices(Vertices);
            if (kept == null) { note = "The picked vertices in the file can not be read."; return none; }
            var result = new Dictionary<int, float>();
            foreach (KeyValuePair<int, float> pair in kept) if (pair.Key >= 0 && pair.Key < VertexCount) result[pair.Key] = pair.Value;
            if (HashTriangles(mesh) != TriangleHash) note = "The mesh changed since the mask was made: check the picked vertices.";
            return result;
        }

        // "picked vertices", "painted pixels", both, or "" for none.
        internal static string HandWorkText(bool vertices, bool pixels)
        {
            return vertices && pixels ? "picked vertices and painted pixels" : vertices ? "picked vertices" : pixels ? "painted pixels" : "";
        }

        // The painted pixels, or null (none, or they can not be read).
        internal byte[] UnpackPixels()
        {
            byte[] data;
            return MaskPaintLayer.TryFromSession(Pixels, PixelId, Uv, out data) ? data : null;
        }

        // Vertex numbers and exact amounts as deflated base64. The numbers are kept as steps to the next one and the four bytes of the
        // amounts in four separate runs: both pack much smaller that way.
        internal static string PackVertices(Dictionary<int, float> amounts)
        {
            if (amounts == null || amounts.Count == 0) return "";
            var numbers = new List<int>(amounts.Keys);
            numbers.Sort();
            int n = numbers.Count;
            var values = new float[n];
            for (int i = 0; i < n; i++) values[i] = amounts[numbers[i]];
            var raw = new byte[n * 4];
            Buffer.BlockCopy(values, 0, raw, 0, raw.Length);
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(new DeflateStream(stream, System.IO.Compression.CompressionLevel.Optimal, true)))
                {
                    var plain = new MemoryStream();
                    var ints = new BinaryWriter(plain);
                    ints.Write(n);
                    for (int i = 0; i < n; i++) ints.Write(numbers[i] - (i > 0 ? numbers[i - 1] : 0));
                    for (int b = 0; b < 4; b++)
                        for (int i = 0; i < n; i++) ints.Write(raw[i * 4 + b]);
                    ints.Flush();
                    writer.Write(plain.ToArray());
                }
                return Convert.ToBase64String(stream.ToArray());
            }
        }

        // The packed vertices again (empty for ""); null when the text can not be read.
        internal static Dictionary<int, float> UnpackVertices(string text)
        {
            var result = new Dictionary<int, float>();
            if (string.IsNullOrEmpty(text)) return result;
            try
            {
                var plain = new MemoryStream();
                using (var zip = new DeflateStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress)) zip.CopyTo(plain);
                plain.Position = 0;
                var reader = new BinaryReader(plain);
                int n = reader.ReadInt32();
                if (n < 0 || plain.Length != 4L + n * 8L) return null;
                var numbers = new int[n];
                for (int i = 0; i < n; i++) numbers[i] = reader.ReadInt32() + (i > 0 ? numbers[i - 1] : 0);
                var raw = new byte[n * 4];
                for (int b = 0; b < 4; b++)
                    for (int i = 0; i < n; i++) raw[i * 4 + b] = reader.ReadByte();
                var values = new float[n];
                Buffer.BlockCopy(raw, 0, values, 0, raw.Length);
                for (int i = 0; i < n; i++) result[numbers[i]] = values[i];
                return result;
            }
            catch (Exception ex) when (ex is FormatException || ex is IOException || ex is InvalidDataException)
            {
                return null;
            }
        }

        // ---- Replace ----

        // The question before a file is replaced, or null when none is needed: the first time for this file while the window is open, a file
        // that changed on the disk since our last write, another mesh than the file was made from, or hand work in the picture that the card does
        // not have (missing = its HandWorkText, "" = none). (A function so a test can reach the text.)
        internal static string ReplaceQuestion(string path, MaskMeshRecipe old, MaskMeshRecipe now, bool firstTime, bool changedOnDisk, string missing = "")
        {
            bool otherMesh = !old.SameMesh(now);
            if (!firstTime && !changedOnDisk && !otherMesh && missing.Length == 0) return null;
            var text = new StringBuilder("Replace " + path + " with a mask made from the settings in the card?");
            if (otherMesh) text.Append("\n\nThe file was made from " + old.MeshText() + ". The card now shows " + now.MeshText() + ".");
            if (changedOnDisk) text.Append("\n\nThe file was changed outside this card since it was last written. Those changes are lost.");
            if (missing.Length > 0) text.Append("\n\nThe mask was made with " + missing + " that the card does not have. They will be gone from the picture.");
            return text.Append("\n\nThis cannot be undone.").ToString();
        }

        // Why this file can not be written (null = it can): locked by another program, or read-only. The .meta is checked too, so a picture is
        // never replaced without its settings.
        internal static string WriteProblem(string path)
        {
            foreach (string file in new[] { path, path + ".meta" })
            {
                try
                {
                    using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    return file + " can not be written (read-only, or open in another program). Nothing was changed.";
                }
            }
            return null;
        }
    }
}
#endif

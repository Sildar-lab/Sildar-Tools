using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // The shapes file of the Shapes tab, for its Save and Load buttons: JSON text with the weight of every listed blendshape, per mesh path below
    // the avatar root. Matching never uses indices: mesh path + shape name, and when no mesh has the path, the one mesh with the same
    // object name. "vrc." viseme shapes are never saved and never loaded. No UI here; ComponentTweakWindowShapesFile.cs shows it.
    [Serializable]
    internal sealed class ShapesFileShape
    {
        public string name;
        public float weight;
    }

    [Serializable]
    internal sealed class ShapesFileMesh
    {
        public string path;     // object path below the avatar root ("" = the root)
        public List<ShapesFileShape> shapes = new List<ShapesFileShape>();
    }

    [Serializable]
    internal sealed class ShapesFileData
    {
        public string format = ShapesFile.FormatName;
        public int version = 1;
        public string avatar;   // the avatar's name when it was saved (information only)
        public List<ShapesFileMesh> meshes = new List<ShapesFileMesh>();
    }

    // What a file would change on an avatar: the rows of the "now -> after" list and the "not found" list.
    internal sealed class ShapesLoad
    {
        public GameObject avatar;
        public string fileName;
        public readonly List<CopyBlendEntry> entries = new List<CopyBlendEntry>();      // shapes whose weight differs (source = null: the weight is `to`)
        public readonly List<string> notFound = new List<string>();                     // meshes / shapes of the file the avatar has no partner for
        public readonly List<string> byName = new List<string>();                       // file mesh paths matched by the mesh name only
        public readonly Dictionary<string, float> baseline = new Dictionary<string, float>();   // ShapeFacts.Key -> the file's weight (every matched shape)
        public int same;                                                                // matched shapes that already have the file's weight
    }

    internal static class ShapesFile
    {
        internal const string FormatName = "sildar-shapes";

        // Every listed shape of every mesh of the avatar, in the Shapes tab's order.
        internal static ShapesFileData Capture(GameObject avatar)
        {
            var data = new ShapesFileData { avatar = avatar != null ? avatar.name : "" };
            foreach (ShapeMesh m in ShapeList.Build(avatar))
            {
                var fm = new ShapesFileMesh { path = m.path };
                foreach (ShapeGroup g in m.groups)
                    foreach (int i in g.indices)
                        fm.shapes.Add(new ShapesFileShape { name = m.renderer.sharedMesh.GetBlendShapeName(i), weight = m.renderer.GetBlendShapeWeight(i) });
                data.meshes.Add(fm);
            }
            return data;
        }

        internal static string ToJson(ShapesFileData data)
        {
            return JsonUtility.ToJson(data, true);
        }

        // Text -> data, or null with the reason in error.
        internal static ShapesFileData Parse(string json, out string error)
        {
            error = null;
            ShapesFileData data = null;
            try
            {
                data = string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<ShapesFileData>(json);
            }
            catch (Exception)
            {
                data = null;
            }
            if (data == null || data.format != FormatName || data.meshes == null)
            {
                error = "This is not a shapes file (the format must be \"" + FormatName + "\").";
                return null;
            }
            return data;
        }

        internal static void Write(string path, ShapesFileData data)
        {
            File.WriteAllText(path, ToJson(data));
        }

        internal static ShapesFileData Read(string path, out string error)
        {
            try
            {
                return Parse(File.ReadAllText(path), out error);
            }
            catch (Exception e)
            {
                error = "Could not read the file: " + e.Message;
                return null;
            }
        }

        // ShapeFacts.Key -> weight of every shape of a captured file (the "Changed since load" baseline after a Save).
        internal static Dictionary<string, float> BaselineOf(ShapesFileData data)
        {
            var baseline = new Dictionary<string, float>();
            foreach (ShapesFileMesh m in data.meshes)
                foreach (ShapesFileShape s in m.shapes)
                    baseline[ShapeFacts.Key(m.path, s.name)] = s.weight;
            return baseline;
        }

        private static string LastName(string path)
        {
            string p = path ?? "";
            return p.Substring(p.LastIndexOf('/') + 1);
        }

        // What the file would change on the avatar. Matches by mesh path + shape name; a mesh whose path is missing falls back to the one
        // mesh with the same object name (two of them: not found). Never changes anything.
        internal static ShapesLoad Plan(ShapesFileData data, GameObject avatar, string fileName)
        {
            var load = new ShapesLoad { avatar = avatar, fileName = fileName };
            if (data == null || avatar == null)
                return load;
            List<ShapeMesh> meshes = ShapeList.Build(avatar);
            var taken = new HashSet<string>();
            foreach (ShapesFileMesh fm in data.meshes)
            {
                if (fm == null)
                    continue;
                string filePath = fm.path ?? "";
                List<ShapesFileShape> shapes = (fm.shapes ?? new List<ShapesFileShape>()).Where(s => s != null && ShapeList.IsListed(s.name)).ToList();
                ShapeMesh m = meshes.Find(x => x.path == filePath);
                if (m == null)
                {
                    // never a mesh a file entry already took (by path or by name)
                    List<ShapeMesh> same = meshes.FindAll(x => LastName(x.path) == LastName(filePath) && !taken.Contains(x.path)
                        && !data.meshes.Any(o => o != null && o != fm && (o.path ?? "") == x.path));
                    if (same.Count == 1)
                    {
                        m = same[0];
                        load.byName.Add(filePath + " -> " + m.path);
                    }
                }
                if (m != null)
                    taken.Add(m.path);
                if (m == null)
                {
                    if (shapes.Count > 0)
                        load.notFound.Add((filePath.Length > 0 ? filePath : "(root)") + ": mesh not found (" + shapes.Count + (shapes.Count == 1 ? " shape)" : " shapes)"));
                    continue;
                }
                foreach (ShapesFileShape s in shapes)
                {
                    int i = m.renderer.sharedMesh.GetBlendShapeIndex(s.name);
                    if (i < 0 || float.IsNaN(s.weight) || float.IsInfinity(s.weight))
                    {
                        load.notFound.Add(m.path + " / " + s.name + (i < 0 ? ": shape not found" : ": not a number"));
                        continue;
                    }
                    float from = m.renderer.GetBlendShapeWeight(i);
                    load.baseline[ShapeFacts.Key(m.path, s.name)] = s.weight;
                    if (Mathf.Abs(s.weight - from) > CopyBlendShapes.WeightEps)
                        load.entries.Add(new CopyBlendEntry { path = m.path, shape = s.name, target = m.renderer, from = from, to = s.weight });
                    else
                        load.same++;
                }
            }
            return load;
        }

        // Sets the ticked entries (not in skip, CopyBlendEntry.Key) in one Undo step. Returns how many weights changed.
        internal static int Apply(ShapesLoad load, HashSet<string> skip)
        {
            if (load == null)
                return 0;
            var picked = load.entries.FindAll(c => skip == null || !skip.Contains(c.Key));
            if (picked.Count == 0)
                return 0;
            Undo.IncrementCurrentGroup();   // a slider edit of the same frame stays its own step
            Undo.SetCurrentGroupName("Load blendshapes");
            int group = Undo.GetCurrentGroup();
            var result = new CopyResult();
            CopyBlendShapes.ApplyEntries(picked, "Load blendshapes", result);
            Undo.CollapseUndoOperations(group);
            return result.blendShapes;
        }
    }
}

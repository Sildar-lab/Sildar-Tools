using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // The transforms file of the Shapes tab's Transform view, for its Save and Load buttons: JSON text with the local position, rotation and
    // scale (and the Modular Avatar Scale Adjuster scale) of every changed bone, per bone path below the avatar root. Matching: the path,
    // and when no bone has it, the one bone of the avatar's armature with the same name. No UI here.
    [Serializable]
    internal sealed class TransformsFileBone
    {
        public string path;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public Vector3 euler;           // rotation as angles, for people reading the file (never read back)
        public Vector3 scale = Vector3.one;
        public bool hasMaScale;
        public Vector3 maScale = Vector3.one;
    }

    [Serializable]
    internal sealed class TransformsFileData
    {
        public string format = TransformsFile.FormatName;
        public int version = 1;
        public string avatar;           // the avatar's name when it was saved (information only)
        public List<TransformsFileBone> bones = new List<TransformsFileBone>();
    }

    // One bone a file would change: what it has now and what the file says, and which kinds differ.
    internal sealed class TransformsEntry
    {
        public string path;             // the avatar's bone path
        public string filePath;         // the path in the file
        public Transform bone;
        public string group;
        public Vector3 fromPos, toPos, fromScale, toScale, fromMa, toMa;
        public Quaternion fromRot, toRot;
        public bool posDiff, rotDiff, scaleDiff, maDiff;
    }

    internal sealed class TransformsLoad
    {
        public GameObject avatar;
        public string fileName;
        public readonly List<TransformsEntry> entries = new List<TransformsEntry>();    // bones with at least one differing value
        public readonly List<string> notFound = new List<string>();                     // file bones the avatar has no partner for
        public readonly List<string> byName = new List<string>();                       // file paths matched by the bone name only
        public int same;                                                                // matched bones that already have the file's values
    }

    internal static class TransformsFile
    {
        internal const string FormatName = "sildar-transforms";
        internal const string KindPosition = "position", KindRotation = "rotation", KindScale = "scale", KindMa = "ma";

        // Key of a whole bone / of one value kind of a bone, for the skip set of Apply.
        internal static string Key(string path) { return path ?? ""; }
        internal static string Key(string path, string kind) { return (path ?? "") + "#" + kind; }

        // Every changed bone of the avatar (BoneTransforms.List), in hierarchy order.
        internal static TransformsFileData Capture(GameObject avatar)
        {
            var data = new TransformsFileData { avatar = avatar != null ? avatar.name : "" };
            foreach (BoneEntry e in BoneTransforms.List(avatar, false))
                data.bones.Add(new TransformsFileBone
                {
                    path = e.path, position = e.pos, rotation = e.rot, euler = e.rot.eulerAngles, scale = e.scale,
                    hasMaScale = e.hasMa, maScale = e.maScale
                });
            return data;
        }

        internal static string ToJson(TransformsFileData data)
        {
            return JsonUtility.ToJson(data, true);
        }

        // Text -> data, or null with the reason in error.
        internal static TransformsFileData Parse(string json, out string error)
        {
            error = null;
            TransformsFileData data = null;
            try
            {
                data = string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<TransformsFileData>(json);
            }
            catch (Exception)
            {
                data = null;
            }
            if (data == null || data.format != FormatName || data.bones == null)
            {
                error = "This is not a transforms file (the format must be \"" + FormatName + "\").";
                return null;
            }
            return data;
        }

        internal static void Write(string path, TransformsFileData data)
        {
            File.WriteAllText(path, ToJson(data));
        }

        internal static TransformsFileData Read(string path, out string error)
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

        private static string LastName(string path)
        {
            string p = path ?? "";
            return p.Substring(p.LastIndexOf('/') + 1);
        }

        private static bool Finite(Vector3 v)
        {
            return !(float.IsNaN(v.x + v.y + v.z) || float.IsInfinity(v.x + v.y + v.z));
        }

        private static bool Finite(Quaternion q)
        {
            float s = q.x + q.y + q.z + q.w;
            return !(float.IsNaN(s) || float.IsInfinity(s)) && (q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w) > 1e-6f;
        }

        // What the file would change on the avatar. Matches by bone path; a path nobody has falls back to the one armature bone with the
        // same object name that no file entry took (two of them: not found). Never changes anything.
        internal static TransformsLoad Plan(TransformsFileData data, GameObject avatar, string fileName)
        {
            var load = new TransformsLoad { avatar = avatar, fileName = fileName };
            if (data == null || avatar == null)
                return load;
            List<BoneEntry> bones = BoneTransforms.List(avatar, true);
            var taken = new HashSet<string>();
            foreach (TransformsFileBone fb in data.bones)
            {
                if (fb == null)
                    continue;
                string filePath = fb.path ?? "";
                BoneEntry b = bones.Find(x => x.path == filePath);
                if (b == null)
                {
                    List<BoneEntry> same = bones.FindAll(x => LastName(x.path) == LastName(filePath) && !taken.Contains(x.path)
                        && !data.bones.Any(o => o != null && o != fb && (o.path ?? "") == x.path));
                    if (same.Count == 1)
                    {
                        b = same[0];
                        load.byName.Add(filePath + " -> " + b.path);
                    }
                }
                if (b == null)
                {
                    load.notFound.Add((filePath.Length > 0 ? filePath : "(root)") + ": bone not found");
                    continue;
                }
                taken.Add(b.path);
                if (!Finite(fb.position) || !Finite(fb.scale) || !Finite(fb.rotation) || (fb.hasMaScale && !Finite(fb.maScale)))
                {
                    load.notFound.Add(b.path + ": not a number");
                    continue;
                }
                if (fb.hasMaScale && !b.hasMa && (fb.maScale - Vector3.one).sqrMagnitude > BoneTransforms.Eps * BoneTransforms.Eps)
                    load.notFound.Add(b.path + ": MA Scale Adjuster missing on the avatar's bone");
                Quaternion rot = fb.rotation.normalized;
                var e = new TransformsEntry
                {
                    path = b.path, filePath = filePath, bone = b.bone, group = b.group,
                    fromPos = b.pos, toPos = fb.position, fromRot = b.rot, toRot = rot, fromScale = b.scale, toScale = fb.scale,
                    fromMa = b.maScale, toMa = fb.maScale
                };
                e.posDiff = (e.fromPos - e.toPos).sqrMagnitude > BoneTransforms.Eps * BoneTransforms.Eps;
                e.rotDiff = Quaternion.Angle(e.fromRot, e.toRot) > 0.01f;
                e.scaleDiff = (e.fromScale - e.toScale).sqrMagnitude > BoneTransforms.Eps * BoneTransforms.Eps;
                e.maDiff = fb.hasMaScale && b.hasMa && (e.fromMa - e.toMa).sqrMagnitude > BoneTransforms.Eps * BoneTransforms.Eps;
                if (e.posDiff || e.rotDiff || e.scaleDiff || e.maDiff)
                    load.entries.Add(e);
                else
                    load.same++;
            }
            return load;
        }

        // Sets the ticked values in one Undo step. skip holds Key(path) for a whole bone and Key(path, kind) for one kind. Returns how many
        // bones changed.
        internal static int Apply(TransformsLoad load, HashSet<string> skip)
        {
            if (load == null || load.entries.Count == 0)
                return 0;
            Undo.IncrementCurrentGroup();   // a slider edit of the same frame stays its own step
            Undo.SetCurrentGroupName("Load transforms");
            int group = Undo.GetCurrentGroup();
            int count = 0;
            foreach (TransformsEntry e in load.entries)
            {
                if (e.bone == null || (skip != null && skip.Contains(Key(e.path))))
                    continue;
                bool done = false;
                bool pos = e.posDiff && (skip == null || !skip.Contains(Key(e.path, KindPosition)));
                bool rot = e.rotDiff && (skip == null || !skip.Contains(Key(e.path, KindRotation)));
                bool scl = e.scaleDiff && (skip == null || !skip.Contains(Key(e.path, KindScale)));
                bool ma = e.maDiff && (skip == null || !skip.Contains(Key(e.path, KindMa)));
                if (pos || rot || scl)
                {
                    Undo.RecordObject(e.bone, "Load transforms");
                    if (pos) e.bone.localPosition = e.toPos;
                    if (rot) e.bone.localRotation = e.toRot;
                    if (scl) e.bone.localScale = e.toScale;
                    EditorUtility.SetDirty(e.bone);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(e.bone);
                    done = true;
                }
                if (ma && BoneTransforms.SetMaScale(e.bone, e.toMa))
                    done = true;
                if (done)
                    count++;
            }
            Undo.CollapseUndoOperations(group);
            return count;
        }
    }
}

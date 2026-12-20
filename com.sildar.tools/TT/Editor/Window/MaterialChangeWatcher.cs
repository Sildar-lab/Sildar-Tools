using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sildar.ToggleTweak.Editor
{
    // Material change watcher (eyedropper in the material property picker): finds which shader property the user
    // changes in the Material inspector. The Undo hook sees nothing there, so the watcher compares the values every frame.
    // It also keeps a JSON copy of each material (values, keywords, render queue, tags) to put everything back.

    // One change found by the watcher: the material, the shader property name and the Vector part (0-3, or -1).
    internal struct MaterialChange
    {
        public Material material;
        public string property;
        public int part;
    }

    internal class MaterialChangeWatcher
    {
        private class Entry
        {
            public Material material;
            public string json;
            public Shader shader;
            public string[] names;
            public ShaderPropertyType[] types;
            public Vector4[] values;
            public Dictionary<string, string> marks;
        }

        // The Animated / Renamed markers are read through the shader adapter (a SerializedObject per read), so only on
        // every MarkEveryPolls-th poll; a click on a marker stays visible until the next check.
        private const int MarkEveryPolls = 3;
        private int polls;

        private readonly List<Entry> entries = new List<Entry>();

        public MaterialChangeWatcher(IEnumerable<Material> materials)
        {
            if (materials == null)
                return;
            foreach (Material material in materials)
            {
                if (material == null || entries.Exists(e => e.material == material))
                    continue;
                var entry = new Entry { material = material, json = EditorJsonUtility.ToJson(material) };
                Snapshot(entry);
                entries.Add(entry);
            }
        }

        public int Count
        {
            get { return entries.Count; }
        }

        // The first changed property since the last snapshot, or false. A material whose shader changed (lock / unlock) is
        // read again and is NOT a pick. The change stays reported until Restore (or a new watcher) puts the values back.
        public bool Poll(out MaterialChange change)
        {
            change = default(MaterialChange);
            bool checkMarks = polls++ % MarkEveryPolls == 0;
            foreach (Entry entry in entries)
            {
                Material material = entry.material;
                if (material == null)
                    continue;
                if (material.shader != entry.shader)
                {
                    entry.json = EditorJsonUtility.ToJson(material);
                    Snapshot(entry);
                    continue;
                }
                for (int i = 0; i < entry.names.Length; i++)
                {
                    Vector4 now = Read(material, entry.names[i], entry.types[i]);
                    Vector4 before = entry.values[i];
                    if (now == before)
                        continue;
                    change = new MaterialChange { material = material, property = entry.names[i], part = -1 };
                    if (entry.types[i] == ShaderPropertyType.Vector)
                    {
                        for (int c = 0; c < 4; c++)
                        {
                            if (now[c] != before[c])
                            {
                                change.part = c;
                                break;
                            }
                        }
                    }
                    return true;
                }
                if (checkMarks && MarkChanged(entry, out change))
                    return true;
            }
            return false;
        }

        // A marker (Animated / Renamed) that is new or changed since the snapshot = the picked property (base name).
        private static bool MarkChanged(Entry entry, out MaterialChange change)
        {
            change = default(MaterialChange);
            Dictionary<string, string> now = ReadMarks(entry.material);
            foreach (KeyValuePair<string, string> mark in now)
            {
                string before;
                if (entry.marks.TryGetValue(mark.Key, out before) && before == mark.Value)
                    continue;
                change = new MaterialChange { material = entry.material, property = mark.Key, part = -1 };
                return true;
            }
            return false;
        }

        private static Dictionary<string, string> ReadMarks(Material material)
        {
            IShaderAdapter adapter = ShaderAdapters.For(material);
            if (adapter == null || !adapter.NeedsAnimatedMark)
                return new Dictionary<string, string>();
            return adapter.GetMarkedProperties(material);
        }

        // Puts the material back as it was when the watcher started: values, keywords, render queue and tags.
        // Never saves the asset. Poll does not report the restore as a change.
        public void Restore(Material material, bool recordUndo = true)
        {
            Entry entry = entries.Find(e => e.material == material);
            if (entry == null || material == null)
                return;
            if (recordUndo)
                Undo.RecordObject(material, "Toggle Tweak: pick property");
            EditorJsonUtility.FromJsonOverwrite(entry.json, material);
            Snapshot(entry, false);
        }

        // Reads the shader's properties (Float, Range, Int, Color, Vector) and their values; once per shader.
        private static void Snapshot(Entry entry, bool rebuildIndex = true)
        {
            Material material = entry.material;
            if (rebuildIndex || entry.shader != material.shader || entry.names == null)
            {
                Shader shader = material.shader;
                var names = new List<string>();
                var types = new List<ShaderPropertyType>();
                int count = shader != null ? shader.GetPropertyCount() : 0;
                for (int i = 0; i < count; i++)
                {
                    ShaderPropertyType type = shader.GetPropertyType(i);
                    if (type == ShaderPropertyType.Texture)
                        continue;
                    names.Add(shader.GetPropertyName(i));
                    types.Add(type);
                }
                entry.shader = shader;
                entry.names = names.ToArray();
                entry.types = types.ToArray();
            }
            entry.values = new Vector4[entry.names.Length];
            for (int i = 0; i < entry.names.Length; i++)
                entry.values[i] = Read(material, entry.names[i], entry.types[i]);
            entry.marks = ReadMarks(material);
        }

        private static Vector4 Read(Material material, string name, ShaderPropertyType type)
        {
            switch (type)
            {
                case ShaderPropertyType.Color:
                    return material.GetColor(name);
                case ShaderPropertyType.Vector:
                    return material.GetVector(name);
                case ShaderPropertyType.Int:
                    return new Vector4(material.GetInteger(name), 0, 0, 0);
                default:
                    return new Vector4(material.GetFloat(name), 0, 0, 0);
            }
        }
    }
}
